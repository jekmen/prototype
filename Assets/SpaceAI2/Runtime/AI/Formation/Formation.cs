using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceAI2
{
    public enum SquadOrder { HoldFormation, Cover, Attack, SplitPairs, Regroup }

    /// <summary>A flight of AI wingmen following an AI or player leader. Keep this on an independent object.</summary>
    [AddComponentMenu("SpaceAI2/Formation")]
    public class Formation : MonoBehaviour
    {
        [SerializeField] private FormationProfile profile;
        [SerializeField] private SpaceShip leader;
        [SerializeField] private List<CombatBrain> wingmen = new List<CombatBrain>();
        [Tooltip("Cover: engage enemies within this distance of the leader or attacking the squad.")]
        [SerializeField, Min(0f)] private float coverRadius = 1200f;
        [Tooltip("In split pairs a wingman breaks pursuit to close back up beyond this distance, in metres.")]
        [SerializeField, Min(10f)] private float pairRadius = 300f;
        [Tooltip("While holding formation, narrow to a column when the leader or multiple escorts need to dodge. Restore the selected shape once clear.")]
        [SerializeField] private bool automaticColumn;
        [SerializeField, Min(1f)] private float clearDelay = 4f;

        private readonly List<CombatBrain> members = new List<CombatBrain>();
        private readonly FormationLayout layout = new FormationLayout();
        private AIPilot leaderPilot;
        private SpaceShip trackedLeader;
        private FormationShape? shapeOverride;
        private FormationShape previousShape;
        private float spacing, verticalStep;
        private bool dirty = true;
        private bool rosterDirty;
        private Vector3 origin, velocity;
        private float pairWeight;
        private float clearAfter;
        private float regroupTime;
        private float throttleLimit;
        private int brokenCount;

        public event Action<Formation, CombatBrain> MemberBroke;
        /// <summary>A wingman is back in its slot. The float is the time away in seconds.</summary>
        public event Action<Formation, CombatBrain, float> MemberRejoined;
        public event Action<Formation, SpaceShip> LeaderChanged;

        public FormationProfile Profile
        {
            get => profile;
            set
            {
                if (profile == value) return;
                profile = value;
                shapeOverride = null;
                dirty = true;
            }
        }

        public bool AutomaticColumn { get => automaticColumn; set => automaticColumn = value; }
        public bool Narrowing { get; private set; }
        public FormationShape Shape => Order == SquadOrder.SplitPairs ? FormationShape.Pairs : Narrowing ? FormationShape.Column :
            shapeOverride ?? (profile != null ? profile.Shape : FormationShape.Wedge);
        public bool IsChanging => layout.Changing;
        /// <summary>Profile spacing expanded for the assigned hulls, in metres.</summary>
        public float EffectiveSpacing => layout.Spacing;
        internal AIPilot LeaderPilot => leaderPilot;
        public bool IsAutomatic { get; private set; }
        internal List<CombatBrain> Roster => wingmen;
        internal CombatBrain FlightLead { get; private set; }

        internal void BeginFlight(FormationProfile preset, CombatBrain lead, int capacity)
        {
            IsAutomatic = true;
            FlightLead = lead;
            leader = lead.Ship;
            Profile = preset;
            Priority = null;
            shapeOverride = null;
            Reserve(capacity);
            Cover();
        }

        internal void RosterChanged() => rosterDirty = true;

        internal void ChangeLead(CombatBrain lead)
        {
            if (lead.Formation == this) Detach(lead);
            FlightLead = lead;
            leader = lead.Ship;
            LeaderChanged?.Invoke(this, leader);
        }

        internal void EndFlight()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
            wingmen.Clear();
            FlightLead = null;
            leader = null;
            MemberBroke = null;
            MemberRejoined = null;
            LeaderChanged = null;
        }

        /// <summary>Returns the current occupant of a station, or null if unassigned.</summary>
        public SpaceShip ShipAt(int slot)
        {
            CombatBrain pilot = (uint)slot < members.Count ? layout[slot].Pilot : null;
            return pilot != null ? pilot.Ship : null;
        }

        public SpaceShip Leader => leader;
        /// <summary>Active wingmen in roster order. Each pilot's Slot identifies its station.</summary>
        public IReadOnlyList<CombatBrain> Members => members;
        public SquadOrder Order { get; private set; }
        public SpaceShip OrderTarget { get; private set; }
        public TargetPriority? Priority { get; set; }
        public Vector3 LeaderVelocity => leader != null ? leader.Velocity : Vector3.zero;
        public int BrokenCount => brokenCount;

        public void Setup(FormationProfile shape, SpaceShip lead, IEnumerable<CombatBrain> wings)
        {
            wingmen.Clear();
            if (wings != null)
                foreach (CombatBrain pilot in wings)
                    if (pilot != null && !wingmen.Contains(pilot)) wingmen.Add(pilot);
            Release();
            Profile = shape;
            shapeOverride = null;
            leader = lead;
            Reserve();
        }

        /// <summary>Change only this flight. Repeating an order does not restart a transition.</summary>
        public void SetShape(FormationShape shape) => shapeOverride = shape;
        public void UseProfileShape() => shapeOverride = null;
        /// <summary>Call after changing a custom profile's offsets from code.</summary>
        public void RefreshLayout() => dirty = true;

        public void HoldFormation() => SetOrder(SquadOrder.HoldFormation, null);
        public void Return() => HoldFormation();
        /// <summary>Break pursuit to rejoin. Resume normal protection on arrival or after RejoinTime.</summary>
        public void Regroup() => SetOrder(SquadOrder.Regroup, null);
        public void Cover() => SetOrder(SquadOrder.Cover, null);
        /// <summary>Pair leaders pick their own targets. Their partners guard them until recalled.</summary>
        public void SplitPairs() => SetOrder(SquadOrder.SplitPairs, null);

        /// <summary>Slot zero covers the leader in automatic cover or split pairs. Other pairs cover the preceding pilot.</summary>
        public SpaceShip PairLeader(int slot)
        {
            if (IsAutomatic && Order == SquadOrder.Cover && slot == 0 && members.Count != 0) return leader;
            if (Order != SquadOrder.SplitPairs || (uint)slot >= members.Count || (slot & 1) != 0) return null;
            return slot == 0 ? leader : ShipAt(slot - 1);
        }

        public void Attack(SpaceShip target)
        {
            if (target == null) HoldFormation();
            else SetOrder(SquadOrder.Attack, target);
        }

        public void Attack(SpaceShip target, TargetPriority priority)
        {
            Priority = priority;
            Attack(target);
        }

        private void SetOrder(SquadOrder order, SpaceShip target)
        {
            if (Order == order && OrderTarget == target) return;
            if (Order == SquadOrder.SplitPairs || order == SquadOrder.SplitPairs) dirty = true;
            bool resume = Order == SquadOrder.Regroup && order == SquadOrder.HoldFormation;
            Order = order;
            OrderTarget = target;
            regroupTime = 0f;
            if (!resume) brokenCount = 0;
            for (int i = 0; i < members.Count; i++)
            {
                if (!resume) layout[i].BrokenAt = -1f;
                if (members[i] != null) members[i].ReconsiderOrders();
            }
        }

        public Vector3 SlotPosition(int slot)
        {
            if (leader == null || profile == null) return transform.position;
            if ((uint)slot >= members.Count) return leader.Position + leader.transform.rotation * profile.Slot(slot, Shape);
            return leader.Position + layout[slot].WorldOffset;
        }

        public bool IsBroken(CombatBrain member) => member != null && member.Formation == this &&
            (uint)member.Slot < members.Count && layout[member.Slot].BrokenAt >= 0f;

        internal void GetStation(int slot, out Vector3 position, out Vector3 course, out Vector3 forward)
        {
            ref FormationStation station = ref layout[slot];
            position = origin + station.WorldOffset;
            course = velocity + station.WorldVelocity;
            forward = leader.Snapshot.Forward;
            if (slot > 0 && PairLeader(slot) is SpaceShip partner)
                forward = Vector3.Lerp(forward, partner.Snapshot.Forward, pairWeight).normalized;
        }

        internal bool MayEngage(SpaceShip enemy, SpaceShip pilot, SpaceShip partner, SpaceShip victim)
        {
            if (partner == null && IsAutomatic && Order == SquadOrder.Cover)
            {
                // Intercept contacts near the flight or defend against a close attacker.
                // A distant lock alone should not scatter the wing before the first pass.
                Vector3 contact = enemy.Snapshot.Position;
                float radiusSq = coverRadius * coverRadius;
                return (contact - leader.Snapshot.Position).sqrMagnitude <= radiusSq ||
                    victim == pilot && (contact - pilot.Snapshot.Position).sqrMagnitude <= radiusSq;
            }
            if (partner == null) return Allows(enemy, victim);
            // Only leave station for a direct threat to the element. Limit the pursuit to the pair.
            if (victim != pilot && victim != partner) return false;
            float radius = Mathf.Max(pairRadius, EffectiveSpacing * 2f);
            return (pilot.Snapshot.Position - partner.Snapshot.Position).sqrMagnitude <= radius * radius &&
                (enemy.Snapshot.Position - partner.Snapshot.Position).sqrMagnitude <= coverRadius * coverRadius;
        }

        public bool MayEngage(SpaceShip enemy) => enemy != null && Allows(enemy, CombatBrain.VictimOf(enemy));

        private bool Allows(SpaceShip enemy, SpaceShip victim)
        {
            switch (Order)
            {
                case SquadOrder.Regroup: return false;
                case SquadOrder.HoldFormation: return Protects(victim);
                case SquadOrder.Cover: return (!IsAutomatic && Protects(victim)) ||
                    leader != null && (enemy.Position - leader.Position).sqrMagnitude <= coverRadius * coverRadius;
                default: return true;
            }
        }

        public bool Attacks(SpaceShip enemy) => enemy != null && Protects(CombatBrain.VictimOf(enemy));

        private bool Protects(SpaceShip victim) =>
            victim != null && (victim == leader || CombatBrain.BelongsTo(victim, this));

        private void OnEnable()
        {
            Reserve();
            SpaceAIWorld.Instance.Add(this);
        }

        private void Reserve() => Reserve(wingmen.Count);

        internal void Reserve(int capacity)
        {
            layout.Reserve(capacity);
            if (wingmen.Capacity < capacity) wingmen.Capacity = capacity;
            if (members.Capacity < capacity) members.Capacity = capacity;
        }

        private void OnValidate() => dirty = true;

        private void OnDisable()
        {
            if (SpaceAIWorld.TryGet(out SpaceAIWorld world)) world.Remove(this);
            Release();
        }

        internal static void Detach(CombatBrain brain)
        {
            brain.Formation = null;
            brain.Slot = -1;
            brain.ReconsiderOrders();
        }

        private void Release()
        {
            foreach (CombatBrain member in members)
                if (member != null && member.Formation == this) Detach(member);
            members.Clear();
            layout.Reset();
            Narrowing = false;
            pairWeight = 0f;
            regroupTime = 0f;
            brokenCount = 0;
            if (leaderPilot != null) leaderPilot.FormationThrottle = 1f;
            leaderPilot = null;
            trackedLeader = null;
            dirty = true;
        }

        internal void Tick(float dt)
        {
            if (profile == null)
            {
                if (members.Count != 0 || trackedLeader != null) Release();
                return;
            }

            // Inspector array expansion can duplicate the last entry. Do this once per edit,
            // otherwise the roster comparison would trigger a rebuild every frame.
            if (dirty)
                for (int i = wingmen.Count - 1; i > 0; i--)
                    if (wingmen[i] != null && wingmen.IndexOf(wingmen[i]) < i) wingmen.RemoveAt(i);

            if (!IsAlive(leader))
            {
                PromoteLeader();
                if (!IsAlive(leader) || !isActiveAndEnabled) return;
            }

            bool changedLeader = trackedLeader != leader;
            if (changedLeader)
            {
                if (leaderPilot != null) leaderPilot.FormationThrottle = 1f;
                trackedLeader = leader;
                leader.TryGetComponent(out leaderPilot);
                throttleLimit = profile.LeaderThrottle;
            }

            if (Order == SquadOrder.Attack && (!IsAlive(OrderTarget) || !leader.IsEnemy(OrderTarget))) HoldFormation();
            // The coordinator already validated automatic rosters against this frame's snapshot.
            bool rosterChanged = (!IsAutomatic || rosterDirty) && RefreshMembers();
            rosterDirty = false;
            bool holding = Order == SquadOrder.HoldFormation || Order == SquadOrder.Regroup;
            Narrowing = automaticColumn && holding && members.Count != 0 && NeedsColumn();
            FormationShape shape = Shape;
            bool remap = changedLeader || dirty || previousShape != shape || spacing != profile.Spacing || verticalStep != profile.VerticalStep;
            if (rosterChanged || remap)
            {
                if (!changedLeader && pairWeight > 0f && Order != SquadOrder.SplitPairs)
                    layout.RebasePairs(profile.BreakDistance);
                if (changedLeader && Order == SquadOrder.SplitPairs) pairWeight = 1f;
                layout.Rebuild(this, shape, changedLeader, remap);
                previousShape = shape;
                spacing = profile.Spacing;
                verticalStep = profile.VerticalStep;
                dirty = false;
            }
            origin = leader.Snapshot.Position;
            velocity = leader.Snapshot.Velocity;
            layout.Advance(leader.transform.rotation, profile.FrameTurnRate, dt);
            if (Order == SquadOrder.SplitPairs)
            {
                pairWeight = Mathf.MoveTowards(pairWeight, 1f, dt);
                layout.AdvancePairs(leader.Snapshot, pairWeight, profile.FrameTurnRate, dt);
            }
            else pairWeight = 0f;
            if (holding)
            {
                bool together = UpdateBreaks();
                if (Order == SquadOrder.Regroup)
                {
                    regroupTime += dt;
                    if ((together && !layout.Changing) || regroupTime >= profile.RejoinTime) HoldFormation();
                }
            }
            if (leaderPilot != null)
            {
                bool pacing = holding || IsAutomatic && Order == SquadOrder.Cover;
                float cruise = brokenCount > 0 ? profile.WaitThrottle : profile.LeaderThrottle;
                float limit = pacing && members.Count > 0 ? Mathf.Min(cruise, layout.PaceThrottle) : 1f;
                throttleLimit = Mathf.MoveTowards(throttleLimit, limit, dt * 1.5f);
                leaderPilot.FormationThrottle = throttleLimit;
            }
        }

        private bool NeedsColumn()
        {
            // Reuse the pilots' staggered obstacle probes. Individual avoidance remains immediate.
            int dodging = 0;
            foreach (CombatBrain pilot in members)
                if (pilot.Context.Pilot.Maneuver != ManeuverKind.None) dodging++;
            if ((leaderPilot != null && leaderPilot.Maneuver != ManeuverKind.None) ||
                dodging >= Mathf.Max(1, (members.Count + 2) / 3))
            {
                clearAfter = Time.time + clearDelay;
                return true;
            }
            return Narrowing && Time.time < clearAfter;
        }

        private void PromoteLeader()
        {
            CombatBrain heir = null;
            foreach (CombatBrain wingman in wingmen)
                if (Available(wingman) && (heir == null || (uint)wingman.Slot < (uint)heir.Slot)) heir = wingman;
            if (heir == null)
            {
                if (members.Count != 0 || trackedLeader != null) Release();
                return;
            }

            // Preserve a disabled AI leader as a reserve wingman if its ship respawns.
            int index = wingmen.IndexOf(heir);
            wingmen[index] = leader != null && leader.TryGetComponent(out CombatBrain former) ? former : null;
            if (wingmen[index] != null) heir.TakeOverNavigation(wingmen[index]);
            leader = heir.Ship;
            Detach(heir);
            LeaderChanged?.Invoke(this, leader);
        }

        private bool Available(CombatBrain pilot) => IsAlive(pilot) && pilot.Ship != null &&
            pilot.Ship.isActiveAndEnabled && (pilot.Formation == null || pilot.Formation == this);

        private bool RefreshMembers()
        {
            // The common case is a linear comparison, no search for free slots.
            int active = 0;
            bool changed = false;
            foreach (CombatBrain pilot in wingmen)
            {
                if (!Available(pilot) || pilot.Ship == leader) continue;
                if (active >= members.Count || members[active] != pilot || pilot.Formation != this)
                {
                    changed = true;
                    break;
                }
                active++;
            }
            if (!changed && active == members.Count) return false;

            foreach (CombatBrain old in members)
                if (old != null && old.Formation == this &&
                    (!Available(old) || old.Ship == leader || !wingmen.Contains(old))) Detach(old);
            members.Clear();
            foreach (CombatBrain pilot in wingmen)
            {
                if (!Available(pilot) || pilot.Ship == leader) continue;
                if (pilot.Formation != this)
                {
                    pilot.Formation = this;
                    pilot.Slot = -1;
                    pilot.ReconsiderOrders();
                }
                members.Add(pilot);
            }
            return true;
        }

        private bool UpdateBreaks()
        {
            float join = profile.JoinDistance * profile.JoinDistance;
            float leave = Mathf.Max(join, profile.BreakDistance * profile.BreakDistance);
            brokenCount = 0;
            bool together = true;
            for (int i = 0; i < members.Count; i++)
            {
                ref FormationStation s = ref layout[i];
                float error = (origin + s.WorldOffset - s.Pilot.Ship.Snapshot.Position).sqrMagnitude;
                if (error >= join) together = false;
                if (s.BrokenAt >= 0f)
                {
                    if (error >= join) { brokenCount++; continue; }
                    float elapsed = Time.time - s.BrokenAt;
                    s.BrokenAt = -1f;
                    MemberRejoined?.Invoke(this, s.Pilot, elapsed);
                }
                else if (error > leave)
                {
                    s.BrokenAt = Time.time;
                    brokenCount++;
                    MemberBroke?.Invoke(this, s.Pilot);
                }
            }
            return together;
        }

        private static bool IsAlive(Behaviour component) => component != null && component.isActiveAndEnabled;

        private void OnDrawGizmosSelected()
        {
            if (leader == null || profile == null) return;
            int count = Application.isPlaying ? members.Count : wingmen.Count;
            for (int i = 0; i < count; i++)
            {
                Vector3 slot = SlotPosition(i);
                Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.7f);
                Gizmos.DrawWireCube(slot, Vector3.one * leader.Radius);
                Gizmos.DrawLine(leader.Position, slot);
                CombatBrain wing = Application.isPlaying ? layout[i].Pilot : wingmen[i];
                if (wing == null) continue;
                Gizmos.color = IsBroken(wing) ? Color.red : Color.green;
                Gizmos.DrawLine(slot, wing.transform.position);
            }
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.15f);
            Gizmos.DrawWireSphere(leader.Position, coverRadius);
        }
    }
}
