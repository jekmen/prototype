using UnityEngine;

namespace SpaceAI2
{
    /// <summary>Short-lived plasma and reflected light on a pooled muzzle particle system.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(ParticleSystem))]
    public sealed class TurretFlash : MonoBehaviour
    {
        [SerializeField] private MeshRenderer plasma;
        [SerializeField] private Light spill;
        [SerializeField, Min(0.01f)] private float duration = 0.18f;
        [SerializeField, Min(1f)] private float detailDistance = 150f;
        [SerializeField, Min(0f)] private float lightDistance = 60f;

        private static readonly int AgeId = Shader.PropertyToID("_Age");
        private static readonly int PhaseId = Shader.PropertyToID("_Phase");
        private MaterialPropertyBlock properties;
        private ParticleSystem[] particles;
        private float startTime, rate, peak, intensity;

        private void Awake()
        {
            particles = GetComponentsInChildren<ParticleSystem>(true);
            properties = new MaterialPropertyBlock();
            if (spill != null) peak = spill.intensity;
        }

        internal void Ignite(bool rapid, float distanceSquared)
        {
            float speed = rapid ? 2f : 1f;
            foreach (ParticleSystem system in particles)
            {
                var main = system.main;
                main.simulationSpeed = speed;
            }

            // Keep the cheaper particle flash visible beyond the volume's detail range.
            if (plasma != null) plasma.enabled = distanceSquared < detailDistance * detailDistance;
            if (spill != null) spill.enabled = distanceSquared < lightDistance * lightDistance;
            enabled = (plasma != null && plasma.enabled) || (spill != null && spill.enabled);
            if (!enabled) return;
            startTime = Time.time;
            rate = speed / duration;
            intensity = peak * (rapid ? 0.46f : 1f);
            properties.SetFloat(PhaseId, Mathf.Repeat(startTime * 4.71f + GetInstanceID() % 97 * 0.13f, 1f));
            UpdatePulse(0f);
        }

        private void LateUpdate()
        {
            float age = Mathf.Max(0f, (Time.time - startTime) * rate);
            if (age >= 1f) enabled = false;
            else UpdatePulse(age);
        }

        private void UpdatePulse(float age)
        {
            if (plasma != null && plasma.enabled)
            {
                properties.SetFloat(AgeId, age);
                plasma.SetPropertyBlock(properties);
            }
            if (spill != null && spill.enabled)
            {
                float light = Mathf.Max(0f, 1f - age * 1.65f);
                spill.intensity = intensity * light * light;
                if (light <= 0f) spill.enabled = false;
            }
        }

        private void OnDisable()
        {
            if (plasma != null) plasma.enabled = false;
            if (spill != null) spill.enabled = false;
        }
    }
}
