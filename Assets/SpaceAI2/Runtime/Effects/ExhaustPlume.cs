using UnityEngine;

namespace SpaceAI2
{
    /// <summary>A local +Z volume inside an exhaust prefab. The front face stays at the nozzle.</summary>
    [RequireComponent(typeof(MeshRenderer)), DisallowMultipleComponent]
    public class ExhaustPlume : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float detailDistance = 150f;

        private static readonly int ThrustId = Shader.PropertyToID("_Thrust");
        private static readonly int PhaseId = Shader.PropertyToID("_Phase");
        private static readonly int SideId = Shader.PropertyToID("_Side");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private MeshRenderer volume;
        private MaterialPropertyBlock properties;
        private float length, start, previous = -1f, previousFade;

        private void Awake()
        {
            volume = GetComponent<MeshRenderer>();
            length = transform.localScale.z;
            start = transform.localPosition.z - length * 0.5f;
            properties = new MaterialPropertyBlock();
            properties.SetFloat(PhaseId, Mathf.Repeat(GetInstanceID() * 0.618034f, 1f));
            // Exhaust prefabs face aft. Local +X points toward the ship's port side.
            if (transform.parent != null) properties.SetFloat(SideId, -Mathf.Sign(transform.parent.localPosition.x));
        }

        internal void SetThrust(float thrust, float distanceSquared)
        {
            float fade = Mathf.Clamp01(1.5f * (1f - distanceSquared / (detailDistance * detailDistance)));
            bool visible = fade > 0f && thrust > 0.01f;
            if (volume.enabled != visible) volume.enabled = visible;
            if (!visible || (Mathf.Abs(previous - thrust) < 0.001f && Mathf.Abs(previousFade - fade) < 0.001f)) return;
            previous = thrust;
            previousFade = fade;
            Vector3 scale = transform.localScale;
            Vector3 position = transform.localPosition;
            scale.z = length * thrust;
            position.z = start + scale.z * 0.5f;
            transform.localScale = scale;
            transform.localPosition = position;
            properties.SetFloat(ThrustId, thrust);
            properties.SetFloat(FadeId, fade);
            volume.SetPropertyBlock(properties);
        }
    }
}
