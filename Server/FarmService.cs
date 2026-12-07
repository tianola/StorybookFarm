#nullable enable
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

// One shared world, serialized commands, and persist-before-publish transactions.
public sealed class FarmService
{
    private readonly object gate = new();
    private readonly TimeProvider clock;
    private readonly IFarmStore store;
    private readonly long growMilliseconds;
    private readonly Dictionary<string, PlayerSession> sessions = new(StringComparer.Ordinal);
    private readonly List<string> expired = new(PlayerSession.PlayerCapacity);
    private readonly string? contentHash;
    private readonly string[] probeVehicles;
    private readonly ServerDiagnostics? diagnostics;
    private readonly CommandJournal? journal;
    private readonly bool replay;
    // Beast behaviour is connection-level state beside the save: it is stepped by the clients'
    // own polls and a restart may forget it, while the health it starts from is persisted.
    private EnemySimulation enemies = new();
    private FarmData state;
    // NPC dialogue, their hourly posts and the room geometry are identical for every poll inside
    // a game hour, so they are built once and shared by every snapshot until the clock or the
    // content set moves. Only the arrays are shared; the DTOs are never mutated after building.
    private StaticView? staticView;
    private string staticKey = string.Empty;
    // The authored world handed to clients that ask for it at join. It is a property of the
    // content set, so it is built once and shared; nothing in it is ever mutated afterwards.
    private WorldCatalog? catalog;
    // Once a world tick drives the simulation, polls stop stepping it: the valley moves at the
    // tick's pace whether one client polls ten times a second or nobody polls at all.
    private bool ticking;

    public FarmService(TimeProvider clock, IFarmStore store, double growSeconds = FarmRules.DefaultGrowSeconds,
        string? contentHash = null, IReadOnlyList<string>? probeVehicles = null,
        ServerDiagnostics? diagnostics = null, CommandJournal? journal = null, bool replay = false)
    {
        if (!double.IsFinite(growSeconds) || growSeconds < 0.001 || growSeconds > TimeSpan.MaxValue.TotalSeconds / 2)
            throw new ArgumentOutOfRangeException(nameof(growSeconds), "Growth duration must be positive and finite.");
        this.clock = clock;
        this.store = store;
        this.contentHash = contentHash;
        this.diagnostics = diagnostics;
        this.journal = journal;
        this.replay = replay;
        this.probeVehicles = probeVehicles?
            .Where(id => GameWorld.Vehicle(id) is not null)
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? Array.Empty<string>();
        growMilliseconds = checked((long)(growSeconds * 1000));
        var saved = store.Load();
        state = (saved?.Copy() ?? new FarmData()).Normalize(clock.GetUtcNow().ToUnixTimeMilliseconds());
        // The seed defines the valley itself, so commit it before the first player joins; a
        // fresh session that never performs an action must still reopen the same generated world.
        if (saved is null || saved.Version != FarmData.CurrentVersion)
        {
            try { store.Save(state); }
            catch (Exception ex)
            {
                // Keep the server available when startup storage is unavailable; the first
                // mutation retries through the normal persist-before-publish transaction path.
                Console.Error.WriteLine("[StorybookFarm.Save] initial world seed was not persisted (" + ex.GetType().Name + ").");
            }
        }
    }

    public ApiResult<JoinReply> Join(JoinRequest request)
    {
        var name = request?.name?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 16
            || name.EnumerateRunes().Any(rune =>
                Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.Surrogate or UnicodeCategory.OtherNotAssigned or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
            return ApiResult<JoinReply>.Failure(400, "Name must contain 1–16 printable characters.");
        var hash = request?.contentHash?.Trim();
        lock (gate)
        {
            var timestamp = clock.GetTimestamp();
            Prune(timestamp);
            // M4 divergence guard: a client that *claims* a different content set never enters the
            // world. An empty hash means the client never learned it and is allowed in — the reply
            // hands it the authoritative one, so the next join can be checked.
            if (contentHash is not null && !string.IsNullOrEmpty(hash) &&
                !string.Equals(hash, contentHash, StringComparison.OrdinalIgnoreCase))
                return ApiResult<JoinReply>.Failure(409,
                    "Content mismatch: this valley is running different content packs. " +
                    "Restart the game so it loads the same packs (server hash " + contentHash + ").");
            if (AdoptClaim(name, request?.claim?.Trim()) is { } refused) return refused;
            // Profiles are keyed by name, so two live sessions sharing one would share an inventory
            // and a wallet. Names are unique per valley, ignoring case so trade targeting is
            // unambiguous too.
            //
            // Reconnect reclaim: a client that lost its wire re-joins with the same name while its
            // old session is still parked here. A quiet session has not sent a presence heartbeat
            // recently (a live client sends one every 0.1 s), so past the reclaim window the join
            // evicts that stale slot and hands the reconnecting player a fresh one. Inside the
            // window the join is refused — nobody can steal an actively playing name. Reclaiming
            // happens before the capacity check so a full valley cannot block its own reconnect.
            var collision = sessions.FirstOrDefault(pair =>
                string.Equals(pair.Value.Name, name, StringComparison.OrdinalIgnoreCase));
            if (collision.Value is not null)
            {
                if (clock.GetElapsedTime(collision.Value.LastActivity, timestamp).TotalSeconds
                    >= PlayerSession.ReclaimSeconds)
                    DropSession(collision.Key);
                else
                {
                    // QA diagnostics: a refused join names the blocker, its exact age and the
                    // valley census, so reconnect storms can be traced from the stderr log alone.
                    Console.Error.WriteLine("{0} [StorybookFarm.Join] refused \'{1}\' (409): name busy, occupant age {2:F1}s, {3}/{4} sessions live",
                        DateTime.UtcNow.ToString("O"), name,
                        clock.GetElapsedTime(collision.Value.LastActivity, timestamp).TotalSeconds,
                        sessions.Count, PlayerSession.PlayerCapacity);
                    return ApiResult<JoinReply>.Failure(409, "That name is already playing. Pick another.");
                }
            }
            if (sessions.Count >= PlayerSession.PlayerCapacity)
                return ApiResult<JoinReply>.Failure(409, "The valley is full (4 players).");
            var player = new PlayerSession(name, timestamp) { HasCatalog = request?.wantsCatalog == true };
            // Joining is read-only: a profile is written the first time the player acts, so a
            // store fault can never keep somebody out of the valley.
            string token;
            do { token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)); }
            while (sessions.ContainsKey(token));
            sessions.Add(token, player);
            SyncSession(player);
            JournalJoin(player);
            return ApiResult<JoinReply>.Success(new JoinReply
            {
                token = token, playerId = player.Id, contentHash = contentHash ?? string.Empty,
                // The join reply carries the whole valley either way: the catalogue is what the
                // client keeps, the complete snapshot is what it can draw immediately.
                farm = Complete(player), catalog = player.HasCatalog ? Catalog() : null
            });
        }
    }

    public ApiResult<FarmSnapshot> GetFarm(string token)
    {
        lock (gate)
        {
            var session = Authenticate(token);
            if (session is null) return Unauthorized<FarmSnapshot>();
            session.LastActivity = clock.GetTimestamp();
            SyncSession(session);
            return ApiResult<FarmSnapshot>.Success(Snapshot(session));
        }
    }

    public ApiResult<FarmSnapshot> Move(string token, MoveRequest request)
    {
        lock (gate)
        {
            var session = Authenticate(token);
            if (session is null) return Unauthorized<FarmSnapshot>();
            if (request is null || !float.IsFinite(request.x) || !float.IsFinite(request.z))
                return ApiResult<FarmSnapshot>.Failure(400, "Movement axes must be finite numbers.");
            var distance = session.Move(request, clock, clock.GetTimestamp());
            // Wildlife reads this: a player who covered ground is walking, one who did not is
            // standing still, whatever their client is sending ten times a second.
            if (distance > 0.0001) session.MovedAtUnixMs = clock.GetUtcNow().ToUnixTimeMilliseconds();
            if (session.TransportMounted)
            {
                var def = GameWorld.Vehicle(session.VehicleType);
                session.Fuel = Math.Max(0, session.Fuel - (float)(distance * (def?.FuelPerMeter ?? .01f)));
            }
            JournalCommand(session, "move", request, state);
            return ApiResult<FarmSnapshot>.Success(Snapshot(session));
        }
    }

    public ApiResult<ActionReply> Act(string token, FarmAction request)
    {
        lock (gate)
        {
            var session = Authenticate(token);
            if (session is null) return Unauthorized<ActionReply>();
            // The pre-action world anchors a journal segment: a replay must start from the state
            // the command actually saw, including the probe grant below.
            var stateBefore = state;
            var farmAction = request.action is "plant" or "water" or "harvest" or "tend" or "sell" or "buySeeds" or "buildPlot" or "upgrade" or "placeDecor" or "removeDecor";
            var validationError = farmAction ? FarmRules.Validate(request) : GameRules.Validate(request);
            if (validationError is not null) return ApiResult<ActionReply>.Failure(400, validationError);
            if (request.action is "plant" or "water" or "harvest" or "tend" && state.Plots.All(plot => plot.Id != request.plotId))
                return ApiResult<ActionReply>.Failure(400, "Unknown plot ID.");
            session.LastActivity = clock.GetTimestamp();
            var id = Guid.Parse(request.commandId);
            var receipt = session.FindCommand(id);
            if (receipt is not null) return Reply(receipt, session);
            CommandOutcome outcome;
            // Dev-only probe grant (Farm:ProbeVehicle): the scripted camera probe needs real
            // server-authoritative mounts to measure bicycle and car speeds. The grant happens
            // before the normal mount rules run, so speed and fuel still come from the server.
            if (probeVehicles.Length > 0 && request.action == "mount" &&
                session.Name.StartsWith("Probe ", StringComparison.Ordinal))
                GrantProbeVehicle(session, request.vehicle);
            // The profile instance the command started from: quest records are immutable, so this
            // is a safe before-image to diff against after the rules ran.
            var beforeProfile = state.Profiles.GetValueOrDefault(session.Name);
            // GameRules currently updates connection state while calculating a world action
            // (movement into rooms, vehicle state, emotes, barter offers, and victim respawns).
            // Keep every live session's state until the save has committed.
            var sessionBefore = sessions.Values.Select(player =>
                (Player: player, State: player.CaptureMutableState())).ToArray();
            var published = false;
            try
            {
                var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
                FarmData candidate;
                if (farmAction)
                {
                    outcome = FarmRules.Apply(state, request, session.X, session.Z,
                        now, growMilliseconds, WorldClock.At(state.WorldStartUnixMs, now).Season, out candidate);
                }
                else
                {
                    outcome = GameRules.Apply(state, session, request, sessions.Values, enemies, now, out candidate);
                    if (outcome.Ok)
                    {
                        // The world action shares whatever progress it earned before the save, so
                        // an ally's journal and this player's land in the same transaction.
                        var allies = ShareQuestProgress(ref candidate, beforeProfile, session);
                        if (allies > 0)
                            outcome = outcome with
                            {
                                Message = outcome.Message.TrimEnd() +
                                          " Progress shared with " + allies + (allies == 1 ? " ally." : " allies.")
                            };
                    }
                }
                if (outcome.Ok)
                {
                    candidate = Guide.Advance(candidate, session.Name, request.action, now, out var met);
                    if (met is not null)
                    {
                        var next = Guide.Current(candidate.Profiles[session.Name]);
                        outcome = outcome with
                        {
                            Message = outcome.Message.TrimEnd() + " (+" + Guide.StepXp + " XP) " +
                                      (next is null ? Guide.Finished : "Next: " + next.Text)
                        };
                    }
                    store.Save(candidate);
                    state = candidate;
                    published = true;
                    SyncSession(session);
                }
                else if (outcome.Commits)
                {
                    // Only the collapse survives a refusal: whatever else the rules touched on the
                    // live sessions is rolled back, then the player is put back at the homestead.
                    RestoreSessions(sessionBefore);
                    GameRules.Collapse(session);
                    store.Save(candidate);
                    state = candidate;
                    published = true;
                    SyncSession(session);
                }
                else
                    RestoreSessions(sessionBefore);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (!published) RestoreSessions(sessionBefore);
                // A swallowed save failure is undiagnosable; name it on stderr (the launcher
                // captures the stream) before telling the client the action bounced untouched.
                Console.Error.WriteLine("{0} [StorybookFarm.Save] world save failed: {1}: {2} | {3}",
                    DateTime.UtcNow.ToString("O"), error.GetType().Name,
                    error.Message, error.InnerException?.Message);
                return ApiResult<ActionReply>.Failure(503, "Could not save the world. Nothing changed; please retry.");
            }
            catch (OverflowException)
            {
                if (!published) RestoreSessions(sessionBefore);
                outcome = new(false, "The inventory or timestamp limit would be exceeded.");
            }
            catch
            {
                if (!published) RestoreSessions(sessionBefore);
                throw;
            }
            // A failed save is deliberately not remembered, so its command can be retried.
            session.Remember(id, outcome);
            JournalCommand(session, "action", request, stateBefore);
            return Reply(outcome, session);
        }
    }

    private static void RestoreSessions((PlayerSession Player, PlayerSession.MutableState State)[] before)
    {
        foreach (var entry in before) entry.Player.RestoreMutableState(entry.State);
    }

    // One step of the world, called by WorldTicker at a fixed rate (and directly by tests). It
    // moves the beasts and applies their bites as persist-before-publish transactions, one save per
    // tick that landed any bite. An empty valley does nothing beyond pruning idle sessions.
    public int Tick()
    {
        lock (gate)
        {
            ticking = true;
            Prune(clock.GetTimestamp());
            if (sessions.Count == 0) return 0;
            var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
            var bites = enemies.Step(state, sessions.Values, now);
            return bites.Count == 0 ? 0 : ApplyBites(bites, now);
        }
    }

    private int ApplyBites(IReadOnlyList<EnemyBite> bites, long now)
    {
        var candidate = state.Copy();
        var landed = new List<(PlayerSession Session, string By, int Amount, bool Downed)>(bites.Count);
        foreach (var bite in bites)
        {
            var session = sessions.Values.FirstOrDefault(s => string.Equals(s.Name, bite.Prey, StringComparison.Ordinal));
            if (session is null) continue;
            var def = GameWorld.Enemy(bite.EnemyId);
            var profile = candidate.Profiles.TryGetValue(session.Name, out var stored)
                ? stored
                : ProfileData.Create(session.Name, now);
            if (profile.Health <= 0) continue;
            // Light i-frames: one beast hit per player per InvulnerableMs, across all beasts.
            if (CombatRules.Invulnerable(session, now) || landed.Any(hit => ReferenceEquals(hit.Session, session)))
                continue;
            var before = profile.Health;
            var damage = bite.Damage > 0 ? bite.Damage : def.Damage;
            profile = ProfileRules.Damage(profile, damage, damage >= 12 ? "bleeding" : null);
            var downed = profile.Health <= 0;
            // Knocked out in the wild: carried home with the same recovery the collapse rule gives.
            if (downed)
                profile = profile with
                {
                    Health = 60, Injury = "none",
                    Hunger = Math.Max(profile.Hunger, 50), Thirst = Math.Max(profile.Thirst, 50),
                    Fatigue = Math.Max(profile.Fatigue, 60)
                };
            candidate.Profiles[session.Name] = profile;
            landed.Add((session, def.Name, Math.Max(0, before - (downed ? 0 : profile.Health)), downed));
        }
        if (landed.Count == 0) return 0;
        candidate = candidate with { Revision = checked(state.Revision + 1) };
        try
        {
            store.Save(candidate);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A bite that cannot be saved simply did not land; the beast will try again.
            Console.Error.WriteLine("{0} [StorybookFarm.Save] bite save failed: {1}: {2}",
                DateTime.UtcNow.ToString("O"), error.GetType().Name, error.Message);
            return 0;
        }
        state = candidate;
        foreach (var (session, by, amount, downed) in landed)
        {
            session.HurtAtUnixMs = now;
            session.HurtBy = by;
            session.HurtAmount = amount;
            if (!downed) continue;
            session.DownedAtUnixMs = now;
            session.Respawn();
            enemies.ForgetPrey(session.Name);
        }
        return landed.Count;
    }

    // The title menu's view of the save. It needs no session: a player deciding between Continue
    // and New game has not joined yet.
    public SaveSummary Summary()
    {
        lock (gate)
        {
            Prune(clock.GetTimestamp());
            return SummaryOf(state, null);
        }
    }

    // Replaces the farm with a fresh valley (new seed, starting coins, no profiles). Refused while
    // anyone is connected: a new farm under a player's feet would strand their session. The old
    // farm is archived before the new one is saved, and nothing changes in memory unless both
    // writes succeed.
    public ApiResult<SaveSummary> StartNewFarm()
    {
        lock (gate)
        {
            Prune(clock.GetTimestamp());
            if (sessions.Count > 0)
                return ApiResult<SaveSummary>.Failure(409,
                    "Someone is still in the valley. Everyone has to leave before a new farm starts.");
            var now = clock.GetUtcNow();
            var fresh = new FarmData().Normalize(now.ToUnixTimeMilliseconds());
            string? archived;
            try
            {
                archived = store.Archive(now.UtcDateTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
                store.Save(fresh);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine("{0} [StorybookFarm.Save] new farm refused: {1}: {2}",
                    DateTime.UtcNow.ToString("O"), error.GetType().Name, error.Message);
                return ApiResult<SaveSummary>.Failure(503, "Could not start a new farm. The current farm is unchanged.");
            }
            state = fresh;
            enemies = new EnemySimulation();
            staticView = null;
            staticKey = string.Empty;
            catalog = null;
            Console.WriteLine("[StorybookFarm.Save] new farm started, seed " + fresh.WorldSeed +
                (archived is null ? "" : ", previous farm kept at " + archived));
            return ApiResult<SaveSummary>.Success(SummaryOf(fresh, archived));
        }
    }

    private SaveSummary SummaryOf(FarmData farm, string? archived)
    {
        var time = WorldClock.At(farm.WorldStartUnixMs, clock.GetUtcNow().ToUnixTimeMilliseconds());
        return new SaveSummary
        {
            started = farm.Revision > 0 || farm.Profiles.Count > 0,
            day = time.Day + 1,
            season = time.SeasonName,
            coins = farm.Coins,
            harvest = farm.Harvest,
            plots = farm.Plots.Length,
            farmers = farm.Profiles.Keys.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray(),
            online = sessions.Count,
            archived = archived is null ? string.Empty : Path.GetFileName(archived)
        };
    }

    public bool HasSession(string token)
    {
        lock (gate) return Authenticate(token) is not null;
    }

    public ApiResult<bool> Leave(string token)
    {
        lock (gate)
        {
            var session = Authenticate(token);
            if (session is null) return Unauthorized<bool>();
            PersistSessionVehicle(session);
            // Social state belongs to the connection: drop their offers and anyone's offer to them.
            TradeRules.Clear(session);
            foreach (var other in sessions.Values) TradeRules.Drop(other, session.Id);
            sessions.Remove(token);
            return ApiResult<bool>.Success(true);
        }
    }

    // M3 shared quests: a valley is worked together, so an objective advanced by one player also
    // advances for every other online player who has accepted that quest. Progress only ever
    // moves forward, is clamped to each objective, and is saved with the triggering command.
    private int ShareQuestProgress(ref FarmData candidate, ProfileData? before, PlayerSession actor)
    {
        if (before?.Quests is null || before.Quests.Count == 0) return 0;
        if (!candidate.Profiles.TryGetValue(actor.Name, out var after) || after.Quests is null) return 0;

        var deltas = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        foreach (var (questId, progress) in after.Quests)
        {
            if (progress is null || progress.Status != QuestStatus.Active) continue;
            var prior = before.Quests.GetValueOrDefault(questId);
            foreach (var (key, count) in progress.Counts)
            {
                var was = prior?.Counts is not null && prior.Counts.TryGetValue(key, out var old) ? old : 0;
                if (count <= was) continue;
                if (!deltas.TryGetValue(questId, out var row))
                    deltas[questId] = row = new Dictionary<string, int>(StringComparer.Ordinal);
                row[key] = count - was;
            }
        }
        if (deltas.Count == 0) return 0;

        var profiles = new Dictionary<string, ProfileData>(candidate.Profiles, StringComparer.Ordinal);
        var shared = 0;
        foreach (var other in sessions.Values)
        {
            if (other.Id == actor.Id) continue;
            if (!profiles.TryGetValue(other.Name, out var ally) || ally.Quests is null) continue;
            var quests = new Dictionary<string, QuestProgress>(ally.Quests, StringComparer.Ordinal);
            var touched = false;
            foreach (var (questId, counts) in deltas)
            {
                var quest = QuestCatalog.Find(questId);
                if (quest is null) continue;
                if (!quests.TryGetValue(questId, out var progress) || progress is null ||
                    progress.Status != QuestStatus.Active) continue;
                var updated = progress;
                foreach (var (key, amount) in counts)
                {
                    var objective = quest.Objectives.FirstOrDefault(
                        candidateObjective => QuestRules.Key(candidateObjective) == key);
                    if (objective is null) continue;
                    var current = QuestRules.Count(updated, objective);
                    if (current >= objective.Count) continue;
                    var merged = new Dictionary<string, int>(updated.Counts, StringComparer.Ordinal)
                    {
                        [key] = Math.Min(objective.Count, current + amount)
                    };
                    updated = updated with { Counts = merged };
                }
                if (ReferenceEquals(updated, progress)) continue;
                quests[questId] = updated;
                touched = true;
            }
            if (!touched) continue;
            profiles[other.Name] = ally with { Quests = quests };
            shared++;
        }
        if (shared > 0) candidate = candidate with { Profiles = profiles };
        return shared;
    }

    // Swaps in the vehicle the probe's phase names, but only within the flag's allowlist and only
    // while the profile's current vehicle was itself granted by this flag (null or allowlisted).
    // A probe profile that legitimately bought a vehicle keeps it, so mount is still refused by
    // the normal rules — the flag can never hand out something it was not launched with.
    private void GrantProbeVehicle(PlayerSession session, string? wanted)
    {
        var vehicle = wanted is not null && probeVehicles.Contains(wanted, StringComparer.Ordinal)
            ? wanted
            : probeVehicles[0];
        // Create() stamps SurvivalAtUnixMs; a bare new ProfileData would look like a farmer who has
        // not eaten since 1970, and the first action would respawn them.
        var profile = state.Profiles.GetValueOrDefault(session.Name) ??
            ProfileData.Create(session.Name, clock.GetUtcNow().ToUnixTimeMilliseconds());
        if (profile.Vehicle is not null && !probeVehicles.Contains(profile.Vehicle, StringComparer.Ordinal))
            return;
        if (profile.Vehicle == vehicle) return;
        state.Profiles[session.Name] = profile with
        {
            Vehicle = vehicle, Mounted = false, Fuel = 100, VehicleHealth = 100,
            VehicleX = session.X, VehicleZ = session.Z
        };
        Console.WriteLine("[StorybookFarm.Probe] granted " + vehicle + " to " + session.Name);
    }

    private void PersistSessionVehicle(PlayerSession session)
    {
        if (session.VehicleType is null) return;
        if (!state.Profiles.TryGetValue(session.Name, out var profile)) return;
        if (profile.Fuel == session.Fuel && profile.VehicleHealth == session.VehicleHealth) return;
        try
        {
            var profiles = new Dictionary<string, ProfileData>(state.Profiles, StringComparer.Ordinal)
            {
                [session.Name] = profile with
                {
                    Fuel = session.Fuel,
                    VehicleHealth = session.VehicleHealth,
                    Mounted = session.TransportMounted
                }
            };
            var candidate = state with { Profiles = profiles };
            store.Save(candidate);
            state = candidate;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Losing a tank of fuel is preferable to failing a leave request.
        }
    }

    // A profile is keyed by name, so without an owner secret the first client to type "Nikos"
    // inherits that farmer's coins, bag and quests. Each install keeps a random claim string and
    // the valley stores only its hash: the first join claims the name, and a later join must
    // match. A legacy profile with no claim is adopted exactly once, which keeps old saves alive.
    private ApiResult<JoinReply>? AdoptClaim(string name, string? claim)
    {
        // A replay is the same server re-running its own recorded commands; it has no install
        // secret to present and must never be refused by the ownership rule it is validating.
        if (replay) return null;
        if (claim is { Length: > 128 })
            return ApiResult<JoinReply>.Failure(400, "The profile claim must be at most 128 characters.");
        var existing = state.Profiles.GetValueOrDefault(name);
        if (existing is not null && !string.IsNullOrEmpty(existing.ClaimHash))
            return string.IsNullOrEmpty(claim) ||
                   !string.Equals(ClaimHash(claim), existing.ClaimHash, StringComparison.Ordinal)
                ? ApiResult<JoinReply>.Failure(409, "That name is claimed by another install. Pick a different name.")
                : null;
        // An old client knows no secret; it keeps the pre-claim behaviour rather than being locked
        // out of a valley it is already playing in.
        if (string.IsNullOrEmpty(claim)) return null;
        var claimed = (existing ?? ProfileData.Create(name, clock.GetUtcNow().ToUnixTimeMilliseconds()))
            with { ClaimHash = ClaimHash(claim) };
        var candidate = state with
        {
            Profiles = new Dictionary<string, ProfileData>(state.Profiles, StringComparer.Ordinal) { [name] = claimed }
        };
        try
        {
            store.Save(candidate);
            state = candidate;
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Ownership must be durable before the name is handed out, or two installs could both
            // believe they claimed it.
            Console.Error.WriteLine("{0} [StorybookFarm.Claim] save failed: {1}: {2}",
                DateTime.UtcNow.ToString("O"), error.GetType().Name, error.Message);
            return ApiResult<JoinReply>.Failure(503, "Could not record profile ownership. Please retry.");
        }
    }

    // Only the hash travels into the save: the install's secret stays on the install, and the
    // name is bound without keeping a credential the server could hand back.
    private static string ClaimHash(string claim) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("storybookfarm.claim.v1|" + claim)))
            .ToLowerInvariant();

    private void JournalJoin(PlayerSession player)
    {
        if (journal is null) return;
        if (journal.NeedsBase) journal.StartSegment(JournalJson.Serialize(state), growMilliseconds / 1000.0);
        journal.Record(new JournalEntry(clock.GetUtcNow().ToUnixTimeMilliseconds(), player.Name, "join",
            "{}", state.Revision, JournalJson.Hash(state)));
    }

    // Called once per command with the world *before* it ran, so a window that opens here can be
    // replayed from the state the command actually saw.
    private void JournalCommand(PlayerSession session, string kind, object request, FarmData before)
    {
        if (journal is null) return;
        if (journal.NeedsBase) journal.StartSegment(JournalJson.Serialize(before), growMilliseconds / 1000.0);
        journal.Record(new JournalEntry(clock.GetUtcNow().ToUnixTimeMilliseconds(), session.Name, kind,
            JsonSerializer.Serialize(request, HttpJson.Replies), state.Revision, JournalJson.Hash(state)));
    }

    // The committed world, for diagnostics and for the replay tool. Immutable, so a reader holds
    // a consistent view without taking the gate.
    public FarmData StateSnapshot()
    {
        lock (gate) return state;
    }

    private PlayerSession? Authenticate(string token)
    {
        Prune(clock.GetTimestamp());
        return token is null ? null : sessions.GetValueOrDefault(token);
    }

    private void Prune(long timestamp)
    {
        expired.Clear();
        foreach (var (token, session) in sessions)
            if (clock.GetElapsedTime(session.LastActivity, timestamp).TotalSeconds >= PlayerSession.IdleSeconds)
                expired.Add(token);
        foreach (var token in expired)
            DropSession(token);
    }

    // Shared by the idle prune and the same-name reconnect reclaim: the leaving session saves
    // its vehicle, closes its trades, and drops every trade offer other sessions held for it.
    private void DropSession(string token)
    {
        var gone = sessions[token];
        PersistSessionVehicle(gone);
        TradeRules.Clear(gone);
        foreach (var other in sessions.Values) TradeRules.Drop(other, gone.Id);
        sessions.Remove(token);
    }

    private void SyncSession(PlayerSession session)
    {
        var profile = ProfileOf(session.Name);
        session.SyncVehicle(profile.Vehicle, profile.Mounted && profile.Vehicle is not null,
            session.Fuel, session.VehicleHealth);
        if (profile.Fuel < session.Fuel) session.Fuel = profile.Fuel;
    }

    private ProfileData ProfileOf(string name) =>
        state.Profiles.TryGetValue(name, out var profile)
            ? profile
            : ProfileData.Create(name, clock.GetUtcNow().ToUnixTimeMilliseconds());

    private static ApiResult<T> Unauthorized<T>() => ApiResult<T>.Failure(401, "Unknown or expired bearer token. Join again.");
    // A rule denial is a successful round-trip: the client needs ok=false plus the current world,
    // while malformed commands are the only action requests answered with an HTTP error.
    private ApiResult<ActionReply> Reply(CommandOutcome outcome, PlayerSession viewer) =>
        ApiResult<ActionReply>.Success(new ActionReply
        {
            ok = outcome.Ok, message = outcome.Message, farm = Snapshot(viewer)
        });

    // Every poll pays this cost, so it is the number /diagnostics reports as snapshot ms: the time
    // spent assembling the world state, measured apart from JSON serialization.
    private FarmSnapshot Snapshot(PlayerSession viewer)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var snapshot = BuildSnapshot(viewer);
        // A client that took the catalogue at join already owns every label, every line of
        // dialogue and every wall in the valley, so sending them again is wire cost for nothing.
        if (viewer.HasCatalog) StateOnly(snapshot);
        diagnostics?.ObserveSnapshot(
            System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return snapshot;
    }

    // The join reply, where even a catalogue client gets the whole valley: the first frame is
    // drawn before anything has been merged, and a snapshot that arrives half-empty would show a
    // valley with no rooms in it.
    private FarmSnapshot Complete(PlayerSession viewer) => BuildSnapshot(viewer);

    // Strips the authored world out of a snapshot, leaving the state the client cannot know:
    // countdowns, positions, postures and door state. Every field cleared here is a field the
    // catalogue carries, and the client fills it back in before anything else reads the snapshot.
    private static void StateOnly(FarmSnapshot snapshot)
    {
        foreach (var node in snapshot.nodes)
        {
            node.kind = null;
            node.label = null;
            node.x = 0;
            node.z = 0;
        }
        // A beast's kind and name never change, and an idle beast has no attack to name, so none
        // of those strings ride along (the serializer drops nulls). Health, boss and the
        // numeric attack fields stay: a numeric field cannot be omitted, only zeroed.
        foreach (var enemy in snapshot.enemies)
        {
            enemy.kind = null;
            enemy.name = null;
            if (string.IsNullOrEmpty(enemy.attackKind)) enemy.attackKind = null;
        }
        foreach (var animal in snapshot.wildlife)
        {
            animal.kind = null;
            animal.name = null;
            animal.gift = null;
        }
        // The villager views are the shared static cache, so they are copied rather than
        // stripped: mutating them would empty the valley for everyone polling this hour. Quest
        // lines stay on the wire because the steward's chore changes with the day.
        snapshot.npcs = snapshot.npcs.Select(npc => new NpcSnapshot
        {
            id = npc.id, x = npc.x, z = npc.z, posture = npc.posture, activity = npc.activity,
            hasQuest = npc.hasQuest, questId = npc.questId, questTitle = npc.questTitle,
            questSummary = npc.questSummary, questObjective = npc.questObjective,
            questReward = npc.questReward, prerequisiteId = npc.prerequisiteId,
            prerequisiteTitle = npc.prerequisiteTitle
        }).ToArray();
        snapshot.interiorStates = snapshot.interiors
            .Select(room => new InteriorStateSnapshot { id = room.id, open = room.open })
            .ToArray();
        snapshot.interiors = null;
    }

    // The authored world, built once per content set. Positions and countdowns are left at zero
    // on purpose: those are state, and state keeps arriving in every snapshot.
    private WorldCatalog Catalog()
    {
        if (catalog is not null) return catalog;
        var time = WorldClock.At(state.WorldStartUnixMs, clock.GetUtcNow().ToUnixTimeMilliseconds());
        var statics = StaticParts(time);
        catalog = new WorldCatalog
        {
            hash = contentHash ?? string.Empty,
            nodes = GameWorld.Nodes
                .Select(def => new NodeSnapshot { id = def.Id, kind = def.Kind, x = def.X, z = def.Z, label = def.Label })
                .ToArray(),
            wildlife = WildlifeCatalog.All
                .Select(def => new WildlifeSnapshot
                {
                    id = def.Id, kind = def.Kind, name = def.Label, gift = def.Gift ?? string.Empty
                })
                .ToArray(),
            enemies = GameWorld.Enemies
                .Select(def => new EnemySnapshot
                {
                    id = def.Id, kind = def.Kind, name = def.Name, maxHealth = def.Health, boss = def.Boss
                })
                .ToArray(),
            npcs = NpcCatalog.All
                .Select(npc => new NpcSnapshot
                {
                    id = npc.Id, name = npc.Name, role = npc.Role, place = npc.Place,
                    greeting = npc.Greeting, interiorId = npc.InteriorId ?? string.Empty
                })
                .ToArray(),
            // Room geometry never moves; `open` and `hours` in this copy are the state at join
            // and the snapshot's `interiorStates` is what the client follows afterwards.
            interiors = statics.Interiors
        };
        return catalog;
    }

    private FarmSnapshot BuildSnapshot(PlayerSession viewer)
    {
        var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        // Without a world tick (tests, tools), every poll is one deterministic simulation step so
        // the world answers with the beasts already moved. Poll steps never bite: a GET must not
        // write the save. With a tick running, the tick alone moves the world.
        if (!ticking) enemies.Step(state, sessions.Values, now);
        var time = WorldClock.At(state.WorldStartUnixMs, now);
        var farming = FarmRules.Farming(time.Season);
        var plots = new PlotSnapshot[state.Plots.Length];
        for (var i = 0; i < plots.Length; i++)
        {
            var plot = state.Plots[i];
            plots[i] = new PlotSnapshot
            {
                id = plot.Id, x = plot.X, z = plot.Z,
                stage = FarmRules.Stage(plot, now), readyAtUnixMs = plot.ReadyAtUnixMs,
                // The live value, so a bed resting between crops is visibly recovering.
                richness = FarmRules.Richness(plot, now),
                soil = FarmRules.SoilName(FarmRules.Richness(plot, now))
            };
        }
        var nodes = state.Nodes.Select(node =>
        {
            var def = GameWorld.Node(node.Id);
            var remaining = (int)Math.Max(0, Math.Ceiling((node.ReadyAtUnixMs - now) / 1000.0));
            return new NodeSnapshot
            {
                id = def.Id, kind = def.Kind, x = def.X, z = def.Z, label = def.Label,
                ready = node.ReadyAtUnixMs <= now, secondsRemaining = remaining
            };
        }).ToArray();
        var wildlife = state.Wildlife.Select(animal =>
        {
            var def = WildlifeCatalog.Find(animal.Id)!;
            var seen = WildlifeCatalog.Where(def, state, time, now, sessions.Values);
            var remaining = (int)Math.Max(0, Math.Ceiling((animal.ReadyAtUnixMs - now) / 1000.0));
            return new WildlifeSnapshot
            {
                id = def.Id, kind = def.Kind, name = def.Label,
                x = seen.X, z = seen.Z,
                posture = WildlifeCatalog.Posture(def, time, seen.Startled),
                startled = seen.Startled,
                ready = WildlifeCatalog.CanGive(def, animal, time.Season, now),
                secondsToReady = def.Gift is null ? 0 : remaining,
                gift = def.Gift ?? string.Empty,
                livestock = WildlifeCatalog.IsLivestock(def),
                fedSecondsLeft = (int)Math.Max(0, Math.Ceiling((animal.FedUntilUnixMs - now) / 1000.0))
            };
        }).ToArray();
        var enemyViews = state.Enemies.Select(enemy =>
        {
            var def = GameWorld.Enemy(enemy.Id);
            var brain = enemies.Brain(enemy.Id);
            var respawned = enemy.Health <= 0 && enemy.RespawnAtUnixMs <= now;
            var health = respawned ? def.Health : enemy.Health;
            var alive = health > 0;
            return new EnemySnapshot
            {
                id = def.Id, kind = def.Kind, name = def.Name, x = brain.X, z = brain.Z,
                health = alive ? health : 0, maxHealth = def.Health, alive = alive, boss = def.Boss,
                state = alive ? brain.Phase : EnemyAi.Idle,
                target = alive ? brain.Target : string.Empty,
                attackAtUnixMs = alive ? brain.AttackAtUnixMs : 0,
                attackRadius = alive && brain.AttackAtUnixMs > 0 ? brain.Style.Radius : EnemyAi.StopRadius + EnemyAi.BiteReach,
                attackKind = alive && brain.AttackAtUnixMs > 0 ? brain.Style.Id : string.Empty,
                attackLength = alive && brain.AttackAtUnixMs > 0 ? brain.Style.Length : 0f,
                aimX = brain.AimX, aimZ = brain.AimZ,
                hitAtUnixMs = brain.HitAtUnixMs,
                secondsToRespawn = alive ? 0 : (int)Math.Max(0, Math.Ceiling((enemy.RespawnAtUnixMs - now) / 1000.0))
            };
        }).ToArray();
        var players = new List<PlayerSnapshot>(sessions.Count);
        var vehicles = new List<VehicleSnapshot>(sessions.Count);
        foreach (var session in sessions.Values)
        {
            var profile = ProfileRules.Survival(ProfileOf(session.Name), now, time.Season, time.Night);
            players.Add(PlayerView(session, profile, now, state, time));
            if (profile.Vehicle is not null)
            {
                var def = GameWorld.Vehicle(profile.Vehicle);
                vehicles.Add(new VehicleSnapshot
                {
                    id = session.Id + ":vehicle", ownerId = session.Id, type = profile.Vehicle,
                    x = session.X, z = session.Z, mounted = session.TransportMounted,
                    fuel = session.Fuel, health = session.VehicleHealth, speed = def?.Speed ?? 1f
                });
            }
        }
        var statics = StaticParts(time);
        var npcs = statics.Npcs;
        var interiors = statics.Interiors;
        var containers = ContainerViews(viewer).ToArray();
        var trades = new List<TradeSnapshot>();
        foreach (var session in sessions.Values)
        {
            TradeRules.DropExpired(session, now);
            foreach (var offer in session.Offers)
                trades.Add(new TradeSnapshot
                {
                    from = offer.FromName, to = session.Name,
                    giveItem = offer.GiveItem, giveName = ItemCatalog.Get(offer.GiveItem).Name,
                    giveCount = offer.GiveCount,
                    wantItem = offer.WantItem,
                    wantName = string.IsNullOrEmpty(offer.WantItem)
                        ? string.Empty
                        : ItemCatalog.Get(offer.WantItem).Name,
                    wantCount = offer.WantCount,
                    secondsLeft = (int)Math.Max(0, Math.Ceiling((offer.ExpiresAtUnixMs - now) / 1000.0))
                });
        }
        return new FarmSnapshot
        {
            revision = state.Revision, serverUnixMs = now, coins = state.Coins, seeds = state.Seeds,
            harvest = state.Harvest,
            harvestQuality = FarmRules.HarvestQuality(state),
            harvestQualityName = FarmRules.SoilName(FarmRules.HarvestQuality(state)),
            harvestValue = FarmRules.HarvestValue(state, time.Season),
            plots = plots, players = players.ToArray(),
            property = new PropertySnapshot
            {
                landTier = state.LandTier, landRadius = FarmUpgrades.Radius(state.LandTier) * 3f,
                nextLandCost = FarmUpgrades.NextLandCost(state.LandTier) ?? -1,
                barnTier = state.BarnTier, barnCapacity = FarmUpgrades.Capacity(state.BarnTier),
                nextBarnCost = FarmUpgrades.NextBarnCost(state.BarnTier) ?? -1,
                wellTier = state.WellTier, growPercent = FarmUpgrades.GrowPercent(state.WellTier),
                nextWellCost = FarmUpgrades.NextWellCost(state.WellTier) ?? -1,
                homeTier = state.HomeTier, homeName = HomeRules.Name(state.HomeTier),
                nextHomeCost = HomeRules.NextCost(state.HomeTier) ?? -1,
                homeChestKg = HomeRules.ChestCapacity(state.HomeTier),
                homeSleepHealing = HomeRules.SleepHealing(state.HomeTier),
                cabinOwner = HomeRules.Owner(state, HomeRules.CabinId) ?? string.Empty,
                cabinCost = HomeRules.CabinCost,
                charm = FarmUpgrades.Charm(state), charmBonusPercent = FarmUpgrades.CharmBonusPercent(state),
                decor = (state.Decor ?? Array.Empty<DecorData>())
                    .Select(d => new DecorSnapshot { id = d.Id, kind = d.Kind, x = d.X, z = d.Z }).ToArray()
            },
            nodes = nodes, wildlife = wildlife, enemies = enemyViews, vehicles = vehicles.ToArray(), npcs = npcs,
            interiors = interiors, containers = containers, trades = trades.ToArray(),
            world = new WorldSnapshot
            {
                seed = state.WorldSeed,
                worldStartUnixMs = state.WorldStartUnixMs, day = time.Day, hour = time.Hour,
                season = time.Season, seasonName = time.SeasonName, night = time.Night,
                growthRate = (float)farming.GrowthRate, harvestYield = farming.HarvestYield,
                seasonFarming = farming.Label,
                cropDemand = FarmRules.DemandPercent(time.Season, "crop"),
                cropQualityShift = FarmRules.Market(time.Season).QualityShift,
                seasonMarket = FarmRules.Market(time.Season).Label
            }
        };
    }

    private sealed record StaticView(string Key, NpcSnapshot[] Npcs, InteriorSnapshot[] Interiors);

    // The authored parts of the world: villager dialogue and posts, and room geometry. They only
    // change when the game hour (or the content set) does, which is once a minute of real time,
    // so a 10 Hz poll reuses the same arrays instead of rebuilding thousands of strings.
    private StaticView StaticParts(WorldTime time)
    {
        // Hourly while everyone stands at a post; every quarter game-minute (a quarter real
        // second) while a villager is walking, so the walk reaches the client.
        var bucket = Rhythm.AnyoneWalking(time)
            ? "w" + Math.Floor(time.Hour * 240).ToString(CultureInfo.InvariantCulture)
            : ((int)Math.Floor(time.Hour)).ToString(CultureInfo.InvariantCulture);
        var key = string.Create(CultureInfo.InvariantCulture,
            $"{contentHash}|{time.Day}|{bucket}|{time.Night}");
        if (staticView is not null && staticKey == key) return staticView;
        var npcs = NpcCatalog.All.Select(npc =>
        {
            // The daily rhythm owns the stage: the steward carries today's chore from the board,
            // and every villager stands on their scheduled post with an authored activity.
            var post = Rhythm.Stage(npc, time);
            var quest = npc.Id == Rhythm.StewardId ? Rhythm.DailyQuest(time.Day + 1) : QuestCatalog.Find(npc.QuestId);
            var prerequisite = quest?.PrerequisiteId is null ? null : QuestCatalog.Find(quest.PrerequisiteId);
            return new NpcSnapshot
            {
                id = npc.Id, name = npc.Name, role = npc.Role, x = post.X, z = post.Z, place = npc.Place,
                posture = post.Posture, activity = post.Activity,
                greeting = npc.Greeting, hasQuest = quest is not null, interiorId = npc.InteriorId ?? string.Empty,
                questId = quest?.Id ?? string.Empty,
                questTitle = quest?.Title ?? string.Empty,
                questSummary = quest?.Summary ?? string.Empty,
                questObjective = quest is null ? string.Empty : QuestRules.ObjectiveLine(quest),
                questReward = quest is null ? string.Empty : QuestRules.RewardLabel(quest),
                prerequisiteId = quest?.PrerequisiteId ?? string.Empty,
                prerequisiteTitle = prerequisite?.Title ?? string.Empty
            };
        }).ToArray();
        var interiors = InteriorCatalog.All.Select(room => new InteriorSnapshot
        {
            id = room.Id, name = room.Name, kind = room.Kind, doorLabel = room.DoorLabel,
            doorX = room.DoorX, doorZ = room.DoorZ, doorRadius = room.DoorRadius,
            baseX = room.BaseX, baseZ = room.BaseZ, halfWidth = room.HalfWidth, halfDepth = room.HalfDepth,
            spawnX = room.SpawnX, spawnZ = room.SpawnZ, openHour = room.OpenHour, closeHour = room.CloseHour,
            open = InteriorCatalog.IsOpen(room, time.Hour), hours = InteriorCatalog.HoursLabel(room),
            fixtures = room.Fixtures.Select(fixture => new FixtureSnapshot
            {
                id = fixture.Id, kind = fixture.Kind, label = fixture.Label,
                x = InteriorCatalog.FixtureX(room, fixture), z = InteriorCatalog.FixtureZ(room, fixture),
                radius = fixture.Radius, containerId = fixture.ContainerId ?? string.Empty
            }).ToArray()
        }).ToArray();
        staticView = new StaticView(key, npcs, interiors);
        staticKey = key;
        return staticView;
    }

    private static ItemSlot[] Slots(Dictionary<string, int> items, Dictionary<string, float>? quality)
    {
        var slots = new List<ItemSlot>();
        foreach (var pair in items)
        {
            if (pair.Value <= 0) continue;
            var def = ItemCatalog.Get(pair.Key);
            var precision = quality is not null && quality.TryGetValue(pair.Key, out var value) ? value : .5f;
            slots.Add(new ItemSlot
            {
                item = pair.Key, name = def.Name, count = pair.Value,
                weight = def.Weight * pair.Value, quality = Quality.Tier(precision)
            });
        }
        return slots
            .OrderBy(slot => ItemCatalog.Get(slot.item).Category, StringComparer.Ordinal)
            .ThenBy(slot => slot.item, StringComparer.Ordinal)
            .ToArray();
    }

    // What this viewer could actually open: the chests of the room they are standing in, and
    // their own trunk. Sending every room's storage told every client what the whole valley had
    // looted, and shipping another farmer's trunk contents leaked their private bag; both are
    // also pure wire cost that grows with the world rather than with the session.
    private List<ContainerSnapshot> ContainerViews(PlayerSession viewer)
    {
        var views = new List<ContainerSnapshot>();
        var room = InteriorCatalog.Find(viewer.InteriorId);
        if (room is not null)
            foreach (var fixture in room.Fixtures)
            {
                if (fixture.ContainerId is null) continue;
                var data = state.Containers.TryGetValue(fixture.ContainerId, out var saved)
                    ? saved
                    : new ContainerData
                    {
                        Id = fixture.ContainerId,
                        CapacityKg = fixture.CapacityKg > 0 ? fixture.CapacityKg : 60f
                    };
                views.Add(ContainerView(data, fixture.Label, "chest", room.Id,
                    InteriorCatalog.FixtureX(room, fixture), InteriorCatalog.FixtureZ(room, fixture),
                    fixture.Radius));
            }
        var profile = ProfileOf(viewer.Name);
        var def = GameWorld.Vehicle(profile.Vehicle);
        if (def is not null && def.Capacity > 0)
        {
            var id = ContainerRules.TrunkId(profile.Name);
            var data = state.Containers.TryGetValue(id, out var saved)
                ? saved
                : new ContainerData { Id = id, OwnerName = profile.Name, CapacityKg = def.Capacity };
            views.Add(ContainerView(data, def.Name + " trunk", "trunk", string.Empty,
                viewer.TransportMounted ? viewer.X : profile.VehicleX,
                viewer.TransportMounted ? viewer.Z : profile.VehicleZ, 3f));
        }
        return views;
    }

    private static ContainerSnapshot ContainerView(ContainerData data, string label, string kind,
        string interiorId, float x, float z, float radius) => new()
    {
        id = data.Id, label = label, kind = kind, interiorId = interiorId, x = x, z = z, radius = radius,
        capacityKg = data.CapacityKg, weight = ContainerRules.Weight(data.Items),
        items = Slots(data.Items, null)
    };

    private static PlayerSnapshot PlayerView(PlayerSession session, ProfileData profile, long now,
        FarmData world, WorldTime time)
    {
        var step = Guide.Current(profile);
        var guideTarget = step is null ? null : Guide.Target(step, world, time);
        var slots = Slots(profile.Items, profile.Quality);
        var skills = profile.Skills
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new SkillSnapshot
            {
                id = pair.Key, level = ProfileRules.SkillLevel(profile, pair.Key), xp = pair.Value
            }).ToArray();
        var quests = new List<QuestSnapshot>();
        if (profile.Quests is not null)
            foreach (var pair in profile.Quests)
            {
                var def = QuestCatalog.Find(pair.Key);
                if (def is null || pair.Value is null) continue;
                quests.Add(new QuestSnapshot
                {
                    id = def.Id, title = def.Title,
                    giver = NpcCatalog.Find(def.GiverId)?.Name ?? def.GiverId,
                    status = pair.Value.Status,
                    progress = QuestRules.ProgressLabel(def, pair.Value),
                    objective = QuestRules.ObjectiveLine(def),
                    reward = QuestRules.RewardLabel(def),
                    ready = pair.Value.Status == QuestStatus.Active && QuestRules.IsComplete(def, pair.Value)
                });
            }
        var orderedQuests = quests
            .OrderBy(quest => quest.status == QuestStatus.Active ? (quest.ready ? 0 : 1) : 2)
            .ThenBy(quest => quest.title, StringComparer.Ordinal)
            .ToArray();
        return new PlayerSnapshot
        {
            id = session.Id, name = session.Name, x = session.X, z = session.Z, yaw = session.Yaw,
            hunger = profile.Hunger, thirst = profile.Thirst, fatigue = profile.Fatigue,
            hygiene = profile.Hygiene, bodyTemp = profile.BodyTemp, health = profile.Health,
            level = profile.Level, xp = profile.Xp, wanted = ProfileRules.WantedStars(profile, now),
            injury = profile.Injury, weight = ProfileRules.CarryWeight(profile),
            capacity = ProfileRules.Capacity(profile), tool = profile.Tool, weapon = profile.Weapon,
            armor = profile.Armor, outfit = profile.Outfit, mounted = session.TransportMounted,
            vehicle = profile.Vehicle ?? string.Empty, fuel = session.Fuel,
            vehicleHealth = session.VehicleHealth, pvp = profile.Pvp,
            interiorId = session.InteriorId ?? string.Empty,
            interiorName = InteriorCatalog.Find(session.InteriorId)?.Name ?? string.Empty,
            items = slots, skills = skills, quests = orderedQuests,
            emote = session.Emote ?? string.Empty, emoteAtUnixMs = session.EmoteAtUnixMs,
            // An expired waypoint is simply not published: clients keep no timer of their own
            // and no stale marker can outlive the rule.
            pingX = PingRules.Visible(session.PingAtUnixMs, now) ? session.PingX : 0f,
            pingZ = PingRules.Visible(session.PingAtUnixMs, now) ? session.PingZ : 0f,
            pingAtUnixMs = PingRules.Visible(session.PingAtUnixMs, now) ? session.PingAtUnixMs : 0,
            hurtAtUnixMs = session.HurtAtUnixMs, hurtBy = session.HurtBy, hurtAmount = session.HurtAmount,
            downedAtUnixMs = session.DownedAtUnixMs,
            guideStep = step?.Id ?? string.Empty,
            guideText = step?.Text ?? Guide.Finished,
            guideIndex = step is null ? Guide.Steps.Length : Array.IndexOf(Guide.Steps, step),
            guideCount = Guide.Steps.Length,
            hasGuideTarget = guideTarget.HasValue,
            guideX = guideTarget?.X ?? 0f,
            guideZ = guideTarget?.Z ?? 0f
        };
    }
}
