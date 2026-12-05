using System;
using System.Globalization;
using System.Linq;
using System.Collections;
using System.Text;
using StorybookFarm.Protocol;
using UnityEngine;
using UnityEngine.Networking;

namespace StorybookFarm.Client
{
    // One coroutine owns the wire. Moves, refreshes and economic actions never overlap.
    // Losing the session (auth failure, transport death, server prune) does not dump the player
    // onto the connect card: a finite, spaced re-join loop runs first and only gives up into the
    // manual card when its budget is spent.
    public sealed class FarmSession : MonoBehaviour
    {
        private const double SendInterval = 0.1;
        private const int TimeoutSeconds = 5;
        // Six tries with 1/2/4/8/15/15 s gaps: ~45 s of patience before the manual card takes
        // over. Long enough to outlive a server restart and the same-name reclaim window.
        private const int ReconnectAttemptsMax = 6;
        private const float ReconnectGapMax = 15f;

        public readonly SnapshotStore Store = new SnapshotStore();
        public readonly ServerClock Clock = new ServerClock();
        public event Action<bool, double> SnapshotReceived;
        public event Action<FarmAction, ActionReply, FarmSnapshot> ActionResolved;
        public bool Connected { get; private set; }
        public ConnectionPhase Phase { get; private set; } = ConnectionPhase.Idle;
        public bool Busy { get; private set; }
        public bool ActionPending => pendingAction != null || actionInFlight;
        public string Status { get; private set; } = "Connecting to the farm...";
        // Client-side toast (e.g. "walk closer"); the next server reply overwrites it.
        public void Hint(string message) { Status = message; }
        public string PlayerId { get; private set; }
        public string Endpoint { get; private set; } = "http://127.0.0.1:5274";
        public string FarmerName { get; private set; } = "Farmer";

        // Ownership of the name, not just a display name: the valley refuses a name another
        // install has claimed. The secret is generated once per machine and stays in PlayerPrefs,
        // so it survives reconnects and reinstalls of the game data but never travels as a token.
        private const string ClaimKey = "StorybookFarm.Claim";
        private static string claim;
        private static string ClaimSecret
        {
            get
            {
                if (string.IsNullOrEmpty(claim))
                {
                    claim = PlayerPrefs.GetString(ClaimKey, string.Empty);
                    if (string.IsNullOrEmpty(claim))
                    {
                        claim = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
                        PlayerPrefs.SetString(ClaimKey, claim);
                        PlayerPrefs.Save();
                    }
                }
                return claim;
            }
        }

        // Auto-reconnect applies to a session that was established at least once. A fresh
        // Connect that fails surfaces the manual card with the phase-specific explanation,
        // because a mistyped URL should never spin in a retry loop.
        private bool retryOnFailure;

        public Vector2 InputAxes { get; set; }
        private string token;
        private double nextSend;
        private UnityWebRequest currentRequest;
        private FarmAction pendingAction;
        private bool actionInFlight;
        private bool paused;
        private bool uncertain;
        private bool reconnectRunning;
        // True when a pause cut a first join short. Unity also sends OnApplicationPause(false) at
        // boot, which must not join anything: the title menu decides when a farm is joined.
        private bool resumeJoin;

        public void Connect(string endpoint, string name)
        {
            if (Busy || Connected)
            {
                Debug.LogWarning("[StorybookFarm.Session] connect refused (busy or wired): name=" + name);
                return;
            }
            if (!Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != "http" && uri.Scheme != "https") || !string.IsNullOrEmpty(uri.UserInfo))
            { Status = "Use an http:// or https:// server URL without credentials."; return; }
            Endpoint = endpoint.Trim().TrimEnd('/');
            FarmerName = string.IsNullOrWhiteSpace(name) ? "Farmer" : name.Trim();
            token = null; PlayerId = null; Store.Reset();
            retryOnFailure = false;
            Status = "Connecting to the farm..."; Phase = ConnectionPhase.Connecting;
            StartCoroutine(Join());
        }

        private void Update()
        {
            if (!Connected || Busy || paused || Time.realtimeSinceStartupAsDouble < nextSend) return;
            if (pendingAction != null)
            {
                var action = pendingAction; pendingAction = null;
                StartCoroutine(SendAction(action));
            }
            else StartCoroutine(Move()); // Including zero axes: presence and crop-growth heartbeat.
        }

        // Every world interaction (gather, craft, trade, fight, drive) travels the same wire as
        // a farm action, so one command is in flight at a time and the server stays authoritative.
        public bool QueueCommand(FarmAction action)
        {
            if (!Connected || paused || ActionPending || action == null) return false;
            pendingAction = action;
            return true;
        }

        private UnityWebRequest Request(string route, string method, string json = null, string bearer = null)
        {
            var request = new UnityWebRequest(Endpoint + route, method);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = TimeoutSeconds;
            if (json != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            if (!string.IsNullOrEmpty(bearer)) request.SetRequestHeader("Authorization", "Bearer " + bearer);
            return request;
        }

        private JoinRequest JoinPayload =>
            new JoinRequest
            {
                name = FarmerName, contentHash = ClientContent.Hash, claim = ClaimSecret,
                // Take the authored valley once and fill it back into every snapshot, instead of
                // being sent the labels, dialogue and room geometry ten times a second.
                wantsCatalog = true
            };

        private IEnumerator Join()
        {
            // State-machine guard: Unity fires a stray OnApplicationPause(false) during early
            // boot, and the resume branch used to start a second concurrent join on top of the
            // welcome join. Both carried the same name with no token yet, so the slower one was
            // refused by the server with 409 "that name is already playing" against the
            // faster one's live session — and because the faster one had adopted first, the
            // refusal escalated into a reconnect storm against the client's own world seat.
            // One join at a time: an in-flight join (Busy), a wired session (token/Connected)
            // or an active reconnect loop all block a new one here.
            if (Busy || Connected || reconnectRunning || token != null)
            {
                Debug.LogWarning("[StorybookFarm.Session] join suppressed: a session is already wired or joining (busy=" +
                    Busy + " connected=" + Connected + " reconnecting=" + reconnectRunning + " token=" + (token != null) + ")");
                yield break;
            }
            Busy = true;
            Status = "Connecting to the farm...";
            double sent = Time.realtimeSinceStartupAsDouble;
            // Resolve the server's content set first, so the join can prove which packs this
            // client is running. A missing or failed endpoint simply means the built-in lists.
            if (!ClientContent.Loaded) yield return LoadContent();
            if (!ClientContent.Loaded)
                Debug.Log("[StorybookFarm.Content] content endpoint unavailable; joining with the built-in catalog.");
            using (var request = Request("/api/join", "POST", JsonUtility.ToJson(JoinPayload)))
            {
                currentRequest = request; yield return request.SendWebRequest(); currentRequest = null;
                if (Succeeded(request))
                {
                    JoinReply reply = Decode<JoinReply>(request.downloadHandler.text);
                    if (reply == null || string.IsNullOrEmpty(reply.token) || string.IsNullOrEmpty(reply.playerId))
                        Fail("Invalid join response.");
                    else if (Adopt(reply, sent))
                    {
                        Connected = true; Phase = ConnectionPhase.Connected;
                        Status = uncertain ? "Reconnected. Check inventory: the last action may have completed." : "Connected · Welcome to the farm";
                        uncertain = false;
                    }
                }
            }
            Busy = false; nextSend = Time.realtimeSinceStartupAsDouble + SendInterval;
        }

        // A single re-join attempt. The server reclaims a same-name stale slot after its quiet
        // window, so a network-lost client converges even though the valley may count it full.
        private IEnumerator Rejoin()
        {
            Busy = true;
            double sent = Time.realtimeSinceStartupAsDouble;
            using (var request = Request("/api/join", "POST", JsonUtility.ToJson(JoinPayload)))
            {
                currentRequest = request; yield return request.SendWebRequest(); currentRequest = null;
                if (Succeeded(request))
                {
                    JoinReply reply = Decode<JoinReply>(request.downloadHandler.text);
                    if (reply == null || string.IsNullOrEmpty(reply.token) || string.IsNullOrEmpty(reply.playerId))
                        Status = "Reconnect reply was invalid.";
                    else if (Adopt(reply, sent))
                    {
                        Connected = true; Phase = ConnectionPhase.Connected;
                        Status = uncertain ? "Reconnected. Check inventory: the last action may have completed." : "Connected · Back in the valley";
                        uncertain = false;
                        Busy = false;
                        yield break;
                    }
                }
            }
            Busy = false;
        }

        private void Lost(string message) { Connected = false; InputAxes = Vector2.zero; pendingAction = null; Status = message; }

        private void BeginReconnect(string initialMessage)
        {
            Lost(initialMessage);
            if (!retryOnFailure || reconnectRunning) return;
            reconnectRunning = true;
            Phase = ConnectionPhase.Reconnecting;
            token = null;
            StartCoroutine(ReconnectLoop());
        }

        private IEnumerator ReconnectLoop()
        {
            for (var attempt = 1; attempt <= ReconnectAttemptsMax; attempt++)
            {
                var gap = Mathf.Min(Mathf.Pow(2f, attempt - 1), ReconnectGapMax);
                Status = "Reconnecting… attempt " + attempt + " of " + ReconnectAttemptsMax;
                yield return new WaitForSeconds(gap);
                if (paused) { reconnectRunning = false; Phase = ConnectionPhase.Paused; yield break; }
                yield return Rejoin();
                if (Connected) { reconnectRunning = false; retryOnFailure = true; yield break; }
            }
            reconnectRunning = false;
            retryOnFailure = false;
            Phase = ConnectionPhase.Unauthorized;
            Status = "Could not reconnect after " + ReconnectAttemptsMax + " attempts. Tap Connect to try again.";
        }

        // Content is fetched once per process and cached by hash; the request itself is best
        // effort because the built-in catalog keeps the game playable against an older server.
        private IEnumerator LoadContent()
        {
            using (var request = Request("/api/content", "GET"))
            {
                currentRequest = request;
                yield return request.SendWebRequest();
                currentRequest = null;
                if (request.result == UnityWebRequest.Result.Success)
                    ClientContent.Apply(request.downloadHandler.text);
            }
        }

        private IEnumerator Move()
        {
            Busy = true;
            double sent = Time.realtimeSinceStartupAsDouble;
            double retryDelay = SendInterval;
            using (var request = Request("/api/move", "POST", ClientWire.MoveJson(InputAxes), token))
            {
                currentRequest = request; yield return request.SendWebRequest(); currentRequest = null;
                if (request.result == UnityWebRequest.Result.Success)
                    Accept(Decode<FarmSnapshot>(request.downloadHandler.text), sent, false);
                else if (HandleTransientResponse(request)) retryDelay = Math.Max(retryDelay, RetryDelaySeconds(request));
                else Succeeded(request);
            }
            Busy = false; nextSend = Math.Max(sent + retryDelay, Time.realtimeSinceStartupAsDouble);
        }

        private IEnumerator SendAction(FarmAction action)
        {
            Busy = true; actionInFlight = true;
            double sent = Time.realtimeSinceStartupAsDouble;
            using (var request = Request("/api/action", "POST", JsonUtility.ToJson(action), token))
            {
                currentRequest = request; yield return request.SendWebRequest(); currentRequest = null;
                if (request.result == UnityWebRequest.Result.Success)
                {
                    var reply = Decode<ActionReply>(request.downloadHandler.text);
                    if (reply == null) Fail("Invalid action response. Reconnect to check inventory.");
                    else
                    {
                        var before = Store.Current;
                        if (Accept(reply.farm, sent, false))
                        {
                            Status = string.IsNullOrEmpty(reply.message) ? (reply.ok ? "Done!" : "Action not available.") : reply.message;
                            ActionResolved?.Invoke(action, reply, before);
                        }
                    }
                }
                else if (request.responseCode == 400)
                {
                    // A rejected command is not a broken connection: the server explains why and
                    // the session stays up so the player can simply try something else.
                    Status = Decode<ErrorReply>(request.downloadHandler?.text)?.message ?? "That action is not possible.";
                }
                else if (request.responseCode == 409)
                {
                    // A refused game rule is a valid reply (HTTP 200, ok=false above); a 409 on
                    // the action wire means the session itself was refused by the world.
                    Lost(Decode<ErrorReply>(request.downloadHandler?.text)?.message ?? "The valley refused the session.");
                    BeginReconnect("Rejoining after the valley refused the last action…");
                }
                else if (request.responseCode == 503 || request.responseCode == 429)
                {
                    // The save or the limiter bounced the command without touching the world;
                    // the session itself is healthy, so switching to reconnecting would merely
                    // punish a transient fault. Surface the reason; the next action retries.
                    Status = Decode<ErrorReply>(request.downloadHandler?.text)?.message ?? "Slow down and try again shortly.";
                }
                else Succeeded(request);
            }
            actionInFlight = false; Busy = false; nextSend = Time.realtimeSinceStartupAsDouble;
        }

        private IEnumerator Refresh()
        {
            Busy = true;
            Status = "Resuming connection...";
            while (!paused && !string.IsNullOrEmpty(token))
            {
                double sent = Time.realtimeSinceStartupAsDouble;
                var retryTransient = false;
                var retryDelay = 1f;
                using (var request = Request("/api/farm", "GET", null, token))
                {
                    currentRequest = request; yield return request.SendWebRequest(); currentRequest = null;
                    var snapshot = request.result == UnityWebRequest.Result.Success
                        ? Decode<FarmSnapshot>(request.downloadHandler.text)
                        : null;
                    // A resume can meet the same rewound world a rejoin can; rebase here too or the
                    // gate refuses the reply and the refresh loop exits with the client unwired.
                    if (snapshot != null && Store.NeedsRebase(snapshot.revision))
                    {
                        Debug.Log("[StorybookFarm.Session] resume met a world that moved back (revision " +
                            snapshot.revision + " after " + Store.Current.revision + "); rebasing the snapshot gate");
                        Store.Reset();
                    }
                    if (request.result == UnityWebRequest.Result.Success && Accept(snapshot, sent, true))
                    {
                        Connected = true; Phase = ConnectionPhase.Connected;
                        Status = uncertain ? "Resumed. Check inventory: the last action may have completed." : "Connected · Welcome back";
                        uncertain = false;
                        Busy = false; nextSend = Time.realtimeSinceStartupAsDouble;
                        yield break;
                    }
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        retryTransient = HandleTransientResponse(request);
                        if (retryTransient) retryDelay = (float)RetryDelaySeconds(request);
                        else Succeeded(request);
                    }
                }
                if (!retryTransient) break;
                yield return new WaitForSeconds(retryDelay);
            }
            Busy = false; nextSend = Time.realtimeSinceStartupAsDouble;
        }

        private bool HandleTransientResponse(UnityWebRequest request)
        {
            if (request.responseCode != 429 && request.responseCode != 503) return false;
            Status = Decode<ErrorReply>(request.downloadHandler?.text)?.message ??
                     "The valley is busy. Your connection is still active; retrying shortly.";
            return true;
        }

        private static double RetryDelaySeconds(UnityWebRequest request)
        {
            var header = request.GetResponseHeader("Retry-After");
            if (!double.TryParse(header, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) ||
                !double.IsFinite(seconds)) return 1;
            return Math.Max(SendInterval, Math.Min(30, seconds));
        }

        private bool Accept(FarmSnapshot farm, double sent, bool initial)
        {
            if (farm?.players == null || farm.plots == null) { Fail("Invalid farm response. Please reconnect."); return false; }
            if (!Store.Apply(farm, PlayerId)) return false;
            if (Store.LocalPlayer == null)
            {
                // QA tour diagnostics: name why the accepted snapshot failed to carry this
                // player, so reconnect storms can be traced without a debugger attached.
                var ids = string.Join(",", (farm.players ?? new PlayerSnapshot[0]).Select(p => p.id + "/" + p.name));
                Debug.LogWarning("[StorybookFarm.Session] snapshot without local player: local=" + PlayerId +
                    " players=[" + ids + "]");
                token = null;
                BeginReconnect("Your session is no longer in this farm. Rejoining…");
                return false;
            }
            Clock.Observe(farm.serverUnixMs, sent, Time.realtimeSinceStartupAsDouble);
            SnapshotReceived?.Invoke(initial, sent);
            return true;
        }

        private bool Adopt(JoinReply reply, double sent)
        {
            token = reply.token; PlayerId = reply.playerId;
            // QA diagnostics: joins never logged their success, which hid double-join races
            // behind one-sided 409 refusals. Every adoption now names itself.
            Debug.Log("[StorybookFarm.Session] joined as " + FarmerName + " (player " + PlayerId + ")");
            // Take the catalogue before the first snapshot is applied: from here on the server
            // sends state only, and this is what fills the labels and rooms back in.
            Store.Catalog.Take(reply.catalog);
            // A rejoin may land on a world that was rewound while this client was away (fresh
            // save after a restart, or the backup a corrupt save recovered from). Without this
            // rebase the stale-revision gate refuses every snapshot the new world can send, and
            // the reconnect loop burns its whole budget against a healthy server.
            if (reply.farm != null && Store.NeedsRebase(reply.farm.revision))
            {
                Debug.Log("[StorybookFarm.Session] joined a world that moved back (revision " +
                    reply.farm.revision + " after " + Store.Current.revision + "); rebasing the snapshot gate");
                Store.Reset();
            }
            if (Accept(reply.farm, sent, true))
            {
                retryOnFailure = true; // The session is real: from now on failures auto-recover.
                return true;
            }
            return false;
        }

        private bool Succeeded(UnityWebRequest request)
        {
            if (request.result == UnityWebRequest.Result.Success) return true;
            string detail = Decode<ErrorReply>(request.downloadHandler?.text)?.message;
            if (request.responseCode == 401) token = null;
            // A rejoin attempt inside the reconnect loop fails quietly; the loop reports every
            // attempt and keeps going until its budget runs out.
            if (reconnectRunning)
            {
                Debug.LogWarning("[StorybookFarm.Session] rejoin attempt refused: HTTP " + request.responseCode +
                    " " + (detail ?? "(no detail)"));
                return false;
            }
            if (retryOnFailure)
            {
                // QA diagnostics: every silent wire drop names its transport reason here,
                // so reconnect storms can be root-caused from the player log alone.
                Debug.LogWarning("[StorybookFarm.Session] wire dropped: result=" + request.result +
                    " HTTP " + request.responseCode + " " + (detail ?? "(no detail)"));
                BeginReconnect(detail ?? "Lost the valley. Rejoining…");
                return false;
            }
            // First contact never established: the manual card carries the specific reason.
            switch (request.responseCode)
            {
                case 409: Fail(detail ?? "This farm is full. Try again shortly.", ConnectionPhase.Full); break;
                case 401: Fail(detail ?? "Session expired. Connect again.", ConnectionPhase.Unauthorized); break;
                default: Fail(detail ?? "Cannot reach the server. Check the URL and use Connect."); break;
            }
            return false;
        }

        private static T Decode<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JsonUtility.FromJson<T>(json); }
            catch (ArgumentException) { return null; }
        }

        private void Fail(string message, ConnectionPhase phase = ConnectionPhase.Unavailable)
        {
            Lost(message);
            Phase = phase;
        }

        public void Disconnect()
        {
            string leavingToken = token;
            CancelWire(); token = null; PlayerId = null; Store.Reset();
            retryOnFailure = false;          // The player chose to leave: no auto-recovery.
            Fail("Your farm is saved. Continue when you are ready.", ConnectionPhase.Idle);
            if (!string.IsNullOrEmpty(leavingToken)) StartCoroutine(Leave(leavingToken));
        }

        private IEnumerator Leave(string leavingToken)
        {
            Busy = true;
            using (var request = Request("/api/leave", "POST", "{}", leavingToken))
            { currentRequest = request; yield return request.SendWebRequest(); currentRequest = null; }
            Busy = false;
        }

        private void OnApplicationPause(bool value)
        {
            paused = value;
            if (value) resumeJoin = string.IsNullOrEmpty(token) && (Busy || Phase == ConnectionPhase.Connecting);
            // QA diagnostics: boot/focus pause pairs are the only state line that owns the wire
            // outside Connect, so every pause transition names itself here.
            Debug.LogWarning("[StorybookFarm.Session] application pause=" + value +
                " connected=" + Connected + " token=" + (token != null));
            if (value)
            {
                CancelWire(); Connected = false; Phase = ConnectionPhase.Paused; InputAxes = Vector2.zero;
                Status = "Paused. Connection will refresh on return.";
            }
            else if (!string.IsNullOrEmpty(token))
            {
                Phase = ConnectionPhase.Connecting;
                StartCoroutine(Refresh());
            }
            else if (!resumeJoin)
            {
                Debug.Log("[StorybookFarm.Session] resume with no join to restore; the menu stays in charge");
                if (Phase == ConnectionPhase.Paused) Phase = ConnectionPhase.Idle;
            }
            else
            {
                resumeJoin = false;
                // A pause mid-join killed that attempt; restart cleanly rather than resuming a
                // half-wired connect. The Join() guard refuses a second join while the welcome
                // join is still in flight, so a duplicated resume cannot double-join the world.
                if (Busy)
                {
                    Debug.LogWarning("[StorybookFarm.Session] resume ignored: a join is already in flight");
                    return;
                }
                Phase = ConnectionPhase.Connecting;
                StartCoroutine(Join());
            }
        }

        private void CancelWire()
        {
            if (actionInFlight) uncertain = true;
            StopAllCoroutines();
            currentRequest?.Abort(); currentRequest?.Dispose(); currentRequest = null;
            reconnectRunning = false;
            pendingAction = null; actionInFlight = false; Busy = false;
        }
        private void OnDestroy() { CancelWire(); token = null; }
    }
}
