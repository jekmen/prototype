using UnityEngine;

namespace SpaceAI2
{
    // Keep the original six serialized values stable.
    public enum FormationShape { Wedge, Echelon, LineAbreast, Diamond, Column, Custom, Box, Pairs, Escort }

    [CreateAssetMenu(menuName = "SpaceAI2/Formation Profile", fileName = "FormationProfile")]
    public class FormationProfile : ScriptableObject
    {
        public FormationShape Shape = FormationShape.Wedge;
        [Tooltip("Base spacing in metres. A flight expands this for large ships and traffic clearance.")]
        [Min(5f)] public float Spacing = 40f;
        [Tooltip("Vertical separation between successive ranks, in metres. Custom slots use their own height.")]
        public float VerticalStep;
        [Tooltip("Slot offsets in the leader's space, meters, for the Custom shape. Wingmen past the list fall back to a wedge.")]
        public Vector3[] CustomSlots = new Vector3[0];

        [Header("Transitions")]
        [Tooltip("Minimum seconds for the whole wing to change shape. Long moves take more time.")]
        [Min(0.25f)] public float TransitionTime = 3.5f;
        [Tooltip("Speed budget for a straight slot transition in m/s. Detours and turns can add velocity.")]
        [Min(1f)] public float TransitionSpeed = 70f;
        [Tooltip("Maximum turn rate of the formation frame in degrees per second, including bank.")]
        [Min(1f)] public float FrameTurnRate = 36f;

        [Header("Keeping station")]
        [Tooltip("A wingman is back in formation within this distance of its slot.")]
        [Min(1f)] public float JoinDistance = 25f;
        [Tooltip("A wingman has broken off beyond this distance from its slot.")]
        [Min(1f)] public float BreakDistance = 80f;
        [Tooltip("Maximum seconds a regroup order suppresses pursuit before normal protection resumes.")]
        [Min(0.1f)] public float RejoinTime = 10f;
        [Tooltip("Leader throttle while the formation holds, so wingmen keep speed in reserve.")]
        [Range(-1f, 1f)] public float LeaderThrottle = 0f;
        [Tooltip("Leader throttle while a wingman is out of formation.")]
        [Range(-1f, 1f)] public float WaitThrottle = -0.4f;

        /// <summary>Offset of a wingman's slot in the leader's space. Index 0 is the first wingman.</summary>
        public Vector3 Slot(int index) => Slot(index, Shape);

        /// <summary>Preview a shape without editing a shared asset. The first ship is always at the origin.</summary>
        public Vector3 Slot(int index, FormationShape shape)
        {
            if (index < 0) return Vector3.zero;
            if (shape == FormationShape.Custom && CustomSlots != null && index < CustomSlots.Length)
                return CustomSlots[index];
            float s = Mathf.Max(5f, Spacing);
            int row = index / 2 + 1;
            Vector3 step = Vector3.up * VerticalStep;
            switch (shape)
            {
                case FormationShape.Echelon:
                    return new Vector3(s, VerticalStep, -s) * (index + 1);
                case FormationShape.LineAbreast:
                    return new Vector3(Side(index) * s, VerticalStep, 0f) * row;
                case FormationShape.Column:
                    return new Vector3(0f, VerticalStep, -s) * (index + 1);
                case FormationShape.Diamond:
                    // Chain diamonds along the centre line, sharing the trailing station as the next tip.
                    int point = index % 3;
                    int depthRank = 2 * (index / 3) + (point == 2 ? 2 : 1);
                    return new Vector3(point == 2 ? 0f : Side(point) * s, VerticalStep * depthRank, -s * depthRank);
                case FormationShape.Box:
                    return new Vector3((index + 1) % 2 * s, VerticalStep * ((index + 1) / 2), -((index + 1) / 2) * s);
                case FormationShape.Pairs:
                    // Finger four, extended in staggered two-ship elements.
                    int pair = (index + 1) / 2;
                    float side = Side(pair);
                    int rank = (pair + 1) / 2;
                    Vector3 lead = new Vector3(side * 1.65f * rank * s, VerticalStep * rank, -1.5f * rank * s);
                    return index % 2 == 1 ? lead : lead + new Vector3(side * s, VerticalStep, -0.75f * s);
                case FormationShape.Escort:
                    // Port, starboard, above and below the protected hull in alternating forward/aft rings.
                    int ring = index / 4;
                    float depth = Side(ring) * (ring / 2 + 0.5f) * s;
                    Vector3 axis = index % 4 < 2 ? Vector3.right : Vector3.up;
                    return axis * (Side(index) * s) + Vector3.forward * depth;
                default:
                    return Wedge(index, s) + step * row;
            }
        }

        private static float Side(int index) => index % 2 == 0 ? -1f : 1f;

        private static Vector3 Wedge(int index, float spacing)
        {
            int row = index / 2 + 1;
            return new Vector3(Side(index) * row * spacing, 0f, -row * spacing);
        }
    }
}
