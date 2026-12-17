using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace UnityCoder.Shadows
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Rendering/UnityCoder PCSS")]
    public sealed class UnityCoderPCSS : MonoBehaviour
    {
        [Range(0.1f, 10f)] public float angularDiameter = 1.5f;
        [Range(1f, 24f)] public float maxRadiusTexels = 8f;
        [Range(0f, 2f)] public float extraBiasTexels = 0.1f;
        [Range(0.5f, 100f)] public float searchDistance = 10f;
        [Range(4, 32)] public int blockerSamples = 12;
        [Range(4, 64)] public int filterSamples = 24;
        [Range(0f, 0.4f)] public float cascadeBlend = 0.2f;
        public bool visualizeRadius;
        public bool visualizeCascades;

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += Apply;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Apply;
            Shader.SetGlobalVector("_UCPCSSConfig", Vector4.zero);
        }

        void Apply(ScriptableRenderContext context, Camera camera)
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null)
            {
                Shader.SetGlobalVector("_UCPCSSConfig", Vector4.zero);
                return;
            }
            float slope = Mathf.Tan(Mathf.Clamp(angularDiameter, 0.1f, 10f) * Mathf.Deg2Rad * 0.5f);
            Shader.SetGlobalVector("_UCPCSSConfig", new Vector4(slope,
                Mathf.Clamp(maxRadiusTexels, 1f, 24f), Mathf.Clamp(extraBiasTexels, 0f, 2f),
                asset.shadowCascadeCount));
            Shader.SetGlobalVector("_UCPCSSQuality", new Vector4(
                Mathf.Clamp(blockerSamples, 4, 32), Mathf.Clamp(filterSamples, 4, 64),
                Mathf.Clamp(searchDistance, 0.5f, 100f), visualizeRadius ? 1f : 0f));
            Shader.SetGlobalVector("_UCPCSSCascade", new Vector4(
                Mathf.Clamp(cascadeBlend, 0f, 0.4f), visualizeCascades ? 1f : 0f, 0f, 0f));
        }

    }
}
