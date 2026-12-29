using UnityEngine;

namespace SpaceAI2
{
    [RequireComponent(typeof(ShipMotor))]
    public class ShipBank : MonoBehaviour
    {
        [SerializeField] private Transform visual;
        [SerializeField, Range(0f, 90f)] private float maxBank = 50f;
        [SerializeField, Range(0f, 30f)] private float maxPitchLean = 6f;
        [SerializeField, Min(0.01f)] private float sharpness = 6f;

        private ShipMotor motor;
        private Quaternion baseRotation;

        public Transform Visual
        {
            get => visual;
            set => visual = value;
        }

        private void Awake() => motor = GetComponent<ShipMotor>();

        private void Start()
        {
            if (visual == null) return;
            baseRotation = visual.localRotation;

            // Some quality presets skip every level of a short group. Keep the hull visible
            // without changing the project's quality settings or duplicating any meshes.
            int skip = QualitySettings.maximumLODLevel;
            if (skip == 0) return;
            foreach (LODGroup group in visual.GetComponentsInChildren<LODGroup>(true))
                KeepVisible(group, skip);
        }

        private static void KeepVisible(LODGroup group, int skip)
        {
            if (group.lodCount == 0 || skip < group.lodCount) return;
            var levels = group.GetLODs();
            if (skip + levels.Length > 8 || levels[0].screenRelativeTransitionHeight >= 1f)
            {
                group.ForceLOD(levels.Length - 1);
                return;
            }
            var adjusted = new LOD[skip + levels.Length];
            for (int i = 0; i < skip; i++)
                adjusted[i] = new LOD(Mathf.Lerp(1f, levels[0].screenRelativeTransitionHeight, i / (float)skip), levels[0].renderers);
            levels.CopyTo(adjusted, skip);
            group.SetLODs(adjusted);
        }

        private void LateUpdate()
        {
            if (visual == null || motor.Profile == null) return;

            Vector3 turn = motor.NormalizedTurn;
            Quaternion lean = Quaternion.Euler(-turn.x * maxPitchLean, 0f, -turn.y * maxBank);
            Quaternion target = lean * baseRotation;
            visual.localRotation = Quaternion.Slerp(visual.localRotation, target, 1f - Mathf.Exp(-sharpness * Time.deltaTime));
        }
    }
}
