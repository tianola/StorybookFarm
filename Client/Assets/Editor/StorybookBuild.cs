using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace StorybookFarm.EditorBuild
{
    // Batchmode build entry points. Run with:
    //   -executeMethod StorybookFarm.EditorBuild.StorybookBuild.Prepare
    //   -executeMethod StorybookFarm.EditorBuild.StorybookBuild.BuildWindows
    //   -executeMethod StorybookFarm.EditorBuild.StorybookBuild.BuildAndroid
    public static class StorybookBuild
    {
        private const string WindowsPath = "C:/DATA/Games/StorybookFarm/Artifacts/Windows/StorybookFarm.exe";
        private const string WindowsPlayPath = "C:/DATA/Games/StorybookFarm/Play/StorybookFarm.exe";
        private const string WindowsReviewPath ="C:/DATA/Games/StorybookFarm/Artifacts/Windows-review/StorybookFarm.exe";
        private const string AndroidPath = "C:/DATA/Games/StorybookFarm/Artifacts/Android/StorybookFarm.apk";
        private const string LitShaderPath = "Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader";
        private const string PipelinesPath = "Assets/Settings/PC_RPAsset.asset";

        public static void Prepare()
        {
            EnsureScene();
            StorybookPaintPass.Ensure();

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(StorybookSceneBuilder.ScenePath, true)
            };

            PlayerSettings.productName = "Storybook Farm";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.cozyfarm.storybook");
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.runInBackground = true;
            PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;

            EnsureUrpPipeline();
            EnsureAlwaysIncludedShaders();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("StorybookBuild.Prepare: project configured for Storybook Farm.");
        }

        private static void EnsureScene()
        {
            var full = Path.Combine(Directory.GetCurrentDirectory(), StorybookSceneBuilder.ScenePath);
            if (!File.Exists(full))
            {
                Debug.Log("StorybookBuild: " + StorybookSceneBuilder.ScenePath + " missing, creating it.");
                StorybookSceneBuilder.CreateAndSave();
            }
        }

        private static void EnsureUrpPipeline()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinesPath);
            if (pipeline == null)
            {
                Debug.LogWarning("StorybookBuild: URP asset at " + PipelinesPath + " not found; leaving current pipeline.");
                return;
            }
            // Keep the template's pipeline + renderer: only fill missing assignments, never overwrite.
            if (GraphicsSettings.defaultRenderPipeline == null) GraphicsSettings.defaultRenderPipeline = pipeline;
            for (int i = 0; i < QualitySettings.count; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                if (QualitySettings.renderPipeline == null) QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(0, true);
        }

        // Hidden pipeline shaders are only referenced by the render pipeline data at runtime, so
        // scene stripping drops them and every post-processing pass that needs them silently stops
        // executing (the player logs "...has been stripped from the build").
        private static readonly string[] HiddenShaders =
        {
            "Universal Render Pipeline/Lit",
            "Universal Render Pipeline/Unlit",  // gradient sky dome + star field (Atmosphere)
            "Hidden/Universal Render Pipeline/BokehDepthOfField",
            "Hidden/Universal Render Pipeline/CameraMotionBlur",
            "Hidden/Universal Render Pipeline/GaussianDepthOfField",
            "Hidden/Universal Render Pipeline/PaniniProjection"
        };

        private static void EnsureAlwaysIncludedShaders()
        {
            // Procedural geometry resolves URP/Lit by name at runtime, so it must survive scene stripping.
            var method = typeof(GraphicsSettings).GetMethod("GetGraphicsSettings",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            var settings = method?.Invoke(null, null) as UnityEngine.Object;
            if (settings == null) { Debug.LogWarning("StorybookBuild: GraphicsSettings asset unavailable."); return; }
            var serialized = new SerializedObject(settings);
            var array = serialized.FindProperty("m_AlwaysIncludedShaders");
            if (array == null) { Debug.LogWarning("StorybookBuild: m_AlwaysIncludedShaders missing."); return; }

            var added = 0;
            foreach (var name in HiddenShaders)
            {
                var shader = Shader.Find(name);
                if (shader == null && name == "Universal Render Pipeline/Lit")
                    shader = AssetDatabase.LoadAssetAtPath<Shader>(LitShaderPath);
                if (shader == null)
                {
                    Debug.LogWarning("StorybookBuild: shader not found and cannot be pinned: " + name);
                    continue;
                }
                var present = false;
                for (int i = 0; i < array.arraySize; i++)
                    if (array.GetArrayElementAtIndex(i).objectReferenceValue == shader) { present = true; break; }
                if (present) continue;
                array.InsertArrayElementAtIndex(array.arraySize);
                array.GetArrayElementAtIndex(array.arraySize - 1).objectReferenceValue = shader;
                added++;
            }
            serialized.ApplyModifiedProperties();
            Debug.Log(added == 0
                ? "StorybookBuild: pipeline shaders already in Always Included Shaders."
                : "StorybookBuild: pinned " + added + " pipeline shader(s) into Always Included Shaders.");
        }

        public static void BuildWindows()
        {
            BuildWindowsTo(WindowsPath);
        }

        // Stable player folder for double-click play (Play-StorybookFarm.cmd in Play/ uses it).
        public static void BuildWindowsPlay()
        {
            BuildWindowsTo(WindowsPlayPath);
        }

        // A separate output keeps visual QA tied to the current source without replacing the
        // existing player build before its screenshots have been compared and approved.
        public static void BuildWindowsReview()
        {
            BuildWindowsTo(WindowsReviewPath);
        }

        private static void BuildWindowsTo(string outputPath)
        {
            Prepare();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { StorybookSceneBuilder.ScenePath },
                locationPathName = outputPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            });
            ReportOrThrow(report, "Windows");
        }

        public static void BuildAndroid()
        {
            Prepare();
            if (string.IsNullOrEmpty(PlayerSettings.Android.keystoreName))
            {
                Debug.LogError("StorybookBuild.BuildAndroid: no keystore configured. Provide signing settings " +
                    "in Player Settings > Publishing (no secrets are invented here); aborting the Android build.");
                throw new System.InvalidOperationException("Android signing (keystore) is not configured.");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(AndroidPath));
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { StorybookSceneBuilder.ScenePath },
                locationPathName = AndroidPath,
                target = BuildTarget.Android,
                options = BuildOptions.Development
            });
            ReportOrThrow(report, "Android");
        }

        private static void ReportOrThrow(BuildReport report, string label)
        {
            if (report.summary.result == BuildResult.Succeeded)
            {
                Debug.Log("StorybookBuild." + label + ": succeeded, " + report.summary.totalSize + " bytes.");
                return;
            }
            Debug.LogError("StorybookBuild." + label + ": " + report.summary.result + " - " + report.summary.totalErrors + " error(s).");
            throw new System.Exception(label + " build failed: " + report.summary.result);
        }
    }
}
