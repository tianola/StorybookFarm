using System;
using StorybookFarm.Client.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace StorybookFarm.Client
{
    // The single scene object the playable boots from. Builds camera/light, the procedural
    // storybook world, the session and the HUD, then drives FarmGame every frame.
    public sealed class FarmBootstrap : MonoBehaviour
    {
        private const string ShaderName = "Universal Render Pipeline/Lit";
        private const string UnlitShaderName = "Universal Render Pipeline/Unlit";
        private const int WorldSeed = 20261023;
        private StorybookPalette palette;
        private ModelLibrary models;
        private MarkerKit markers;
        private FarmShapes shapes;
        private FarmGame game;
        private OpenWorldView world;
        private SampleTour tour;
        private FarmerCrowd crowd;
        private GameplayView gameplay;
        private FarmUi ui;
        private BiomeId lastBiome = (BiomeId)(-1);

        private void Awake()
        {
            var shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError("Shader " + ShaderName +
                    " is missing from the build - add it to Always Included Shaders via StorybookBuild.Prepare().");
                return;
            }
            SetupStage();
            var root = new GameObject("Storybook Farm").transform;
            palette = new StorybookPalette(shader);
            shapes = new FarmShapes(root);
            models = new ModelLibrary(shader, palette);
            // Halos and quest glyphs are unlit on purpose: a glow that the sun could dim at dusk
            // would stop being feedback exactly when the valley is hardest to read.
            markers = new MarkerKit(Shader.Find(UnlitShaderName) ?? shader);
            var farm = new FarmWorld(shapes, palette, root, models);
            var landscape = new GameObject("Open World").transform;
            landscape.SetParent(root, false);
            world = new OpenWorldView(shapes, palette, landscape, WorldSeed, models);
            crowd = new FarmerCrowd(shapes, palette, root, models);
            gameplay = new GameplayView(shapes, palette, root, models, markers);
            var session = new GameObject("Farm Session").AddComponent<FarmSession>();
            ui = new FarmUi();
            ui.Build("Farmer", "http://127.0.0.1:5274", WorldSeed);
            session.SnapshotReceived += (_, _) =>
            {
                int seed = session.Store.Current?.world?.seed ?? WorldSeed;
                // SampleTour has its own fixed camera choreography and intentionally keeps the
                // art seed used by its capture fixtures. Play sessions adopt the valley seed.
                if (tour != null) return;
                world?.Rebuild(seed);
                ui?.SetWorldSeed(seed);
            };
            var camera = EnsureCamera();
            PerformanceProbe.Attach(PerformanceProfile.ProbeSeconds);
            game = new FarmGame(session, farm, crowd, ui, camera, gameplay);
            tour = SampleTour.Create(world, farm, crowd, ui, camera, game);
            if (tour != null)
            {
                ui.SetCinematic(true);
                game.ForceTourLighting(); // capture the art in daylight at any world hour
                tour.Begin();
                // The tour joins as its own visitor with a UNIQUE name: it must never collide
                // with the roster's "Farmer" (which the real player owns), nor with the parked
                // session of a previous tour. UnityEngine.Random is seeded identically every
                // batch-mode boot, so all captures used to share "Visitor 948" and memorized
                // each other's refused joins; the process tick count cannot repeat that way.
                string visitorName = "Visitor " + (100 + Math.Abs(Environment.TickCount) % 900);
                Debug.Log("[StorybookFarm.Tour] joining as " + visitorName);
                session.Connect("http://127.0.0.1:5274", visitorName);
            }
            // The scripted camera probe is a gameplay run without a server: the cinematic flag
            // keeps the welcome card and HUD off the captured frames, and FarmGame feeds the
            // probe's input through the same controller the keyboard drives.
            else if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cameraProbeNet") >= 0)
            {
                // Networked probe: a real join against the local server, cinematic so no HUD
                // lands in the frames, and a unique name so repeat runs never collide.
                ui.SetCinematic(true);
                session.Connect("http://127.0.0.1:5274",
                    "Probe " + (100 + System.Math.Abs(System.Environment.TickCount) % 900));
            }
            else if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cameraProbe") >= 0)
            {
                ui.SetCinematic(true);
                ui.HideOverlayAndStartPlaying();
            }
            // Joining at boot means the welcome card only lingers while the join is in flight;
            // if the server is down it stays up with the failure text and a Retry button.
            // A player gets the title menu, which reads the save and offers Continue, New game and Quit
            // (MainMenu); -autoJoin keeps the old join-at-boot behaviour for scripted runs.
            else if (Array.IndexOf(Environment.GetCommandLineArgs(), "-autoJoin") >= 0)
                session.Connect("http://127.0.0.1:5274", "Farmer");
            else MainMenu.Create(session, ui);
        }

        // Day/night and season keys (N/M) are handled in FarmGame.ReadKeys and routed to the
        // Atmosphere director, which owns every light, fog and sky colour once per frame.
        private void Update()
        {
            var dt = Time.deltaTime;
            game?.Tick(dt);
            var focus = tour != null && tour.Active ? tour.Focus : game?.Position ?? Vector2.zero;
            // A room is not a place in the landscape: keep streaming where the player came from.
            var worldFocus = game != null && game.Inside ? game.Exterior : focus;
            world?.Tick(worldFocus, dt);
            if (tour == null || !tour.Active) UpdateZone(worldFocus);
            tour?.Tick(dt);
        }

        // Crossing a region boundary hands the player that region's character and HUD mode.
        private void UpdateZone(Vector2 focus)
        {
            var info = BiomeCatalog.Get(world.BiomeAt(focus));
            if (info.Id == lastBiome) return;
            lastBiome = info.Id;
            crowd.Local.SetRole(info.Role);
            ui.SetZone(info.Name, info.Character, info.Mode);
            ui.SetFarmMode(info.Id == BiomeId.Homestead);
        }

        private void OnDestroy()
        {
            gameplay?.Dispose();
            world?.Dispose();
            shapes?.Dispose();
            markers?.Dispose();
            models?.Dispose();
            palette?.Dispose();
        }


        // Hex swatch from the GDD. Lights, camera background and ambient are authored in gamma
        // space, which is what Unity expects for these properties in a linear project.
        private static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

        private static Camera EnsureCamera()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            return cam;
        }

        private static void SetupStage()
        {
            // Keep the game loop and its session heartbeat running behind other windows: a player
            // alt-tabbing away is not a goodbye. Without this, Unity pauses Update(), the silent
            // heartbeat stops, and the server idle-prunes the session while the UI still claims
            // the valley will refresh on return.
            Application.runInBackground = true;
            // The scene is not a competitive shooter: a 60 fps cap keeps the GPU out of the
            // 90%+ range it was sitting in while rendering frames nobody can see.
            if (!PerformanceProfile.Baseline)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = PerformanceProfile.Uncapped ? -1 : 60;
            }
            var cam = EnsureCamera();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Hex(0xBFD9E6);            // locked storybook sky
            cam.fieldOfView = 40f;                          // GDD 1.6.1: 38-42 diorama lens
            cam.nearClipPlane = .3f; cam.farClipPlane = 220f;
            StorybookLook.Apply(cam);

            // The scene carries a sun object, so configure it every boot instead of only on
            // creation: a serialised old rotation/intensity must not survive an art pass.
            var sun = GameObject.Find("Storybook Sun");
            if (sun == null) sun = new GameObject("Storybook Sun");
            var sunLight = sun.GetComponent<Light>();
            if (sunLight == null) sunLight = sun.AddComponent<Light>();
            sunLight.type = LightType.Directional;
            sunLight.color = Hex(0xFFE3B0);                    // golden-hour sun
            // Flat-shaded kit geometry has no gradient of its own: a face is one value, so the
            // sun is pulled back and the shadow strength eased, or every facet turned away from
            // it crushes into a single black shape.
            sunLight.intensity = 1.32f;
            sunLight.shadows = LightShadows.Soft;
            sunLight.shadowStrength = .72f;
            // Low golden-hour sun from the south-west: long shadows to the right and toward the
            // viewer, which is what gives the reference its depth.
            sun.transform.rotation = Quaternion.Euler(28f, 35f, 0f);
            // Shadow-side fill: a second, shadowless directional light keeps foliage and the
            // forest floor readable instead of crushed to black. It lifts shadow value without
            // flattening the sunlit faces.
            var fill = GameObject.Find("Storybook Fill");
            if (fill == null) fill = new GameObject("Storybook Fill");
            var fillLight = fill.GetComponent<Light>();
            if (fillLight == null) fillLight = fill.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.color = Hex(0xA9C3D6);
            // The fill does the modelling the flat faces cannot: it separates a tree's shaded
            // side from the one behind it, which is the whole depth read of a kit canopy.
            fillLight.intensity = .42f;
            fillLight.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(32f, 215f, 0f);

            // Gradient ambient: cool sky above, warm bounce from the meadow below.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex(0xA9C3D6) * .58f;
            RenderSettings.ambientEquatorColor = Hex(0xC9B08A) * .54f;
            RenderSettings.ambientGroundColor = Hex(0x9C8663) * .50f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = UnityEngine.FogMode.Exponential;
            RenderSettings.fogColor = Hex(0xDDE8EE);
            RenderSettings.fogDensity = .006f;            if (EventSystem.current == null)
            {
                var es = new GameObject("Event System");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }
        }
    }
}
