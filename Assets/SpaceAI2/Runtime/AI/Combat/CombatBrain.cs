using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceAI2
{
    /// <summary>
    /// Utility AI for dogfights: picks a target, watches for threats and every reaction interval switches to the
    /// best-scoring behavior, with hysteresis, a minimum commit time and fatigue for behaviors that run too long.
    /// </summary>
    [RequireComponent(typeof(AIPilot))]
    public partial class CombatBrain : MonoBehaviour, IPilotBrain
    {
        [SerializeField, Min(100f)] private float sensorRange = 4000f;
        [SerializeField, Min(0.1f)] private float targetInterval = 1f;
        [Tooltip("Seconds a pilot stays on a target before it considers another one.")]
        [SerializeField, Min(0f)] private float targetCommitTime = 5f;
        [Tooltip("How much better another target must score to take the pilot off the current one.")]
        [SerializeField, Min(0f)] private float targetSwitchMargin = 0.4f;
        [Tooltip("Area to patrol when there is nothing to fight. Defaults to the spawn point.")]
        [SerializeField] private Transform patrolCenter;
        [SerializeField, Min(10f)] private float patrolRadius = 800f;
        [Tooltip("Attack large ships in runs from their turrets' dead zones instead of dogfighting them.")]
        [SerializeField] private bool useAttackRuns = true;
        [Tooltip("Allow the world to group this pilot with nearby allies. Explicit formations take priority.")]
        [SerializeField] private bool allowAutoFormation = true;

        private const float ThreatCone = 25f;
        private const float RecentDamageTime = 2f;
        private const float FiringChanceAngle = 12f;
        private const float FatigueFactor = 0.3f;
        private const float AwarenessDelay = 4f;
        private const float JoustAspect = 120f;
        private const float JoustFireRange = 0.75f;
        private const float JoustAimError = 2.5f;

        private static readonly List<CombatBrain> active = new List<CombatBrain>();
        // Rebuild on the first scan of a frame, then publish changes before the next pilot decides.
        private static readonly Dictionary<(int side, SpaceShip target), int> engaged = new Dictionary<(int, SpaceShip), int>();
        private static readonly Dictionary<SpaceShip, CombatBrain> brainOf = new Dictionary<SpaceShip, CombatBrain>();
        private static int engagedFrame = -1;
        private static PilotProfile fallbackProfile;

        private readonly CombatContext context = new CombatContext();
        private readonly List<SpaceShip> scratch = new List<SpaceShip>();
        private readonly List<MissileTrack> incoming = new List<MissileTrack>();
        private CombatBehavior[] behaviors;
        private CombatBehavior current;
        private AIPilot pilot;
        private SpaceShip ship;
        private ShipHealth health;
        private MissileLauncher launcher;
        private Vector3 spawnPoint;
        private static readonly Unity.Profiling.ProfilerMarker TargetMarker = new Unity.Profiling.ProfilerMarker("SpaceAI.SelectTarget");
        private static readonly Unity.Profiling.ProfilerMarker DecideMarker = new Unity.Profiling.ProfilerMarker("SpaceAI.Decide");
        private static readonly Unity.Profiling.ProfilerMarker ExecuteMarker = new Unity.Profiling.ProfilerMarker("SpaceAI.Execute");

        private float decisionTimer;
        private float targetTimer;
        private float targetSince;
        private float lastDamageTime = float.NegativeInfinity;
        private SpaceShip lastAttacker;
        private SpaceShip noticedThreat;
        private float noticedSince;

        public event Action<CombatBrain, CombatBehavior, CombatBehavior> BehaviorChanged;
        /// <summary>Raised when the brain picks a new target; the target is null when it has none.</summary>
        public event Action<CombatBrain, SpaceShip> TargetChanged;

        public static IReadOnlyList<CombatBrain> Active => active;
        public IReadOnlyList<CombatBehavior> Behaviors => behaviors;
        public CombatBehavior Current => current;
        public CombatContext Context => context;
        public SpaceShip Target => context.Target;
        // A flight may be assembled by another component before this brain's Awake.
        public SpaceShip Ship => ship ??= GetComponent<SpaceShip>();
        public int Switches { get; private set; }
        /// <summary>Times the pilot dropped a living target for another one.</summary>
        public int TargetSwitches { get; private set; }

        /// <summary>Squad this ship flies in as a wingman, set by the formation.</summary>
        public Formation Formation { get; internal set; }
        public int Slot { get; internal set; } = -1;
        public bool AllowAutoFormation { get => allowAutoFormation; set => allowAutoFormation = value; }
        /// <summary>Automatic flight, including when this pilot is its leader.</summary>
        public Formation AutomaticFlight { get; internal set; }
        internal float SeparatedTime;
        internal static bool TryFind(SpaceShip member, out CombatBrain brain) => brainOf.TryGetValue(member, out brain);
        internal bool CanFormUp => allowAutoFormation && isActiveAndEnabled && pilot.isActiveAndEnabled &&
            ship.Snapshot.Active && ship.Control == ShipControl.AI && ship.Motor.Profile != null &&
            ship.Motor.Power > 0f && !IsAlive(ForcedTarget);
        internal bool PaceFlight => Formation == null && (Current is PatrolBehavior or OrderBehavior ||
            Current is InterceptBehavior && AutomaticFlight != null);

        internal void ReconsiderOrders()
        {
            targetTimer = 0f;
            decisionTimer = 0f;
        }

        /// <summary>Overrides target selection while it is alive.</summary>
        public SpaceShip ForcedTarget { get; set; }

        /// <summary>Overrides subsystem selection while it is on the target and intact.</summary>
        public Subsystem ForcedSubsystem { get; set; }

        /// <summary>Overrides the wing's and the profile's subsystem priority when set.</summary>
        public TargetPriority? PriorityOverride { get; set; }

        public TargetPriority Priority =>
            PriorityOverride ?? (Formation != null ? Formation.Priority : null) ?? context.Profile?.SubsystemPriority ?? TargetPriority.Utility;

        public Subsystem TargetSubsystem => context.Subsystem;

        public bool UseAttackRuns
        {
            get => useAttackRuns;
            set => useAttackRuns = value;
        }

        public Vector3 PatrolCenter => patrolCenter != null ? patrolCenter.position : hasPatrolPoint ? patrolPoint : spawnPoint;
        public float PatrolRadius => patrolRadius;
        internal bool RecentlyDamaged => Time.time - lastDamageTime < RecentDamageTime;

        public Transform PatrolArea
        {
            get => patrolCenter;
            set => patrolCenter = value;
        }

        public void ResetPatience() => context.TimeSinceFiringChance = 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            active.Clear();
            engaged.Clear();
            brainOf.Clear();
            engagedFrame = -1;
        }

        private void Awake()
        {
            pilot = GetComponent<AIPilot>();
            ship = GetComponent<SpaceShip>();
            health = GetComponent<ShipHealth>();
            spawnPoint = transform.position;
            SpaceAI.OriginShifted += OnOriginShifted;
            behaviors = new CombatBehavior[]
            {
                new PatrolBehavior(), new InterceptBehavior(), new PursuitBehavior(), new OvershootBehavior(),
                new DefendBehavior(), new ExtendBehavior(), new HeadOnBehavior(), new MergeBehavior(), new SplitSBehavior(),
                new ImmelmannBehavior(), new BarrelRollBehavior(), new FormationBehavior(),
                new MissileEvadeBehavior(), new AttackRunBehavior(), new OrderBehavior(), new FleeBehavior()
            };
            launcher = GetComponent<MissileLauncher>();
            context.Brain = this;
            context.Pilot = pilot;
            context.Ship = ship;
            InitOrders();
        }

        private void OnEnable()
        {
            // ApplySetup can add this component after the pilot is already flying.
            pilot.RefreshBrain();
            active.Add(this);
            brainOf[ship] = this;
            if (health != null) health.Damaged += OnDamaged;
            current = null;
            context.Target = null;
            context.Subsystem = null;
            context.Threat = null;
            context.Danger = null;
            context.MergeTarget = null;
            context.LastMerge = float.NegativeInfinity;
            context.ManeuverReadyAt = 0f;
            context.ExtendReadyAt = 0f;
            context.HasMissile = false;
            context.TimeSinceFiringChance = 0f;
            lastDamageTime = float.NegativeInfinity;
            lastAttacker = null;
            decisionTimer = UnityEngine.Random.value * 0.3f;
            targetTimer = 0f;
        }

        private void OnDestroy() => SpaceAI.OriginShifted -= OnOriginShifted;

        // Kept while disabled too: a destroyed ship can respawn at its spawn point.
        private void OnOriginShifted(Vector3 offset)
        {
            spawnPoint -= offset;
            ShiftOrders(offset);
        }

        private void OnDisable()
        {
            if (engagedFrame == Time.frameCount && Target != null) CountTarget(ship.Side, Target, -1);
            brainOf.Remove(ship);
            active.Remove(this);
            if (health != null) health.Damaged -= OnDamaged;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 1f, 0.3f, 0.25f);
            Gizmos.DrawWireSphere(transform.position, sensorRange);
            Gizmos.color = new Color(0.4f, 1f, 0.4f, 0.25f);
            Gizmos.DrawWireSphere(Application.isPlaying ? PatrolCenter : patrolCenter != null ? patrolCenter.position : transform.position, patrolRadius);
            DrawOrderGizmos();
            if (!Application.isPlaying || context.Target == null) return;
            Gizmos.color = Color.red;
            Vector3 aim = context.Subsystem != null ? context.Subsystem.AimPoint : context.Target.Position;
            Gizmos.DrawLine(transform.position, aim);
        }

        private void OnDamaged(ShipHealth _, HitInfo hit)
        {
            lastDamageTime = Time.time;
            if (hit.Source != null && ship.IsEnemy(hit.Source)) lastAttacker = hit.Source;
        }

        public void Think(AIPilot _, float dt)
        {
            context.Profile = pilot.Profile != null ? pilot.Profile : FallbackProfile();
            context.TimeInBehavior += dt;

            targetTimer -= dt;
            bool lost = context.Target is not null && !IsAlive(context.Target);
            if (targetTimer <= 0f || lost)
            {
                using var targetScope = TargetMarker.Auto();
                SpaceShip previous = context.Target;
                context.Target = SelectTarget();
                if (engagedFrame == Time.frameCount && previous != context.Target)
                {
                    int side = ship.Side;
                    if (previous != null) CountTarget(side, previous, -1);
                    if (context.HasTarget) CountTarget(side, context.Target, 1);
                }
                SelectSubsystem();
                targetTimer = targetInterval;
                if (context.Target != previous)
                {
                    // A live target can leave sensor range or the area an escort protects.
                    lost |= !context.HasTarget;
                    targetSince = Time.time;
                    context.TimeSinceFiringChance = 0f;
                    if (IsAlive(previous) && context.Target != null) TargetSwitches++;
                    TargetChanged?.Invoke(this, context.Target);
                }
            }
            else if (context.Subsystem != null && (context.Subsystem.IsDestroyed || context.Subsystem.Ship != context.Target))
            {
                SelectSubsystem();
            }

            int warned = context.HasMissile ? context.Missile.Id : 0;
            SenseMissiles();
            bool newMissile = context.HasMissile && context.Missile.Id != warned;

            UpdateOrder();
            decisionTimer -= dt;
            bool decide = decisionTimer <= 0f || current == null || current.Finished || lost || newMissile;
            if (decide)
            {
                using var senseScope = DecideMarker.Auto();
                FindThreat();
                FindDanger();
            }
            UpdateGeometry();
            UpdatePatience(dt);

            if (decide)
            {
                using var decideScope = DecideMarker.Auto();
                Decide();
                decisionTimer = context.Profile.ReactionTime;
            }
            // Head-on both sides would hit almost every shot and trade kills, so a joust is a short, inaccurate burst.
            bool joust = context.HasTarget && context.Aspect > JoustAspect;
            pilot.FireRangeScale = joust ? JoustFireRange : 1f;
            pilot.ExtraAimError = joust ? JoustAimError : 0f;
            pilot.FireSubsystem = context.Subsystem;
            using (ExecuteMarker.Auto()) current.Execute(context, dt);
            UpdateLauncher();
        }

        /// <summary>Picks the noticed missile closest to impact. Pilots notice a launch only after their warning delay.</summary>
        private void SenseMissiles()
        {
            context.HasMissile = false;
            if (engagement == Engagement.Passive || !MissileSystem.TryGet(out MissileSystem system)) return;
            system.GetIncoming(ship, incoming);
            float soonest = float.PositiveInfinity;
            foreach (MissileTrack missile in incoming)
            {
                if (missile.Age < context.Profile.MissileWarningDelay) continue;
                Vector3 offset = ship.Position - missile.Position;
                float distance = offset.magnitude;
                float closing = Vector3.Dot(missile.Velocity - ship.Velocity, offset / Mathf.Max(distance, 0.01f));
                float timeToGo = closing > 1f ? distance / closing : 60f;
                if (context.HasMissile && timeToGo >= soonest) continue;
                context.HasMissile = true;
                context.Missile = missile;
                soonest = timeToGo;
            }
            context.MissileTimeToGo = soonest;
        }

        private void UpdateLauncher()
        {
            if (launcher == null || launcher.Missile == null) return;
            MissileProfile missile = launcher.Missile;
            SpaceShip target = context.Target;
            if (target != null && target.Radius < missile.MinTargetRadius) target = null;
            launcher.LockTarget = target;
            if (target == null || !launcher.CanLaunch) return;
            if (context.Distance < missile.MinRange || context.Distance > missile.LockRange) return;
            if (!missile.IsGuided && context.AngleOff > 3f) return;
            // Long head-on shots are easy to beam; wait until the closure leaves less time to react.
            if (context.Aspect > 120f && context.Distance > missile.LockRange * 0.5f) return;
            if (MissileSystem.TryGet(out MissileSystem system) && system.IsTracking(ship, target)) return;
            launcher.Launch();
        }

        private static bool IsAlive(SpaceShip other) => other != null && other.isActiveAndEnabled;

        private static PilotProfile FallbackProfile()
        {
            if (fallbackProfile == null)
            {
                fallbackProfile = ScriptableObject.CreateInstance<PilotProfile>();
                fallbackProfile.hideFlags = HideFlags.HideAndDontSave;
            }
            return fallbackProfile;
        }

        private void Decide()
        {
            PilotProfile profile = context.Profile;
            bool canContinue = current != null && !current.Finished && (context.HasTarget || !current.Offensive);
            CombatBehavior best = null;
            float bestScore = float.MinValue;
            foreach (CombatBehavior behavior in behaviors)
            {
                if (behavior == current && !canContinue)
                {
                    behavior.LastScore = 0f;
                    continue;
                }
                float score = behavior.Score(context);
                if (behavior == current)
                {
                    if (context.TimeInBehavior > behavior.MaxTime) score *= FatigueFactor;
                    else score += profile.Hysteresis;
                }
                behavior.LastScore = score;
                if (score > bestScore)
                {
                    best = behavior;
                    bestScore = score;
                }
            }

            if (best == current) return;
            bool committed = canContinue && context.TimeInBehavior < profile.MinCommitTime && !best.Urgent;
            if (!committed) Switch(best);
        }

        private void Switch(CombatBehavior next)
        {
            CombatBehavior previous = current;
            current = next;
            context.TimeInBehavior = 0f;
            if (previous != null) Switches++;
            next.Enter(context);
            BehaviorChanged?.Invoke(this, previous, next);
        }

        private SpaceShip SelectTarget()
        {
            if (engagement == Engagement.Flee || engagement == Engagement.Passive) return null;
            if (IsAlive(ForcedTarget) && ship.IsEnemy(ForcedTarget)) return ForcedTarget;
            Formation formation = Formation;
            if (formation != null && formation.Order == SquadOrder.Regroup) return null;
            if (formation != null && formation.Order == SquadOrder.Attack && IsAlive(formation.OrderTarget) &&
                ship.IsEnemy(formation.OrderTarget))
                return formation.OrderTarget;

            if (!SpaceAIWorld.TryGet(out SpaceAIWorld world)) return null;
            Vector3 position = ship.Snapshot.Position;
            SpaceShip held = Target;
            SpaceShip partner = formation != null ? formation.PairLeader(Slot) : null;
            // A committed pilot can validate one contact instead of scoring the whole sensor volume.
            if (IsAlive(held) && Time.time - targetSince < targetCommitTime &&
                context.TimeSinceFiringChance < context.Profile.Patience &&
                (held.Snapshot.Position - position).sqrMagnitude <= sensorRange * sensorRange &&
                ship.IsEnemy(held))
            {
                SpaceShip victim = VictimOf(held);
                if ((formation == null || formation.MayEngage(held, ship, partner, victim)) && MayFight(held, victim))
                    return held;
            }

            Vector3 forward = ship.Snapshot.Forward;
            world.Registry.Query(position, sensorRange, scratch);
            RefreshEngagement();
            int side = ship.Side;
            float weaponRange = WeaponRange();
            float teamwork = context.Profile.Teamwork;
            bool hitRecently = Time.time - lastDamageTime < RecentDamageTime * 2f;
            SpaceShip best = null;
            float bestScore = float.MinValue;
            float heldScore = float.MinValue;
            foreach (SpaceShip enemy in scratch)
            {
                if (!ship.IsEnemy(enemy) || !enemy.isActiveAndEnabled) continue;
                SpaceShip victim = VictimOf(enemy);
                if (formation != null && !formation.MayEngage(enemy, ship, partner, victim)) continue;
                if (!MayFight(enemy, victim)) continue;
                ref readonly ShipSnapshot state = ref enemy.Snapshot;
                Vector3 offset = state.Position - position;
                float distance = Mathf.Max(offset.magnitude, 0.01f);
                Vector3 direction = offset / distance;
                bool holding = ReferenceEquals(enemy, held);
                bool hitMe = hitRecently && ReferenceEquals(enemy, lastAttacker);
                ShipHealth enemyHealth = enemy.Health;
                float damage = enemyHealth != null ? 1f - enemyHealth.Hull / enemyHealth.MaxHull : 0f;
                float score = 1f - distance / sensorRange + 0.3f * Vector3.Dot(forward, direction);
                // Only enemies facing us within the threat cone need an angle calculation.
                if (distance < weaponRange * 1.3f && Vector3.Dot(state.Forward, -direction) > 0.866f)
                    score += 0.8f * Mathf.Clamp01(1f - Vector3.Angle(state.Forward, -direction) / 30f);
                if (hitMe) score += 0.5f;
                score += 0.3f * damage;

                engaged.TryGetValue((side, enemy), out int allies);
                if (holding) allies--;
                if (enemy.Subsystems.Count > 0)
                {
                    // Large hulls support simultaneous passes on different subsystems.
                    score -= 0.25f * allies;
                }
                else
                {
                    bool protectingPartner = partner != null && victim == partner;
                    bool cover = protectingPartner || NeedsCover(enemy, victim, weaponRange);
                    if (protectingPartner) score += teamwork;
                    bool finish = damage >= 0.65f && enemyHealth.Shield <= 0f && distance <= weaponRange;
                    if (cover) score += 0.35f + 0.55f * teamwork;
                    score -= PursuitPenalty(allies, teamwork, cover || finish || hitMe, hitMe);
                }

                if (holding)
                {
                    score += 0.3f;
                    heldScore = score;
                }
                if (score > bestScore)
                {
                    best = enemy;
                    bestScore = score;
                }
            }

            return heldScore > float.MinValue && bestScore < heldScore + targetSwitchMargin ? held : best;
        }

        /// <summary>
        /// Picks the part of a large target to shoot by the priority, preferring damaged parts and spreading the wing
        /// over parts allies are not already on.
        /// </summary>
        private void SelectSubsystem()
        {
            SpaceShip target = context.Target;
            Subsystem forced = ForcedSubsystem;
            if (target == null || target.Subsystems.Count == 0)
            {
                context.Subsystem = null;
                return;
            }
            if (forced != null && !forced.IsDestroyed && forced.Ship == target)
            {
                context.Subsystem = forced;
                return;
            }

            TargetPriority priority = Priority;
            Subsystem best = null;
            float bestScore = 0f;
            if (priority != TargetPriority.Hull)
            {
                foreach (Subsystem part in target.Subsystems)
                {
                    if (part.IsDestroyed) continue;
                    float score = SubsystemValue(part, priority);
                    if (score <= 0f) continue;
                    score += 0.4f * (1f - part.Health / part.MaxHealth);
                    if (part == context.Subsystem) score += 0.2f;
                    foreach (CombatBrain brain in active)
                        if (brain != this && brain.context.Subsystem == part && !ship.IsEnemy(brain.ship)) score -= 0.5f;
                    score -= 0.2f * Vector3.Distance(ship.Position, part.AimPoint) / sensorRange;
                    if (score > bestScore)
                    {
                        best = part;
                        bestScore = score;
                    }
                }
            }
            context.Subsystem = best;
        }

        private float SubsystemValue(Subsystem part, TargetPriority priority)
        {
            ShipTurret turret = part.Turret;
            bool pointDefense = turret != null && turret.Role == TurretRole.PointDefense;
            // A turret busy with an ally or with our missiles is the one hurting the wing right now.
            bool hostile = turret != null && turret.HasTarget && (turret.TargetIsMissile || !ship.IsEnemy(turret.TargetShip));
            float value;
            switch (priority)
            {
                case TargetPriority.PointDefense:
                    value = pointDefense ? 3f : turret != null ? 1f : 0.5f;
                    break;
                case TargetPriority.Turrets:
                    value = turret != null ? 2f : 0.5f;
                    break;
                case TargetPriority.Engines:
                    value = part.Kind == SubsystemKind.Engine ? 3f : turret != null ? 1f : 0.5f;
                    break;
                default:
                    value = pointDefense ? 1.6f : turret != null ? 1f : part.Kind == SubsystemKind.Engine ? 1.2f : 0.5f;
                    break;
            }
            if (hostile) value += 0.8f;
            return value;
        }

        private bool NeedsCover(SpaceShip enemy, SpaceShip victim, float range)
        {
            if (ReferenceEquals(victim, ship) || !IsAlive(victim)) return false;
            if (ReferenceEquals(victim, EscortTarget)) return true;

            ref readonly ShipSnapshot ally = ref victim.Snapshot;
            Vector3 offset = ally.Position - enemy.Snapshot.Position;
            float distanceSq = offset.sqrMagnitude;
            if (distanceSq > range * range) return false;
            // In the ally's rear cone, nose on the ally. A passing head-on contact needs no rescue.
            float distance = Mathf.Sqrt(distanceSq);
            return Vector3.Dot(ally.Forward, offset) > 0.5f * distance &&
                   Vector3.Dot(enemy.Snapshot.Forward, offset) > 0.866f * distance &&
                   Factions.AreAllied(ship, victim);
        }

        private static float PursuitPenalty(int allies, float teamwork, bool support, bool underFire)
        {
            if (allies <= 0) return 0f;
            if (allies == 1) return support ? 0.35f : 0.55f + 0.55f * teamwork;
            // Keep a fallback when every enemy is covered. Self-defense can justify a third fighter.
            return (underFire ? 1.2f : 2.4f) + 0.4f * teamwork + (allies - 2) * 1.5f;
        }

        private static void CountTarget(int side, SpaceShip target, int delta)
        {
            var key = (side, target);
            engaged.TryGetValue(key, out int count);
            if (count + delta > 0) engaged[key] = count + delta;
            else engaged.Remove(key);
        }

        private static void RefreshEngagement()
        {
            if (engagedFrame == Time.frameCount) return;
            engagedFrame = Time.frameCount;
            engaged.Clear();
            foreach (CombatBrain brain in active)
                if (brain.Target != null) CountTarget(brain.ship.Side, brain.Target, 1);
        }

        private void FindThreat()
        {
            context.Threat = null;
            context.ThreatLevel = 0f;
            if (engagement == Engagement.Passive || !SpaceAIWorld.TryGet(out SpaceAIWorld world)) return;

            float range = WeaponRange() * 1.3f;
            Vector3 position = ship.Position;
            world.Registry.Query(position, range, scratch);
            foreach (SpaceShip enemy in scratch)
            {
                // A large ship's nose says nothing about its turrets; attack runs deal with those.
                if (!ship.IsEnemy(enemy) || !enemy.isActiveAndEnabled || enemy.Subsystems.Count > 0) continue;
                ref readonly ShipSnapshot state = ref enemy.Snapshot;
                Vector3 offset = position - state.Position;
                float distance = offset.magnitude;
                float angle = Vector3.Angle(state.Forward, offset);
                if (angle > ThreatCone) continue;

                float level = (1f - angle / ThreatCone) * 0.6f + (1f - distance / range) * 0.4f;
                if (level > context.ThreatLevel)
                {
                    context.Threat = enemy;
                    context.ThreatLevel = level;
                }
            }

            if (RecentlyDamaged && IsAlive(lastAttacker) && lastAttacker.Subsystems.Count == 0 && context.ThreatLevel < 0.7f)
            {
                context.Threat = lastAttacker;
                context.ThreatLevel = 0.7f;
            }

            // A new threat takes a few reaction times to notice; this is what gives better pilots their openings.
            if (context.Threat != noticedThreat)
            {
                noticedThreat = context.Threat;
                noticedSince = Time.time;
            }
            if (context.Threat != null)
                context.ThreatLevel *= Mathf.Clamp01((Time.time - noticedSince) / (context.Profile.ReactionTime * AwarenessDelay));
        }

        private void UpdateGeometry()
        {
            ShipMotor motor = ship.Motor;
            context.WeaponRange = WeaponRange();
            context.TurnRadius = motor.Profile.TurnRadius(motor.Speed);
            context.HullShare = health != null ? health.Hull / health.MaxHull : 1f;

            if (!IsAlive(context.Threat)) context.Threat = null;
            if (context.Threat != null)
            {
                context.ToThreat = context.Threat.Position - ship.Position;
                context.ThreatDistance = context.ToThreat.magnitude;
            }

            if (!IsAlive(context.Danger)) context.Danger = null;
            if (context.Danger != null)
            {
                context.ToDanger = context.Danger.Position - ship.Position;
                context.DangerDistance = context.ToDanger.magnitude;
            }

            SpaceShip target = context.Target;
            if (target == null) return;
            Vector3 toTarget = target.Position - ship.Position;
            float distance = Mathf.Max(toTarget.magnitude, 0.01f);
            context.ToTarget = toTarget;
            context.Distance = distance;
            context.AngleOff = Vector3.Angle(ship.Forward, toTarget);
            context.TargetAngleOff = Vector3.Angle(target.Forward, -toTarget);
            context.Aspect = 180f - context.TargetAngleOff;
            context.Closure = Vector3.Dot(motor.Velocity - target.Velocity, toTarget / distance);
        }

        private void UpdatePatience(float dt)
        {
            if (!context.HasTarget) return;
            bool chance = pilot.FireTarget == context.Target && pilot.HasFiringSolution &&
                          pilot.GunAimAngle < FiringChanceAngle && context.Distance < context.WeaponRange;
            if (chance) context.TimeSinceFiringChance = 0f;
            else if (current != null && current.Offensive) context.TimeSinceFiringChance += dt;
        }

        private float WeaponRange() => pilot.Gun != null && pilot.Gun.Weapon != null ? pilot.Gun.Weapon.Range : 900f;
    }
}
