using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceAI2
{
    public enum PursuitMode { Lead, Pure, Lag }

    /// <summary>
    /// Flies the ship through the same stick input as a player. Commands set an intent (direction, throttle, boost);
    /// traffic separation and obstacle avoidance are layered on top, and the gun tracks its own fire target.
    /// An optional <see cref="IPilotBrain"/> on the same object issues the commands every tick.
    /// </summary>
    [RequireComponent(typeof(SpaceShip))]
    public class AIPilot : MonoBehaviour
    {
        private enum Order { None, FlyTo, Pursue, Direct }

        private struct Intent
        {
            public Vector3 Direction;
            public float? RollError;
            public float Throttle;
            public bool Boost;
        }

        [Tooltip("Skill and temperament. Without one the gunnery fields below are used.")]
        [SerializeField] private PilotProfile profile;

        [Header("Steering")]
        [Tooltip("Stick deflection per radian of error.")]
        [SerializeField, Min(0.1f)] private float steerGain = 2.5f;
        [Tooltip("Time constant in seconds for blending flight commands. Zero follows the requested stick directly.")]
        [SerializeField, Min(0f)] private float stickResponse;
        [Tooltip("How far ahead the pilot anticipates its own rotation, in multiples of the ship's turn response.")]
        [SerializeField, Min(0f)] private float anticipation = 0.4f;
        [Tooltip("Angle off the nose where the pilot starts rolling into the turn.")]
        [SerializeField, Range(0f, 90f)] private float bankTurnStart = 10f;
        [Tooltip("Angle off the nose where the pilot banks fully into the turn.")]
        [SerializeField, Range(0f, 180f)] private float bankTurnFull = 40f;
        [SerializeField, Min(0f)] private float levelGain = 0.6f;

        [Header("Navigation")]
        [SerializeField, Min(1f)] private float arrivalRadius = 60f;
        [SerializeField, Min(1f)] private float slowdownDistance = 300f;

        [Header("Pursuit")]
        [SerializeField, Min(0f)] private float pursuitRange = 150f;
        [SerializeField, Min(1f)] private float rangeTolerance = 150f;
        [SerializeField, Min(0f)] private float boostDistance = 1000f;
        [SerializeField, Min(0f)] private float maxLeadTime = 2f;
        [SerializeField, Min(0f)] private float lagTime = 0.6f;

        [Header("Traffic")]
        [Tooltip("Steer clear of ships whose closest approach is less than this many seconds away.")]
        [SerializeField, Min(0f)] private float trafficTime = 1.5f;
        [Tooltip("Desired miss distance from other ships, in multiples of the combined radii.")]
        [SerializeField, Min(1f)] private float trafficClearance = 3f;

        [Header("Obstacle avoidance")]
        [SerializeField] private bool avoidObstacles = true;
        [Tooltip("Seconds of flight the forward probe covers, on top of the turn radius.")]
        [SerializeField, Min(0.1f)] private float lookAheadTime = 2.5f;
        [Tooltip("Probe radius in multiples of the ship radius.")]
        [SerializeField, Min(1f)] private float clearance = 1.5f;
        [Tooltip("Below this time to impact the pilot brakes and uses lateral thrust.")]
        [SerializeField, Min(0.05f)] private float emergencyTime = 0.8f;
        [SerializeField, Range(0f, 1f)] private float maneuverRandomness = 0.3f;
        [SerializeField, Min(0f)] private float minManeuverTime = 0.5f;
        [SerializeField, Min(0.1f)] private float maxManeuverTime = 4f;

        [Header("Gunnery")]
        [Tooltip("Slow random aim wobble, degrees. Overridden by the pilot profile.")]
        [SerializeField, Min(0f)] private float aimError = 0.3f;
        [Tooltip("Fire when the predicted miss is within this many target radii. Overridden by the pilot profile.")]
        [SerializeField, Min(0f)] private float fireTolerance = 1f;
        [Tooltip("Open fire within this share of the weapon range.")]
        [SerializeField, Range(0.1f, 1f)] private float fireRange = 0.9f;
        [SerializeField] private bool checkFriendlyFire = true;

        private const float EscapeAlignedAngle = 15f;

        private readonly AvoidanceManeuver avoidance = new AvoidanceManeuver();
        private readonly List<SpaceShip> scratch = new List<SpaceShip>();
        private const int TrafficInterval = 3;
        private TrafficAvoidance traffic;
        private int trafficFrame = -100;
        private int trafficPhase;
        private ObstacleReading lastReading;

        private SpaceShip ship;
        private ShipMotor motor;
        private ShipGun gun;
        private static readonly Unity.Profiling.ProfilerMarker BrainMarker = new Unity.Profiling.ProfilerMarker("SpaceAI.Brain");
        private static readonly Unity.Profiling.ProfilerMarker SolutionMarker = new Unity.Profiling.ProfilerMarker("SpaceAI.FiringSolution");
        private static readonly Unity.Profiling.ProfilerMarker SteerMarker = new Unity.Profiling.ProfilerMarker("SpaceAI.Steer");

        private IPilotBrain brain;
        private float noiseSeed;
        private PilotSteering steering;
        private float CombatThrottle => profile != null ? profile.CombatThrottle : 0f;
        private Order order;
        private Transform destination;
        private SpaceShip target;
        private SpaceShip fireTarget;
        private PursuitMode pursuitMode;
        private Intent direct;
        private Vector3 solutionDirection;
        private float solutionTime;

        public event Action<AIPilot> Arrived;
        public event Action<AIPilot, ManeuverKind, ProbeSide> ManeuverStarted;

        public ManeuverKind Maneuver => avoidance.Kind;
        public ProbeSide ManeuverSide => avoidance.Side;
        public SpaceShip Ship => ship;
        public ShipGun Gun => gun;
        public SpaceShip Target => target;
        public Transform Destination => destination;
        public PursuitMode PursuitMode => pursuitMode;
        public Vector3 AimPoint { get; private set; }

        /// <summary>Ship the gun shoots at whenever a firing solution lines up, whatever the pilot is doing.</summary>
        public SpaceShip FireTarget
        {
            get => fireTarget;
            set => fireTarget = value;
        }

        /// <summary>Part of the fire target to aim at instead of its center. Ignored once destroyed or on another ship.</summary>
        public Subsystem FireSubsystem { get; set; }

        public bool HasFiringSolution { get; private set; }
        public Vector3 FiringDirection => solutionDirection;

        /// <summary>Angle between the nose and the firing solution, degrees; negative when there is none.</summary>
        public float GunAimAngle { get; private set; } = -1f;

        public PilotProfile Profile
        {
            get => profile;
            set => profile = value;
        }

        public float AimError
        {
            get => profile != null ? profile.AimError : aimError;
            set => aimError = Mathf.Max(0f, value);
        }

        public float FireTolerance => profile != null ? profile.FireTolerance : fireTolerance;
        public float SprayAngle => profile != null ? profile.SprayAngle : 0f;

        /// <summary>Shrinks the open-fire range, e.g. to hold fire in a joust until the pass. Set per tick by a brain.</summary>
        public float FireRangeScale { get; set; } = 1f;

        /// <summary>Extra aim wobble in degrees on top of the profile, e.g. for hard shots like a joust. Set per tick by a brain.</summary>
        public float ExtraAimError { get; set; }

        /// <summary>Caps the throttle, e.g. so a formation leader leaves wingmen speed in reserve. No boost below 1.</summary>
        public float MaxThrottle { get; set; } = 1f;
        // Flight pacing must not overwrite an external throttle limit or block emergency thrust.
        internal float FormationThrottle { get; set; } = 1f;

        public float PursuitRange
        {
            get => pursuitRange;
            set => pursuitRange = Mathf.Max(0f, value);
        }

        public void FlyTo(Transform point)
        {
            order = point != null ? Order.FlyTo : Order.None;
            destination = point;
            target = null;
        }

        public void Pursue(SpaceShip targetShip, PursuitMode mode = PursuitMode.Lead)
        {
            order = targetShip != null ? Order.Pursue : Order.None;
            target = targetShip;
            fireTarget = targetShip;
            pursuitMode = mode;
            destination = null;
        }

        /// <summary>Fly along a world direction. Meant to be refreshed every tick by a brain.</summary>
        public void Direct(Vector3 direction, float throttle = 0f, bool boost = false)
        {
            order = Order.Direct;
            direct = new Intent { Direction = direction, Throttle = throttle, Boost = boost };
            destination = null;
            target = null;
        }

        internal bool CanManeuver => !avoidance.Active && !traffic.Separating;

        internal void Roll(Vector3 direction, float degreesRemaining, float throttle)
        {
            Direct(direction, throttle);
            direct.RollError = degreesRemaining * Mathf.Deg2Rad;
        }

        public void Stop()
        {
            order = Order.None;
            destination = null;
            target = null;
            fireTarget = null;
        }

        private void Awake()
        {
            // Spread the traffic checks of many pilots over frames.
            trafficPhase = UnityEngine.Random.Range(0, TrafficInterval);
            ship = GetComponent<SpaceShip>();
            motor = GetComponent<ShipMotor>();
            gun = GetComponent<ShipGun>();
            brain = GetComponent<IPilotBrain>();
            noiseSeed = UnityEngine.Random.value * 100f;
        }

        private void OnEnable() => SpaceAIWorld.Instance.Add(this);

        private void OnDisable()
        {
            if (SpaceAIWorld.TryGet(out SpaceAIWorld world)) world.Remove(this);
            avoidance.End();
            lastReading = default;
            trafficFrame = -100;
            traffic = default;
            steering = default;
            motor.Input = default;
            if (gun != null) gun.Trigger = false;
        }

        internal void Tick(float dt)
        {
            if (motor.Profile == null) return;
            using (BrainMarker.Auto()) brain?.Think(this, dt);
            using (SolutionMarker.Auto()) UpdateFiringSolution();
            using var steer = SteerMarker.Auto();

            Intent intent;
            switch (order)
            {
                case Order.FlyTo when destination != null:
                    intent = FlyToDestination();
                    break;
                case Order.Pursue when IsValid(target):
                    intent = PursueTarget();
                    break;
                case Order.Direct:
                    intent = direct;
                    if (intent.Direction.sqrMagnitude < 0.0001f) intent.Direction = transform.forward;
                    AimPoint = transform.position + intent.Direction.normalized * 100f;
                    break;
                default:
                    order = Order.None;
                    intent = new Intent { Direction = transform.forward };
                    AimPoint = transform.position + transform.forward * 100f;
                    break;
            }

            if (avoidance.Active)
            {
                avoidance.Elapsed += dt;
                bool clear = avoidance.Elapsed >= minManeuverTime && avoidance.ClearReadings >= 2;
                if (clear || !avoidObstacles || (avoidance.Elapsed >= maxManeuverTime && !lastReading.Blocked))
                    avoidance.End();
            }

            Vector3 desired = avoidance.Active ? avoidance.Escape : intent.Direction;
            Vector3 course = AvoidTraffic(desired);
            float? rollError = CanManeuver ? intent.RollError : null;
            float limit = avoidance.Active || profile == null ? 1f : profile.TurnSkill;

            // Anticipate both the pilot's stick and the motor response. Braking
            // and lateral thrust in an emergency must take effect on this tick.
            float response = avoidance.Braking ? 0f :
                avoidance.Active || traffic.Separating ? stickResponse * 0.4f : stickResponse;
            float lead = motor.Profile.TurnResponse * anticipation + response * 0.5f;
            ShipInput input = steering.Aim(motor, course, rollError, steerGain, lead, bankTurnStart, bankTurnFull, levelGain, limit);
            if (avoidance.Active) input = avoidance.Shape(input, CombatThrottle);
            else
            {
                input.Throttle = intent.Throttle;
                float limitThrottle = FormationThrottle;
                if (limitThrottle < 1f && brain is CombatBrain combat &&
                    (combat.Formation != null || combat.Current is not (PatrolBehavior or OrderBehavior)))
                    limitThrottle = 1f;
                input.Boost = intent.Boost && MaxThrottle >= 1f && limitThrottle >= 1f;
                input.Throttle = Mathf.Min(input.Throttle, limitThrottle);
            }

            traffic.Apply(ref input, transform.right, avoidance.Active);
            input = PilotSteering.Blend(motor.Input, input, response, dt);
            input.Throttle = Mathf.Min(input.Throttle, MaxThrottle);
            UpdateTrigger();
            motor.Input = input;
        }

        internal bool TryPrepareProbes(out ProbeSetup setup)
        {
            setup = default;
            if (!avoidObstacles || motor.Profile == null) return false;

            float speed = motor.Speed;
            Vector3 forward = speed > 1f ? motor.Velocity / speed : transform.forward;
            Vector3 up = Vector3.ProjectOnPlane(transform.up, forward);
            if (up.sqrMagnitude < 0.0001f) up = Vector3.ProjectOnPlane(-transform.forward, forward);
            up.Normalize();

            // Project the flight path through the next part of the turn. Velocity still
            // trails the nose, which itself keeps rotating during the motor response.
            Rigidbody body = motor.Body;
            Vector3 nose = body.rotation * Vector3.forward;
            Vector3 slew = Vector3.Cross(body.angularVelocity, nose);
            Vector3 chord = Vector3.Lerp(forward, nose, 0.7f) + slew * 0.18f;
            float radius = ship.Radius * clearance;
            float range = speed * lookAheadTime + motor.Profile.TurnRadius(speed) * 1.5f;
            float turnRange = Mathf.Min(range, speed * 0.85f);

            setup = new ProbeSetup
            {
                Origin = body.position,
                Forward = forward,
                Up = up,
                Right = Vector3.Cross(up, forward),
                TurnDirection = chord.sqrMagnitude > 0.001f ? chord.normalized : forward,
                TurnRange = turnRange,
                TurnRadius = radius + turnRange * Mathf.Min(0.13f, slew.magnitude * 0.06f),
                Radius = radius,
                Range = range
            };
            return true;
        }

        internal void ReceiveReading(in ObstacleReading reading)
        {
            lastReading = reading;
            float speed = motor.Speed;

            if (!avoidance.Active)
            {
                if (reading.Blocked) StartManeuver(reading, speed);
                return;
            }

            if (!reading.Blocked)
            {
                avoidance.ClearReadings++;
                return;
            }

            avoidance.ClearReadings = 0;
            bool urgent = reading.Distance / Mathf.Max(speed, 1f) < emergencyTime;
            bool escalate = urgent && avoidance.Kind != ManeuverKind.EmergencyBrake && avoidance.Kind != ManeuverKind.Reverse;
            bool exhausted = Vector3.Angle(reading.Probe.Forward, avoidance.Escape) < EscapeAlignedAngle;
            if (escalate || exhausted || avoidance.Elapsed >= maxManeuverTime) StartManeuver(reading, speed);
        }

        private void StartManeuver(in ObstacleReading reading, float speed)
        {
            avoidance.Choose(reading, speed, emergencyTime, maneuverRandomness);
            ManeuverStarted?.Invoke(this, avoidance.Kind, avoidance.Side);
        }

        private static bool IsValid(SpaceShip other) => other != null && other.isActiveAndEnabled;

        private Intent FlyToDestination()
        {
            AimPoint = destination.position;
            Vector3 offset = AimPoint - transform.position;
            float distance = offset.magnitude;

            var intent = new Intent { Direction = offset, Throttle = Mathf.Lerp(-0.5f, 1f, distance / slowdownDistance) };
            float turnRadius = motor.Profile.TurnRadius(motor.Speed);
            if (Vector3.Angle(transform.forward, offset) > 60f && distance < turnRadius * 2.5f) intent.Throttle = -1f;

            if (distance < Mathf.Max(arrivalRadius, ship.Radius * 2f))
            {
                Transform reached = destination;
                Arrived?.Invoke(this);
                if (destination == reached) order = Order.None;
            }
            return intent;
        }

        private Intent PursueTarget()
        {
            Vector3 toTarget = target.Position - transform.position;
            float distance = toTarget.magnitude;
            AimPoint = HasFiringSolution && fireTarget == target
                ? transform.position + solutionDirection * distance
                : target.Position + AimOffset(distance);

            float closing = distance > 0.01f ? Vector3.Dot(target.Velocity - motor.Velocity, toTarget / distance) : 0f;
            return new Intent
            {
                Direction = AimPoint - transform.position,
                // Project the separation through the braking response, in metres.
                Throttle = Mathf.Max(CombatThrottle - 0.65f, (distance + closing * 0.65f - pursuitRange) / rangeTolerance),
                Boost = distance > boostDistance && Vector3.Angle(transform.forward, toTarget) < 20f
            };
        }

        private Vector3 AimOffset(float distance)
        {
            Vector3 velocity = target.Velocity;
            switch (pursuitMode)
            {
                case PursuitMode.Lead:
                    float time = Mathf.Min(distance / Mathf.Max(motor.Speed, 1f), maxLeadTime);
                    return velocity * time;
                case PursuitMode.Lag:
                    return -velocity * lagTime;
                default:
                    return Vector3.zero;
            }
        }

        private Vector3 AvoidTraffic(Vector3 direction)
        {
            // Stagger the neighbour queries across pilots, refreshing immediately after a respawn.
            int frame = Time.frameCount;
            if ((frame + trafficPhase) % TrafficInterval == 0 || frame - trafficFrame > TrafficInterval)
            {
                trafficFrame = frame;
                traffic.Scan(ship, SpaceAIWorld.Instance.Registry, trafficTime, trafficClearance, scratch);
            }
            return traffic.Course(direction, avoidance.Active);
        }

        private void UpdateFiringSolution()
        {
            HasFiringSolution = false;
            GunAimAngle = -1f;
            WeaponProfile weapon = gun != null ? gun.Weapon : null;
            if (weapon == null) return;
            gun.AimDirection = Vector3.zero;
            gun.ConvergeDistance = 0f;
            if (!IsValid(fireTarget) || !ship.IsEnemy(fireTarget)) return;

            Vector3 aim = AimsAtSubsystem ? FireSubsystem.AimPoint : fireTarget.Motor.Body.position;
            Vector3 toTarget = aim - motor.Body.position;
            float distance = toTarget.magnitude;
            if (distance > weapon.Range * 1.5f) return;

            Vector3 direction;
            float time;
            float convergence = distance;
            if (weapon.IsInstant)
            {
                direction = toTarget / Mathf.Max(distance, 0.001f);
                time = 0f;
            }
            else if (!Ballistics.InterceptShip(toTarget, gun.MuzzleOffset, motor.Velocity, fireTarget.Motor,
                         weapon.MuzzleSpeed, out direction, out time, out convergence))
            {
                return;
            }

            solutionDirection = Wobble(direction);
            solutionTime = time;
            HasFiringSolution = true;
            GunAimAngle = Vector3.Angle(transform.forward, solutionDirection);
            gun.AimDirection = solutionDirection;
            gun.ConvergeDistance = convergence;
            gun.FuseTime = weapon.Kind == WeaponKind.Flak ? time : 0f;
        }

        private void UpdateTrigger()
        {
            if (gun == null) return;
            gun.Trigger = false;
            if (!HasFiringSolution) return;

            WeaponProfile weapon = gun.Weapon;
            float distance = Vector3.Distance(FirePoint(out float radius), transform.position);
            float travel = weapon.IsInstant ? distance : weapon.MuzzleSpeed * solutionTime;
            if (travel > weapon.Range * fireRange * FireRangeScale) return;

            Vector3 fireDirection = gun.FireDirection;
            float angle = Vector3.Angle(fireDirection, solutionDirection);
            float miss = angle < 90f ? Mathf.Sin(angle * Mathf.Deg2Rad) * travel : float.MaxValue;
            // Spraying across a fighter's path pays off, but on a subsystem it only spends rounds on the hull around it.
            float spray = AimsAtSubsystem ? 0f : SprayAngle;
            float tolerance = radius * FireTolerance + travel * Mathf.Tan(spray * Mathf.Deg2Rad) +
                              (weapon.Kind == WeaponKind.Flak ? weapon.BlastRadius * 0.5f : 0f);
            if (miss > tolerance) return;
            if (checkFriendlyFire && AllyInLineOfFire(fireDirection, travel)) return;
            if (ObstacleInLineOfFire(fireDirection, travel - fireTarget.Radius * 2f)) return;
            gun.Trigger = true;
        }

        private bool AimsAtSubsystem => FireSubsystem != null && !FireSubsystem.IsDestroyed && FireSubsystem.Ship == fireTarget;

        private Vector3 FirePoint(out float radius)
        {
            if (AimsAtSubsystem)
            {
                radius = FireSubsystem.Radius;
                return FireSubsystem.AimPoint;
            }
            radius = fireTarget.Radius;
            return fireTarget.Position;
        }

        private bool ObstacleInLineOfFire(Vector3 direction, float range)
        {
            if (range <= 0f || !SpaceAIWorld.TryGet(out SpaceAIWorld world)) return false;
            // Ships have rigidbodies, static rocks do not.
            return Physics.Raycast(transform.position, direction, out RaycastHit hit, range, world.ObstacleMask, QueryTriggerInteraction.Ignore) &&
                   hit.rigidbody == null;
        }

        private bool AllyInLineOfFire(Vector3 direction, float range)
        {
            if (!SpaceAIWorld.TryGet(out SpaceAIWorld world)) return false;
            Vector3 origin = transform.position;
            world.Registry.Query(origin + direction * (range * 0.5f), range * 0.5f + 20f, scratch);
            foreach (SpaceShip other in scratch)
            {
                if (other == ship || ship.IsEnemy(other)) continue;
                Vector3 offset = other.Position - origin;
                float along = Vector3.Dot(offset, direction);
                if (along < 0f || along > range) continue;
                if ((offset - direction * along).sqrMagnitude < other.Radius * other.Radius * 4f) return true;
            }
            return false;
        }

        private Vector3 Wobble(Vector3 direction)
        {
            float error = AimError + ExtraAimError;
            if (error <= 0f) return direction;
            float t = Time.time * 0.8f;
            float yaw = (Mathf.PerlinNoise(noiseSeed, t) * 2f - 1f) * error;
            float pitch = (Mathf.PerlinNoise(t, noiseSeed) * 2f - 1f) * error;
            return Quaternion.AngleAxis(yaw, transform.up) * Quaternion.AngleAxis(pitch, transform.right) * direction;
        }

        private void OnDrawGizmosSelected()
        {
            if (!Application.isPlaying) return;
            if (order != Order.None)
            {
                Gizmos.color = order == Order.Pursue ? Color.red : Color.cyan;
                Gizmos.DrawLine(transform.position, AimPoint);
                Gizmos.DrawWireSphere(AimPoint, 3f);
            }

            ProbeSetup probe = lastReading.Probe;
            if (probe.Range <= 0f) return;
            Gizmos.color = lastReading.Blocked ? Color.yellow : Color.green;
            Gizmos.DrawLine(probe.Origin, probe.Origin + probe.Forward * lastReading.Distance);
            if (avoidance.Active)
            {
                Gizmos.color = Color.magenta;
                Gizmos.DrawLine(transform.position, transform.position + avoidance.Escape * 60f);
            }
        }
    }
}
