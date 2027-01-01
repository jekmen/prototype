using UnityEngine;

namespace SpaceAI2
{
    [RequireComponent(typeof(Rigidbody))]
    public class ShipMotor : MonoBehaviour
    {
        [SerializeField] private ShipProfile profile;

        private const float AccelerationSmoothing = 0.15f;

        private Rigidbody body;
        private ShipInput input = ShipInput.Idle;
        private Vector3 localRates;
        private float power = 1f;
        private Vector3 acceleration;
        private float strafe;

        public ShipProfile Profile
        {
            get => profile;
            set => profile = value;
        }

        public ShipInput Input
        {
            get => input;
            set => input = value.Clamped();
        }

        public Rigidbody Body => body;
        public Vector3 Velocity
        {
#if UNITY_6000_0_OR_NEWER
            get => body.linearVelocity;
            internal set => body.linearVelocity = value;
#else
            get => body.velocity;
            internal set => body.velocity = value;
#endif
        }
        public float Speed => Velocity.magnitude;
        /// <summary>Smoothed acceleration, including the centripetal part of turns. Used for aim prediction.</summary>
        public Vector3 Acceleration => acceleration;
        /// <summary>Share of thrust and turn rate left, 0–1. Large ships lose it with their engines.</summary>
        public float Power
        {
            get => power;
            set => power = Mathf.Clamp01(value);
        }
        public float TargetSpeed => profile.TargetSpeed(input.Throttle, input.Boost);

        public Vector3 NormalizedTurn
        {
            get
            {
                Vector3 rates = Quaternion.Inverse(body.rotation) * body.angularVelocity * Mathf.Rad2Deg;
                return new Vector3(
                    profile.PitchRate > 0f ? -rates.x / profile.PitchRate : 0f,
                    profile.YawRate > 0f ? rates.y / profile.YawRate : 0f,
                    profile.RollRate > 0f ? -rates.z / profile.RollRate : 0f);
            }
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.useGravity = false;
#if UNITY_6000_0_OR_NEWER
            body.linearDamping = 0f;
            body.angularDamping = 0f;
#else
            body.drag = 0f;
            body.angularDrag = 0f;
#endif
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.maxAngularVelocity = 20f;
        }

        private void OnEnable()
        {
            acceleration = Vector3.zero;
            strafe = 0f;
            if (!body.isKinematic)
            {
                Velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private void OnDisable() => input = ShipInput.Idle;

        private void FixedUpdate()
        {
            if (profile == null) return;
            float dt = Time.fixedDeltaTime;
            Vector3 before = Velocity;
            ApplyRotation(dt);
            ApplyVelocity(dt);
            acceleration = Vector3.Lerp(acceleration, (Velocity - before) / dt, 1f - Mathf.Exp(-dt / AccelerationSmoothing));
        }

        private void ApplyRotation(float dt)
        {
            float factor = (input.Boost ? profile.BoostTurnFactor : 1f) * power;
            Vector3 maxRates = new Vector3(profile.PitchRate, profile.YawRate, profile.RollRate) * (factor * Mathf.Deg2Rad);
            Vector3 target = new Vector3(-input.Pitch * maxRates.x, input.Yaw * maxRates.y, -input.Roll * maxRates.z);

            Quaternion rotation = body.rotation;
            localRates = Quaternion.Inverse(rotation) * body.angularVelocity;
            float step = dt / profile.TurnResponse;
            localRates.x = Mathf.MoveTowards(localRates.x, target.x, maxRates.x * step);
            localRates.y = Mathf.MoveTowards(localRates.y, target.y, maxRates.y * step);
            localRates.z = Mathf.MoveTowards(localRates.z, target.z, maxRates.z * step);
            body.angularVelocity = rotation * localRates;
        }

        private void ApplyVelocity(float dt)
        {
            Vector3 forward = body.rotation * Vector3.forward;
            Vector3 right = body.rotation * Vector3.right;
            // Strafe is kept apart from the main velocity, or grip would swing it back onto the nose.
            Vector3 velocity = Velocity - right * strafe;
            float speed = velocity.magnitude;
            Vector3 direction = speed > 0.01f ? velocity / speed : forward;

            direction = Vector3.Slerp(direction, forward, 1f - Mathf.Exp(-profile.Grip * power * dt));
            float target = TargetSpeed;
            float rate = (target > speed ? profile.Acceleration : profile.Deceleration) * power;
            speed = Mathf.MoveTowards(speed, target, rate * dt);

            strafe = Mathf.MoveTowards(strafe, input.Strafe * profile.StrafeSpeed * power, profile.Acceleration * power * dt);
            Velocity = direction * speed + right * strafe;
        }
    }
}
