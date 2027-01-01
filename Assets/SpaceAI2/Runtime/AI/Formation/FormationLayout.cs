using System;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("SpaceAI2.Tests")]

namespace SpaceAI2
{
    /// <summary>
    /// A station moves in the leader's local frame. Replanning samples both position and velocity
    /// so reversing a command mid-turn does not reset a wingman's steering.
    /// </summary>
    internal struct FormationStation
    {
        public CombatBrain Pilot;
        public Vector3 Offset;
        public Vector3 Velocity;
        public Vector3 Goal;
        public Vector3 WorldOffset;
        public Vector3 WorldVelocity;
        public Quaternion PairFrame;
        public Vector3 PairAngularVelocity;
        public float BrokenAt;
        private Vector3 start, tangent, detour;

        public void Plan(float duration)
        {
            start = Offset;
            tangent = Velocity * duration;
            detour = Vector3.zero;
        }

        // Two stations that would pass too close take opposite sides of the formation plane.
        public void Pass(Vector3 clearance) => detour += clearance;

        public void Sample(float t, float rate)
        {
            if (t >= 1f)
            {
                Offset = Goal;
                Velocity = Vector3.zero;
                return;
            }

            float u = 1f - t;
            Vector3 delta = Goal - start;
            Offset = start + delta * (t * t * (3f - 2f * t)) + tangent * (t * u * u)
                + detour * (16f * t * t * u * u);
            Velocity = (delta * (6f * t * u) + tangent * (u * (1f - 3f * t))
                + detour * (32f * t * u * (1f - 2f * t))) * rate;
        }
    }

    /// <summary>Reuses its working set. Assignment and path separation only run on a layout change.</summary>
    internal sealed class FormationLayout
    {
        private FormationStation[] slots = Array.Empty<FormationStation>();
        private FormationStation[] previous = Array.Empty<FormationStation>();
        private int count;
        private float time, rate;
        private Quaternion orientation;
        private Vector3 angularVelocity;
        private bool moving;

        public bool Changing => moving;
        public ref FormationStation this[int i] => ref slots[i];

        public void Reset()
        {
            Array.Clear(slots, 0, count);
            Array.Clear(previous, 0, count);
            count = 0;
            moving = false;
            angularVelocity = Vector3.zero;
        }

        public void Reserve(int capacity)
        {
            if (slots.Length >= capacity) return;
            Array.Resize(ref slots, capacity);
            Array.Resize(ref previous, capacity);
        }

        public void RebasePairs(float maxDistance)
        {
            Quaternion inverse = Quaternion.Inverse(orientation);
            for (int i = 2; i < count; i += 2)
            {
                ref FormationStation station = ref slots[i];
                Vector3 offset = inverse * station.WorldOffset - station.Offset;
                // A pair in a distant fight must not lengthen everyone else's transition.
                station.Offset += Vector3.ClampMagnitude(offset, maxDistance);
            }
        }

        public void Rebuild(Formation group, FormationShape shape, bool leaderChanged, bool remap)
        {
            var members = group.Members;
            var profile = group.Profile;
            int oldCount = count;
            count = members.Count;
            Reserve(count);
            var temp = slots;
            slots = previous;
            previous = temp;
            if (leaderChanged || oldCount == 0)
            {
                orientation = group.Leader.transform.rotation;
                angularVelocity = Vector3.zero;
            }
            Quaternion inverse = Quaternion.Inverse(orientation);
            Vector3 origin = group.Leader.Position;
            for (int i = 0; i < count; i++)
            {
                CombatBrain pilot = members[i];
                int was = pilot.Slot;
                bool kept = was >= 0 && was < oldCount && ReferenceEquals(previous[was].Pilot, pilot);
                ref FormationStation s = ref slots[i];
                s = kept ? previous[was] : new FormationStation { Pilot = pilot, BrokenAt = -1f };
                if (!kept || leaderChanged)
                {
                    s.Offset = inverse * (pilot.Ship.Position - origin);
                    s.Velocity = Vector3.zero;
                }
                s.Goal = profile.Slot(i, shape);
            }
            Array.Clear(previous, 0, oldCount);

            if (remap && group.Order == SquadOrder.SplitPairs)
                PairByDistance(origin);
            else
                AssignSlots(remap);

            if (group.Order == SquadOrder.SplitPairs)
                for (int i = 2; i < count; i += 2)
                {
                    if (!remap && slots[i].Pilot.Slot == i && slots[i - 1].Pilot.Slot == i - 1) continue;
                    slots[i].PairFrame = leaderChanged ? slots[i - 1].Pilot.transform.rotation : orientation;
                    slots[i].PairAngularVelocity = Vector3.zero;
                }
            PlanTransition(profile, leaderChanged);
        }

        private void PairByDistance(Vector3 leader)
        {
            // A scattered flight can span kilometres. Form elements where the ships are fighting.
            // First cover the leader. Then give each element leader the nearest free partner.
            for (int i = 0; i < count; i += 2)
            {
                Vector3 anchor = i == 0 ? leader : slots[i - 1].Pilot.Ship.Snapshot.Position;
                int partner = i;
                float distance = float.PositiveInfinity;
                for (int j = i; j < count; j++)
                {
                    float d = (slots[j].Pilot.Ship.Snapshot.Position - anchor).sqrMagnitude;
                    if (d >= distance) continue;
                    distance = d;
                    partner = j;
                }
                SwapPilots(i, partner);
            }
        }

        private void AssignSlots(bool remap)
        {
            // Preserve slot ownership when closing holes. On shape changes start from the nearest
            // available points, then un-cross pairs of paths where swapping shortens both trips in total.
            for (int i = 0; i < count; i++)
            {
                int best = i;
                float distance = float.PositiveInfinity;
                for (int j = i; j < count; j++)
                {
                    if (!remap && slots[j].Pilot.Slot == i) { best = j; break; }
                    if (!remap && slots[j].Pilot.Slot >= 0 && slots[j].Pilot.Slot < count) continue;
                    float d = (slots[j].Offset - slots[i].Goal).sqrMagnitude;
                    if (d >= distance) continue;
                    distance = d;
                    best = j;
                }
                SwapPilots(i, best);
            }
            if (remap)
                for (int i = 1; i < count; i++)
                    for (int j = 0; j < i; j++)
                        if (Vector3.Dot(slots[i].Goal - slots[j].Goal, slots[i].Offset - slots[j].Offset) < -0.01f)
                            SwapPilots(i, j);
        }

        private void PlanTransition(FormationProfile profile, bool leaderChanged)
        {
            float longest = 0f;
            for (int i = 0; i < count; i++)
            {
                ref FormationStation s = ref slots[i];
                bool fresh = s.Pilot.Slot < 0;
                s.Pilot.Slot = i;
                // Ships joining from far away must actually fly to the wing. Never slow the whole
                // transition or hide a broken station behind a moving target on the far side of the map.
                if (fresh || (leaderChanged && (s.Goal - s.Offset).sqrMagnitude > 4f * profile.BreakDistance * profile.BreakDistance))
                {
                    s.Offset = s.Goal;
                    s.Velocity = Vector3.zero;
                }
                longest = Mathf.Max(longest, (s.Goal - s.Offset).sqrMagnitude);
            }

            float duration = Mathf.Max(Mathf.Max(0.25f, profile.TransitionTime), 1.5f * Mathf.Sqrt(longest) / Mathf.Max(1f, profile.TransitionSpeed));
            time = 0f;
            rate = 1f / duration;
            moving = longest > 0.0001f;
            for (int i = 0; i < count; i++)
            {
                if (moving) slots[i].Plan(duration);
                else slots[i].Sample(1f, rate);
            }
            if (moving) SeparatePaths(profile.Spacing);
        }

        private void SwapPilots(int a, int b)
        {
            if (a == b) return;
            Vector3 goal = slots[a].Goal;
            FormationStation tmp = slots[a];
            slots[a] = slots[b];
            slots[b] = tmp;
            slots[b].Goal = slots[a].Goal;
            slots[a].Goal = goal;
        }

        private void SeparatePaths(float spacing)
        {
            float clearance = spacing * 0.88f;
            for (int i = 0; i < count; i++)
            {
                for (int j = -1; j < i; j++)
                {
                    Vector3 from = slots[i].Offset - (j < 0 ? Vector3.zero : slots[j].Offset);
                    Vector3 to = slots[i].Goal - (j < 0 ? Vector3.zero : slots[j].Goal);
                    Vector3 path = to - from;
                    float length = path.sqrMagnitude;
                    if (length < 0.01f) continue;
                    float at = -Vector3.Dot(from, path) / length;
                    if (at <= 0f || at >= 1f) continue;
                    Vector3 miss = from + path * at;
                    if (miss.sqrMagnitude >= clearance * clearance) continue;
                    Vector3 normal = Vector3.Cross(from, to);
                    if (normal.sqrMagnitude < 0.01f) normal = TrafficAvoidance.PassingSide(path);
                    Vector3 step = normal.normalized * (Mathf.Sqrt(clearance * clearance - miss.sqrMagnitude) * (j < 0 ? 1f : 0.5f));
                    slots[i].Pass(step);
                    if (j >= 0) slots[j].Pass(-step);
                }
            }
        }

        // A bounded frame keeps a roll from flinging a distant slot across its leader in one frame.
        private static void Turn(ref Quaternion frame, ref Vector3 spin, Quaternion rotation, float turnRate, float dt)
        {
            if (dt <= 0f) return;
            Quaternion next = Quaternion.RotateTowards(frame, rotation, turnRate * dt);
            Quaternion delta = next * Quaternion.Inverse(frame);
            Vector3 omega = new Vector3(delta.x, delta.y, delta.z) * ((delta.w < 0f ? -2f : 2f) / dt);
            spin = Vector3.Lerp(spin, omega, 1f - Mathf.Exp(-8f * dt));
            frame = next;
        }

        public void Advance(Quaternion rotation, float turnRate, float dt)
        {
            Turn(ref orientation, ref angularVelocity, rotation, turnRate, dt);
            if (moving) time = Mathf.Min(1f, time + dt * rate);
            for (int i = 0; i < count; i++)
            {
                ref FormationStation s = ref slots[i];
                if (moving) s.Sample(time, rate);
                s.WorldOffset = orientation * s.Offset;
                s.WorldVelocity = orientation * s.Velocity + Vector3.Cross(angularVelocity, s.WorldOffset);
            }
            if (time >= 1f) moving = false;
        }

        // Each detached element banks about its own leader. Store the result relative to the
        // flight origin so the inspector, origin shifts and the pilot all use the same station.
        public void AdvancePairs(in ShipSnapshot leader, float weight, float turnRate, float dt)
        {
            for (int i = 2; i < count; i += 2)
            {
                ref FormationStation station = ref slots[i];
                ref FormationStation anchor = ref slots[i - 1];
                SpaceShip partner = anchor.Pilot.Ship;
                Turn(ref station.PairFrame, ref station.PairAngularVelocity, partner.transform.rotation, turnRate, dt);
                Vector3 offset = station.PairFrame * (station.Offset - anchor.Offset);
                Vector3 speed = station.PairFrame * (station.Velocity - anchor.Velocity)
                    + Vector3.Cross(station.PairAngularVelocity, offset);
                station.WorldOffset = Vector3.Lerp(station.WorldOffset, partner.Snapshot.Position - leader.Position + offset, weight);
                station.WorldVelocity = Vector3.Lerp(station.WorldVelocity, partner.Snapshot.Velocity - leader.Velocity + speed, weight);
            }
        }
    }
}
