using UnityEngine;

namespace SpaceAI2
{
    /// <summary>One utility-scored combat behavior. Instances belong to a single brain and may keep state.</summary>
    public abstract class CombatBehavior
    {
        public abstract string Name { get; }
        /// <summary>May replace the current behavior before its commit time runs out.</summary>
        public virtual bool Urgent => false;
        /// <summary>Requires a target and counts towards the pilot's patience.</summary>
        public virtual bool Offensive => false;
        /// <summary>After this many seconds the behavior's score is cut, so the pilot moves on.</summary>
        public virtual float MaxTime => float.PositiveInfinity;
        public bool Finished { get; protected set; }
        public float LastScore { get; internal set; }

        public abstract float Score(CombatContext c);
        public virtual void Enter(CombatContext c) { }
        public abstract void Execute(CombatContext c, float dt);
    }

    public class PatrolBehavior : CombatBehavior
    {
        private readonly float seed = Random.value * 100f;

        public override string Name => "Patrol";
        public override float Score(CombatContext c)
        {
            if (c.Brain.Order != ShipOrder.Patrol) return 0f;
            return c.HasTarget ? 0.05f : 0.3f;
        }

        public override void Execute(CombatContext c, float dt)
        {
            Vector3 offset = c.Brain.PatrolCenter - c.Ship.Position;
            float radius = c.Brain.PatrolRadius;
            float distance = offset.magnitude;
            if (distance > radius)
            {
                bool returning = distance > radius + c.WeaponRange;
                bool aligned = Vector3.Dot(c.Ship.Forward, offset) > 0.9f * distance;
                c.Pilot.Direct(offset, returning ? 1f : 0f, returning && aligned);
            }
            else
            {
                float t = Time.time * 0.1f;
                Vector3 wander = new Vector3(Mathf.PerlinNoise(seed, t) - 0.5f, (Mathf.PerlinNoise(t, seed) - 0.5f) * 0.5f, Mathf.PerlinNoise(seed + t, seed) - 0.5f);
                c.Pilot.Direct(c.Ship.Forward + wander * 1.5f);
            }
            c.Pilot.FireTarget = c.Target;
        }
    }

    public class InterceptBehavior : CombatBehavior
    {
        public override string Name => "Intercept";
        public override float Score(CombatContext c) => c.HasTarget && c.Distance > c.WeaponRange * 1.3f ? 0.6f : 0f;
        public override void Execute(CombatContext c, float dt) => c.Pilot.Pursue(c.Target, PursuitMode.Lead);
    }

    public class PursuitBehavior : CombatBehavior
    {
        private PursuitMode mode;

        public override string Name => mode switch
        {
            PursuitMode.Lead => "Pursuit Lead",
            PursuitMode.Lag => "Pursuit Lag",
            _ => "Pursuit Pure"
        };
        public override bool Offensive => true;
        public override float MaxTime => 25f;

        public override float Score(CombatContext c)
        {
            if (!c.HasTarget) return 0f;
            float score = 0.3f + 0.6f * (1f - c.Aspect / 180f) + 0.2f * c.Profile.Aggression;
            if (c.Distance > c.WeaponRange * 1.3f) score *= 0.5f;
            if (c.TimeSinceFiringChance > c.Profile.Patience) score *= 0.3f;
            return score;
        }

        public override void Enter(CombatContext c) => mode = PursuitMode.Pure;

        public override void Execute(CombatContext c, float dt)
        {
            bool overrunning = c.Closure > (mode == PursuitMode.Lag ? 20f : 35f) && c.Distance < 300f;
            if (overrunning) mode = PursuitMode.Lag;
            else if (c.AngleOff < (mode == PursuitMode.Lead ? 40f : 30f)) mode = PursuitMode.Lead;
            else mode = PursuitMode.Pure;
            c.Pilot.Pursue(c.Target, mode);
        }
    }

    /// <summary>High yo-yo: climbs out of the target's turn plane to bleed closure instead of flying past it.</summary>
    public class OvershootBehavior : CombatBehavior
    {
        private Vector3 climb;

        public override string Name => "Yo-yo";
        public override bool Urgent => true;
        public override bool Offensive => true;
        public override float MaxTime => 3f;

        public override float Score(CombatContext c)
        {
            if (!c.HasTarget) return 0f;
            bool close = c.Distance < Mathf.Max(c.TurnRadius * 3f, 200f);
            if (close && c.Closure > 25f && c.AngleOff > 45f && c.Aspect < 90f) return 0.95f;
            // A flat turning circle never ends by itself: go vertical to change the geometry.
            bool stalemate = c.TimeSinceFiringChance > c.Profile.Patience && c.Distance < c.WeaponRange;
            return stalemate ? 0.75f : 0f;
        }

        public override void Enter(CombatContext c)
        {
            c.Brain.ResetPatience();
            Vector3 up = c.Ship.transform.up;
            climb = Vector3.Cross(c.Target.Velocity, c.ToTarget);
            if (climb.sqrMagnitude < 1f) climb = up;
            else if (Vector3.Dot(climb, up) < 0f) climb = -climb;
            climb.Normalize();
        }

        public override void Execute(CombatContext c, float dt)
        {
            // Hold the original plane as the ship rolls, then pitch back in over the target.
            float recover = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1.1f, c.TimeInBehavior));
            Vector3 line = (c.ToTarget + c.Target.Velocity * (0.25f * recover)).normalized;
            c.Pilot.Direct(line + climb * (1.4f * (1f - recover)), Mathf.Lerp(-0.55f, c.Profile.CombatThrottle, recover));
            c.Pilot.FireTarget = c.Target;
        }
    }

    /// <summary>Attacker on the tail: random jinks to spoil its aim, a hard break when it gets close.</summary>
    public class DefendBehavior : CombatBehavior
    {
        private const float BreakDistance = 250f;

        private bool breaking;
        private Vector3 jink;
        private float jinkTimer;

        public override string Name => breaking ? "Defend break" : "Defend jink";
        public override bool Urgent => true;
        public override float MaxTime => 12f;

        public override float Score(CombatContext c)
        {
            if (c.Threat == null) return 0f;
            float level = c.ThreatLevel;
            // Both noses on each other is a joust, not an attacker on the tail.
            if (c.Threat == c.Target && c.AngleOff < 30f) level *= 0.4f;
            return level * (0.9f + 0.4f * c.Profile.Caution);
        }

        public override void Enter(CombatContext c) => jinkTimer = 0f;

        public override void Execute(CombatContext c, float dt)
        {
            Transform t = c.Ship.transform;
            if (c.Threat == null)
            {
                c.Pilot.Direct(t.forward);
                return;
            }

            Vector3 toThreat = c.ToThreat.normalized;
            float closure = Vector3.Dot(c.Threat.Velocity - c.Ship.Velocity, -toThreat);
            if (c.ThreatDistance < BreakDistance && closure > -10f)
            {
                breaking = true;
                Vector3 lateral = Vector3.ProjectOnPlane(toThreat, t.forward);
                if (lateral.sqrMagnitude < 0.01f) lateral = t.up;
                c.Pilot.Direct(lateral.normalized * 2f + t.forward * 0.3f, c.Profile.CombatThrottle);
            }
            else
            {
                breaking = false;
                jinkTimer -= dt;
                if (jinkTimer <= 0f)
                {
                    jinkTimer = Random.Range(0.45f, 0.95f) + c.Profile.ReactionTime;
                    Vector3 away = Vector3.ProjectOnPlane(-toThreat, Vector3.up).normalized;
                    jink = (away + Random.onUnitSphere * 0.9f).normalized;
                }
                bool aligned = Vector3.Angle(t.forward, jink) < 30f;
                c.Pilot.Direct(jink, 1f, aligned && c.ThreatDistance > BreakDistance * 2f);
            }
            c.Pilot.FireTarget = c.Threat;
        }
    }

    /// <summary>Boosts away to regain shields or to reset a fight that is going nowhere.</summary>
    public class ExtendBehavior : CombatBehavior
    {
        private const float ReengageTime = 5f;
        private Vector3 away;

        public override string Name => "Extend";
        public override float MaxTime => 5f;

        public override float Score(CombatContext c)
        {
            if (ClearOfGuns(c)) return 0f;
            if (c.Brain.Current != this && Time.time < c.ExtendReadyAt) return 0f;
            float score = 0.35f;
            float caution = c.Profile.Caution;
            // After a pass cautious pilots open the distance instead of turning back into a knife fight.
            if (Time.time - c.LastMerge < 4f) score = Mathf.Max(score, 0.45f + 0.5f * (1f - c.Profile.Aggression));
            // Hull damage persists for the whole sortie. Only fresh hits warrant a defensive extension.
            if (c.HullShare < caution && c.Brain.RecentlyDamaged)
                score = Mathf.Max(score, 0.75f + 0.3f * (1f - c.HullShare / caution));
            return score;
        }

        private static bool ClearOfGuns(CombatContext c) => c.Threat != null
            ? c.ThreatDistance >= c.WeaponRange
            : !c.HasTarget || c.Distance >= c.WeaponRange;

        public override void Enter(CombatContext c)
        {
            Finished = false;
            c.ExtendReadyAt = Time.time + MaxTime + ReengageTime;
            c.Brain.ResetPatience();
            Vector3 from = c.Threat != null ? c.ToThreat : c.ToTarget;
            away = Vector3.ProjectOnPlane(-from.normalized, Vector3.up) + Random.insideUnitSphere * 0.4f;
            if (away.sqrMagnitude < 0.01f) away = c.Ship.Forward;
        }

        public override void Execute(CombatContext c, float dt)
        {
            Finished = c.TimeInBehavior >= MaxTime || ClearOfGuns(c);
            bool aligned = Vector3.Angle(c.Ship.Forward, away) < 30f;
            c.Pilot.Direct(away, 1f, aligned);
            c.Pilot.FireTarget = c.Target;
        }
    }

    /// <summary>Closing the last few hundred meters of a joust: slide off the line of fire and pass, then turn back.</summary>
    public class MergeBehavior : CombatBehavior
    {
        private Vector3 side;
        private Vector3 approach;
        private float passOffset;

        public override string Name => "Merge";
        public override bool Urgent => true;
        public override float MaxTime => 4f;

        public override float Score(CombatContext c)
        {
            if (!c.HasTarget) return 0f;
            bool merging = c.Aspect > 120f && c.TargetAngleOff < 45f && c.Distance < 450f && c.Closure > 30f;
            return merging ? 1f : 0f;
        }

        public override void Enter(CombatContext c)
        {
            c.LastMerge = Time.time;
            c.MergeTarget = c.Target;
            Finished = false;
            passOffset = 0f;
            approach = c.ToTarget.normalized;
            Vector3 relative = c.Ship.Velocity - c.Target.Velocity;
            side = Vector3.ProjectOnPlane(relative, approach);
            if (side.sqrMagnitude < 25f) side = TrafficAvoidance.PassingSide(-approach);
            side.Normalize();
        }

        public override void Execute(CombatContext c, float dt)
        {
            if (!c.HasTarget || c.Target != c.MergeTarget || c.Closure <= 0f)
            {
                Finished = true;
                c.Pilot.Direct(c.Ship.Forward, c.Profile.CombatThrottle);
                c.Pilot.FireTarget = c.Target;
                return;
            }
            // The ace holds the sight picture longer, then banks hard across the merge.
            float seconds = c.Distance / Mathf.Max(c.Closure, 1f);
            float breakAt = 0.65f + c.Profile.ReactionTime;
            if (passOffset == 0f && seconds > breakAt + 0.35f)
            {
                c.Pilot.Pursue(c.Target);
                return;
            }
            // Once committed, fly past the contact. Its bearing can swing behind the
            // nose in a few frames as closure falls, reversing a line-of-sight command.
            float offset = Mathf.SmoothStep(0.12f, 1.35f, (breakAt + 0.35f - seconds) / 0.35f);
            passOffset = Mathf.Max(passOffset, offset);
            c.Pilot.Direct(approach + side * passOffset, c.Profile.CombatThrottle);
            c.Pilot.FireTarget = c.Target;
        }
    }

    public class HeadOnBehavior : CombatBehavior
    {
        public override string Name => "Head-on";
        public override bool Offensive => true;
        public override float MaxTime => 8f;

        public override float Score(CombatContext c)
        {
            if (!c.HasTarget) return 0f;
            bool joust = c.Aspect > 135f && c.TargetAngleOff < 30f && c.Distance < c.WeaponRange * 1.5f && c.Distance > 350f;
            return joust ? 0.5f + 0.6f * c.Profile.Aggression : 0f;
        }

        public override void Execute(CombatContext c, float dt) => c.Pilot.Pursue(c.Target, PursuitMode.Pure);
    }
}
