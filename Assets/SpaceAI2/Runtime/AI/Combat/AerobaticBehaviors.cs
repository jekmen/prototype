using UnityEngine;

namespace SpaceAI2
{
    /// <summary>A combat maneuver owns the stick only while the flight path is clear.</summary>
    public abstract class AerobaticBehavior : CombatBehavior
    {
        private const float RecoveryTime = 5f;
        private Quaternion entry;
        private float rollSign;
        private float lastBank;
        private float bank;

        protected Vector3 Forward => entry * Vector3.forward;
        public override bool Urgent => true;
        public override float MaxTime => 3.6f;
        protected abstract float EntryScore(CombatContext c);
        protected abstract bool FlyToCompletion(CombatContext c);
        protected virtual bool CanContinue(CombatContext c) => true;

        public sealed override float Score(CombatContext c)
        {
            if (!Clear(c)) return 0f;
            if (c.Brain.Current == this) return CanContinue(c) ? 1.25f : 0f;
            if (Time.time < c.ManeuverReadyAt) return 0f;

            ShipMotor motor = c.Ship.Motor;
            float authority = motor.Power * c.Profile.TurnSkill;
            // Keep slow-rolling capital ships and damaged engines out of fighter maneuvers.
            if (motor.Profile.RollRate * authority < 140f || motor.Profile.PitchRate * authority < 90f)
                return 0f;
            return EntryScore(c);
        }

        private static bool Clear(CombatContext c) =>
            c.HasTarget && !c.HasMissile && c.Pilot.CanManeuver && c.HullShare >= c.Profile.Caution &&
            c.Target.Subsystems.Count == 0 && c.Brain.Engagement != Engagement.Flee && c.Brain.Engagement != Engagement.Passive;

        public override void Enter(CombatContext c)
        {
            Finished = false;
            c.ManeuverReadyAt = Time.time + RecoveryTime;
            ShipMotor motor = c.Ship.Motor;
            float currentRoll = motor.NormalizedTurn.z;
            Vector3 side = c.Threat != null ? -c.ToThreat : c.ToTarget;
            rollSign = Mathf.Abs(currentRoll) > 0.15f ? Mathf.Sign(currentRoll) :
                Mathf.Sign(Vector3.Dot(motor.Body.rotation * Vector3.right, side));
            BeginRoll(motor.Body.rotation);
        }

        protected void BeginRoll(Quaternion rotation)
        {
            entry = rotation;
            bank = lastBank = 0f;
        }

        // Remove the change in nose direction, then unwrap bank about the entry axis.
        // Reading the body pose counts actual travel even across several physics steps.
        protected float MeasureRoll(Quaternion rotation)
        {
            Quaternion local = Quaternion.Inverse(entry) * rotation;
            float wrapped = -2f * Mathf.Atan2(local.z, local.w) * Mathf.Rad2Deg;
            bank += Mathf.DeltaAngle(lastBank, wrapped);
            lastBank = wrapped;
            return bank * rollSign;
        }

        protected void Roll(CombatContext c, Vector3 direction, float remaining, float throttle) =>
            c.Pilot.Roll(direction, remaining * rollSign, throttle);

        public sealed override void Execute(CombatContext c, float dt)
        {
            c.Pilot.FireTarget = c.Target;
            Finished = !Clear(c) || !CanContinue(c) || c.TimeInBehavior >= MaxTime || FlyToCompletion(c);
            if (Finished) c.Pilot.Pursue(c.Target);
        }
    }

    /// <summary>Displace the flight path around a corkscrew to break a pursuer's tracking.</summary>
    public sealed class BarrelRollBehavior : AerobaticBehavior
    {
        private float readyAt;

        public override string Name => "Barrel roll";

        protected override float EntryScore(CombatContext c)
        {
            if (c.Profile.BarrelRollCooldown <= 0f || Time.time < readyAt || c.Threat == null ||
                c.ThreatLevel < 0.2f || c.ThreatDistance < 85f || c.ThreatDistance > c.WeaponRange ||
                c.AngleOff < 18f || c.Ship.Motor.Speed < c.Ship.Motor.Profile.CruiseSpeed * 0.75f) return 0f;

            // Roll out of a pursuer's guns, never into a head-on pass.
            float aft = -Vector3.Dot(c.Ship.Forward, c.ToThreat) / c.ThreatDistance;
            return aft > 0.15f ? 1.12f : 0f;
        }

        public override void Enter(CombatContext c)
        {
            base.Enter(c);
            readyAt = Time.time + c.Profile.BarrelRollCooldown;
        }

        protected override bool FlyToCompletion(CombatContext c)
        {
            Quaternion rotation = c.Ship.Motor.Body.rotation;
            float degrees = MeasureRoll(rotation);
            if (degrees >= 360f) return true;
            float pull = Mathf.SmoothStep(0.58f, 0f, Mathf.InverseLerp(255f, 346f, degrees));
            Vector3 direction = Forward + (rotation * Vector3.up) * pull;
            // Carry a little roll rate through the last degree instead of asymptotically settling short.
            Roll(c, direction, 362f - degrees, 1f);
            return false;
        }
    }

    /// <summary>Reverse in a fixed vertical plane. The half-roll comes before or after the turn.</summary>
    public abstract class ReversalBehavior : AerobaticBehavior
    {
        private Vector3 axis;
        private Vector3 start;
        private bool rolling;
        private SpaceShip opponent;

        protected abstract bool Climb { get; }
        protected override bool CanContinue(CombatContext c) => c.Target == opponent;

        protected override float EntryScore(CombatContext c)
        {
            if (Climb ? !c.Profile.UseImmelmann : !c.Profile.UseSplitS) return 0f;
            if (c.AngleOff < 110f || c.Distance > 550f) return 0f;
            bool passed = c.Target == c.MergeTarget && Time.time - c.LastMerge < 2.5f;
            // Reverse on a crossing pass or pull up to counter a tail chase.
            bool crossing = c.Closure < 0f && (passed || c.AngleOff > 125f);
            bool chased = c.Threat == c.Target && c.ThreatLevel > 0.25f && c.Distance > 160f;
            if (!crossing && !(Climb && chased)) return 0f;
            bool above = Vector3.Dot(c.Ship.transform.up, c.ToTarget + c.Target.Velocity * 0.35f) > 0f;
            return above == Climb ? 1.21f : 1.16f;
        }

        public override void Enter(CombatContext c)
        {
            base.Enter(c);
            opponent = c.Target;
            rolling = !Climb;
            start = Forward;
            axis = c.Ship.Motor.Body.rotation * (Climb ? Vector3.left : Vector3.right);
        }

        protected override bool FlyToCompletion(CombatContext c)
        {
            Quaternion rotation = c.Ship.Motor.Body.rotation;
            Vector3 nose = rotation * Vector3.forward;
            Vector3 aim = (c.ToTarget + c.Target.Velocity * 0.25f).normalized;
            if (rolling)
            {
                float remaining = 180f - MeasureRoll(rotation);
                if (remaining > 4f)
                {
                    Vector3 course = Climb ? Vector3.RotateTowards(Forward, aim, 0.65f, 0f) : Forward;
                    Roll(c, course, remaining, c.Profile.CombatThrottle);
                    return false;
                }
                if (Climb) return true;
                rolling = false;
            }

            // Roll rate is damped throughout the pull so the bank controller cannot undo the inversion.
            float angle = Vector3.Angle(start, nose);
            if (angle >= 156f || (angle > 120f && c.AngleOff < 30f))
            {
                if (!Climb) return true;
                BeginRoll(rotation);
                rolling = true;
            }
            Vector3 tangent = Vector3.Cross(axis, nose);
            float recover = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(120f, 156f, angle));
            Roll(c, Vector3.Lerp(tangent, -start, recover), 0f, Mathf.Lerp(-0.2f, c.Profile.CombatThrottle, recover));
            return false;
        }
    }

    public sealed class SplitSBehavior : ReversalBehavior
    {
        public override string Name => "Split-S";
        protected override bool Climb => false;
    }

    public sealed class ImmelmannBehavior : ReversalBehavior
    {
        public override string Name => "Immelmann";
        protected override bool Climb => true;
    }
}
