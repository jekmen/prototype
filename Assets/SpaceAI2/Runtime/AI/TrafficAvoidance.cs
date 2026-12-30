using System.Collections.Generic;
using UnityEngine;

namespace SpaceAI2
{
    /// <summary>Local steering from relative motion. No physics queries or per-contact allocations.</summary>
    internal struct TrafficAvoidance
    {
        private const float TurnHorizon = 0.55f;
        private const float BrakeThreshold = 0.25f;
        private const float MaxTurnMargin = 50f;

        private Vector3 push;
        private float brake;

        public bool Separating => push.sqrMagnitude > 0.01f;

        public Vector3 Course(Vector3 desired, bool avoidingObstacle)
        {
            if (push.sqrMagnitude < 0.0001f) return desired;
            // Traffic must not cancel the escape direction when a rock is close.
            return desired.normalized + Vector3.ClampMagnitude(push * 2.5f, avoidingObstacle ? 0.55f : 1.8f);
        }

        public void Apply(ref ShipInput input, Vector3 right, bool avoidingObstacle)
        {
            if (Separating && !avoidingObstacle) input.Strafe = Vector3.Dot(push, right) * 2f;
            if (brake <= BrakeThreshold) return;
            input.Boost = false;
            input.Throttle = Mathf.Min(input.Throttle, 1f - brake * 3f);
        }

        public void Scan(SpaceShip ship, ShipRegistry registry, float horizon, float clearance, List<SpaceShip> scratch)
        {
            this = default;
            if (horizon <= 0f) return;
            ref readonly ShipSnapshot self = ref ship.Snapshot;
            float range = (self.Velocity.magnitude + registry.MaxSpeed) * horizon;
            registry.Query(self.Position, range + (self.Radius + registry.MaxRadius) * clearance, scratch);

            foreach (SpaceShip other in scratch)
            {
                if (ReferenceEquals(ship, other)) continue;
                ref readonly ShipSnapshot state = ref other.Snapshot;
                Vector3 offset = state.Position - self.Position;
                Vector3 relative = state.Velocity - self.Velocity;
                float closing = -Vector3.Dot(offset, relative);
                float safe = (self.Radius + state.Radius) * clearance;
                if (closing <= 0f && offset.sqrMagnitude > 4f * safe * safe) continue;

                float time = Mathf.Clamp(closing / Mathf.Max(relative.sqrMagnitude, 1f), 0f, horizon);
                Vector3 miss = offset + relative * time;
                float speed = relative.magnitude;
                float nearby = safe + (speed + MaxTurnMargin) * TurnHorizon;
                if (offset.sqrMagnitude < nearby * nearby)
                    CheckTurn(offset, relative, state.Acceleration - self.Acceleration, horizon, ref time, ref miss);

                // Allow space for both ships to bank before their paths cross.
                float margin = safe + Mathf.Min(0.7f, time) * Mathf.Min(MaxTurnMargin, speed * 0.22f);
                if (miss.sqrMagnitude >= margin * margin) continue;
                float distance = miss.magnitude;
                Vector3 away = distance > 0.1f ? -miss / distance : PassingSide(relative);
                float urgency = (1f - distance / margin) * (1f - time / horizon);

                // Wingmen can be very close yet have almost no relative speed.
                float proximity = 1f - offset.magnitude / safe;
                if (proximity > urgency)
                {
                    away = -offset.normalized;
                    urgency = proximity;
                }
                push += away * urgency;
                if (Vector3.Dot(offset, self.Forward) > 0f && ship.IsAlly(other))
                    brake = Mathf.Max(brake, urgency);
            }
        }

        // Two turning ships can miss along both tangents and still collide inside the turn.
        private static void CheckTurn(Vector3 offset, Vector3 relative, Vector3 acceleration, float horizon,
            ref float time, ref Vector3 miss)
        {
            horizon = Mathf.Min(horizon, TurnHorizon);
            Vector3 chord = relative + acceleration * (0.5f * horizon);
            float closest = -Vector3.Dot(offset, chord) / Mathf.Max(chord.sqrMagnitude, 1f);
            if (closest <= 0f || closest >= horizon) return;
            Vector3 curvedMiss = offset + (relative + acceleration * (0.5f * closest)) * closest;
            if (curvedMiss.sqrMagnitude >= miss.sqrMagnitude) return;
            time = closest;
            miss = curvedMiss;
        }

        // Reversing the relative velocity gives the opposite passing side in a symmetric head-on.
        public static Vector3 PassingSide(Vector3 relative)
        {
            Vector3 axis = Mathf.Abs(relative.normalized.y) > 0.9f ? Vector3.forward : Vector3.up;
            return Vector3.Cross(relative, axis).normalized;
        }
    }
}
