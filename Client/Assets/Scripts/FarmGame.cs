using System.Collections.Generic;
using StorybookFarm.Protocol;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StorybookFarm.Client
{
    // Per-frame orchestration: input → session axes, client-side prediction with server
    // reconciliation, follow camera, interaction focus, world markers and HUD refresh.
    // The server owns every rule; this only mirrors and asks.
    public sealed class FarmGame
    {
        // GDD 1.6.1: 35-45 degree diorama pitch at a 12-16 m distance.
        public const float FollowHeight = 8.4f, FollowBack = 11.6f;
        private const float CameraRate = 5f;
        private const float TurnRate = 12f;

        private readonly FarmSession session;
        private readonly FarmWorld world;
        private readonly FarmerCrowd crowd;
        private readonly FarmUi ui;
        private readonly GameplayView gameplay;
        private readonly Camera cam;
        private readonly Transform cameraTransform;
        private readonly Transform emoteRoot;
        private readonly Transform pingRoot;
        private readonly Dictionary<string, PingMarker> pings = new Dictionary<string, PingMarker>();
        private static readonly Color LocalPing = new Color(1f, .84f, .35f, 1f);
        private static readonly Color RemotePing = new Color(.45f, .88f, 1f, 1f);
        private static readonly Color GuideGold = new Color(1f, .7f, .25f, 1f);
        private PingMarker guideMark;
        private readonly AudioDirector audio;
        private readonly Atmosphere atmosphere;
        private readonly Dictionary<string, EmoteBubble> bubbles = new Dictionary<string, EmoteBubble>();
        private readonly Dictionary<string, long> emoteSeen = new Dictionary<string, long>();
        private Vector2 lastAudioPosition;
        private float travelled;
        private string lastAudioStatus = "";
        // Clock watch: remembers the last reported server hour so each hour crossing logs once.
        private int clockHour = -1;
        private bool clockNight;

        private Vector2 predicted;
        private float yaw, yawTarget;
        public Vector2 Position => predicted;
        private FarmFocus focus;
        private bool snapped;
        private long focusRevision = -1;
        private long drawnRevision = -1;
        private Vector2 focusAnchor;
        private bool focusConnected;
        private Vector2 exterior;
        private string insideShown = "";
        private bool buildMode;
        private string decorKind;

        // The open world keeps streaming where the player last stood, not where the room is.
        public bool Inside => !string.IsNullOrEmpty(session.Store.LocalPlayer?.interiorId);

        // The sample tour captures its stops in whichever hour the shared world is in; daylight
        // is forced for the tour only, so the art reads and no other client sees a difference.
        public void ForceTourLighting() => atmosphere.ForceNight(false);
        // The review gate asks for a night shot, and the sky is the game's to set, not the
        // tour's: the capture run only says which hour it wants to look at.
        public void SetTourNight(bool night) => atmosphere.ForceNight(night);
        public Vector2 Exterior => exterior;

        public FarmGame(FarmSession session, FarmWorld world, FarmerCrowd crowd, FarmUi ui, Camera cam,
            GameplayView gameplay)
        {
            this.session = session; this.world = world; this.crowd = crowd; this.ui = ui;
            this.gameplay = gameplay;
            this.cam = cam;
            cameraTransform = cam.transform;
            cameraTransform.position = new Vector3(0, FollowHeight, -8 - FollowBack);
            predicted = new Vector2(0, -8);
            // Start aimed at the player. Without this the damped rotation slerps in from identity
            // on the first second of play, which reads as a kick and was the only camera spike
            // the scripted probe measured.
            SnapCamera();
            session.SnapshotReceived += OnSnapshot;
            session.ActionResolved += OnActionResolved;
            ui.WireCallbacks(
                (name, url) => session.Connect(url, name),
                () => session.Disconnect(),
                () => { if (session != null && session.Connected) { ui.HideOverlayAndStartPlaying(); } else { ui.ForceDismissOverlayAndRestoreSafeRoot(); } },
                () => { var primary = focus?.Primary; if (primary != null) Send(primary); else Hint(session.Connected ? "Nothing in reach - walk closer to a bed, node or villager." : "Connect to the valley first."); },
                null, null, null, null);
            ui.ContextRequested += Send;
            ui.OverlayWantsRelaunch += () => { if (session != null) session.Connect(session.Endpoint, session.FarmerName); };
            ui.QuickRequested += Quick;
            ui.FarmBuildModeRequested += ToggleBuildMode;
            ui.PropertyActionRequested += Send;
            ui.DecorPlaceRequested += StartDecorPlacement;
            ui.RemoveNearestDecorRequested += RemoveNearestDecor;
            ui.CraftRequested += (recipe, precision) => Send(new FocusAction
            {
                action = "craft", recipe = recipe, precision = precision, label = "Craft"
            });
            ui.BuyRequested += item => Send(new FocusAction { action = "buyItem", item = item, label = "Buy" });
            ui.MarketRequested += action => Send(new FocusAction { action = action, label = action });
            ui.QuestRequested += (action, questId) =>
                Send(new FocusAction { action = action, questId = questId, label = action });
            ui.ContainerRequested += (action, containerId, item) =>
                Send(new FocusAction
                {
                    action = action, containerId = containerId, item = item, label = action
                });
            ui.TradeOfferRaised += (partner, give, want) =>
            {
                if (string.IsNullOrEmpty(give)) { Hint("Pick an item to give first."); return; }
                var command = new FarmAction
                {
                    commandId = System.Guid.NewGuid().ToString(), action = "tradeOffer", target = partner,
                    item = give, amount = 1, wantItem = want ?? string.Empty,
                    wantAmount = string.IsNullOrEmpty(want) ? 0 : 1
                };
                if (session.QueueCommand(command)) ui.CloseTrade();
                else Hint(session.ActionPending ? "Wait for the last action to finish." : "You cannot trade right now.");
            };
            ui.TradeRespondRaised += (from, accept) =>
            {
                if (string.IsNullOrEmpty(from)) return;
                session.QueueCommand(new FarmAction
                {
                    commandId = System.Guid.NewGuid().ToString(),
                    action = accept ? "tradeAccept" : "tradeDecline", target = from
                });
            };
            emoteRoot = new GameObject("Emote bubbles").transform;
            pingRoot = new GameObject("Co-op pings").transform;
            audio = new AudioDirector(cameraTransform);
            atmosphere = new Atmosphere(cameraTransform);
            ui.SetMuteState(audio.Muted);
            ui.MuteRequested += () =>
            {
                var muted = audio.ToggleMute();
                ui.SetMuteState(muted);
                session.Hint(muted ? "Sound off." : "Sound on.");
            };
            lastAudioPosition = predicted;
        }

        private void OnSnapshot(bool initial, double sent)
        {
            var local = session.Store.LocalPlayer;
            if (local == null) return;
            if (initial || !snapped) { predicted = new Vector2(local.x, local.z); snapped = true; }
            if (initial) { seenHurtUnixMs = local.hurtAtUnixMs; seenDownedUnixMs = local.downedAtUnixMs; return; }
            // Beasts bite on the server's own tick; each new bite is announced once.
            if (local.downedAtUnixMs > seenDownedUnixMs)
            {
                seenDownedUnixMs = local.downedAtUnixMs;
                seenHurtUnixMs = System.Math.Max(seenHurtUnixMs, local.hurtAtUnixMs);
                // Carried home: jump there instead of easing across half the valley.
                predicted = new Vector2(local.x, local.z);
                audio.Play(Sfx.Hit);
                Hint("The " + local.hurtBy + " knocked you out. You wake up back home.");
            }
            else if (local.hurtAtUnixMs > seenHurtUnixMs)
            {
                seenHurtUnixMs = local.hurtAtUnixMs;
                audio.Play(Sfx.Hit);
                Hint("The " + local.hurtBy + " bit you for " + local.hurtAmount + "! Run or fight back.");
            }
        }

        private long seenHurtUnixMs, seenDownedUnixMs;

        // One line per game-hour crossing: the sky night factor is the same number that drives
        // the stars and fireflies, and the music flag is the crossfade target. Headless QA reads
        // the phase transitions from here instead of squinting at pixels.
        private void WatchClock(Protocol.WorldSnapshot world)
        {
            if (world == null) return;
            var hour = Mathf.FloorToInt(world.hour);
            if (hour == clockHour && world.night == clockNight) return;
            clockHour = hour; clockNight = world.night;
            Debug.Log("[StorybookFarm.Clock] hour=" + world.hour.ToString("0.0") +
                " night=" + world.night +
                " skyNight=" + atmosphere.NightFactor.ToString("0.00") +
                " music=" + (audio.Night ? "night" : "day"));
        }

        public void Tick(float dt)
        {
            var phase = session.Phase;
            // Drives the welcome/retry card and the HUD: the card stays up until the server
            // confirms the join, then the HUD takes over for the rest of the session.
            ui.SetPhase(phase, session);
            var axes = cameraProbe ? ProbeAxes() : ReadAxes(typing: ui.IsTyping, phase);
            session.InputAxes = axes;
            // Prediction must mirror the authoritative speed, otherwise mounting a car would
            // rubber-band the player forward as reconciliation catches up every frame.
            var localPlayer = session.Store.LocalPlayer;
            // The networked run walks at the server's authority speed: the client cannot sprint
            // without a mount the server knows about, and a deliberate speed mismatch would
            // measure the harness, not the camera.
            float probeSpeed = cameraProbe && probePhase >= 0 && !cameraProbeNet
                ? ProbeScript[probePhase].speed
                : 1f;
            predicted = PlayerMotion.Predict(predicted, axes, dt * SpeedFactor(localPlayer) * probeSpeed,
                (session.Connected && !ui.IsTyping) || cameraProbe);
            ui.SetPlayerPosition(predicted);

            var farm = session.Store.Current;
            var local = session.Store.LocalPlayer;
            if (local != null && session.Connected)
            {
                var beforeReconcile = predicted;
                predicted = PlayerMotion.Reconcile(predicted, new Vector2(local.x, local.z), dt);
                // A correction is the whole distance the server just moved this avatar in one
                // frame; the probe reports the worst one so a jump can be sized, not guessed.
                probeMaxCorrection = Mathf.Max(probeMaxCorrection,
                    Vector2.Distance(beforeReconcile, predicted));
            }


            // Crossing a doorway is a different place, not a long walk: snap rather than glide.
            var room = local == null ? string.Empty : local.interiorId ?? string.Empty;
            if (room != insideShown)
            {
                insideShown = room;
                SnapCamera();
            }
            if (string.IsNullOrEmpty(room)) exterior = predicted;

            if (axes.sqrMagnitude > .0001f)
                yawTarget = Mathf.Atan2(axes.x, axes.y) * Mathf.Rad2Deg;
            yaw = Mathf.LerpAngle(yaw, yawTarget, 1f - Mathf.Exp(-TurnRate * dt));
            crowd.Local.SetPose(predicted, yaw, session.Connected ? axes.magnitude : 0f, Time.time);

            TickRemotes(dt);
            world.Tick(dt);

            if (farm != null)
            {
                drawnRevision = farm.revision;
                gameplay?.Apply(farm, local);
                world.Apply(farm, -1);
                // The server clock decides night, so the sky, light and beds all fade in step
                // with the HUD's own day/night text rather than with a client-side guess.
                atmosphere.Tick(farm.world, dt);
                audio.ApplyWorld(farm.world != null && farm.world.night, dt);
                WatchClock(farm.world);
            }
            gameplay?.Tick(dt, predicted, local != null && local.mounted, local?.vehicle);

            focus = ResolveFocusIfChanged(farm);
            world.SetBuildPreview(GridPoint(predicted), buildMode && !Inside);
            world.SetPropertyLine(farm?.property, buildMode && !Inside);
            var countdown = 0;
            if (focus != null && focus.plotId >= 0)
            {
                var plot = FindPlot(farm, focus.plotId);
                if (plot != null) countdown = session.Clock.SecondsRemaining(plot, Time.realtimeSinceStartupAsDouble);
            }
            var focusForUi = buildMode ? BuildFocus() : focus;
            ui.SetFocus(focusForUi, countdown);
            ui.SetProfile(local, farm?.world, farm);
            ui.SetGoal(HudText.Goal(local, predicted.x, predicted.y));
            ui.RefreshContainer(farm, local);
            ui.SetQuickState(session.Connected, local != null && local.mounted, local != null && local.pvp);
            var targetLine = buildMode
                ? (decorKind != null ? "Decoration  ·  E place near " : "Build plot  ·  E place near ") + Mathf.RoundToInt(GridPoint(predicted).x) + ", " + Mathf.RoundToInt(GridPoint(predicted).y)
                : HudText.Target(focus);
            ui.Tick(farm, targetLine, session.Status);
            ui.RefreshTrade(farm, local);
            ui.RefreshProperty(farm);
            ui.SetIncomingTrade(IncomingTrade(farm, local?.name));
            TickEmotes(farm);
            TickPings(farm);
            TickAudio();

            // Look-ahead follows intent, not the reconciled position delta: a server correction
            // must not be read as "the player suddenly moved", or the camera leans into it.
            cameraIntent = axes * (PlayerMotion.Speed * SpeedFactor(localPlayer) * probeSpeed);
            probeGroundSpeed = cameraIntent.magnitude;
            FollowCamera(dt);
            if (cameraProbe) ProbeMeasure(dt);
            ReadKeys();
        }

        // ---- camera probe ----

        private Vector2 ProbeAxes()
        {
            // The scripted clock starts at the first authoritative move, so the join round trip
            // never eats an idle phase or skews a phase boundary.
            if (cameraProbeNet && !session.Connected) return Vector2.zero;
            probeTime += Time.deltaTime;
            float start = 0f;
            int index = ProbeScript.Length - 1;
            for (int i = 0; i < ProbeScript.Length; i++)
            {
                if (probeTime < start + ProbeScript[i].seconds) { index = i; break; }
                start += ProbeScript[i].seconds;
            }
            if (index != probePhase)
            {
                if (probePhase >= 0) FinishProbePhase(probePhase);
                probePhase = index;
                probeShot = false;
            }
            var phase = ProbeScript[index];
            var axes = phase.axes;
            // Fast movement is a vehicle in this game, so the networked pass asks the server to
            // mount the vehicle the phase names and to dismount after it (the grant itself is the
            // dev-only Farm:ProbeVehicle flag). Waiting for the authoritative vehicle and flag
            // keeps walk/turn/reverse at their offline speeds and proves the phase really rode the
            // vehicle it reports, instead of trusting the client's own guess.
            if (cameraProbeNet && probeMountPhase != index)
            {
                var local = session.Store.LocalPlayer;
                bool mounted = local?.mounted ?? false;
                bool wantMount = phase.vehicle != null;
                bool settled = wantMount
                    ? mounted && string.Equals(local?.vehicle ?? string.Empty, phase.vehicle,
                        System.StringComparison.Ordinal)
                    : !mounted;
                if (!settled)
                {
                    if (probeMountDeadline == 0f) probeMountDeadline = Time.time + 6f;
                    if (Time.time < probeMountDeadline)
                    {
                        if (Time.time >= probeMountNextTry)
                        {
                            session.QueueCommand(new FarmAction
                            {
                                commandId = System.Guid.NewGuid().ToString(),
                                action = wantMount ? "mount" : "dismount",
                                vehicle = phase.vehicle
                            });
                            probeMountNextTry = Time.time + .5f;
                        }
                        return Vector2.zero;
                    }
                    Debug.LogWarning("[StorybookFarm.CameraProbe] server did not " +
                        (wantMount ? "mount a " + phase.vehicle : "dismount") +
                        "; phase speed is not comparable to offline.");
                }
                probeMountPhase = index;
                probeMountDeadline = 0f;
            }
            // The turn phase walks a slow arc so the camera has to lead a continuously changing
            // heading, which is where a bad follow loop shows up as wobble.
            if (phase.name == "turn")
            {
                float t = probeTime - start;
                float angle = t * 1.15f;
                axes = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            // One gameplay screenshot per phase, taken once the camera has had a moment to settle.
            if (!probeShot && probeTime - start > phase.seconds * .45f)
            {
                probeShot = true;
                CaptureProbe(phase.name);
            }
            return axes;
        }

        private void CaptureProbe(string phase)
        {
            var args = System.Environment.GetCommandLineArgs();
            int at = System.Array.IndexOf(args, "-cameraProbeDir");
            string dir = at >= 0 && at + 1 < args.Length ? args[at + 1] : "camera-probe";
            System.IO.Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "probe-" + phase + ".png"));
        }

        private void ProbeMeasure(float dt)
        {
            if (dt <= 0f || probeDone) return;
            // A phase is only comparable to the offline pass when the server had the player mounted
            // for it, so the ride state is recorded with the samples. Reading it once at the end
            // would always say false: the run dismounts as soon as the sprint phase is over.
            // probeMounted is sticky for the run ("this run rode at all"); the phase flag keeps the
            // state the phase settled in, so a phase that ends on foot cannot claim a bike sprint.
            var local = session.Store.LocalPlayer;
            var mountedNow = cameraProbeNet && (local?.mounted ?? false);
            probeMounted |= mountedNow;
            probePhaseMounted = mountedNow;
            probePhaseVehicle = mountedNow ? local.vehicle ?? string.Empty : string.Empty;
            // The first sample defines the reference frame: the camera starts at an authored
            // rotation, so measuring against identity would report one fake monster step.
            if (probeSteps.Count == 0)
            {
                probeLastRotation = cameraTransform.rotation;
                probeLastPosition = cameraTransform.position;
            }
            // Real ground speed of the scripted phase, measured from the client's own position:
            // it is what proves a networked sprint phase actually ran at sprint speed.
            if (probePhaseFrames == 0) probeLastWalkPoint = predicted;
            else probePhaseDistance += Vector2.Distance(probeLastWalkPoint, predicted);
            probeLastWalkPoint = predicted;
            probePhaseSeconds += dt;
            float step = Quaternion.Angle(probeLastRotation, cameraTransform.rotation);
            float rate = step / dt;
            float jerk = Mathf.Abs(rate - probePrevRate);
            float posStep = Vector3.Distance(probeLastPosition, cameraTransform.position);
            probePrevRate = rate;
            probeSteps.Add(step);
            probePhaseSteps.Add(step);
            probePhaseFrames++;
            probePhaseSumRate += rate;
            probeGlobalSumRate += rate;
            if (step > probeGlobalMaxStep) probeGlobalMaxStep = step;
            if (jerk > probeGlobalMaxJerk) probeGlobalMaxJerk = jerk;
            if (jerk > probePhaseMaxJerk) probePhaseMaxJerk = jerk;
            if (posStep > probeGlobalMaxPosStep)
            {
                probeGlobalMaxPosStep = posStep;
                probeMaxPosPhase = ProbeScript[Mathf.Max(0, probePhase)].name;
                probeMaxPosDt = dt;
            }
            // A frame longer than 50 ms is a hitch (the screenshot capture itself stalls a frame),
            // not camera jitter: at a fixed follow rate the camera legitimately covers more ground
            // in a long frame. Count hitches separately and keep the smoothness test on real frames.
            if (CameraProbeMetric.IsHitch(dt)) probeHitches++;
            else
            {
                // The per-phase position number is the worst step on a frame the spike rule
                // actually judged, so it can be read against the same bounds as the spikes.
                if (posStep > probePhaseMaxPosStep) probePhaseMaxPosStep = posStep;
                if (CameraProbeMetric.IsSpike(dt, step, jerk, posStep, probeGroundSpeed))
                {
                    probeGlobalSpikes++;
                    probePhaseSpikes++;
                }
            }
            probeLastRotation = cameraTransform.rotation;
            probeLastPosition = cameraTransform.position;

            if (probeTime >= TotalProbeSeconds() - .001f)
            {
                FinishProbePhase(probePhase);
                Debug.Log("[StorybookFarm.CameraProbe] mode=" + (cameraProbeNet ? "networked" : "offline") +
                    " mounted=" + probeMounted +
                    " frames=" + probeSteps.Count +
                    " p95Step=" + Percentile(probeSteps, .95f).ToString("0.000") + "deg" +
                    " maxStep=" + probeGlobalMaxStep.ToString("0.000") + "deg" +
                    " maxJerk=" + probeGlobalMaxJerk.ToString("0") + "deg/s" +
                    " maxPosStep=" + probeGlobalMaxPosStep.ToString("0.000") + "m" +
                    " at=" + probeMaxPosPhase + "/" + probeMaxPosDt.ToString("0.000") + "s" +
                    " maxCorrection=" + probeMaxCorrection.ToString("0.000") + "m" +
                    " spikes=" + probeGlobalSpikes +
                    (probeGlobalSpikes == 0 ? " smooth" : " JITTER") +
                    " hitches=" + probeHitches +
                    " meanStep=" + (probeSteps.Count == 0 ? 0f : probeGlobalSumRate / probeSteps.Count).ToString("0.000") + "deg" +
                    " | " + string.Join(" | ", probeReport));
                probeDone = true;
            }
        }

        private static float TotalProbeSeconds()
        {
            float total = 0f;
            foreach (var phase in ProbeScript) total += phase.seconds;
            return total;
        }

        // Per-phase summary: the max single-frame step is the jitter number that matters, the
        // mean rate is context (a turn is supposed to move the camera).
        private void FinishProbePhase(int index)
        {
            if (index < 0 || probePhaseFrames == 0) return;
            probeReport.Add(ProbeScript[index].name +
                "(frames=" + probePhaseFrames +
                ",meanRate=" + (probePhaseSumRate / probePhaseFrames).ToString("0") + "deg/s" +
                ",speed=" + (probePhaseDistance / Mathf.Max(.001f, probePhaseSeconds)).ToString("0.0") + "m/s" +
                ",mounted=" + probePhaseMounted +
                ",vehicle=" + (probePhaseVehicle.Length == 0 ? "foot" : probePhaseVehicle) +
                ",spikes=" + probePhaseSpikes +
                ",pos=" + probePhaseMaxPosStep.ToString("0.000") + "m" +
                ",p95=" + Percentile(probePhaseSteps, .95f).ToString("0.000") +
                ",max=" + Percentile(probePhaseSteps, 1f).ToString("0.000") +
                ",jerk=" + probePhaseMaxJerk.ToString("0") + ")");
            probePhaseSteps.Clear();
            probePhaseSumRate = 0f; probePhaseMaxJerk = 0f; probePhaseFrames = 0;
            probePhaseDistance = 0f; probePhaseSeconds = 0f; probePhaseSpikes = 0;
            probePhaseMaxPosStep = 0f;
            probePhaseMounted = false;
            probePhaseVehicle = string.Empty;
        }

        private static float Percentile(List<float> values, float at)
        {
            if (values.Count == 0) return 0f;
            var sorted = new List<float>(values);
            sorted.Sort();
            return sorted[Mathf.Clamp(Mathf.RoundToInt(at * (sorted.Count - 1)), 0, sorted.Count - 1)];
        }

        private void ReadKeys()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.eKey.wasPressedThisFrame && !ui.IsTyping && !ui.PanelsOpen)
            {
                var primary = buildMode ? BuildFocus().Primary : focus?.Primary;
                if (primary != null) Send(primary);
                else if (session.Connected) Hint("Nothing in reach - walk closer to a bed, node or villager.");
            }
            if (keyboard.bKey.wasPressedThisFrame && !ui.IsTyping && !ui.PanelsOpen) ToggleBuildMode();
            if (keyboard.uKey.wasPressedThisFrame && !ui.IsTyping) ui.ToggleProperty();
            if (keyboard.nKey.wasPressedThisFrame && !ui.IsTyping)
            {
                atmosphere.ToggleNight();
                Hint("[QA] sky: " + atmosphere.Describe());
            }
            if (keyboard.mKey.wasPressedThisFrame && !ui.IsTyping)
            {
                if (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
                {
                    atmosphere.CycleSeason();
                    Hint("[QA] sky: " + atmosphere.Describe());
                }
                else ui.ToggleMap();
            }
            if (keyboard.cKey.wasPressedThisFrame && !ui.IsTyping) ui.ToggleCraft();
            if (keyboard.yKey.wasPressedThisFrame && !ui.IsTyping)
            {
                if (focus != null && focus.isMarket) ui.ToggleMarket();
                else Hint("Walk up to the market stall first. The Y key opens it there.");
            }
            if (keyboard.tKey.wasPressedThisFrame && !ui.IsTyping)
            {
                if (focus != null && focus.isMarket) ui.ToggleMarket();
                else if (focus?.Primary?.action == "shop") ui.ToggleShop();
                else Hint("Find a shop counter or the market stall to browse.");
            }
            if (keyboard.iKey.wasPressedThisFrame && !ui.IsTyping) ui.ToggleBag();
            if (keyboard.jKey.wasPressedThisFrame && !ui.IsTyping) ui.ToggleBag();
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (buildMode) ToggleBuildMode();
                ui.ToggleCraft(false); ui.ToggleShop(false); ui.ToggleBag(false); ui.HideNpc();
                ui.HideContainer(); ui.CloseTrade(); ui.ToggleMap(false); ui.ToggleProperty(false);
            }
            if (!ui.IsTyping && !ui.PanelsOpen && session.Connected)
            {
                if (keyboard.digit1Key.wasPressedThisFrame) Emote("wave");
                else if (keyboard.digit2Key.wasPressedThisFrame) Emote("bow");
                else if (keyboard.digit3Key.wasPressedThisFrame) Emote("cheer");
                else if (keyboard.digit4Key.wasPressedThisFrame) Emote("dance");
                if (keyboard.pKey.wasPressedThisFrame) Ping();
            }
        }

        private void ToggleBuildMode()
        {
            if (!session.Connected) { Hint("Connect to the valley before building."); return; }
            if (Inside) { Hint("Garden beds can only be placed outside."); return; }
            buildMode = !buildMode;
            if (!buildMode) decorKind = null;
            ui.SetBuildMode(buildMode);
            Hint(buildMode ? "Choose land beside your farm. Press E to prepare a garden bed." : "Build mode closed.");
        }

        // A decoration picked on the property screen reuses build mode: the grid marker follows the
        // farmer and E places it, for as long as the mode stays on.
        private void StartDecorPlacement(string kind)
        {
            if (!session.Connected) { Hint("Connect to the valley first."); return; }
            if (Inside) { Hint("Decorations can only be placed outside."); return; }
            decorKind = kind;
            if (!buildMode) { buildMode = true; ui.SetBuildMode(true); }
            Hint("Walk to the spot and press E to place it. B or Esc stops.");
        }

        private void RemoveNearestDecor()
        {
            var property = session.Store.Current?.property;
            var nearest = PropertyMenu.NearestDecor(property, predicted);
            if (nearest == null) { Hint("No decoration within reach."); return; }
            Send(PropertyMenu.RemoveDecor(nearest.id));
        }

        private static Vector2 GridPoint(Vector2 position) =>
            new Vector2(Mathf.Round(position.x / 3f) * 3f, Mathf.Round(position.y / 3f) * 3f);

        private FarmFocus BuildFocus()
        {
            var point = GridPoint(predicted);
            if (decorKind != null)
            {
                var decor = new FarmFocus { title = "Place a decoration", stage = "build" };
                decor.actions.Add(PropertyMenu.PlaceDecor(decorKind, point));
                return decor;
            }
            var placement = new FarmFocus { title = "Prepare a garden bed", stage = "build" };
            placement.actions.Add(new FocusAction
            {
                action = "buildPlot", label = "Place plot", plotX = point.x, plotZ = point.y
            });
            return placement;
        }

        private void Emote(string id) =>
            session.QueueCommand(new FarmAction
            {
                commandId = System.Guid.NewGuid().ToString(), action = "emote", emote = id
            });

        // P is the waypoint key: the server answers with its own last position, a 3 s lifetime and
        // a per-session cooldown, so a quick double tap is refused with the remaining seconds.
        private void Ping() =>
            session.QueueCommand(new FarmAction
            {
                commandId = System.Guid.NewGuid().ToString(), action = "ping"
            });

        // Waypoints are visible while the server publishes them; indoors the room has its own
        // coordinate space, so an outdoor ping would be drawn in the wrong place.
        // The guide's goal gets a waypoint of its own, in gold, for as long as it has a place and
        // the player is not already there.
        private void TickGuideMark(PlayerSnapshot local, long now)
        {
            var show = local != null && !string.IsNullOrEmpty(local.guideStep) && local.hasGuideTarget &&
                       (new Vector2(local.guideX - predicted.x, local.guideZ - predicted.y)).magnitude >= HudText.GoalReach;
            if (!show) { guideMark?.Hide(); return; }
            if (guideMark == null) guideMark = new PingMarker(pingRoot, "guide", GuideGold);
            guideMark.Show(local.guideX, local.guideZ, long.MaxValue);
            guideMark.Tick(now, Time.time);
        }

        private void TickPings(FarmSnapshot farm)
        {
            if (farm?.players == null || Inside)
            {
                guideMark?.Hide();
                // No snapshot or a room of our own: an outdoor waypoint would be drawn at the
                // wrong place in interior space, so nothing is shown until we step outside.
                foreach (var pair in pings) pair.Value.Hide();
                return;
            }
            foreach (var pair in pings) pair.Value.Tick(farm.serverUnixMs, Time.time);
            var local = session.Store.LocalPlayer;
            TickGuideMark(local, farm.serverUnixMs);
            foreach (var player in farm.players)
            {
                if (player.pingAtUnixMs <= 0) continue;
                var expires = player.pingAtUnixMs + PingMarker.LifetimeSeconds * 1000L;
                if (farm.serverUnixMs >= expires) continue;
                if (!pings.TryGetValue(player.id, out var mark))
                {
                    mark = new PingMarker(pingRoot, player.name,
                        local != null && local.id == player.id ? LocalPing : RemotePing);
                    pings[player.id] = mark;
                }
                mark.Show(player.pingX, player.pingZ, expires);
            }
        }

        // FarmFocus is a small heap object; rebuild it only when the inputs to the
        // decision actually move, keeping the hot loop allocation-free at rest.
        private FarmFocus ResolveFocusIfChanged(FarmSnapshot farm)
        {
            long revision = farm?.revision ?? -1;
            bool connected = session.Connected;
            if (focus != null && revision == focusRevision && connected == focusConnected &&
                (predicted - focusAnchor).sqrMagnitude < .0025f) return focus;
            focusConnected = connected; focusRevision = revision; focusAnchor = predicted;
            var resolved = FocusResolver.Resolve(farm, predicted, connected,
                session.Store.LocalPlayer?.interiorId, session.Store.LocalPlayer?.name);
            // A flagged rival standing next to you is the one interaction the snapshot's enemy
            // list cannot describe, so the local crowd supplies it.
            if (resolved == null && connected && session.Store.LocalPlayer != null && session.Store.LocalPlayer.pvp)
            {
                foreach (var pair in session.Store.Remotes)
                {
                    if ((pair.Value.Position - predicted).sqrMagnitude > 9f) continue;
                    var duel = new FarmFocus { title = pair.Value.Name + " (PvP)", stage = "pvp" };
                    duel.actions.Add(new FocusAction { action = "strike", target = pair.Key, label = "Strike" });
                    return duel;
                }
            }
            return resolved;
        }

        private Vector2 ReadAxes(bool typing, ConnectionPhase phase)
        {
            if (!InputGate.AllowsMovement(typing, phase) || ui.PanelsOpen) return Vector2.zero;
            var kb = Vector2.zero;
            var key = Keyboard.current;
            if (key != null)
            {
                if (key.wKey.isPressed || key.upArrowKey.isPressed) kb.y += 1f;
                if (key.sKey.isPressed || key.downArrowKey.isPressed) kb.y -= 1f;
                if (key.dKey.isPressed || key.rightArrowKey.isPressed) kb.x += 1f;
                if (key.aKey.isPressed || key.leftArrowKey.isPressed) kb.x -= 1f;
            }
            return Vector2.ClampMagnitude(kb + ui.TouchAxes, 1f);
        }

        private void TickRemotes(float dt)
        {
            foreach (var remote in session.Store.Remotes.Values) remote.Tick(dt);
            crowd.SyncRemotes(session.Store);
            crowd.PoseRemotes(session.Store, Time.time);
        }

        private void SnapCamera()
        {
            var look = new Vector3(predicted.x, 1.1f, predicted.y);
            cameraTransform.position = look + new Vector3(0, FollowHeight, -FollowBack);
            var dir = look - cameraTransform.position;
            if (dir.sqrMagnitude > .001f) camRotation = Quaternion.LookRotation(dir, Vector3.up);
            cameraTransform.rotation = camRotation;
        }

        private Vector2 cameraIntent;
        private Vector2 lookAhead;
        private Quaternion camRotation = Quaternion.identity;
        private float field;

        // ---- scripted camera probe ----
        // -cameraProbe drives the real follow camera through a fixed movement script with no
        // server, and logs per-frame camera rotation so the smoothness claim is measured rather
        // than asserted. It feeds the same input path the keyboard would, so the probe exercises
        // the shipping controller (damping, dead zone, look-ahead) and not a review camera.
        // -cameraProbe runs the offline pass; -cameraProbeNet joins a local server first and
        // measures the same script with server reconciliation live, which is the only way to
        // see correction jitter that the offline run cannot produce.
        private static bool HasFlag(string flag) =>
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), flag) >= 0;
        private readonly bool cameraProbeNet = HasFlag("-cameraProbeNet");
        private readonly bool cameraProbe = HasFlag("-cameraProbe") || HasFlag("-cameraProbeNet");
        private readonly List<float> probeSteps = new List<float>();
        private readonly List<float> probePhaseSteps = new List<float>();
        private readonly List<string> probeReport = new List<string>();
        private float probeTime;
        private int probePhase = -1;
        private bool probeShot;
        private bool probeDone;
        private Quaternion probeLastRotation = Quaternion.identity;
        private Vector3 probeLastPosition = Vector3.zero;
        private float probePrevRate;
        private float probePhaseSumRate;
        private float probePhaseMaxJerk;
        private float probePhaseMaxPosStep;
        private float probePhaseSeconds;
        private float probeGlobalSumRate;
        private int probePhaseSpikes;
        private float probeGroundSpeed;
        private float probePhaseDistance;

        private Vector2 probeLastWalkPoint;
        // Sticky per run (true if the server had this session mounted for any measured frame) and
        // the state each phase ended in, which is what makes a sprint sample comparable to the
        // offline pass.
        private bool probeMounted;
        private bool probePhaseMounted;
        private string probePhaseVehicle = string.Empty;
        private float probeMountDeadline;
        private float probeMountNextTry;
        private int probeMountPhase = -1;
        private int probePhaseFrames;
        private float probeGlobalMaxStep;
        private float probeGlobalMaxJerk;
        private float probeGlobalMaxPosStep;
        private string probeMaxPosPhase = string.Empty;
        private float probeMaxPosDt;
        private float probeMaxCorrection;
        private int probeGlobalSpikes;
        private int probeHitches;

        // The bounds and the teleport/hitch rules live in CameraProbeMetric so the EditMode tests
        // can prove the detector still catches a real jump (and still ignores a clean sprint).

        // vehicle is null for on-foot phases; speed is the offline scripted multiplier (the
        // vehicle's own speed factor), so the offline pass runs the same paces a server would.
        private static readonly (string name, float seconds, Vector2 axes, string vehicle, float speed)[] ProbeScript =
        {
            ("idle", 2.5f, Vector2.zero, null, 1f),
            ("walk", 3f, new Vector2(0, 1), null, 1f),
            ("turn", 3.5f, new Vector2(0, 1), null, 1f),
            ("sprint", 3f, new Vector2(0, 1), "bicycle", 1.9f),
            ("reverse", 1.5f, new Vector2(0, -1), null, 1f),
            // The car is the fastest vehicle (4.2x walk, 14.7 m/s): the phase that shows whether
            // reconciliation and the spike bound still hold well above bicycle speed.
            ("drive", 3f, new Vector2(0, 1), "car", 4.2f),
            ("stop", 2.5f, Vector2.zero, null, 1f),
        };

        // The camera glides: it leans into the direction of motion so the world reads faster
        // than the player, and widens the lens as speed rises so a sprint or a car ride feels
        // fast without shaking. Walking keeps the authored 40-degree lens.
        private void FollowCamera(float dt)
        {
            var velocity = cameraIntent;
            var lean = Vector2.ClampMagnitude(velocity * .34f, 2.8f);
            lookAhead = Vector2.ClampMagnitude(lookAhead + (lean - lookAhead) * (1f - Mathf.Exp(-2.6f * dt)), 3.2f);
            var look = new Vector3(predicted.x + lookAhead.x, 1.1f, predicted.y + lookAhead.y);
            var wanted = look + new Vector3(0, FollowHeight, -FollowBack);
            // Position and aim are both damped. Setting the rotation straight from a lagging
            // position each frame is what made the old camera jitter: every position step
            // produced a matching aim step, and the two feedback loops doubled the wobble.
            // A yaw/pitch slerp with a small dead zone makes the camera glide instead.
            float positionRate = velocity.sqrMagnitude > 9f ? 4.6f : CameraRate;
            // Shared with the probe's own terms: the camera carries the player's speed plus a fixed
            // lag-closing allowance, so braking from car speed glides the gap shut instead of
            // snapping it, while a walk-speed camera is untouched.
            cameraTransform.position = CameraFollow.Step(cameraTransform.position, wanted,
                positionRate, velocity.magnitude, dt);
            var dir = look - cameraTransform.position;
            if (dir.sqrMagnitude > .001f)
            {
                var wantedRotation = Quaternion.LookRotation(dir, Vector3.up);
                if (Quaternion.Angle(camRotation, wantedRotation) > .12f)
                    camRotation = Quaternion.Slerp(camRotation, wantedRotation, 1f - Mathf.Exp(-8.5f * dt));
                cameraTransform.rotation = camRotation;
            }

            var open = Mathf.Clamp01((velocity.magnitude - 4.5f) / 8f);
            field = field < .1f ? 40f : Mathf.Lerp(field, 40f + open * 9f, 1f - Mathf.Exp(-2.4f * dt));
            cam.fieldOfView = field;
        }

        private void Send(FocusAction action)
        {
            if (action == null) return;
            if (action.action == "talk") { OpenDialogue(action.npcId); return; }
            if (action.action == "trade") { OpenTrade(action.target); return; }
            if (action.action == "openContainer") { OpenContainer(action.containerId); return; }
            if (action.action == "shop") { ui.ToggleShop(true); return; }
            if (!session.Connected) { Hint("Connect to the valley first."); return; }
            if (action.action == "craft" && action.recipe == null) { ui.OpenCraft(); return; }
            if (action.action == "buyVehicle" || action.action == "sellAll") { /* still a normal command */ }
            if (!session.QueueCommand(action.ToCommand()))
                Hint(session.ActionPending ? "Wait for the last action to finish." : "You cannot do that right now.");
            else audio.Play(Sfx.Ui);
        }

        private void OnActionResolved(FarmAction action, ActionReply reply, FarmSnapshot before)
        {
            string delta = "";
            if (before != null && reply.farm != null)
            {
                var coins = reply.farm.coins - before.coins;
                var seeds = reply.farm.seeds - before.seeds;
                var harvest = reply.farm.harvest - before.harvest;
                if (coins != 0) delta = (coins > 0 ? "+" : "") + coins + " coins";
                else if (seeds != 0) delta = (seeds > 0 ? "+" : "") + seeds + " seeds";
                else if (harvest != 0) delta = (harvest > 0 ? "+" : "") + harvest + " produce";
            }
            ui.ShowFeedback(reply.message, reply.ok, delta);
            if (!reply.ok) return;
            crowd.Local?.Perform(action.action);
            if (action.action is "plant" or "water" or "harvest" or "tend")
            {
                world.Pulse(action.plotId, reply.farm);
                audio.Play(action.action == "harvest" ? Sfx.Gather : Sfx.Craft);
            }
            else if (action.action is "buildPlot" or "upgrade" or "placeDecor" or "removeDecor")
            {
                audio.Play(Sfx.Coin);
            }
        }

        // Footsteps are tied to distance actually walked, and feedback sounds to the server's own
        // message, so nothing here can describe an event the rules did not produce.
        private void TickAudio()
        {
            if (session.Status != lastAudioStatus)
            {
                lastAudioStatus = session.Status;
                audio.PlayForStatus(lastAudioStatus);
            }
            if (!session.Connected || ui.PanelsOpen) { lastAudioPosition = predicted; return; }
            travelled += (predicted - lastAudioPosition).magnitude;
            lastAudioPosition = predicted;
            if (travelled < 1.9f) return;
            travelled = 0f;
            audio.Play(Sfx.Step);
        }

        // Container contents arrive with the snapshot; opening one is pure presentation.
        private void OpenContainer(string containerId)
        {
            var farm = session.Store.Current;
            if (farm?.containers == null) return;
            foreach (var box in farm.containers)
                if (box.id == containerId)
                {
                    ui.ShowContainer(box);
                    return;
                }
        }

        // Dialogue is a local card built from the snapshot, so talking works without a round trip.
        private void OpenDialogue(string npcId)
        {
            var farm = session.Store.Current;
            if (farm?.npcs == null) return;
            foreach (var npc in farm.npcs)
                if (npc.id == npcId)
                {
                    ui.ShowNpc(npc, session.Store.LocalPlayer);
                    return;
                }
        }

        private void OpenTrade(string partner)
        {
            if (string.IsNullOrEmpty(partner)) return;
            var farm = session.Store.Current;
            var local = session.Store.LocalPlayer;
            if (farm?.players == null || local == null) return;
            foreach (var player in farm.players)
                if (player.name == partner) { ui.ShowTrade(partner, local, player); return; }
        }

        // The banner shows the newest offer addressed to the local player; the server owns expiry.
        private static TradeSnapshot IncomingTrade(FarmSnapshot farm, string name)
        {
            if (farm?.trades == null || string.IsNullOrEmpty(name)) return null;
            foreach (var trade in farm.trades)
                if (trade.to == name) return trade;
            return null;
        }

        private void TickEmotes(FarmSnapshot farm)
        {
            if (farm?.players == null) return;
            foreach (var player in farm.players)
            {
                var position = new Vector3(player.x, 2.15f, player.z);
                var shown = emoteSeen.TryGetValue(player.id, out var at) ? at : 0;
                if (!string.IsNullOrEmpty(player.emote) && player.emoteAtUnixMs > shown)
                {
                    emoteSeen[player.id] = player.emoteAtUnixMs;
                    if (!bubbles.TryGetValue(player.id, out var bubble))
                    {
                        bubble = new EmoteBubble(emoteRoot, player.name);
                        bubbles[player.id] = bubble;
                    }
                    bubble.Show(player.emote, position, player.emoteAtUnixMs, 4);
                }
                if (bubbles.TryGetValue(player.id, out var live)) live.Tick(position, farm.serverUnixMs);
            }
        }

        private void Quick(string action)
        {
            var local = session.Store.LocalPlayer;
            var command = new FocusAction { action = action, label = action };
            if (action == "mount") command.action = local != null && local.mounted ? "dismount" : "mount";
            Send(command);
        }

        private void Hint(string message)
        {
            if (session.Connected) session.Hint(message);
        }

        private static float SpeedFactor(PlayerSnapshot local)
        {
            if (local == null || !local.mounted) return 1f;
            switch (local.vehicle)
            {
                case "bicycle": return 1.9f;
                case "scooter": return 2.6f;
                case "car": return 4.2f;
                case "suv": return 3.9f;
                case "truck": return 3.4f;
                default: return 1f;
            }
        }

        private static PlotSnapshot FindPlot(FarmSnapshot farm, int plotId)
        {
            if (farm?.plots == null) return null;
            foreach (var plot in farm.plots) if (plot.id == plotId) return plot;
            return null;
        }
    }
}
