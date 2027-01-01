using UnityEngine;

namespace SpaceAI2
{
    /// <summary>Continuous stick and bank control shared across the pilot's changes of intent.</summary>
    internal struct PilotSteering
    {
        private const float BankHysteresis = 0.25f;
        private bool pullDown;

        public ShipInput Aim(ShipMotor motor, Vector3 direction, float? rollError, float gain, float lead,
            float bankStart, float bankFull, float levelGain, float limit)
        {
            Quaternion inverse = Quaternion.Inverse(motor.Body.rotation);
            Vector3 local = inverse * direction.normalized;
            float angle = direction.sqrMagnitude > 0.0001f ? Mathf.Acos(Mathf.Clamp(local.z, -1f, 1f)) : 0f;
            float bank = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(bankStart, bankFull, angle * Mathf.Rad2Deg));

            // Find the shortest arc. Bound combined deflection so crossing a diagonal
            // cannot abruptly give a pilot an extra 41% turn rate.
            Vector2 pull = new Vector2(local.x, local.y);
            if (pull.sqrMagnitude < 0.000001f && local.z < 0f) pull = Vector2.up;
            pull.Normalize();
            Vector3 rates = inverse * motor.Body.angularVelocity;
            Vector2 stick = Vector2.ClampMagnitude((pull * angle - new Vector2(rates.y, -rates.x) * lead) * gain, limit);

            float roll;
            if (rollError.HasValue)
            {
                // A full roll needs the unwrapped error. Its start and end up vectors coincide.
                roll = gain * rollError.Value;
            }
            else
            {
                // Use negative pitch for a target below the nose. Keep the chosen
                // side through small changes of bearing instead of flipping the wings.
                if (Mathf.Abs(pull.y) > BankHysteresis) pullDown = pull.y < 0f;
                float error = pullDown ? Mathf.Atan2(-pull.x, -pull.y) : Mathf.Atan2(pull.x, pull.y);
                // The projected horizon fades continuously in a vertical climb.
                float level = (inverse * Vector3.up).x;
                roll = Mathf.Lerp(levelGain * level, gain * error, bank);
            }

            return new ShipInput
            {
                Pitch = stick.y,
                Yaw = stick.x,
                Roll = Mathf.Clamp(roll + gain * rates.z * lead, -limit, limit)
            };
        }

        public static ShipInput Blend(ShipInput previous, ShipInput next, float response, float dt, bool emergency = false)
        {
            if (response <= 0f) return next;
            next = next.Clamped();
            float t = 1f - Mathf.Exp(-dt / response);
            next.Pitch = Mathf.Lerp(previous.Pitch, next.Pitch, t);
            next.Yaw = Mathf.Lerp(previous.Yaw, next.Yaw, t);
            next.Roll = Mathf.Lerp(previous.Roll, next.Roll, t);
            if (emergency) return next;
            next.Strafe = BlendThrust(previous.Strafe, next.Strafe, t);
            next.Throttle = BlendThrust(previous.Throttle, next.Throttle, t);
            return next;
        }

        private static float BlendThrust(float previous, float target, float t)
        {
            // Exponential smoothing can stall a few float steps short of idle and cause drift.
            float value = Mathf.Lerp(previous, target, t);
            return t > 0f && Mathf.Abs(target - value) < 0.00001f ? target : value;
        }
    }
}
