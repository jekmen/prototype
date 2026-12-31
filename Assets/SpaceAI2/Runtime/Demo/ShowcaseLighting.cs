using UnityEngine;

namespace SpaceAI2.Demo
{
    /// <summary>Local bloom and highlight roll-off for the Built-in showcase camera.</summary>
    [RequireComponent(typeof(Camera)), DisallowMultipleComponent]
    public sealed class ShowcaseLighting : MonoBehaviour
    {
        [SerializeField] private Shader shader;
        [SerializeField, Range(0, 2)] private float bloom = 0.41f;
        [SerializeField, Min(0)] private float threshold = 1.74f;
        private Material composite;
        private static readonly int Threshold = Shader.PropertyToID("_Threshold");
        private static readonly int Strength = Shader.PropertyToID("_Strength");
        private static readonly int Glow = Shader.PropertyToID("_Glow");

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (shader == null || !shader.isSupported)
            {
                Graphics.Blit(source, destination);
                return;
            }

            if (composite == null)
                composite = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };

            int width = Mathf.Max(1, source.width / 4), height = Mathf.Max(1, source.height / 4);
            var bright = RenderTexture.GetTemporary(width, height, 0, source.format);
            var blur = RenderTexture.GetTemporary(width, height, 0, source.format);
            try
            {
                bright.filterMode = blur.filterMode = FilterMode.Bilinear;
                bright.wrapMode = blur.wrapMode = TextureWrapMode.Clamp;
                composite.SetFloat(Threshold, threshold);
                composite.SetFloat(Strength, bloom);
                Graphics.Blit(source, bright, composite, 0);
                Graphics.Blit(bright, blur, composite, 1);
                Graphics.Blit(blur, bright, composite, 2);
                composite.SetTexture(Glow, bright);
                Graphics.Blit(source, destination, composite, 3);
            }
            finally
            {
                composite.SetTexture(Glow, null);
                RenderTexture.ReleaseTemporary(blur);
                RenderTexture.ReleaseTemporary(bright);
            }
        }

        private void OnDisable()
        {
            if (composite != null) Destroy(composite);
        }
    }
}
