using UnityEngine;

namespace SpaceAI2
{
    [CreateAssetMenu(menuName = "SpaceAI2/Pilot Profile", fileName = "PilotProfile")]
    public class PilotProfile : ScriptableObject
    {
        [Header("Gunnery")]
        [Tooltip("Slow random aim wobble, degrees.")]
        [Min(0f)] public float AimError = 0.3f;
        [Tooltip("Fire when the predicted miss is within this many target radii.")]
        [Min(0f)] public float FireTolerance = 1f;
        [Tooltip("Extra cone around the firing solution the pilot still shoots into, degrees. Bursts and visible misses.")]
        [Range(0f, 15f)] public float SprayAngle = 3f;

        [Header("Targeting")]
        [Tooltip("Which subsystems of large ships to go for. A wing order or the brain's override replaces it.")]
        public TargetPriority SubsystemPriority = TargetPriority.Utility;
        [Tooltip("How strongly the pilot spreads out and helps allies with an enemy on their tail.")]
        [Range(0f, 1f)] public float Teamwork = 0.65f;

        [Header("Flying")]
        [Tooltip("Share of the stick the pilot dares to use. Lower means wider turns, so better pilots win turn fights.")]
        [Range(0.3f, 1f)] public float TurnSkill = 0.85f;

        [Tooltip("Throttle in a fighting turn. Higher values carry more energy through a pass and into the next attack.")]
        [Range(-1f, 1f)] public float CombatThrottle = 0.25f;

        [Tooltip("Can reverse through a half-roll and descending half-loop after a close head-on pass.")]
        public bool UseSplitS;

        [Tooltip("Can reverse with a climbing half-loop followed by a half-roll.")]
        public bool UseImmelmann;

        [Tooltip("Minimum time between defensive barrel rolls, in seconds. Zero disables them.")]
        [Min(0f)] public float BarrelRollCooldown;

        [Header("Decisions")]
        [Tooltip("Seconds between behavior decisions.")]
        [Min(0.02f)] public float ReactionTime = 0.3f;
        [Tooltip("Bonus to the current behavior's score, so close calls do not flip every decision.")]
        [Min(0f)] public float Hysteresis = 0.15f;
        [Tooltip("Seconds a behavior is kept before a non-urgent one may replace it.")]
        [Min(0f)] public float MinCommitTime = 1.5f;

        [Header("Missiles")]
        [Tooltip("Seconds after a launch before the pilot notices the missile.")]
        [Min(0f)] public float MissileWarningDelay = 0.8f;
        [Tooltip("Random error of the last-moment break against a missile, seconds either way. Early or late breaks let it follow.")]
        [Min(0f)] public float BreakTimingError = 0.5f;

        [Header("Temperament")]
        [Range(0f, 1f)] public float Aggression = 0.5f;
        [Tooltip("Hull share below which a fresh hit makes the pilot more likely to break away briefly.")]
        [Range(0f, 1f)] public float Caution = 0.3f;
        [Tooltip("Seconds of pursuit without a firing chance before the pilot breaks off to reset the fight.")]
        [Min(1f)] public float Patience = 12f;
    }
}
