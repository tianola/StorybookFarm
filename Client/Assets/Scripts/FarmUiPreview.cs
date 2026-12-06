using System;
using System.Collections;
using System.IO;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client
{
    // Opt-in layout review: `StorybookFarm.exe -uiPreview <folder>` walks the contextual cards with
    // sample data once the player has joined, and saves one screenshot per card. It sends nothing
    // to the server and is inert without the flag.
    public sealed partial class FarmUi
    {
        public static FarmUi Current { get; private set; }
        private bool previewHold, previewCall;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartPreview()
        {
            var args = Environment.GetCommandLineArgs();
            var at = Array.IndexOf(args, "-uiPreview");
            if (at < 0 || at + 1 >= args.Length) return;
            var host = new GameObject("UI preview").AddComponent<PreviewRunner>();
            host.Folder = args[at + 1];
        }

        private sealed class PreviewRunner : MonoBehaviour
        {
            public string Folder;
            private IEnumerator Start()
            {
                Directory.CreateDirectory(Folder);
                DontDestroyOnLoad(gameObject);
                // Join without a click so the preview needs no visible window: the shots come from the
                // engine itself, so every window size can be reviewed.
                float waited = 0f;
                while (Current == null || !Current.HudShowing)
                {
                    waited += Time.unscaledDeltaTime;
                    if (waited > 8f && Current != null && Current.ConnectRequested != null)
                    {
                        Current.ConnectRequested("Hudqa", Current.MenuUrl);
                        waited = -30f;
                    }
                    yield return null;
                }
                yield return new WaitForSecondsRealtime(3f);
                var ui = Current;
                ui.previewHold = true;
                var names = new[] { "hud", "shop", "market", "craft", "npc", "container", "trade", "journal", "map", "property" };
                foreach (var name in names)
                {
                    ui.PreviewOpen(name);
                    yield return new WaitForSecondsRealtime(.6f);
                    ScreenCapture.CaptureScreenshot(Path.Combine(Folder, name + ".png"));
                    yield return new WaitForSecondsRealtime(.8f);
                }
                ui.previewHold = false;
                File.WriteAllText(Path.Combine(Folder, "done.txt"), "ok");
                Application.Quit();
            }
        }

        private bool HudShowing => safeRoot != null && safeRoot.gameObject.activeInHierarchy && lastPhase == ConnectionPhase.Connected;

        private void PreviewOpen(string name)
        {
            ToggleCraft(false); ToggleShop(false); ToggleBag(false); HideNpc(); HideContainer(); CloseTrade(); ToggleMap(false); ToggleProperty(false);
            var items = new[]
            {
                new ItemSlot { item = "wood", name = "Oak wood", count = 12 }, new ItemSlot { item = "fiber", name = "Wild fiber", count = 5 },
                new ItemSlot { item = "stone", name = "River stone", count = 8 }, new ItemSlot { item = "egg", name = "Hen egg", count = 3 },
                new ItemSlot { item = "honey", name = "Wildflower honey", count = 2 }, new ItemSlot { item = "milk", name = "Fresh milk", count = 1 }
            };
            previewCall = true;
            switch (name)
            {
                case "shop": ToggleShop(true); break;
                case "market": ToggleMarket(true); break;
                case "craft": OpenCraft(); break;
                case "npc":
                    ShowNpc(new NpcSnapshot
                    {
                        name = "Mara Finch", role = "Baker", activity = "Kneading dough", place = "Willowbrook Village",
                        greeting = "Morning! The oven is warm and the village is hungry.", hasQuest = true, questId = "q1",
                        questTitle = "Flour for the Festival", questSummary = "Bring me wheat from your beds and I will bake for the whole village.",
                        questObjective = "Harvest 5 wheat", questReward = "40 coins and a loaf"
                    }, new PlayerSnapshot { quests = new QuestSnapshot[0] });
                    break;
                case "container":
                    var box = new ContainerSnapshot { id = "c1", label = "Cottage chest", weight = 14f, capacityKg = 60f, items = items };
                    ShowContainer(box);
                    RefreshContainer(new FarmSnapshot { containers = new[] { box } },
                        new PlayerSnapshot { items = items, weight = 31f, capacity = 80f });
                    break;
                case "trade":
                    var me = new PlayerSnapshot { name = "Hudqa", items = items };
                    var them = new PlayerSnapshot { name = "Rowan", items = items };
                    ShowTrade("Rowan", me, them);
                    break;
                case "journal":
                    journalPages[0] = "Oak wood x12  ·  Wild fiber x5  ·  River stone x8";
                    journalPages[1] = "Farming 3  ·  Foraging 2  ·  Crafting 1";
                    journalPages[2] = "Quests\n- Flour for the Festival: 2/5 wheat";
                    ShowJournalTab(0); ToggleBag(true); break;
                case "map": ToggleMap(true); break;
                case "property": ToggleProperty(true); break;
            }
            previewCall = false;
        }
    }
}
