using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace StorybookFarm.Client
{
    // Runtime half of the art pass: the authored volume profile plus the pipeline settings that
    // make the painted palette read at 720p. Without it the scene renders raw URP output - clipped
    // highlight greens, no roll-off and hard aliased prop edges.
    public static class StorybookLook
    {
        public const string ProfilePath = "Storybook/StorybookVolumeProfile";

        public static Volume Apply(Camera camera)
        {
            var authored = Resources.Load<VolumeProfile>(ProfilePath);
            if (authored == null)
            {
                Debug.LogError("[StorybookFarm.Look] " + ProfilePath + " is missing from Resources");
                return null;
            }

            var go = new GameObject("Storybook Look");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            // A runtime copy: the grade is authored once in the asset and never dirtied by play.
            volume.profile = Object.Instantiate(authored);

            if (camera != null)
            {
                var data = camera.GetUniversalAdditionalCameraData();
                if (data != null)
                {
                    data.renderPostProcessing = true;
                    data.antialiasing = AntialiasingMode.None; // the pipeline's MSAA is cheaper here
                }
            }
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
            {
                // Measured profile: 2x MSAA and two cascades at 38 m hold the painted edge at
                // 1280x720 while cutting the resolve and the shadow atlas roughly in half.
                // -perfBaseline restores the heavy settings for a same-build comparison.
                // Each quality tier has its own pipeline asset, so this tunes the active one: the
                // Mobile tier draws shadows to 24 m in one cascade, PC keeps 38 m in two.
                bool mobile = QualitySettings.names[QualitySettings.GetQualityLevel()] == "Mobile";
                pipeline.msaaSampleCount = PerformanceProfile.Baseline ? 4 : 2;
                pipeline.shadowCascadeCount = PerformanceProfile.Baseline ? 4 : mobile ? 1 : 2;
                pipeline.shadowDistance = PerformanceProfile.Baseline ? 50f : mobile ? 24f : 38f;
            }

            // Every grade value lives in the asset: ACES tone curve, bloom, vignette, colour
            // adjustments, white balance, split toning, film grain and the distant-only depth of
            // field. Tune the look in the Inspector on StorybookVolumeProfile, not here.
            Debug.Log("[StorybookFarm.Look] ACES grade + MSAA " + (PerformanceProfile.Baseline ? 4 : 2) + "x online");
            return volume;
        }
    }
}
