using UnityEngine;

namespace SpaceAI2
{
    /// <summary>Controls the optional near-field layers on a pooled explosion.</summary>
    [RequireComponent(typeof(ParticleSystem)), DisallowMultipleComponent]
    public sealed class ExplosionBurst : MonoBehaviour
    {
        [System.Serializable]
        private struct Wreck
        {
            public Mesh Hull;
            public Mesh Fracture;
            public Material Material;
        }

        [SerializeField] private Wreck[] wrecks = System.Array.Empty<Wreck>();
        [SerializeField] private MeshRenderer debris;
        [SerializeField] private ParticleSystem[] closeEffects = System.Array.Empty<ParticleSystem>();
        [SerializeField] private Light spill;
        [Tooltip("Limit the cost of the debris, light and heat wave by apparent size.")]
        [SerializeField, Min(1f)] private float detailRange = 72f;
        [SerializeField, Min(0.01f)] private float flashTime = 0.32f;
        [SerializeField, Min(0.1f)] private float debrisTime = 2.4f;

        private static readonly int Age = Shader.PropertyToID("_Age");
        private static readonly int Variation = Shader.PropertyToID("_Variation");
        private MaterialPropertyBlock properties;
        private MeshFilter filter;
        private Vector3 drift;
        private Vector3 advection;
        private ParticleSystem particles;
        private float startTime, peak, advectedTime;
        private bool hasDebris;

        private void Awake()
        {
            particles = GetComponent<ParticleSystem>();
            if (debris != null)
            {
                if (!debris.TryGetComponent(out filter)) filter = debris.gameObject.AddComponent<MeshFilter>();
                properties = new MaterialPropertyBlock();
            }
            if (spill != null) peak = spill.intensity;
        }

        internal void Ignite(Mesh hull, Vector3 velocity, float scale, float distanceSquared)
        {
            Clear();
            float range = scale * detailRange;
            bool near = distanceSquared <= range * range;
            startTime = Time.time;
            advectedTime = 0f;
            // Local-space fuel and fire retain their source's momentum.
            advection = hull == null ? velocity : Vector3.zero;
            // Play(true) restarts these children when the pool next lends this copy to a nearby blast.
            if (!near)
            {
                foreach (ParticleSystem layer in closeEffects)
                    if (layer != null) layer.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                enabled = advection != Vector3.zero;
                return;
            }

            if (spill != null)
            {
                spill.range = Mathf.Min(6f * scale, 95f);
                spill.intensity = peak;
                spill.enabled = true;
            }

            if (hull != null && debris != null)
            {
                foreach (Wreck wreck in wrecks)
                {
                    if (wreck.Hull != hull || wreck.Fracture == null || wreck.Material == null) continue;
                    filter.sharedMesh = wreck.Fracture;
                    debris.sharedMaterial = wreck.Material;
                    debris.transform.localScale = Vector3.one / scale;
                    drift = transform.InverseTransformDirection(velocity) / scale;
                    properties.SetFloat(Variation, Mathf.Repeat(startTime * 2.73f, 1f));
                    hasDebris = true;
                    AnimateDebris(0f);
                    debris.enabled = true;
                    break;
                }
            }
            enabled = hasDebris || spill != null || advection != Vector3.zero;
        }

        private void LateUpdate()
        {
            float elapsed = Mathf.Max(0f, Time.time - startTime);
            if (advection != Vector3.zero)
            {
                if (particles.IsAlive(true))
                {
                    transform.position += advection * (elapsed - advectedTime);
                    advectedTime = elapsed;
                }
                else advection = Vector3.zero;
            }
            if (spill != null && spill.enabled)
            {
                float light = Mathf.Clamp01(1f - elapsed / flashTime);
                spill.intensity = peak * light * light;
                if (light <= 0f) spill.enabled = false;
            }

            if (hasDebris)
            {
                if (elapsed < debrisTime) AnimateDebris(elapsed);
                else hasDebris = debris.enabled = false;
            }
            if (!hasDebris && advection == Vector3.zero && (spill == null || !spill.enabled)) enabled = false;
        }

        private void AnimateDebris(float elapsed)
        {
            // The wreck follows the original flight path while the flash stays at the impact point.
            debris.transform.localPosition = drift * (elapsed * 0.31f);
            properties.SetFloat(Age, elapsed / debrisTime);
            debris.SetPropertyBlock(properties);
        }

        private void OnDisable() => Clear();

        private void Clear()
        {
            hasDebris = false;
            if (debris != null) debris.enabled = false;
            if (spill != null) spill.enabled = false;
        }
    }
}
