using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StorybookFarm.EditorBuild
{
    // Authoring-time scene creation, run through batchmode -executeMethod.
    // The playable builds its geometry at runtime; the scene carries the entry object,
    // camera and light that FarmBootstrap configures.
    public static class StorybookSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/StorybookFarm.unity";

        public static void CreateAndSave()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.93f, .87f, .76f);
            cam.nearClipPlane = .3f; cam.farClipPlane = 120f;
            camGo.transform.position = new Vector3(0, 9f, -19f);
            camGo.transform.rotation = Quaternion.Euler(39f, 0f, 0f);

            var sun = new GameObject("Storybook Sun");
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, .93f, .80f);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = .55f;
            sun.transform.rotation = Quaternion.Euler(48f, -32f, 0f);

            var entry = new GameObject("Storybook Farm Entry");
            entry.AddComponent<StorybookFarm.Client.FarmBootstrap>();

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new System.Exception("Could not save " + ScenePath);
            Debug.Log("StorybookSceneBuilder: saved " + ScenePath);
        }
    }
}
