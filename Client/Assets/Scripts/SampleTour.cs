using System;
using System.Collections.Generic;
using System.IO;
using StorybookFarm.Client.World;
using UnityEngine;

namespace StorybookFarm.Client
{
    // Review tool for the open world sample: one cinematic stop per region, the local avatar
    // posed in that region's role, and a PNG written for each stop. Runs only when the player
    // is started with -sampleTour, so the shipping game is untouched.
    //
    // Every stop is framed by solving rather than by hand. The subject is the avatar's own
    // rendered bounds (the chibi body renders at .64 scale, and each role kit changes the
    // silhouette), the floor comes from the authored ground plates, and the camera pose is
    // chosen from candidate bearings/pitches that hold the subject at a fixed share of the
    // frame while keeping every tree canopy out of the near field. The authored eye supplies
    // only a bearing and a preferred elevation; no stop relies on a shared hardcoded height.
    public sealed class SampleTour
    {
        // What the stop is reviewing. Most stops are the valley itself; the last few exist
        // because the art direction's review gate asks for a night scene and for the journal
        // and map, and a tour that only ever shot daylight landscapes never covered them.
        private enum Dressing { World, Night, Journal, Map }

        private sealed class Stop
        {
            public BiomeInfo Info;
            public Dressing Wearing;
            public Vector2 Avatar;
            public Vector2 Back;    // unit horizontal bearing from the subject to the camera
            public float Pitch;     // authored/preferred elevation in degrees
            public float Bearing;   // bearing preference offset in degrees
            public string File;

            // Solved pose and the measurements the frame log reports.
            public Vector3 Eye, Aim;
            public float UsedPitch, UsedAzimuth, Distance, Fraction, CenterY;
            public int Crowns, Intrusions;
            public bool Margins;
        }

        private struct Crown { public Vector3 Center; public float Radius; }
        private struct Trunk { public Vector3 Base; public float Scale; }

        private const float SettleSeconds = 1.6f;
        private const float HoldSeconds = .8f;
        private const float TargetFraction = .14f;   // avatar height share of the frame
        private const float DesiredCenterY = .46f;   // subject centre, slightly low in frame
        private const float MinPitch = 24f, MaxPitch = 42f;
        private const float Margin = .06f;
        private const float LensFov = 40f;
        // Canopies farther than this belong to the background; anything nearer is treated as a
        // lens intrusion and rejected.
        private const float NearField = 20f;

        private readonly List<Stop> stops = new List<Stop>();
        private readonly FarmGame game;
        private readonly FarmWorld farm;
        private readonly FarmerCrowd crowd;
        private readonly FarmUi ui;
        private readonly Camera camera;
        private readonly string directory;
        private readonly OpenWorldView world;
        private readonly int seed;
        private readonly List<Crown> crowns = new List<Crown>();
        // Authored backdrop foliage (the meadow treeline): measured in the frame coverage, but
        // excluded from the clearance solve, which exists to keep seeded canopies off the lens.
        private readonly List<Crown> backdrop = new List<Crown>();
        private readonly List<Trunk> trunks = new List<Trunk>();
        private readonly List<ChunkKey> window = new List<ChunkKey>();

        private int index;
        private float timer;
        private bool shot;
        private bool reportPending;
        // A perf probe must not share its window with PNG captures: the encode + disk write
        // lands inside the sampled frames and shows up as 10-25ms p95 spikes that have nothing
        // to do with the scene.
        private readonly bool captureFrames = true;

        public bool Active { get; private set; }
        public Vector2 Focus { get; private set; }

        private SampleTour(OpenWorldView world, FarmWorld farm, FarmerCrowd crowd, FarmUi ui, Camera camera,
            string directory, FarmGame game)
        {
            this.world = world; seed = world.Seed; this.game = game;
            this.farm = farm; this.crowd = crowd; this.ui = ui; this.camera = camera; this.directory = directory;
            captureFrames = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-perfProbe") < 0;
        }

        public static SampleTour Create(OpenWorldView world, FarmWorld farm, FarmerCrowd crowd, FarmUi ui,
            Camera camera, FarmGame game = null)
        {
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-sampleTour");
            if (at < 0) return null;
            // QA diagnostics: proves the flag reached Unity's argv and names the capture
            // directory, so a silently absent tour is no longer indistinguishable from a
            // rehearsal whose screenshots were simply never written.
            if (at + 1 < args.Length)
                Debug.Log("[StorybookFarm.Tour] capture directory " + args[at + 1]);
            else
                Debug.LogWarning("[StorybookFarm.Tour] -sampleTour had no directory argument; captures default to ./sample-captures");
            string directory = at + 1 < args.Length && !args[at + 1].StartsWith("-")
                ? args[at + 1]
                : Path.Combine(Directory.GetCurrentDirectory(), "sample-captures");
            Directory.CreateDirectory(directory);
            var tour = new SampleTour(world, farm, crowd, ui, camera, directory, game);
            tour.Fill();
            return tour;
        }

        private void Fill()
        {
            // Authored stops supply the reference bearing and the elevation the art pass liked;
            // the solver still derives the eye from the rendered subject and the ground.
            Add(BiomeId.Homestead, new Vector2(.6f, -2.0f), new Vector3(2.4f, 6.6f, -11.4f), 0f, "01-homestead");
            Add(BiomeId.Homestead, new Vector2(.4f, -1.2f), new Vector3(1f, 4f, -8f), 12f, "02-garden");
            Add(BiomeId.Village, new Vector2(0, 29), new Vector3(1f, 7.5f, 20f), 0f, "03-village");
            AddWild(BiomeId.Wood, 28f, 0f, "04-whisperwood");
            AddWild(BiomeId.Grotto, 28f, 0f, "05-grotto");
            AddWild(BiomeId.Coast, 28f, 0f, "06-tideflats");
            AddWild(BiomeId.Meadow, 28f, 0f, "07-meadow");
            AddWild(BiomeId.Highlands, 28f, 0f, "08-highlands");
            AddWild(BiomeId.Ruins, 28f, 0f, "09-ruins");
            AddWild(BiomeId.Pinewood, 26f, 0f, "13-pinewood");
            AddWild(BiomeId.Marsh, 27f, 0f, "14-lilyfen");
            AddWild(BiomeId.Badlands, 28f, 0f, "15-dustbreak");
            // The homestead again, after dark and then with the interface up: same framing, so a
            // night pass or a HUD change can be read against the daylight shot beside it.
            Add(BiomeId.Homestead, new Vector2(.6f, -2.0f), new Vector3(2.4f, 6.6f, -11.4f), 0f, "10-night",
                Dressing.Night);
            Add(BiomeId.Homestead, new Vector2(.6f, -2.0f), new Vector3(2.4f, 6.6f, -11.4f), 0f, "11-journal",
                Dressing.Journal);
            Add(BiomeId.Homestead, new Vector2(.6f, -2.0f), new Vector3(2.4f, 6.6f, -11.4f), 0f, "12-map",
                Dressing.Map);
            // Perf runs need one biome held on screen for the whole probe window: -onlyStop keeps
            // that stop and loops it instead of walking the tour.
            var args = Environment.GetCommandLineArgs();
            int onlyAt = Array.IndexOf(args, "-onlyStop");
            if (onlyAt >= 0 && onlyAt + 1 < args.Length)
            {
                string only = args[onlyAt + 1];
                stops.RemoveAll(stop => stop.File != only);
                if (stops.Count == 0) Debug.LogWarning("[StorybookFarm.Tour] -onlyStop matched no stop: " + only);
            }
        }

        private void Add(BiomeId biome, Vector2 avatar, Vector3 authoredEye, float bearing, string file,
            Dressing wearing = Dressing.World)
        {
            var flat = new Vector2(authoredEye.x - avatar.x, authoredEye.z - avatar.y);
            float length = Mathf.Max(.01f, flat.magnitude);
            float ground = world.GroundHeight(avatar);
            stops.Add(new Stop
            {
                Info = BiomeCatalog.Get(biome),
                Avatar = avatar,
                Back = flat / length,
                Pitch = Mathf.Clamp(Mathf.Atan2(authoredEye.y - (ground + .8f), length) * Mathf.Rad2Deg, 26f, 32f),
                Bearing = bearing,
                File = file,
                Wearing = wearing,
            });
        }

        // The avatar stands just inside the region's inner edge and the camera stands just
        // outside it, between the hub and the biome: the near field is open meadow, the region
        // itself is the backdrop. Authoring the *inset* (not a camera height) is what keeps a
        // dense wood from filling the lens; the solver still owns distance, pitch and clearance.
        private void AddWild(BiomeId biome, float pitch, float bearing, string file)
        {
            var site = WorldGen.Site(seed, biome);
            var outward = site.Center.normalized;
            var avatar = OpenPocket(site.Center, site.Radius, outward,
                site.Center - outward * (site.Radius * .86f));
            // A stand that stays dense right to its edge leaves no clearing for the lens: step the
            // avatar just outside it and let the whole block fill the background instead.
            if (Room(avatar) < 3f)
                avatar = site.Center - outward * (site.Radius * 1.05f);
            var flat = -outward;
            stops.Add(new Stop
            {
                Info = BiomeCatalog.Get(biome),
                Avatar = avatar,
                Back = flat,
                Pitch = pitch,
                Bearing = bearing,
                File = file,
            });
        }

        // The meadow keeps the authored wild framing (avatar inside the biome, camera outside
        // looking in): the treeline now sits between the avatar and the biome centre, so it
        // reads as the wood behind the character without moving the established camera.

        // The frame corners sit right beside the avatar, so a trunk or crown a couple of metres
        // to the side is what put foliage into the lens in earlier passes. Walk the inner edge band
        // and keep the spot with the most room around it, preferring the authored bearing.
        private Vector2 OpenPocket(Vector2 center, float radius, Vector2 outward, Vector2 fallback)
        {
            var best = fallback;
            float bestRoom = Room(fallback) - .25f;
            var side = new Vector2(-outward.y, outward.x);
            for (int lateral = -5; lateral <= 5; lateral++)
            {
                for (int ring = 0; ring < 4; ring++)
                {
                    var candidate = center - outward * (radius * (.74f + ring * .04f))
                                    + side * (lateral * radius * .035f);
                    if ((candidate - center).magnitude > radius * .94f) continue;
                    float room = Room(candidate) - Mathf.Abs(lateral) * .15f;
                    if (room <= bestRoom) continue;
                    bestRoom = room;
                    best = candidate;
                }
            }
            return best;
        }

        private float Room(Vector2 point)
        {
            WorldGen.Window(point, 4, window);
            float room = 14f;
            foreach (var key in window)
            {
                foreach (var prop in WorldGen.Props(seed, key))
                {
                    // Crystals are chest-high stone: a shard cluster within a metre of the avatar
                    // is exactly what crossed the lens in the grotto captures.
                    float clearance;
                    if (prop.Kind == PropKind.Tree) clearance = 2.4f * prop.Scale;
                    else if (prop.Kind == PropKind.Crystal) clearance = 1.35f * prop.Scale;
                    else continue;
                    float gap = Vector2.Distance(prop.Position, point) - clearance;
                    if (gap < room) room = gap;
                }
            }
            return room;
        }

        public void Begin()
        {
            Active = true;
            index = 0;
            Show();
        }

        public void Tick(float dt)
        {
            if (!Active) return;
            timer += dt;
            if (!shot && timer >= SettleSeconds)
            {
                shot = true;
                reportPending = true;
                if (captureFrames) ScreenCapture.CaptureScreenshot(Path.Combine(directory, stops[index].File + ".png"));
            }
            else if (shot && timer >= SettleSeconds + HoldSeconds)
            {
                index++;
                if (index >= stops.Count)
                {
                    if (stops.Count == 0) { Active = false; return; }
                    // A single-stop run holds the same framing so the perf probe measures one biome.
                    index = 0;
                }
                Show();
            }
            Pose();
            if (reportPending) { Report(); reportPending = false; }
        }

        private void Show()
        {
            timer = 0f;
            shot = false;
            var stop = stops[index];
            Focus = stop.Avatar;
            Solve(stop);
            Apply(stop);
            ui.SetZone(stop.Info.Name, stop.Info.Character, stop.Info.Mode);
            ui.SetFarmMode(stop.Info.Id == BiomeId.Homestead);
            Dress(stop);
        }

        // Each dressed stop sets the whole state it needs rather than toggling from whatever
        // the stop before it left behind: a capture run has to produce the same frames in any
        // order, including when -onlyStop runs one of them alone.
        private void Dress(Stop stop)
        {
            game?.SetTourNight(stop.Wearing == Dressing.Night);
            ui.ToggleBag(stop.Wearing == Dressing.Journal);
            ui.ToggleMap(stop.Wearing == Dressing.Map);
            // The HUD is the subject of the interface stops and clutter in every other one.
            ui.SetCinematic(stop.Wearing == Dressing.World || stop.Wearing == Dressing.Night);
        }

        private void Pose()
        {
            farm.PreviewHarvest();
            Apply(stops[index]);
        }

        private void Apply(Stop stop)
        {
            // The tour camera is re-asserted every frame: FarmGame's follow camera runs first in
            // the same Update and would otherwise pull the lens back to the player before the
            // frame is captured.
            camera.fieldOfView = LensFov;   // the follow camera widens with speed; the tour lens is fixed
            camera.transform.position = stop.Eye;
            camera.transform.rotation = Quaternion.LookRotation(stop.Aim - stop.Eye, Vector3.up);
            var toCamera = (Vector2)camera.transform.position - stop.Avatar;
            float yaw = Mathf.Atan2(-toCamera.x, -toCamera.y) * Mathf.Rad2Deg;
            crowd.Local.SetRole(stop.Info.Role);
            crowd.Local.SetPose(stop.Avatar, yaw, 0f, Time.time);
        }

        // ---- framing solver ----

        private void Solve(Stop stop)
        {
            float ground = world.GroundHeight(stop.Avatar);
            var feet = new Vector3(stop.Avatar.x, ground, stop.Avatar.y);
            var startYaw = Mathf.Atan2(-stop.Back.x, -stop.Back.y) * Mathf.Rad2Deg;
            crowd.Local.SetRole(stop.Info.Role);
            crowd.Local.SetPose(stop.Avatar, startYaw, 0f, Time.time);
            Bounds bounds;
            if (!AvatarBounds(out bounds))
                bounds = new Bounds(feet + Vector3.up * .7f, new Vector3(.8f, 1.3f, .8f));
            var subject = bounds.center;
            float height = Mathf.Max(.5f, bounds.size.y);

            CollectCrowns(stop.Avatar, 52f);
            float tanV = Mathf.Tan(LensFov * .5f * Mathf.Deg2Rad);
            float aspect = camera.aspect > .1f ? camera.aspect : 16f / 9f;
            float tanH = tanV * aspect;

            // Preference order: authored subject size first, then a slightly smaller subject
            // that buys a stand-off in the open. A clear frame at 11% is a better review shot
            // than a top-down at 14% taken from inside a canopy.
            float[] fractions = { TargetFraction, .12f, .105f };
            float[] azimuths = { 0f, 10f, -10f, 20f, -20f, 32f, -32f, 46f, -46f, 60f, -60f, 75f, -75f, 90f, -90f, 105f, -105f, 120f, -120f, 135f, -135f };
            float bestScore = float.MaxValue, bestPitch = stop.Pitch, bestAzimuth = stop.Bearing, bestFraction = TargetFraction;
            Vector3 bestEye = Vector3.zero;

            for (int f = 0; f < fractions.Length && bestScore > 0f; f++)
            {
                for (int a = 0; a < azimuths.Length && bestScore > 0f; a++)
                {
                    float azimuth = stop.Bearing + azimuths[a];
                    var back = Quaternion.Euler(0f, azimuth, 0f) * new Vector3(stop.Back.x, 0f, stop.Back.y);
                    for (float pitch = Mathf.Max(MinPitch, stop.Pitch - 4f); pitch <= MaxPitch; pitch += 3f)
                    {
                        float p = Mathf.Clamp(pitch, MinPitch, MaxPitch);
                        float distance = SubjectDistance(height, p, tanV, fractions[f]);
                        // Back points from the subject towards the camera, so the eye is subject +
                        // back: subtracting it put every wild camera on the far side of its biome,
                        // inside the tree field it was trying to clear.
                        var eye = subject + back * (distance * Mathf.Cos(p * Mathf.Deg2Rad))
                                  + Vector3.up * (distance * Mathf.Sin(p * Mathf.Deg2Rad));
                        if (!InsideWorld(eye)) continue;
                        if (eye.y < world.GroundHeight(new Vector2(eye.x, eye.z)) + 1f) continue;
                        int score = Clearance(eye, subject, tanV, tanH);
                        if (score < bestScore)
                        {
                            bestScore = score; bestEye = eye; bestPitch = p; bestAzimuth = azimuth; bestFraction = fractions[f];
                        }
                        if (score == 0) break;
                    }
                }
            }

            var chosenBack = Quaternion.Euler(0f, bestAzimuth, 0f) * new Vector3(stop.Back.x, 0f, stop.Back.y);
            float chosenPitch = bestPitch;
            if (bestScore == float.MaxValue)
                bestEye = subject + chosenBack * 8f + Vector3.up * 5f;
            float chosenDistance = Vector3.Distance(bestEye, subject);
            if (chosenDistance < .01f) chosenDistance = SubjectDistance(height, chosenPitch, tanV, bestFraction);
            var aim = subject;
            Vector3 finalEye = bestEye;
            int nearCorners = 0;

            // Refine against what the camera actually reports, then re-check the near field: if a
            // canopy still reaches a corner, lift the pitch and solve again rather than shipping
            // a frame with a crown across it.
            for (int attempt = 0; attempt < 6; attempt++)
            {
                for (int i = 0; i < 4; i++)
                {
                    finalEye = subject + chosenBack * (chosenDistance * Mathf.Cos(chosenPitch * Mathf.Deg2Rad))
                               + Vector3.up * (chosenDistance * Mathf.Sin(chosenPitch * Mathf.Deg2Rad));
                    camera.transform.position = finalEye;
                    camera.transform.rotation = Quaternion.LookRotation(aim - finalEye, Vector3.up);
                    var top = camera.WorldToViewportPoint(subject + Vector3.up * height * .5f);
                    var bottom = camera.WorldToViewportPoint(subject - Vector3.up * height * .5f);
                    var middle = camera.WorldToViewportPoint(subject);
                    float fraction = Mathf.Abs(top.y - bottom.y);
                    // Only the first attempt normalises the subject size. Later attempts are the
                    // pull-back that buys clearance; re-normalising here would drag the camera
                    // straight back into the canopy it just escaped.
                    if (attempt == 0 && fraction > .0001f)
                        chosenDistance *= Mathf.Clamp(fraction / bestFraction, .72f, 1.4f);
                    // Aiming up makes the subject sit lower in frame, so the correction runs from
                    // the measured centre towards the wanted one.
                    aim += Vector3.up * ((middle.y - DesiredCenterY) * (2f * chosenDistance * tanV) * .9f);
                }

                // Final pose for this attempt, then verify the whole subject box and the corners.
                finalEye = subject + chosenBack * (chosenDistance * Mathf.Cos(chosenPitch * Mathf.Deg2Rad))
                           + Vector3.up * (chosenDistance * Mathf.Sin(chosenPitch * Mathf.Deg2Rad));
                camera.transform.position = finalEye;
                camera.transform.rotation = Quaternion.LookRotation(aim - finalEye, Vector3.up);
                nearCorners = CornerHits(finalEye, aim, tanV, tanH, (subject - finalEye).magnitude + 2f);
                if (nearCorners == 0) break;
                // Pull back into the open instead of climbing over the canopy: the subject loses a
                // little size, but the frame keeps its diorama read and no crown reaches the lens.
                chosenDistance = Mathf.Min(18f, chosenDistance * 1.18f);
                aim = subject;
            }

            ProjectBounds(bounds, out var min, out var max);
            bool margins = min.x >= Margin && max.x <= 1f - Margin && min.y >= Margin && max.y <= 1f - Margin;
            var top2 = camera.WorldToViewportPoint(subject + Vector3.up * height * .5f);
            var bottom2 = camera.WorldToViewportPoint(subject - Vector3.up * height * .5f);
            var middle2 = camera.WorldToViewportPoint(subject);

            stop.Eye = finalEye;
            stop.Aim = aim;
            stop.UsedPitch = chosenPitch;
            stop.UsedAzimuth = bestAzimuth;
            stop.Distance = chosenDistance;
            stop.Fraction = Mathf.Abs(top2.y - bottom2.y);
            stop.CenterY = middle2.y;
            stop.Margins = margins;
            stop.Crowns = crowns.Count;
            stop.Intrusions = nearCorners;

            Debug.Log("[StorybookFarm.Tour] stop " + stop.File +
                " subject=(" + subject.x.ToString("0.0") + "," + subject.y.ToString("0.0") + "," + subject.z.ToString("0.0") + ")" +
                " size=" + bounds.size.y.ToString("0.00") +
                " eye=(" + finalEye.x.ToString("0.0") + "," + finalEye.y.ToString("0.0") + "," + finalEye.z.ToString("0.0") + ")" +
                " pitch=" + chosenPitch.ToString("0.0") +
                " yaw=" + bestAzimuth.ToString("0") +
                " distance=" + chosenDistance.ToString("0.0") +
                " crowns=" + crowns.Count +
                " corners=" + stop.Intrusions);
        }

        private static float SubjectDistance(float height, float pitch, float tanV, float fraction) =>
            Mathf.Clamp(height * Mathf.Cos(pitch * Mathf.Deg2Rad) / (2f * tanV * fraction), 6f, 20f);

        private bool InsideWorld(Vector3 point) =>
            Mathf.Abs(point.x) <= WorldGen.WorldHalf + 6f && Mathf.Abs(point.z) <= WorldGen.WorldHalf + 6f;

        // Canopy clearance: the camera must sit outside every crown, the subject must not be
        // hidden behind one, and no crown may be inside the near field from any frame corner.
        private int Clearance(Vector3 eye, Vector3 subject, float tanV, float tanH)
        {
            int bad = 0;
            foreach (var trunk in trunks)
            {
                // A trunk inside the stand-off reads as a pole across the lens; one in front of
                // the subject hides the avatar. Both are worse than moving the camera.
                if ((eye - trunk.Base).magnitude < 7f) bad += 90;
                if (SegmentHit(eye, subject, trunk.Base + Vector3.up * (1.5f * trunk.Scale), 1.2f)) bad += 60;
            }
            foreach (var crown in crowns)
            {
                if ((eye - crown.Center).magnitude < crown.Radius + 1.4f) bad += 120;
                if (SegmentHit(eye, subject, crown.Center, crown.Radius * .9f)) bad += 40;
            }
            return bad + CornerHits(eye, subject, tanV, tanH, (subject - eye).magnitude + 2f) * 15;
        }

        // Only foliage between the lens and the subject counts as an intrusion: a canopy behind
        // the avatar is the wood's backdrop, and rejecting those pushed the camera into the open
        // far enough that the subject shrank to 8% of frame height.
        private int CornerHits(Vector3 eye, Vector3 aim, float tanV, float tanH, float reach)
        {
            var rotation = Quaternion.LookRotation(aim - eye, Vector3.up);
            var forward = rotation * Vector3.forward;
            var right = rotation * Vector3.right;
            var up = rotation * Vector3.up;
            // Distance of the subject along the lens. Anything farther is backdrop, not an
            // intrusion: without this test a treeline behind the avatar was scored as covering
            // the corners, which pulled the framed stops back into the open.
            float subjectDepth = Vector3.Dot(aim - eye, forward);
            float[] xs = { -1f, 1f, -1f, 1f, 0f, 0f, -1f, 1f };
            float[] ys = { -1f, -1f, 1f, 1f, -1f, 1f, 0f, 0f };
            int hits = 0;
            for (int i = 0; i < xs.Length; i++)
            {
                var dir = (forward + right * (xs[i] * tanH) + up * (ys[i] * tanV)).normalized;
                var end = eye + dir * NearField;
                foreach (var crown in crowns)
                {
                    if ((crown.Center - eye).magnitude > reach) continue;
                    if (Vector3.Dot(crown.Center - eye, forward) > subjectDepth + .5f) continue;
                    if (!SegmentHit(eye, end, crown.Center, crown.Radius)) continue;
                    hits++;
                    break;
                }
            }
            return hits;
        }

        // A tree is two overlapping crowns in the builder: the low underside mass and the tall
        // clump ball. Both are registered so the solver can never sit between them or thread a
        // corner ray through the gap where one stops and the other begins.
        private void CollectCrowns(Vector2 around, float range)
        {
            crowns.Clear();
            trunks.Clear();
            WorldGen.Window(around, 5, window);
            float limit = range * range;
            foreach (var key in window)
            {
                foreach (var prop in WorldGen.Props(seed, key))
                {
                    if (prop.Kind != PropKind.Tree) continue;
                    var at = new Vector3(prop.Position.x, 0f, prop.Position.y);
                    if ((new Vector2(at.x, at.z) - around).sqrMagnitude > limit) continue;
                    float scale = prop.Scale;
                    trunks.Add(new Trunk { Base = at, Scale = scale });
                    crowns.Add(new Crown { Center = at + Vector3.up * (2.55f * scale), Radius = 1.35f * scale });
                    crowns.Add(new Crown { Center = at + Vector3.up * (3.55f * scale), Radius = 1.85f * scale });
                }
            }
            // Authored trees (the meadow treeline) are not in the seeded prop stream. They count
            // toward the measured frame, but not toward clearance: they are the backdrop the
            // stop is composed against, not an intrusion the solver should run from.
            backdrop.Clear();
            foreach (var tree in world.LandmarkTrees)
            {
                var at = new Vector3(tree.At.x, 0f, tree.At.z);
                if ((new Vector2(at.x, at.z) - around).sqrMagnitude > limit) continue;
                float scale = tree.Scale;
                backdrop.Add(new Crown { Center = at + Vector3.up * (2.55f * scale), Radius = 1.35f * scale });
                backdrop.Add(new Crown { Center = at + Vector3.up * (3.55f * scale), Radius = 1.85f * scale });
            }
        }

        private bool AvatarBounds(out Bounds bounds)
        {
            bounds = new Bounds();
            bool any = false;
            var renderers = crowd.Local.Root.GetComponentsInChildren<Renderer>(false);
            foreach (var renderer in renderers)
            {
                if (renderer == null || !renderer.enabled) continue;
                if (!any) { bounds = renderer.bounds; any = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
            return any && bounds.size.y > .05f;
        }

        private void ProjectBounds(Bounds bounds, out Vector3 min, out Vector3 max)
        {
            min = new Vector3(1f, 1f, 0f);
            max = new Vector3(0f, 0f, 0f);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3(
                    (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                    (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                var v = camera.WorldToViewportPoint(corner);
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, v);
            }
        }

        // Frame share of tree canopy and avatar, measured by casting a coarse ray grid through
        // the live camera against the same crowns the solver uses. Colour-independent, so it
        // compares runs whose grade or lighting changed.
        private void Coverage(out float canopy, out float avatarShare)
        {
            const int cols = 96, rows = 54;
            int canopyHits = 0, avatarHits = 0;
            AvatarBounds(out var box);
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < cols; x++)
                {
                    var ray = camera.ViewportPointToRay(new Vector3((x + .5f) / cols, (y + .5f) / rows, 0f));
                    var origin = ray.origin;
                    var direction = ray.direction;
                    bool hit = false;
                    foreach (var crown in AllCrowns())
                    {
                        var toCrown = crown.Center - origin;
                        float along = Vector3.Dot(toCrown, direction);
                        if (along <= 0f) continue;
                        if ((toCrown - direction * along).sqrMagnitude > crown.Radius * crown.Radius) continue;
                        hit = true;
                        break;
                    }
                    if (hit) canopyHits++;
                    else if (RayHitsBox(origin, direction, box)) avatarHits++;
                }
            }
            float cells = cols * rows;
            canopy = 100f * canopyHits / cells;
            avatarShare = 100f * avatarHits / cells;
        }

        private IEnumerable<Crown> AllCrowns()
        {
            foreach (var crown in crowns) yield return crown;
            foreach (var crown in backdrop) yield return crown;
        }

        private static bool RayHitsBox(Vector3 origin, Vector3 direction, Bounds box)
        {
            float tMin = 0f, tMax = float.MaxValue;
            for (int axis = 0; axis < 3; axis++)
            {
                float o = origin[axis], d = direction[axis];
                float lo = box.min[axis], hi = box.max[axis];
                if (Mathf.Abs(d) < 1e-5f)
                {
                    if (o < lo || o > hi) return false;
                    continue;
                }
                float t1 = (lo - o) / d, t2 = (hi - o) / d;
                if (t1 > t2) { var swap = t1; t1 = t2; t2 = swap; }
                tMin = Mathf.Max(tMin, t1);
                tMax = Mathf.Min(tMax, t2);
                if (tMin > tMax) return false;
            }
            return true;
        }

        private static bool SegmentHit(Vector3 a, Vector3 b, Vector3 center, float radius)
        {
            var ab = b - a;
            float length = ab.sqrMagnitude;
            float t = length <= 1e-5f ? 0f : Mathf.Clamp01(Vector3.Dot(center - a, ab) / length);
            var closest = a + ab * t;
            return (closest - center).sqrMagnitude <= radius * radius;
        }

        // One line per capture with the numbers the QA review reads: where the subject landed,
        // how much of the frame it fills, whether it stays off every edge, and how many canopies
        // reached the near field. Measured from the live camera, not from the solver's intent.
        private void Report()
        {
            var stop = stops[index];
            if (!AvatarBounds(out var live)) return;
            var view = camera.WorldToViewportPoint(live.center);
            var top = camera.WorldToViewportPoint(live.center + Vector3.up * live.extents.y);
            var bottom = camera.WorldToViewportPoint(live.center - Vector3.up * live.extents.y);
            float fraction = Mathf.Abs(top.y - bottom.y);
            ProjectBounds(live, out var min, out var max);
            bool margins = min.x >= Margin && max.x <= 1f - Margin && min.y >= Margin && max.y <= 1f - Margin;
            Coverage(out float canopyShare, out float avatarShare);
            Debug.Log("[StorybookFarm.Tour] frame " + stop.File +
                " viewport=(" + view.x.ToString("0.00") + "," + view.y.ToString("0.00") + ")" +
                " height=" + fraction.ToString("0.00") +
                " box=(" + min.x.ToString("0.00") + "," + min.y.ToString("0.00") + ")..(" + max.x.ToString("0.00") + "," + max.y.ToString("0.00") + ")" +
                " insideMargin=" + margins +
                " corners=" + stop.Intrusions +
                " hud=cinematic" +
                " centerY=" + stop.CenterY.ToString("0.00") +
                " canopy=" + canopyShare.ToString("0.0") + "%" +
                " avatar=" + avatarShare.ToString("0.0") + "%" +
                " ground=" + (100f - canopyShare - avatarShare).ToString("0.0") + "%");
        }
    }
}
