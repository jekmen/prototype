using UnityEngine;

namespace SpaceAI2
{
    public enum ManeuverKind { None, TurnAway, BoostTurn, RollAround, EmergencyBrake, Reverse }

    internal class AvoidanceManeuver
    {
        public ManeuverKind Kind;
        public ProbeSide Side;
        public Vector3 Escape;
        public float Elapsed;
        public int ClearReadings;

        public bool Active => Kind != ManeuverKind.None;
        public bool Braking => Kind == ManeuverKind.EmergencyBrake || Kind == ManeuverKind.Reverse;

        public void End() => Kind = ManeuverKind.None;

        public void Choose(in ObstacleReading reading, float speed, float emergencyTime, float randomness)
        {
            ProbeSetup probe = reading.Probe;
            float timeToImpact = reading.Distance / Mathf.Max(speed, 1f);
            // Keep the side of the previous pass in world space even as the pilot rolls.
            Vector3 previous = Active ? Vector3.ProjectOnPlane(Escape, probe.Forward).normalized : Vector3.zero;
            float best = float.MinValue;
            float longest = 0f;
            for (int i = 0; i < 4; i++)
            {
                var side = (ProbeSide)i;
                Vector3 lateral = probe.SideDirection(side);
                float free = reading.Free(side);
                longest = Mathf.Max(longest, free);
                float score = Mathf.Min(1f, free / Mathf.Max(1f, reading.Distance + probe.Radius * 3f))
                              + 0.65f * Vector3.Dot(reading.Normal, lateral)
                              + 0.4f * Vector3.Dot(previous, lateral)
                              + Random.value * randomness;
                if (score <= best) continue;
                best = score;
                Side = side;
            }

            // Normally follow the actual clear probe. If boxed in, slow down and turn out on
            // the best available side. A 180-degree aim has no lateral component to steer with.
            if (longest < speed * emergencyTime) Kind = ManeuverKind.Reverse;
            else if (timeToImpact < emergencyTime) Kind = ManeuverKind.EmergencyBrake;
            else Kind = ManeuverKind.TurnAway;

            float angle = Kind == ManeuverKind.TurnAway ? ObstacleSensing.SideProbeAngle : 80f;
            float radians = angle * Mathf.Deg2Rad;
            Escape = probe.Forward * Mathf.Cos(radians) + probe.SideDirection(Side) * Mathf.Sin(radians);
            Elapsed = 0f;
            ClearReadings = 0;
        }

        public ShipInput Shape(ShipInput steer, float combatThrottle)
        {
            steer.Throttle = Braking ? -1f : combatThrottle;
            if (Braking) steer.Strafe = steer.Yaw;
            return steer;
        }
    }
}
