using UnityEngine;

namespace SpaceAI2
{
    public enum ManeuverKind { None, TurnAway, BoostTurn, RollAround, EmergencyBrake, Reverse }

    internal class AvoidanceManeuver
    {
        private const float RecoveryTime = 0.42f;
        private const float EscapeAlignedAngle = 15f;
        private float elapsed, recovery;
        private int clearPath, clearReturn;

        public ManeuverKind Kind { get; private set; }
        public ProbeSide Side { get; private set; }
        public Vector3 Escape { get; private set; }
        public float ReturnRange { get; private set; }

        public bool Active => Kind != ManeuverKind.None;
        public bool Braking => Kind == ManeuverKind.EmergencyBrake || Kind == ManeuverKind.Reverse;

        public void End()
        {
            Kind = ManeuverKind.None;
            recovery = 0f;
        }

        public Vector3 Course(Vector3 desired, float dt, float minimum, float maximum)
        {
            if (Active)
            {
                elapsed += dt;
                if (clearPath == 0 || elapsed < minimum || (clearReturn < 2 && elapsed < maximum))
                    return Escape;

                Kind = ManeuverKind.None;
                recovery = RecoveryTime;
            }
            if (recovery <= 0f) return desired;

            // Advance from the last command so a moving target crossing directly behind
            // the ship cannot flip the whole arc to the opposite side.
            float remaining = Mathf.SmoothStep(0f, 1f, recovery / RecoveryTime);
            recovery = Mathf.Max(0f, recovery - dt);
            if (recovery == 0f || remaining < 0.0001f) return desired;
            float step = 1f - Mathf.SmoothStep(0f, 1f, recovery / RecoveryTime) / remaining;
            Escape = Vector3.Slerp(Escape, desired.normalized, step);
            return Escape;
        }

        // True only when a new escape vector has been selected.
        public bool UpdateReading(in ObstacleReading reading, Vector3 intent, float speed,
            float emergencyTime, float maximum, float randomness)
        {
            if (!reading.Blocked)
            {
                if (!Active) return false;
                clearReturn = reading.ReturnBlocked ? 0 : clearReturn + 1;
                clearPath++;
                // Resume thrust along the escape path even if the shortcut back is still blocked.
                if (Braking && clearPath >= 2) Kind = ManeuverKind.TurnAway;
                return false;
            }

            clearReturn = clearPath = 0;
            float emergencyDistance = Mathf.Max(speed, 1f) * emergencyTime;
            if (Active)
            {
                bool escalate = !Braking && reading.Distance < emergencyDistance;
                if (!escalate && elapsed < maximum &&
                    Vector3.Angle(reading.Probe.Forward, Escape) >= EscapeAlignedAngle) return false;
            }
            else if (TurningClear(reading, intent, emergencyDistance)) return false;

            Choose(reading, emergencyDistance, randomness, intent);
            return true;
        }

        // A banking fighter's velocity trails its nose. Keep an existing turn when the
        // curved probe and the exit on that side are clear beyond a distant tangent hit.
        private static bool TurningClear(in ObstacleReading reading, Vector3 intent, float emergencyDistance)
        {
            ProbeSetup probe = reading.Probe;
            if (reading.Distance <= Mathf.Max(probe.TurnRange * 1.15f, emergencyDistance)) return false;
            Vector3 turn = Vector3.ProjectOnPlane(probe.TurnDirection, probe.Forward);
            if (turn.sqrMagnitude < 0.045f || Vector3.Dot(turn, intent.normalized) < 0.06f) return false;
            float up = Vector3.Dot(turn, probe.Up), right = Vector3.Dot(turn, probe.Right);
            var side = Mathf.Abs(up) > Mathf.Abs(right) ? (up > 0f ? ProbeSide.Up : ProbeSide.Down)
                : (right > 0f ? ProbeSide.Right : ProbeSide.Left);
            return reading.Free(side) >= Mathf.Min(probe.Range, reading.Distance + 2f * probe.Radius);
        }

        private void Choose(in ObstacleReading reading, float emergencyDistance, float randomness, Vector3 intent)
        {
            ProbeSetup probe = reading.Probe;
            // Keep the side of the previous pass in world space even as the pilot rolls.
            Vector3 previous = Active || recovery > 0f ? Vector3.ProjectOnPlane(Escape, probe.Forward).normalized : Vector3.zero;
            Vector3 desired = intent.normalized;
            Vector3 turn = Vector3.ProjectOnPlane(probe.TurnDirection, probe.Forward);
            float best = float.MinValue;
            float longest = Mathf.Max(Mathf.Max(reading.FreeUp, reading.FreeDown), Mathf.Max(reading.FreeLeft, reading.FreeRight));
            float needed = Mathf.Min(longest, reading.Distance + 3f * probe.Radius);
            for (int i = 0; i < 4; i++)
            {
                var side = (ProbeSide)i;
                Vector3 lateral = probe.SideDirection(side);
                float free = reading.Free(side);
                // Never let a preferred bank or random variation win over an open exit.
                if (free < needed) continue;
                float score = 0.65f * Vector3.Dot(reading.Normal, lateral)
                              + 0.55f * Vector3.Dot(previous, lateral)
                              + 0.5f * Vector3.Dot(desired, lateral)
                              + 0.85f * Vector3.Dot(turn, lateral)
                              + Random.value * randomness;
                if (score <= best) continue;
                best = score;
                Side = side;
            }

            // Normally follow the actual clear probe. If boxed in, slow down and turn out on
            // the best available side. A 180-degree aim has no lateral component to steer with.
            if (longest < emergencyDistance) Kind = ManeuverKind.Reverse;
            else if (reading.Distance < emergencyDistance) Kind = ManeuverKind.EmergencyBrake;
            else Kind = ManeuverKind.TurnAway;

            float angle = Kind == ManeuverKind.TurnAway ? ObstacleSensing.SideProbeAngle : 65f;
            float radians = angle * Mathf.Deg2Rad;
            Escape = probe.Forward * Mathf.Cos(radians) + probe.SideDirection(Side) * Mathf.Sin(radians);
            // Slowing for the turn shortens both forward probes. Keep the original reach
            // for the return check so the same obstacle cannot disappear beyond the range.
            ReturnRange = probe.Range;
            elapsed = 0f;
            recovery = 0f;
        }

        public ShipInput Shape(ShipInput steer, float combatThrottle)
        {
            steer.Throttle = Braking ? -1f : combatThrottle;
            if (Braking) steer.Strafe = steer.Yaw;
            return steer;
        }
    }
}
