using System;
using System.IO;
using StorybookFarm.Client;
using StorybookFarm.Protocol;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace StorybookFarm.EditorBuild
{
    // Renders the property pieces without a server or a player build, so a change to the decoration
    // models, the boundary posts or the property screen can be looked at, not just compiled:
    //   Unity.exe -batchmode -projectPath Client -executeMethod StorybookFarm.EditorBuild.PropertyReview.Capture -reviewOut <dir>
    // Needs a graphics device, so do not pass -nographics. Writes PNGs into <dir>.
    public static class PropertyReview
    {
        private const int Width = 1280, Height = 720;

        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        public static void Capture()
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, "-reviewOut");
            var outDir = index >= 0 && index + 1 < args.Length ? args[index + 1] : Path.Combine(Path.GetTempPath(), "property-review");
            Directory.CreateDirectory(outDir);
            try { Run(outDir); }
            catch (Exception e) { Debug.LogError("[PropertyReview] " + e); EditorApplication.Exit(1); return; }
            EditorApplication.Exit(0);
        }

        private static void Run(string outDir)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camObject = new GameObject("Review Camera") { tag = "MainCamera" };
            var cam = camObject.AddComponent<Camera>();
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
            var farm = new FarmWorld(shapes, palette, root, models);

            var snapshot = Snapshot(landTier: 3, radius: 30f);
            farm.Apply(snapshot, -1);

            // Whole farm with the line up, then the line at the first tier, then each piece close.
            farm.SetPropertyLine(snapshot.property, true);
            Shot(cam, outDir, "01-farm-wide-line-tier3", new Vector3(0, 26, -30), new Vector3(0, 0, 4));
            var small = Snapshot(landTier: 0, radius: 12f);
            farm.SetPropertyLine(small.property, true);
            Shot(cam, outDir, "02-line-tier0", new Vector3(0, 24, -26), new Vector3(0, 0, 2));
            Shot(cam, outDir, "04-line-tier0-play-camera", new Vector3(0, 9, -12), new Vector3(0, 0, 2));
            farm.SetPropertyLine(small.property, false);
            Shot(cam, outDir, "03-farm-decor-no-line", new Vector3(0, 16, -18), new Vector3(0, 0, 2));
            foreach (var d in snapshot.property.decor)
                Shot(cam, outDir, "10-" + d.kind, new Vector3(d.x + 3.2f, 2.6f, d.z - 4.6f), new Vector3(d.x, .8f, d.z));

            // The look's depth of field would blur the HUD, which is not how the game shows it.
            foreach (var volume in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsSortMode.None)) volume.enabled = false;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            // The screen itself: an overlay canvas will not show in a camera render, so borrow the camera.
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == "Property line") Debug.Log("[PropertyReview] line object active=" + t.gameObject.activeInHierarchy + " children=" + t.childCount);
            var ui = new FarmUi();
            ui.Build("Reviewer", "http://127.0.0.1:1");
            // The title card sits over the HUD until a join; there is no join here, so take it down.
            var overlayField = typeof(FarmUi).GetField("overlay", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            (overlayField?.GetValue(ui) as GameObject)?.SetActive(false);
            var hud = GameObject.Find("Valley HUD").GetComponent<Canvas>();
            hud.renderMode = RenderMode.ScreenSpaceCamera; hud.worldCamera = cam; hud.planeDistance = 1f;
            ui.ToggleProperty(true);
            ui.RefreshProperty(snapshot);
            Canvas.ForceUpdateCanvases();
            Shot(cam, outDir, "20-property-screen-rich", new Vector3(0, 16, -18), new Vector3(0, 0, 2));
            var poor = Snapshot(landTier: 0, radius: 12f);
            poor.coins = 20;
            ui.RefreshProperty(poor);
            Canvas.ForceUpdateCanvases();
            Shot(cam, outDir, "21-property-screen-poor", new Vector3(0, 16, -18), new Vector3(0, 0, 2));
        }

        private static FarmSnapshot Snapshot(int landTier, float radius)
        {
            var plots = new PlotSnapshot[6];
            for (int i = 0; i < plots.Length; i++)
                plots[i] = new PlotSnapshot { id = i, x = (i % 3 - 1) * 3, z = i / 3 * 3, stage = "empty", richness = 100, soil = "rich" };
            return new FarmSnapshot
            {
                revision = 1, coins = 400, seeds = 6, plots = plots, players = new PlayerSnapshot[0],
                property = new PropertySnapshot
                {
                    landTier = landTier, landRadius = radius, nextLandCost = landTier >= 3 ? -1 : 200,
                    barnTier = 1, barnCapacity = 120, nextBarnCost = 150, wellTier = 0, growPercent = 100, nextWellCost = 60,
                    charm = 32,
                    decor = new[]
                    {
                        new DecorSnapshot { id = 0, kind = "hedge", x = 3, z = -6 },
                        new DecorSnapshot { id = 1, kind = "lantern", x = 9, z = -6 },
                        new DecorSnapshot { id = 2, kind = "flowerbed", x = -3, z = -6 },
                        new DecorSnapshot { id = 3, kind = "scarecrow", x = -9, z = 9 },
                        new DecorSnapshot { id = 4, kind = "bench", x = 12, z = 3 },
                        new DecorSnapshot { id = 5, kind = "fountain", x = 0, z = 12 }
                    }
                }
            };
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
