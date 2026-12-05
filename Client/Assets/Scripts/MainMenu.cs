using System;
using System.Collections;
using System.Text;
using StorybookFarm.Protocol;
using UnityEngine;
using UnityEngine.Networking;

namespace StorybookFarm.Client
{
    // What the title card says about the save. Pure, so EditMode tests can pin the wording and
    // the button rules without a server.
    public static class MenuText
    {
        public const string Title = "Storybook Farm";

        public static bool CanContinue(SaveSummary save) => save != null && save.started;

        public static string PrimaryLabel(SaveSummary save) => CanContinue(save) ? "Continue" : "Start farming";

        public static string Summary(SaveSummary save)
        {
            if (save == null) return "Looking for your farm...";
            if (!save.started) return "No farm yet. Your first action starts one, and every action after it is saved.";
            var farmers = save.farmers == null || save.farmers.Length == 0 ? "" :
                save.farmers.Length == 1 ? " · " + save.farmers[0] :
                save.farmers.Length == 2 ? " · " + save.farmers[0] + " and " + save.farmers[1] :
                " · " + save.farmers[0] + " and " + (save.farmers.Length - 1) + " others";
            var line = "Day " + save.day + " of " + (string.IsNullOrEmpty(save.season) ? "the year" : save.season) +
                       " · " + save.coins + " coins · " + save.plots + " beds" + farmers;
            return save.online > 0 ? line + "\n" + save.online + (save.online == 1 ? " farmer is" : " farmers are") + " in the valley now." : line;
        }

        // New game wipes a farm only after a second press, and only when nobody is connected.
        public static string NewGameLabel(SaveSummary save, bool armed) =>
            !CanContinue(save) ? "" : armed ? "Press again to start over" : "New game";

        public static string NewGameWarning(SaveSummary save) =>
            "A new farm replaces day " + save.day + ". The old one is copied to LocalData/Archive first.";
    }

    // The title menu. It owns no layout (FarmUi draws the card); it reads the save from the
    // server before anyone joins, decides which buttons the card offers, and runs New game and
    // Quit. Continue is the card's existing join, so a running farm is never changed by the menu.
    public sealed class MainMenu : MonoBehaviour
    {
        private const float RefreshSeconds = 3f;
        private const float ArmSeconds = 5f;
        private FarmSession session;
        private FarmUi ui;
        private SaveSummary save;
        private bool requesting;
        private float nextRefresh;
        private float armedUntil = -1f;
        private string notice;

        public static MainMenu Create(FarmSession session, FarmUi ui)
        {
            var menu = new GameObject("Main Menu").AddComponent<MainMenu>();
            menu.session = session;
            menu.ui = ui;
            ui.NewGameRequested += menu.NewGamePressed;
            ui.QuitRequested += Quit;
            return menu;
        }

        private bool Showing => session != null && !session.Connected && !session.Busy &&
                                (session.Phase == ConnectionPhase.Idle || session.Phase == ConnectionPhase.Unavailable ||
                                 session.Phase == ConnectionPhase.Full || session.Phase == ConnectionPhase.Unauthorized);

        private void Update()
        {
            if (!Showing) { armedUntil = -1f; return; }
            var armed = Time.unscaledTime < armedUntil;
            if (!armed && armedUntil > 0f) { armedUntil = -1f; notice = null; }
            ui.SetMenu(notice ?? MenuText.Summary(save), MenuText.PrimaryLabel(save),
                MenuText.NewGameLabel(save, armed), session.Phase == ConnectionPhase.Idle);
            if (!requesting && Time.unscaledTime >= nextRefresh) StartCoroutine(Refresh());
        }

        private IEnumerator Refresh()
        {
            requesting = true;
            using (var request = Request("/api/save", "GET", null))
            {
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success)
                    save = Parse(request.downloadHandler.text) ?? save;
                // An old server without the route still lets the card join it; the menu simply
                // offers the plain join until it learns about a save.
                else if (request.responseCode == 404) save = null;
            }
            nextRefresh = Time.unscaledTime + RefreshSeconds;
            requesting = false;
        }

        private void NewGamePressed()
        {
            if (requesting || !Showing || !MenuText.CanContinue(save)) return;
            if (save.online > 0)
            {
                notice = "Someone is still in the valley. A new farm can start once everyone has left.";
                armedUntil = Time.unscaledTime + ArmSeconds;
                return;
            }
            if (Time.unscaledTime >= armedUntil)
            {
                armedUntil = Time.unscaledTime + ArmSeconds;
                notice = MenuText.NewGameWarning(save);
                return;
            }
            armedUntil = -1f;
            StartCoroutine(StartNewFarm());
        }

        private IEnumerator StartNewFarm()
        {
            requesting = true;
            notice = "Clearing a new patch of valley...";
            var body = JsonUtility.ToJson(new NewFarmRequest { confirm = NewFarmRequest.Phrase });
            bool started = false;
            using (var request = Request("/api/new-farm", "POST", body))
            {
                yield return request.SendWebRequest();
                if (request.result == UnityWebRequest.Result.Success)
                {
                    save = Parse(request.downloadHandler.text);
                    started = true;
                    notice = null;
                }
                else notice = ErrorText(request.downloadHandler?.text) ??
                              "The new farm did not start. Your current farm is unchanged.";
            }
            requesting = false;
            nextRefresh = Time.unscaledTime + RefreshSeconds;
            if (started) session.Connect(ui.MenuUrl, ui.MenuName);
        }

        private UnityWebRequest Request(string route, string method, string json)
        {
            var url = (ui.MenuUrl ?? "").Trim().TrimEnd('/');
            var request = new UnityWebRequest(url + route, method) { downloadHandler = new DownloadHandlerBuffer(), timeout = 4 };
            if (json != null)
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.SetRequestHeader("Content-Type", "application/json");
            }
            return request;
        }

        private static SaveSummary Parse(string json)
        {
            try { return string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<SaveSummary>(json); }
            catch (ArgumentException) { return null; }
        }

        private static string ErrorText(string json)
        {
            try { return string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<ErrorReply>(json)?.message; }
            catch (ArgumentException) { return null; }
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
