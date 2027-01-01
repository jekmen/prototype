using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace SpaceAI2
{
    [RequireComponent(typeof(ShipMotor))]
    public class PlayerPilot : MonoBehaviour
    {
        public enum MouseHorizontal { Yaw, Roll }

        [Header("Mouse virtual stick")]
        [SerializeField] private MouseHorizontal mouseHorizontal = MouseHorizontal.Yaw;
        [SerializeField, Min(0.01f)] private float mouseSensitivity = 0.04f;
        [SerializeField, Range(0f, 0.5f)] private float deadZone = 0.05f;
        [SerializeField] private bool invertPitch;
        [Tooltip("Stick recentering speed, 1/s. Zero keeps the stick where the mouse left it.")]
        [SerializeField, Min(0f)] private float recenter = 0f;

        [Header("Keys")]
        [SerializeField] private KeyCode throttleUp = KeyCode.W;
        [SerializeField] private KeyCode throttleDown = KeyCode.S;
        [FormerlySerializedAs("yawLeft")]
        [SerializeField] private KeyCode strafeLeft = KeyCode.A;
        [FormerlySerializedAs("yawRight")]
        [SerializeField] private KeyCode strafeRight = KeyCode.D;
        [SerializeField] private KeyCode rollLeft = KeyCode.Q;
        [SerializeField] private KeyCode rollRight = KeyCode.E;
        [SerializeField] private KeyCode boost = KeyCode.LeftShift;
        [SerializeField] private KeyCode centerStick = KeyCode.Space;
        [SerializeField] private KeyCode fire = KeyCode.Mouse0;
        [SerializeField] private KeyCode launchMissile = KeyCode.Mouse1;

        [Header("Missile lock")]
        [Tooltip("Enemies within this many lock angles of the nose become the seeker's target.")]
        [SerializeField, Min(1f)] private float targetCone = 2f;

        private ShipMotor motor;
        private float commandedSpeed;
        private Vector2 stick;
        private SpaceShip ship;
        private ShipGun gun;
        private MissileLauncher launcher;
        private float nextTargetSearch;
        private readonly List<SpaceShip> nearby = new List<SpaceShip>();

        public Vector2 Stick => stick;
        /// <summary>Speed held on release of the throttle keys, before temporary boost.</summary>
        public float CommandedSpeed => commandedSpeed;
        public float DeadZone => deadZone;

        public MissileLauncher Launcher => launcher;
        public ShipGun Gun => gun;
        public SpaceShip Ship => ship;

        private void Awake()
        {
            motor = GetComponent<ShipMotor>();
            ship = GetComponent<SpaceShip>();
        }

        private void Start()
        {
            gun = GetComponent<ShipGun>();
            launcher = GetComponent<MissileLauncher>();
        }

        private void OnEnable()
        {
            stick = Vector2.zero;
            // Taking over a moving AI ship must not reset its speed. The motor can still be
            // waiting for Awake on a fresh spawn.
            commandedSpeed = motor.Body != null ? motor.Speed : 0f;
            nextTargetSearch = 0f;
            LockCursor(true);
        }

        private void OnDisable()
        {
            LockCursor(false);
            motor.Input = ShipInput.Idle;
            if (gun != null) gun.Trigger = false;
        }

        private void Update()
        {
            if (FlightInput.GetKeyDown(KeyCode.Escape)) LockCursor(false);
            if (FlightInput.GetKeyDown(KeyCode.Mouse0)) LockCursor(true);

            UpdateStick();
            Vector2 axes = ApplyDeadZone(stick);

            float pitch = invertPitch ? -axes.y : axes.y;
            float yaw = 0f;
            float roll = Axis(rollLeft, rollRight);
            if (mouseHorizontal == MouseHorizontal.Yaw) yaw = axes.x;
            else roll += axes.x;

            motor.Input = new ShipInput
            {
                Pitch = pitch,
                Yaw = yaw,
                Roll = roll,
                Throttle = UpdateThrottle(motor.Profile, Axis(throttleDown, throttleUp), Time.deltaTime),
                Strafe = Axis(strafeLeft, strafeRight),
                Boost = FlightInput.GetKey(boost)
            };

            UpdateWeapons();
        }

        internal float UpdateThrottle(ShipProfile profile, float axis, float dt)
        {
            if (profile == null) return -1f;
            float rate = axis > 0f ? profile.Acceleration : profile.Deceleration;
            commandedSpeed = Mathf.Clamp(commandedSpeed + axis * rate * dt, profile.MinSpeed, profile.MaxSpeed);
            return profile.ThrottleFor(commandedSpeed);
        }

        private void UpdateWeapons()
        {
            bool armed = Cursor.lockState == CursorLockMode.Locked;
            if (gun != null) gun.Trigger = armed && FlightInput.GetKey(fire);
            if (launcher == null || launcher.Missile == null) return;

            if (Time.time >= nextTargetSearch)
            {
                nextTargetSearch = Time.time + 0.2f;
                FindLockTarget(launcher.Missile);
            }
            if (armed && FlightInput.GetKeyDown(launchMissile)) launcher.Launch();
        }

        /// <summary>
        /// Locks the ship or part closest to the nose. The current lock keeps a margin so the seeker doesn't hop
        /// between parts a few degrees apart; a part destroyed under the lock gives way at once.
        /// </summary>
        private void FindLockTarget(MissileProfile missile)
        {
            if (!missile.IsGuided || ship == null || !SpaceAIWorld.TryGet(out SpaceAIWorld world))
            {
                launcher.Lock(null, null);
                return;
            }
            float cone = missile.LockAngle * targetCone;
            Vector3 position = ship.Position;
            Vector3 forward = ship.Forward;

            SpaceShip current = launcher.LockTarget;
            Subsystem currentPart = launcher.LockSubsystem;
            if (currentPart != null && currentPart.IsDestroyed) current = null;
            float currentAngle = IsCandidate(current, missile) ? Vector3.Angle(forward, launcher.LockPoint - position) : float.MaxValue;

            world.Registry.Query(position, missile.LockRange, nearby);
            SpaceShip best = null;
            Subsystem bestPart = null;
            float bestAngle = Mathf.Min(cone, currentAngle * 0.5f);
            foreach (SpaceShip other in nearby)
            {
                if (!IsCandidate(other, missile)) continue;
                Consider(other, null, other.Position);
                foreach (Subsystem part in other.Subsystems)
                    if (!part.IsDestroyed) Consider(other, part, part.AimPoint);
            }

            if (best != null) launcher.Lock(best, bestPart);
            else if (currentAngle > cone) launcher.Lock(null, null);

            void Consider(SpaceShip other, Subsystem part, Vector3 point)
            {
                float angle = Vector3.Angle(forward, point - position);
                if (angle >= bestAngle) return;
                bestAngle = angle;
                best = other;
                bestPart = part;
            }
        }

        private bool IsCandidate(SpaceShip other, MissileProfile missile) =>
            other != null && other.isActiveAndEnabled && ship.IsEnemy(other) && other.Radius >= missile.MinTargetRadius &&
            (other.Position - ship.Position).sqrMagnitude <= missile.LockRange * missile.LockRange;

        private void UpdateStick()
        {
            if (FlightInput.GetKeyDown(centerStick)) stick = Vector2.zero;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 mouse = FlightInput.MouseDelta;
                stick.x += mouse.x * mouseSensitivity;
                stick.y += mouse.y * mouseSensitivity;
            }
            if (recenter > 0f) stick = Vector2.Lerp(stick, Vector2.zero, 1f - Mathf.Exp(-recenter * Time.deltaTime));
            stick = Vector2.ClampMagnitude(stick, 1f);
        }

        private Vector2 ApplyDeadZone(Vector2 value)
        {
            float magnitude = value.magnitude;
            if (magnitude <= deadZone) return Vector2.zero;
            return value / magnitude * ((magnitude - deadZone) / (1f - deadZone));
        }

        private static float Axis(KeyCode negative, KeyCode positive) =>
            (FlightInput.GetKey(positive) ? 1f : 0f) - (FlightInput.GetKey(negative) ? 1f : 0f);

        private static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
