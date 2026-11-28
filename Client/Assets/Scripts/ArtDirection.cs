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
                pipeline.msaaSampleCount = PerformanceProfile.Baseline ? 4 : 2;
                pipeline.shadowCascadeCount = PerformanceProfile.Baseline ? 4 : 2;
                pipeline.shadowDistance = PerformanceProfile.Baseline ? 50f : 38f;
            }

            // The authored profile carries the tone curve, bloom and vignette. The colour pass is
            // layered on top here, so the grade can be tuned without touching the asset: a warm
            // print, a touch more saturation in the painted swatches, split-toned shadows and a
            // faint film grain that keeps the flat-shaded faces from banding.
            var grade = volume.profile;
            var adjustments = Override(grade, out ColorAdjustments color) ? color : grade.Add<ColorAdjustments>(true);
            adjustments.active = true;
            adjustments.postExposure.Override(.10f);
            // Lower than the painted-tile pass needed. The kits carry their colour in a flat
            // atlas that is already saturated, so the old +7 pushed the meadow greens and the
            // terracotta roofs past the palette into neon.
            adjustments.contrast.Override(5f);
            adjustments.saturation.Override(2f);
            adjustments.colorFilter.Override(new Color(.99f, .98f, .96f));

            var balance = Override(grade, out WhiteBalance white) ? white : grade.Add<WhiteBalance>(true);
            balance.active = true;
            balance.temperature.Override(7f);
            balance.tint.Override(-2f);

            var split = Override(grade, out SplitToning toning) ? toning : grade.Add<SplitToning>(true);
            split.active = true;
            split.shadows.Override(new Color(.52f, .62f, .74f));
            split.highlights.Override(new Color(1f, .89f, .70f));
            split.balance.Override(-8f);

            var grain = Override(grade, out FilmGrain film) ? film : grade.Add<FilmGrain>(true);
            grain.active = true;
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(.11f);
            grain.response.Override(.72f);

            // Distant-only softening: the diorama's foreground and the farmer stay crisp while
            // the far treeline and sky melt back, which is what gives the shots depth.
            var depth = Override(grade, out DepthOfField blur) ? blur : grade.Add<DepthOfField>(true);
            depth.active = true;
            depth.mode.Override(DepthOfFieldMode.Gaussian);
            depth.gaussianStart.Override(34f);
            depth.gaussianEnd.Override(110f);
            depth.gaussianMaxRadius.Override(.9f);
            depth.highQualitySampling.Override(true);

            Debug.Log("[StorybookFarm.Look] ACES grade + MSAA " + (PerformanceProfile.Baseline ? 4 : 2) + "x online");
            return volume;
        }

        // Volume profiles ship without these components most of the time; one helper keeps the
        // add-or-reuse branch out of the grade itself.
        private static bool Override<T>(VolumeProfile profile, out T component) where T : VolumeComponent
            => profile.TryGet(out component);
    }
}
