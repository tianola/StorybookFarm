using System;
using System.IO;
using StorybookFarm.Client;
using StorybookFarm.Client.World;
using StorybookFarm.Protocol;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace StorybookFarm.EditorBuild
{
    // Renders the hillside cabin outside and in without a server, so its building can be looked
    // at, not just compiled:
    //   Unity.exe -batchmode -projectPath Client -executeMethod StorybookFarm.EditorBuild.CabinReview.Capture -reviewOut <dir>
    // Needs a graphics device, so do not pass -nographics. Writes PNGs into <dir>.
    public static class CabinReview
    {
        private const int Width = 1280, Height = 720;

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        public static void Capture()
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-reviewOut");
            var outDir = index >= 0 && index + 1 < args.Length ? args[index + 1] : Path.Combine(Path.GetTempPath(), "cabin-review");
            Directory.CreateDirectory(outDir);
            try { Run(outDir); }
            catch (Exception e) { Debug.LogError("[CabinReview] " + e); EditorApplication.Exit(1); return; }
            EditorApplication.Exit(0);
        }

        private static void Run(string outDir)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Review Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Hex(0xBFD9E6);
            cam.fieldOfView = 40f; cam.nearClipPlane = .3f; cam.farClipPlane = 220f;
            StorybookLook.Apply(cam);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.color = Hex(0xFFE3B0); sun.intensity = 1.32f;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = .72f;
            sun.transform.rotation = Quaternion.Euler(28f, 35f, 0f);
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.type = LightType.Directional; fill.color = Hex(0xA9C3D6); fill.intensity = .42f;
            fill.transform.rotation = Quaternion.Euler(32f, 215f, 0f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex(0xA9C3D6) * .58f;
            RenderSettings.ambientEquatorColor = Hex(0xC9B08A) * .54f;
            RenderSettings.ambientGroundColor = Hex(0x9C8663) * .50f;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var root = new GameObject("Storybook Farm").transform;
            var palette = new StorybookPalette(shader);
            var shapes = new FarmShapes(root);
            var models = new ModelLibrary(shader, palette);
            var world = new OpenWorldView(shapes, palette, root, 20261023, models);
            var door = WorldGen.CabinDoor;
            world.Tick(door, 0f);
            // What GameplayView stands at the cabin's door point: a lantern, no kit door panel.
            var marker = new GameObject("Door cabin").transform;
            marker.SetParent(root, false);
            marker.position = new Vector3(door.x, 0, door.y);
            models.Spawn("Town/lantern", marker, new Vector3(1.05f, 0f, -.2f), -20f, 1.6f);

            var at = new Vector3(door.x, 0, door.y);
            // The first render after a domain load comes out tinted; throw one away.
            Shot(cam, outDir, "00-warm-up", at + new Vector3(0, 8, -11), at);
            Shot(cam, outDir, "01-cabin-play-camera", at + new Vector3(0, 8, -11), at + new Vector3(0, 1, 2));
            Shot(cam, outDir, "02-cabin-front-low", at + new Vector3(2.5f, 2.2f, -6.5f), at + new Vector3(0, 1.6f, 2.5f));
            Shot(cam, outDir, "03-cabin-three-quarter", at + new Vector3(-8f, 4.5f, -5f), at + new Vector3(0, 1.4f, 3f));
            Shot(cam, outDir, "04-cabin-with-village", at + new Vector3(10f, 20f, -22f), at + new Vector3(6f, 0, 6f));

            var markers = new MarkerKit(Shader.Find("Universal Render Pipeline/Unlit") ?? shader);
            var interior = new InteriorView(shapes, palette, root, models, markers);
            interior.Show(new InteriorSnapshot
            {
                id = HomeFocus.CabinId, name = "Hillside cabin", kind = "home",
                baseX = 660, baseZ = 0, halfWidth = 3.4f, halfDepth = 3f, open = true,
                fixtures = new[]
                {
                    new FixtureSnapshot { id = "door", kind = "door", label = "Door", x = 660, z = -2.65f, radius = 1.6f },
                    new FixtureSnapshot { id = "bed", kind = "bed", label = "Cabin bed", x = 658.6f, z = -1f, radius = 2.2f },
                    new FixtureSnapshot { id = "chest", kind = "chest", label = "Cabin chest", x = 662.2f, z = -1.8f, radius = 1.6f },
                    new FixtureSnapshot { id = "hearth", kind = "hearth", label = "Cabin hearth", x = 662f, z = 1.8f, radius = 2f }
                }
            });
            var room = new Vector3(660, 0, 0);
            Shot(cam, outDir, "10-cabin-interior-play-camera", room + new Vector3(0, 8, -9), room + new Vector3(0, .5f, .5f));
            Shot(cam, outDir, "11-cabin-interior-top", room + new Vector3(0, 12, -3), room);
            markers.Dispose();
        }

        private static void Shot(Camera cam, string dir, string name, Vector3 eye, Vector3 aim)
        {
            cam.transform.position = eye;
            cam.transform.rotation = Quaternion.LookRotation(aim - eye, Vector3.up);
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = previous;
            UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
