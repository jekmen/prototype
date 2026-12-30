using UnityEngine;

namespace SpaceAI2
{
    public static class Ballistics
    {
        /// <summary>
        /// Direction to fire a projectile so it meets the target. Projectiles inherit the shooter's velocity,
        /// so position and velocity are relative to the shooter; acceleration is the target's own.
        /// </summary>
        public static bool Intercept(Vector3 relativePosition, Vector3 relativeVelocity, Vector3 targetAcceleration,
            float projectileSpeed, out Vector3 direction, out float time, int iterations = 3)
        {
            direction = relativePosition.sqrMagnitude > 0f ? relativePosition.normalized : Vector3.forward;
            if (!SolveConstantVelocity(relativePosition, relativeVelocity, projectileSpeed, out time)) return false;

            Vector3 predicted = Predict(relativePosition, relativeVelocity, targetAcceleration, time);
            for (int i = 0; i < iterations; i++)
            {
                time = predicted.magnitude / projectileSpeed;
                predicted = Predict(relativePosition, relativeVelocity, targetAcceleration, time);
            }

            if (predicted.sqrMagnitude > 0f) direction = predicted.normalized;
            return true;
        }

        /// <summary>
        /// Solve for a gun on a moving ship. The sight points from the hull centre to the
        /// convergence point, but the projectile's flight starts at the active barrel.
        /// </summary>
        internal static bool InterceptShip(Vector3 offset, Vector3 barrel, Vector3 shooterVelocity, ShipMotor target,
            float muzzleSpeed, out Vector3 direction, out float time, out float convergence)
        {
            Vector3 velocity = target.Velocity;
            Vector3 relative = velocity - shooterVelocity;
            direction = Vector3.zero;
            convergence = 0f;
            if (!SolveConstantVelocity(offset - barrel, relative, muzzleSpeed, out time)) return false;

            // The nose turns before grip brings the velocity around. Average the present
            // pull with the nose's rotation to catch both entry into and exit from a bank.
            float speed = velocity.magnitude;
            Vector3 course = speed > 1f ? velocity / speed : Vector3.zero;
            Vector3 nose = target.Body.rotation * Vector3.forward;
            float grip = target.Profile != null ? target.Profile.Grip * target.Power : 0f;
            Vector3 pull = (nose - course) * grip;
            Vector3 slew = Vector3.Cross(target.Body.angularVelocity, nose);
            Vector3 bend = Vector3.ProjectOnPlane((pull + slew) * 0.5f, course);
            float rate = bend.magnitude;
            Vector3 inward = rate > 0.001f ? bend / rate : Vector3.zero;
            Vector3 thrust = course * Vector3.Dot(target.Acceleration, course);

            // ProjectileSystem sweeps each segment against the body poses at the start of
            // the physics step. Account for half a step on average for crossing targets.
            Vector3 point = offset;
            for (int i = 0; i < 4; i++)
            {
                float t = Mathf.Max(0f, time - Time.fixedDeltaTime * 0.5f);
                Vector3 travel = velocity * t;
                if (rate > 0.001f)
                {
                    float angle = t * rate;
                    travel = (course * Mathf.Sin(angle) + inward * (1f - Mathf.Cos(angle))) * (speed / rate);
                }
                // Speed changes are transient. A short burn should not grow quadratically at long range.
                point = offset - shooterVelocity * time + travel + thrust * (0.5f * t * t / (1f + 3f * t));
                time = (point - barrel).magnitude / muzzleSpeed;
            }

            convergence = point.magnitude;
            if (convergence < 0.001f) return false;
            direction = point / convergence;
            return true;
        }

        public static Vector3 Predict(Vector3 position, Vector3 velocity, Vector3 acceleration, float time) =>
            position + velocity * time + acceleration * (0.5f * time * time);

        private static bool SolveConstantVelocity(Vector3 p, Vector3 v, float speed, out float time)
        {
            // |p + v t| = speed t
            float a = Vector3.Dot(v, v) - speed * speed;
            float b = 2f * Vector3.Dot(p, v);
            float c = Vector3.Dot(p, p);
            time = 0f;

            if (Mathf.Abs(a) < 1e-4f)
            {
                if (b >= 0f) return false;
                time = -c / b;
                return true;
            }

            float discriminant = b * b - 4f * a * c;
            if (discriminant < 0f) return false;
            float root = Mathf.Sqrt(discriminant);
            float t1 = (-b - root) / (2f * a);
            float t2 = (-b + root) / (2f * a);
            time = t1 > 0f && (t1 < t2 || t2 <= 0f) ? t1 : t2;
            return time > 0f;
        }
    }
}
