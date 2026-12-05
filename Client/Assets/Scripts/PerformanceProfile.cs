using System;
using System.Collections.Generic;
using Unity.Profiling;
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

        // -perfVsync N forces QualitySettings.vSyncCount after the bootstrap has set its own, so a
        // run can compare presentation modes. -perfSeries <file> writes every sampled frame.
        public static int VsyncOverride
        {
            get
            {
                int at = Array.IndexOf(Args, "-perfVsync");
                if (at < 0 || at + 1 >= Args.Length) return -1;
                return int.TryParse(Args[at + 1], out var count) ? Mathf.Clamp(count, 0, 4) : -1;
            }
        }

        // -perfTarget N overrides Application.targetFrameRate (the bootstrap defaults to 60).
        public static int TargetOverride
        {
            get
            {
                int at = Array.IndexOf(Args, "-perfTarget");
                if (at < 0 || at + 1 >= Args.Length) return 0;
                return int.TryParse(Args[at + 1], out var fps) ? fps : 0;
            }
        }

        public static string SeriesPath
        {
            get
            {
                int at = Array.IndexOf(Args, "-perfSeries");
                return at < 0 || at + 1 >= Args.Length ? null : Args[at + 1];
            }
        }

        // -perfQuality Mobile runs the Mobile tier in a Windows player, which otherwise always
        // boots the Standalone default (PC). It switches before the first scene so StorybookLook
        // tunes that tier's pipeline asset.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyQualityOverride()
        {
            int at = Array.IndexOf(Args, "-perfQuality");
            if (at < 0 || at + 1 >= Args.Length) return;
            int level = Array.IndexOf(QualitySettings.names, Args[at + 1]);
            if (level < 0) { Debug.LogWarning("[StorybookFarm.Perf] unknown -perfQuality " + Args[at + 1]); return; }
            QualitySettings.SetQualityLevel(level, true);
        }
    }

    // One line of measured cost per run. FrameTimingManager reports the GPU time the platform
    // actually spent. The legacy cpu columns are elapsed frame intervals, including scheduling
    // and presentation waits; they do not measure main-thread CPU execution time.
    public sealed class PerformanceProbe : MonoBehaviour
    {
        private readonly List<float> cpu = new List<float>(1024);
        private readonly List<float> gpu = new List<float>(256);
        // Main- and render-thread execution time from FrameTimingManager: these, not the elapsed
        // interval, say whether a frame is CPU- or GPU-bound.
        private readonly List<float> mainThread = new List<float>(1024);
        private readonly List<float> renderThread = new List<float>(1024);
        // Render counters per sampled frame. Started in OnEnable, disposed in OnDisable.
        private static readonly string[] CounterNames =
            { "Batches Count", "SetPass Calls Count", "Draw Calls Count", "Triangles Count", "Shadow Casters Count" };
        private readonly ProfilerRecorder[] counters = new ProfilerRecorder[CounterNames.Length];
        private readonly long[] counterSum = new long[CounterNames.Length];
        private readonly long[] counterMax = new long[CounterNames.Length];
        private int counterFrames;
        // Per-frame series for -perfSeries: time since level load, elapsed interval, GPU, main thread.
        private readonly List<string> series = new List<string>(2048);
        private bool vsyncApplied;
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

        private void OnEnable()
        {
            for (int i = 0; i < counters.Length; i++)
                counters[i] = ProfilerRecorder.StartNew(ProfilerCategory.Render, CounterNames[i]);
        }

        private void OnDisable()
        {
            for (int i = 0; i < counters.Length; i++) counters[i].Dispose();
        }

        private void Update()
        {
            // Skip the documented warm-up window: shader warm-up and the first chunk stream are
            // startup, not the scene. The skipped frame count is reported with the sample.
            if (!vsyncApplied)
            {
                vsyncApplied = true;
                if (PerformanceProfile.VsyncOverride >= 0) QualitySettings.vSyncCount = PerformanceProfile.VsyncOverride;
                if (PerformanceProfile.TargetOverride != 0) Application.targetFrameRate = PerformanceProfile.TargetOverride;
            }
            if (Time.timeSinceLevelLoad < 1f + discard || reported) { skipped++; return; }
            cpu.Add(Time.unscaledDeltaTime * 1000f);
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
            {
                gpu.Add((float)timings[0].gpuFrameTime);
                mainThread.Add((float)timings[0].cpuMainThreadFrameTime);
                renderThread.Add((float)timings[0].cpuRenderThreadFrameTime);
            }
            if (PerformanceProfile.SeriesPath != null)
                series.Add(Time.timeSinceLevelLoad.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + "," +
                    (Time.unscaledDeltaTime * 1000f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "," +
                    (gpu.Count > 0 ? gpu[gpu.Count - 1].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "") + "," +
                    (mainThread.Count > 0 ? mainThread[mainThread.Count - 1].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : ""));
            // LastValue is the previous frame's count, which is the frame being sampled.
            counterFrames++;
            for (int i = 0; i < counters.Length; i++)
            {
                if (!counters[i].Valid) continue;
                long value = counters[i].LastValue;
                counterSum[i] += value;
                if (value > counterMax[i]) counterMax[i] = value;
            }
            remaining -= Time.unscaledDeltaTime;
            if (remaining > 0f) return;
            reported = true;
            Report();
            if (PerformanceProfile.SeriesPath != null)
            {
                series.Insert(0, "t,frameMs,gpuMs,mainMs");
                System.IO.File.WriteAllLines(PerformanceProfile.SeriesPath, series);
            }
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
                " frameMetric=elapsedInterval" +
                " resolution=" + Screen.width + "x" + Screen.height +
                " device=" + SystemInfo.graphicsDeviceName +
                " graphics=" + SystemInfo.graphicsDeviceType +
                " development=" + Debug.isDebugBuild +
                " targetFps=" + Application.targetFrameRate +
                " vsync=" + QualitySettings.vSyncCount +
                " msaa=" + (pipeline != null ? pipeline.msaaSampleCount.ToString() : "n/a") +
                " cascades=" + (pipeline != null ? pipeline.shadowCascadeCount.ToString() : "n/a"));
            // CPU vs GPU attribution and the render counters behind the GPU and render-thread cost.
            var cost = "[StorybookFarm.PerfCost] mainAvg=" +
                (mainThread.Count > 0 ? Mean(mainThread).ToString("0.0") : "n/a") +
                " mainP95=" + (mainThread.Count > 0 ? Percentile(mainThread, .95f).ToString("0.0") : "n/a") +
                " renderAvg=" + (renderThread.Count > 0 ? Mean(renderThread).ToString("0.0") : "n/a") +
                " renderP95=" + (renderThread.Count > 0 ? Percentile(renderThread, .95f).ToString("0.0") : "n/a") +
                " shadowDistance=" + (pipeline != null ? pipeline.shadowDistance.ToString("0") : "n/a") +
                " quality=" + QualitySettings.names[QualitySettings.GetQualityLevel()] +
                " directionalLights=" + CountDirectional();
            for (int i = 0; i < counters.Length; i++)
                cost += " " + CounterNames[i].Replace(" Count", "").Replace(" ", "") + "=" +
                    (counters[i].Valid && counterFrames > 0
                        ? (counterSum[i] / counterFrames) + "/" + counterMax[i] : "n/a");
            Debug.Log(cost + " (avg/max per frame)");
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

        private static int CountDirectional()
        {
            int count = 0;
            foreach (var light in FindObjectsByType<Light>())
                if (light.isActiveAndEnabled && light.type == LightType.Directional) count++;
            return count;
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
