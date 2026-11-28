using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace StorybookFarm.Client
{
    // The performance pass is switchable so the same build can measure its own before/after:
    // -perfBaseline restores the pre-pass renderer cost (per-clump draw calls, 4 MSAA, 4 shadow
    // cascades at 50 m, uncapped frame rate), -perfProbe N logs N seconds of frame timings.
    public static class PerformanceProfile
    {
        private static readonly string[] Args = Environment.GetCommandLineArgs();

        public static readonly bool Baseline = Array.IndexOf(Args, "-perfBaseline") >= 0;
        // Removes the 60 fps cap only, so the perf probe can compare raw cost against the
        // baseline instead of measuring the cap itself.
        public static readonly bool Uncapped = Array.IndexOf(Args, "-perfUncapped") >= 0;

        public static float ProbeSeconds
        {
            get
            {
                int at = Array.IndexOf(Args, "-perfProbe");
                if (at < 0 || at + 1 >= Args.Length) return 0f;
                return float.TryParse(Args[at + 1], out var seconds) ? Mathf.Clamp(seconds, 2f, 120f) : 0f;
            }
        }

        // Frames that fall inside the first seconds are startup, not the scene: the shader warm-up,
        // the first chunk stream and the first captures all land there. They are discarded and the
        // count is logged, so the report can say exactly what left the sample. -perfDiscard
        // overrides the window for diagnostics; the default is the published policy.
        public static float DiscardSeconds
        {
            get
            {
                int at = Array.IndexOf(Args, "-perfDiscard");
                if (at < 0 || at + 1 >= Args.Length) return DefaultDiscard;
                return float.TryParse(Args[at + 1], out var seconds)
                    ? Mathf.Clamp(seconds, 0f, 30f) : DefaultDiscard;
            }
        }

        public const float DefaultDiscard = 2f;
    }

    // One line of measured cost per run. FrameTimingManager reports the GPU time the platform
    // actually spent; the CPU column is the main-thread frame delta, which is what the tick
    // systems and the draw-call submission show up in.
    public sealed class PerformanceProbe : MonoBehaviour
    {
        private readonly List<float> cpu = new List<float>(1024);
        private readonly List<float> gpu = new List<float>(256);
        private readonly FrameTiming[] timings = new FrameTiming[1];
        private float remaining;
        private bool reported;
        private float discard = PerformanceProfile.DefaultDiscard;
        private int skipped;

        public static void Attach(float seconds)
        {
            if (seconds <= 0f) return;
            var probe = new GameObject("Performance Probe").AddComponent<PerformanceProbe>();
            probe.remaining = seconds;
            probe.discard = PerformanceProfile.DiscardSeconds;
            DontDestroyOnLoad(probe.gameObject);
        }

        private void Update()
        {
            // Skip the documented warm-up window: shader warm-up and the first chunk stream are
            // startup, not the scene. The skipped frame count is reported with the sample.
            if (Time.timeSinceLevelLoad < 1f + discard || reported) { skipped++; return; }
            cpu.Add(Time.unscaledDeltaTime * 1000f);
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0) gpu.Add((float)timings[0].gpuFrameTime);
            remaining -= Time.unscaledDeltaTime;
            if (remaining > 0f) return;
            reported = true;
            Report();
        }

        private void Report()
        {
            if (cpu.Count == 0) return;
            var meshes = FindObjectsByType<MeshRenderer>().Length;
            var pipeline = GraphicsSettings.currentRenderPipeline as
                UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            Debug.Log("[StorybookFarm.Perf] baseline=" + PerformanceProfile.Baseline +
                " frames=" + cpu.Count +
                " cpuAvg=" + Mean(cpu).ToString("0.0") + "ms" +
                " cpuP95=" + Percentile(cpu, .95f).ToString("0.0") + "ms" +
                " gpuAvg=" + (gpu.Count > 0 ? Mean(gpu).ToString("0.0") + "ms" : "n/a") +
                " gpuP95=" + (gpu.Count > 0 ? Percentile(gpu, .95f).ToString("0.0") + "ms" : "n/a") +
                " fps=" + (1000f / Mean(cpu)).ToString("0") +
                " renderers=" + meshes +
                " msaa=" + (pipeline != null ? pipeline.msaaSampleCount.ToString() : "n/a") +
                " cascades=" + (pipeline != null ? pipeline.shadowCascadeCount.ToString() : "n/a"));
            // The distribution and the window thirds are what separate a warm-up ramp or a captured
            // spike from a genuinely flat cost, so the verdict never rests on the mean alone.
            Debug.Log("[StorybookFarm.PerfDist] discard=" + discard.ToString("0.0") + "s" +
                " skipped=" + skipped + " sampled=" + cpu.Count +
                " min=" + Min(cpu).ToString("0.0") +
                " p05=" + Percentile(cpu, .05f).ToString("0.0") +
                " p25=" + Percentile(cpu, .25f).ToString("0.0") +
                " p50=" + Percentile(cpu, .5f).ToString("0.0") +
                " p75=" + Percentile(cpu, .75f).ToString("0.0") +
                " p95=" + Percentile(cpu, .95f).ToString("0.0") +
                " max=" + Max(cpu).ToString("0.0") +
                " thirds=" + Third(cpu, 0).ToString("0.0") + "/" +
                Third(cpu, 1).ToString("0.0") + "/" + Third(cpu, 2).ToString("0.0"));
        }

        private static float Min(List<float> values)
        {
            float min = float.MaxValue;
            foreach (var value in values) if (value < min) min = value;
            return min;
        }

        private static float Max(List<float> values)
        {
            float max = 0f;
            foreach (var value in values) if (value > max) max = value;
            return max;
        }

        // Mean of one third of the sampled window, in capture order: a falling ramp means the run
        // never settled, a flat triple means the whole window sat at one cost.
        private static float Third(List<float> values, int index)
        {
            int from = values.Count * index / 3;
            int to = values.Count * (index + 1) / 3;
            if (to <= from) return 0f;
            float sum = 0f;
            for (int i = from; i < to; i++) sum += values[i];
            return sum / (to - from);
        }

        private static float Mean(List<float> values)
        {
            float sum = 0f;
            foreach (var value in values) sum += value;
            return sum / values.Count;
        }

        private static float Percentile(List<float> values, float at)
        {
            var sorted = new List<float>(values);
            sorted.Sort();
            return sorted[Mathf.Clamp(Mathf.RoundToInt(at * (sorted.Count - 1)), 0, sorted.Count - 1)];
        }
    }
}
