using System.Collections.Generic;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client
{
    // Coarse connection state driving every UI affordance. FarmSession owns transitions.
    public enum ConnectionPhase { Idle, Connecting, Connected, Reconnecting, Paused, Unauthorized, Full, Unavailable }

    // One thing the player can do right now. The primary action is triggered by E / the big
    // button; the rest fill the context row.
    public sealed class FocusAction
    {
        public string action;
        public string label;
        public string item;
        public string recipe;
        public string target;
        public string vehicle;
        public string questId;
        public string npcId;
        public string interiorId;
        public string containerId;
        public int nodeId = -1;
        public int enemyId = -1;
        public int animalId = -1;
        public int plotId = -1;
        public float plotX, plotZ;
        public int amount;
        public float precision = -1f;

        public FarmAction ToCommand() => new FarmAction
        {
            commandId = System.Guid.NewGuid().ToString(),
            action = action, item = item, recipe = recipe, target = target, vehicle = vehicle,
            questId = questId, nodeId = nodeId, enemyId = enemyId, animalId = animalId, plotId = plotId,
            interiorId = interiorId, containerId = containerId, amount = amount, precision = precision,
            plotX = plotX, plotZ = plotZ
        };
    }

    // Everything in reach, nearest first. A plot keeps its farm semantics (plant/water/harvest);
    // wilderness nodes, enemies and town fixtures each contribute their own actions.
    public sealed class FarmFocus
    {
        public string title;
        public string stage;
        public int plotId = -1;
        public bool isMarket;
        public readonly List<FocusAction> actions = new List<FocusAction>();
        public FocusAction Primary => actions.Count > 0 ? actions[0] : null;
    }

    public sealed class PoiInfo
    {
        public string id;
        public string label;
        public float x;
        public float z;
        public float radius;
    }

    public static class WorldPoints
    {
        public static readonly PoiInfo[] All =
        {
            Poi("bed", "Cottage bed", -7f, 4.2f, 3.4f),
            Poi("well", "Village well", 0f, 30f, 3.2f),
            Poi("market", "Market stall", 6f, -3f, 3f),
            Poi("workbench", "Homestead workbench", -5f, 2f, 3.2f),
            Poi("forge", "City forge", 62f, -58f, 3.4f),
            Poi("office", "City office tower", 60f, -57f, 3.6f),
            Poi("gas", "Gas station", 53f, -55f, 3.4f),
            Poi("dealer", "Vehicle dealership", 68f, -60f, 3.6f),
            Poi("police", "Police station", 52f, -60f, 3.4f)
        };

        private static PoiInfo Poi(string id, string label, float x, float z, float radius) =>
            new PoiInfo { id = id, label = label, x = x, z = z, radius = radius };

        public static PoiInfo Get(string id)
        {
            foreach (var poi in All) if (poi.id == id) return poi;
            return null;
        }
    }

    public sealed class RecipeView
    {
        public string id;
        public string name;
        public string cost;
        public string station;
    }

    public static class ClientCatalog
    {
        public static readonly RecipeView[] Recipes =
        {
            Recipe("axe", "Wood axe", "2 timber + 3 stone", "hand"),
            Recipe("pickaxe", "Iron pickaxe", "2 timber + 4 stone", "hand"),
            Recipe("rod", "Fishing rod", "2 timber + 2 fiber", "hand"),
            Recipe("bandage", "Linen bandages", "3 fiber", "hand"),
            Recipe("bread", "Baked bread", "2 produce", "hand"),
            Recipe("stew", "Hearth stew", "2 produce + mushroom + fish", "hand"),
            Recipe("bow", "Hunting bow", "4 timber + 4 fiber", "workbench"),
            Recipe("leatherVest", "Explorer vest", "3 hide + 3 fiber", "workbench"),
            Recipe("shield", "Heraldic shield", "4 timber + 2 iron", "workbench"),
            Recipe("hoe", "Garden hoe", "3 timber + 1 iron", "workbench"),
            Recipe("sword", "Longsword", "3 iron + 1 timber", "forge"),
            Recipe("greatsword", "Greatsword", "6 iron + 1 hide", "forge"),
            Recipe("plateArmor", "Knight plate", "7 iron + 2 hide", "forge"),
            Recipe("engine", "Rebuilt engine", "5 iron + 2 crystal", "forge"),
            Recipe("tires", "All-terrain tires", "3 hide + 1 iron", "workbench"),
            Recipe("splint", "Wooden splint", "2 timber + 1 fiber", "hand"),
            Recipe("antibiotic", "Herbal antibiotic", "3 mushroom + 1 crystal", "workbench"),
            Recipe("grilledFish", "Grilled fish", "1 fish + 1 timber", "hand"),
            Recipe("tea", "Herbal tea", "3 berries", "hand")
        };

        public static readonly string[][] Shop =
        {
            new[] { "axe", "Wood axe", "25" },
            new[] { "pickaxe", "Iron pickaxe", "28" },
            new[] { "rod", "Fishing rod", "18" },
            new[] { "bread", "Baked bread", "10" },
            new[] { "bandage", "Linen bandage", "5" },
            new[] { "tea", "Herbal tea", "6" }
        };

        private static RecipeView Recipe(string id, string name, string cost, string station) =>
            new RecipeView { id = id, name = name, cost = cost, station = station };
    }

    public static class FocusResolver
    {
        // These match the server's authoritative interaction radii.
        private const float GatherRadius = 3.2f;
        private const float EnemyRadius = 4.5f;
        private const float CoaxRadius = 2.4f;
        // Wildlife is offered a little beyond touching distance, so the prompt is already there
        // while the animal is closing the last step towards a player who stopped.
        private const float WildlifeNotice = 5f;

        public static FarmFocus Resolve(FarmSnapshot farm, Vector2 position, bool connected,
            string interiorId = null, string selfName = null)
        {
            if (!connected || farm == null) return null;
            if (!string.IsNullOrEmpty(interiorId)) return ResolveIndoor(farm, position, interiorId, selfName);
            FarmFocus best = null;
            var bestSlack = float.MaxValue;

            var plot = FarmRules.SelectPlot(farm, position);
            if (plot != null)
            {
                var action = FarmRules.ContextAction(farm, position, true);
                best = new FarmFocus
                {
                    // The soil is the reason one bed is worth working before another, so the card
                    // says what the ground is like rather than making the player guess.
                    title = "Bed " + (plot.id + 1) + " (" + plot.stage +
                            (string.IsNullOrEmpty(plot.soil) ? "" : " · " + plot.soil + " soil " + plot.richness) + ")",
                    stage = plot.stage, plotId = plot.id
                };
                if (action != null) best.actions.Add(new FocusAction
                {
                    action = action, label = Capitalise(action), plotId = plot.id
                });
                bestSlack = Distance(position, plot.x, plot.z) - FarmRules.PlotRadius;
            }

            var market = WorldPoints.Get("market");
            var marketSlack = Distance(position, market.x, market.z) - market.radius;
            if (marketSlack <= 0 && marketSlack < bestSlack)
            {
                var focus = new FarmFocus { title = market.label, stage = "market", isMarket = true };
                if (farm.harvest > 0)
                    focus.actions.Add(new FocusAction
                    {
                        action = "sell",
                        // What the stall will actually pay, quality bonus included.
                        label = farm.harvestValue > 0
                            ? "Sell harvest (" + farm.harvestValue + ")"
                            : "Sell harvest"
                    });
                if (farm.coins >= FarmRules.SeedCost)
                    focus.actions.Add(new FocusAction { action = "buySeeds", label = "Buy seed (3)" });
                focus.actions.Add(new FocusAction { action = "sellAll", label = "Sell goods" });
                focus.actions.Add(new FocusAction { action = "rob", label = "Rob stall" });
                best = focus;
                bestSlack = marketSlack;
            }

            if (farm.nodes != null)
                foreach (var node in farm.nodes)
                {
                    if (!node.ready) continue;
                    var slack = Distance(position, node.x, node.z) - GatherRadius;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus
                    {
                        title = string.IsNullOrEmpty(node.label) ? node.kind : node.label,
                        stage = node.kind, plotId = -1
                    };
                    focus.actions.Add(new FocusAction
                    {
                        action = "gather", label = "Gather " + node.kind, nodeId = node.id
                    });
                    best = focus; bestSlack = slack;
                }

            if (farm.wildlife != null)
                foreach (var animal in farm.wildlife)
                {
                    var distance = Distance(position, animal.x, animal.z);
                    var slack = distance - WildlifeNotice;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus { title = animal.name, stage = animal.kind, plotId = -1 };
                    if (animal.startled) focus.title = animal.name + " (keeping its distance)";
                    else if (!animal.ready && !string.IsNullOrEmpty(animal.gift))
                        focus.title = animal.name + " (nothing to spare yet)";
                    // Offering the verb while the animal is still a step away is what teaches the
                    // rule: the refusal names what to do, and doing it works.
                    if (!string.IsNullOrEmpty(animal.gift) && animal.ready)
                        focus.actions.Add(new FocusAction
                        {
                            action = "coax", animalId = animal.id,
                            label = distance <= CoaxRadius && !animal.startled
                                ? "Take the " + ClientContent.ItemName(animal.gift).ToLowerInvariant()
                                : "Stand still"
                        });
                    best = focus; bestSlack = slack;
                }

            if (farm.enemies != null)
                foreach (var enemy in farm.enemies)
                {
                    if (!enemy.alive) continue;
                    var slack = Distance(position, enemy.x, enemy.z) - EnemyRadius;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus
                    {
                        title = enemy.name + " (" + enemy.health + "/" + enemy.maxHealth + ")",
                        stage = enemy.kind, plotId = -1
                    };
                    focus.actions.Add(new FocusAction
                    {
                        action = "attack", label = "Attack", enemyId = enemy.id
                    });
                    best = focus; bestSlack = slack;
                }

            foreach (var poi in WorldPoints.All)
            {
                if (poi.id == "market") continue;
                var slack = Distance(position, poi.x, poi.z) - poi.radius;
                if (slack > 0 || slack >= bestSlack) continue;
                var focus = new FarmFocus { title = poi.label, stage = poi.id, plotId = -1 };
                AddPoiActions(focus, poi.id, farm);
                if (focus.actions.Count == 0) continue;
                best = focus; bestSlack = slack;
            }

            // Doorways into the server-owned rooms, then vehicle trunks left in the open.
            if (farm.interiors != null)
                foreach (var room in farm.interiors)
                {
                    var slack = Distance(position, room.doorX, room.doorZ) - room.doorRadius;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus
                    {
                        title = room.name + (room.open ? "" : "  ·  locked"), stage = "door", plotId = -1
                    };
                    focus.actions.Add(new FocusAction
                    {
                        action = "enter", interiorId = room.id,
                        label = room.open ? "Enter " + room.name : "Locked (" + room.hours + ")"
                    });
                    HomeFocus.AddDoorActions(focus, room, farm);
                    best = focus; bestSlack = slack;
                }
            if (farm.containers != null)
                foreach (var box in farm.containers)
                {
                    if (box.kind != "trunk") continue;
                    var slack = Distance(position, box.x, box.z) - box.radius;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus { title = box.label, stage = "trunk", plotId = -1 };
                    focus.actions.Add(new FocusAction
                    {
                        action = "openContainer", containerId = box.id, label = "Open trunk"
                    });
                    best = focus; bestSlack = slack;
                }

            // Other players are a barter target before villagers are, since you are standing with them.
            if (farm.players != null)
                foreach (var other in farm.players)
                {
                    if (string.IsNullOrEmpty(selfName) || other.name == selfName) continue;
                    if (!string.IsNullOrEmpty(other.interiorId)) continue;
                    var slack = Distance(position, other.x, other.z) - 4.5f;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus { title = other.name, stage = "player", plotId = -1 };
                    focus.actions.Add(new FocusAction
                    {
                        action = "trade", target = other.name, label = "Trade with " + other.name
                    });
                    best = focus; bestSlack = slack;
                }

            // Villagers are checked last so a person standing at a fixture wins the focus.
            if (farm.npcs != null)
                foreach (var npc in farm.npcs)
                {
                    if (!string.IsNullOrEmpty(npc.interiorId)) continue;
                    var slack = Distance(position, npc.x, npc.z) - 3.4f;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus { title = npc.name, stage = "npc", plotId = -1 };
                    // Talking is local presentation: the dialogue card is built from the snapshot,
                    // so opening it costs no round trip and works while offline-safe.
                    focus.actions.Add(new FocusAction
                    {
                        action = "talk", label = "Talk to " + npc.name, npcId = npc.id
                    });
                    best = focus; bestSlack = slack;
                }
            return best;
        }

        // Inside, only this room exists: its door, its storage, the villagers posted here and the
        // fixtures the server recognises. Everything else is filtered out before it can be seen.
        private static FarmFocus ResolveIndoor(FarmSnapshot farm, Vector2 position, string interiorId,
            string selfName = null)
        {
            InteriorSnapshot room = null;
            if (farm.interiors != null)
                foreach (var def in farm.interiors)
                    if (def.id == interiorId) { room = def; break; }
            if (room == null) return null;

            FarmFocus best = null;
            var bestSlack = float.MaxValue;
            if (farm.containers != null)
                foreach (var box in farm.containers)
                {
                    if (box.interiorId != room.id) continue;
                    var slack = Distance(position, box.x, box.z) - 2.2f;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus
                    {
                        title = box.label + "  " + Mathf.RoundToInt(box.weight) + "/" +
                                Mathf.RoundToInt(box.capacityKg) + " kg",
                        stage = "container", plotId = -1
                    };
                    focus.actions.Add(new FocusAction
                    {
                        action = "openContainer", containerId = box.id, label = "Open " + box.label
                    });
                    best = focus; bestSlack = slack;
                }

            if (room.fixtures != null)
                foreach (var fixture in room.fixtures)
                {
                    var slack = Distance(position, fixture.x, fixture.z) - fixture.radius;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus { title = fixture.label, stage = fixture.kind, plotId = -1 };
                    switch (fixture.kind)
                    {
                        case "door":
                            focus.actions.Add(new FocusAction { action = "exitInterior", label = "Step outside" });
                            break;
                        case "bed":
                        case "cot":
                            focus.actions.Add(new FocusAction { action = "sleep", label = "Sleep" });
                            break;
                        case "forge":
                        case "workbench":
                            focus.actions.Add(new FocusAction { action = "craft", label = "Craft" });
                            break;
                        case "counter":
                            if (room.kind == "trade")
                                focus.actions.Add(new FocusAction { action = "shop", label = "Browse wares" });
                            if (room.kind == "work")
                                focus.actions.Add(new FocusAction { action = "work", label = "Work shift" });
                            if (room.kind == "law")
                                focus.actions.Add(new FocusAction { action = "payFine", label = "Pay fine" });
                            if (focus.actions.Count == 0)
                                focus.actions.Add(new FocusAction { action = "work", label = "Work shift" });
                            break;
                        case "hearth":
                            focus.actions.Add(new FocusAction { action = "drink", label = "Drink" });
                            focus.actions.Add(new FocusAction { action = "wash", label = "Wash up" });
                            break;
                        case "altar":
                            focus.actions.Add(new FocusAction { action = "heal", label = "Pray for healing" });
                            break;
                    }
                    HomeFocus.AddIndoorActions(focus, room.id, fixture.kind, farm);
                    if (focus.actions.Count == 0) continue;
                    best = focus; bestSlack = slack;
                }

            if (farm.players != null)
                foreach (var other in farm.players)
                {
                    if (string.IsNullOrEmpty(selfName) || other.name == selfName) continue;
                    if (other.interiorId != room.id) continue;
                    var slack = Distance(position, other.x, other.z) - 4.5f;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus { title = other.name, stage = "player", plotId = -1 };
                    focus.actions.Add(new FocusAction
                    {
                        action = "trade", target = other.name, label = "Trade with " + other.name
                    });
                    best = focus; bestSlack = slack;
                }

            if (farm.npcs != null)
                foreach (var npc in farm.npcs)
                {
                    if (npc.interiorId != room.id) continue;
                    var slack = Distance(position, npc.x, npc.z) - 3.4f;
                    if (slack > 0 || slack >= bestSlack) continue;
                    var focus = new FarmFocus { title = npc.name, stage = "npc", plotId = -1 };
                    focus.actions.Add(new FocusAction
                    {
                        action = "talk", label = "Talk to " + npc.name, npcId = npc.id
                    });
                    best = focus; bestSlack = slack;
                }
            return best;
        }

        private static void AddPoiActions(FarmFocus focus, string id, FarmSnapshot farm)
        {
            switch (id)
            {
                case "bed":
                    focus.actions.Add(new FocusAction { action = "sleep", label = "Sleep" });
                    break;
                case "well":
                    focus.actions.Add(new FocusAction { action = "drink", label = "Drink" });
                    focus.actions.Add(new FocusAction { action = "wash", label = "Wash" });
                    break;
                case "workbench":
                case "forge":
                    focus.actions.Add(new FocusAction { action = "craft", label = "Craft" });
                    break;
                case "office":
                    focus.actions.Add(new FocusAction { action = "work", label = "Work shift" });
                    break;
                case "gas":
                    focus.actions.Add(new FocusAction { action = "refuel", label = "Refuel (12)" });
                    focus.actions.Add(new FocusAction { action = "repair", label = "Repair" });
                    break;
                case "dealer":
                    AddVehicle(focus, "bicycle", "Bicycle", 80);
                    AddVehicle(focus, "scooter", "Scooter", 260);
                    AddVehicle(focus, "car", "Compact car", 900);
                    break;
                case "police":
                    focus.actions.Add(new FocusAction { action = "payFine", label = "Pay fine" });
                    break;
            }
        }

        private static void AddVehicle(FarmFocus focus, string id, string label, int price) =>
            focus.actions.Add(new FocusAction
            {
                action = "buyVehicle", vehicle = id, label = label + " (" + price + ")"
            });

        private static float Distance(Vector2 position, float x, float z) =>
            (new Vector2(x, z) - position).magnitude;

        private static string Capitalise(string action) => char.ToUpper(action[0]) + action.Substring(1);
    }

    public static class HudText
    {
        public static string Countdown(int seconds)
        {
            if (seconds <= 0) return "";
            return seconds / 60 + ":" + (seconds % 60).ToString("00");
        }

        public static string Target(FarmFocus focus) => focus == null ? "No target" :
            focus.isMarket ? focus.title + "  ·  Y Browse" : focus.title;

        // The newcomer guide's current goal, with how far away it is once the player is not
        // already standing at it. Empty when the server has no guide or every goal is met.
        public static string Goal(PlayerSnapshot local, float x, float z)
        {
            if (local == null || local.guideCount <= 0 || string.IsNullOrEmpty(local.guideStep)) return "";
            var line = "Goal " + (local.guideIndex + 1) + "/" + local.guideCount + "  ·  " + local.guideText;
            if (!local.hasGuideTarget) return line;
            var dx = local.guideX - x;
            var dz = local.guideZ - z;
            var distance = Mathf.Sqrt(dx * dx + dz * dz);
            return distance < GoalReach ? line : line + "  ·  " + Mathf.RoundToInt(distance) + " m";
        }

        public const float GoalReach = 3f;

        public static string Inventory(FarmSnapshot farm)
        {
            if (farm == null) return "";
            return "Coins " + farm.coins + " / Seeds " + farm.seeds + " / Produce " + farm.harvest;
        }

        public static string Clock(WorldSnapshot world)
        {
            if (world == null) return "";
            var hour = Mathf.FloorToInt(world.hour);
            var minute = Mathf.FloorToInt((world.hour - hour) * 60f);
            var line = (world.night ? "Night " : "Day ") + hour.ToString("00") + ":" + minute.ToString("00") +
                       "  ·  " + world.seasonName + " " + (world.day + 1);
            // Seasons change growth and yield on the server, so the clock line says which way the
            // beds are running instead of leaving the player to notice a 40 s vs 109 s timer.
            if (world.harvestYield > 0)
                line += "  ·  growth " +
                        world.growthRate.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) +
                        "x, yield " + world.harvestYield;
            return line;
        }

        public static string Profile(PlayerSnapshot player)
        {
            if (player == null) return "";
            var line = "Lv " + player.level + "   " + Mathf.RoundToInt(player.weight) + "/" +
                       Mathf.RoundToInt(player.capacity) + " kg";
            if (player.wanted > 0) line += "   Wanted " + new string('*', player.wanted);
            if (player.mounted) line += "   Mounted";
            return line;
        }

        public static string Bag(PlayerSnapshot player)
        {
            if (player?.items == null || player.items.Length == 0) return "Pack empty";
            var parts = new List<string>(5);
            foreach (var item in player.items)
            {
                if (item.count <= 0) continue;
                parts.Add(item.name + " x" + item.count);
                if (parts.Count == 5) break;
            }
            return string.Join("  ·  ", parts);
        }

        public static string Skills(PlayerSnapshot player)
        {
            if (player?.skills == null) return "";
            var parts = new List<string>();
            foreach (var skill in player.skills)
                if (skill.xp > 0) parts.Add(skill.id + " " + skill.level);
            return string.Join("  ", parts);
        }

        public static string Journal(PlayerSnapshot player)
        {
            if (player?.quests == null || player.quests.Length == 0) return "Quests: none taken yet";
            var lines = new List<string>(player.quests.Length + 1) { "Quests" };
            foreach (var quest in player.quests)
            {
                var state = quest.status == "completed" ? "done" : quest.ready ? "ready to hand in" : quest.progress;
                lines.Add("- " + quest.title + ": " + state);
            }
            return string.Join("\n", lines);
        }
    }

    public static class InputGate
    {
        public const float StickDeadZone = 0.12f;

        public static bool AllowsMovement(bool typing, ConnectionPhase phase) =>
            !typing && phase == ConnectionPhase.Connected;

        public static Vector2 DeadZone(Vector2 raw, float radius)
        {
            if (radius <= 0f) return raw;
            return raw.sqrMagnitude < radius * radius ? Vector2.zero : raw;
        }
    }

    public static class FailureNotice
    {
        public static bool CanRetry(ConnectionPhase phase) =>
            phase == ConnectionPhase.Idle || phase == ConnectionPhase.Unauthorized ||
            phase == ConnectionPhase.Full || phase == ConnectionPhase.Unavailable;

        public static string Title(ConnectionPhase phase)
        {
            switch (phase)
            {
                case ConnectionPhase.Idle: return "Not connected";
                case ConnectionPhase.Connecting: return "Connecting...";
                case ConnectionPhase.Reconnecting: return "Reconnecting...";
                case ConnectionPhase.Paused: return "Paused";
                case ConnectionPhase.Unauthorized: return "Session expired";
                case ConnectionPhase.Full: return "Valley full";
                case ConnectionPhase.Unavailable: return "Server unreachable";
                default: return "";
            }
        }

        public static string Detail(ConnectionPhase phase)
        {
            switch (phase)
            {
                case ConnectionPhase.Idle: return "Enter the valley address and tap Connect.";
                case ConnectionPhase.Connecting: return "Reaching the valley server...";
                case ConnectionPhase.Reconnecting: return "Rebuilding the link to the valley…";
                case ConnectionPhase.Paused: return "The game was paused; the connection will refresh when you return.";
                case ConnectionPhase.Unauthorized: return "Your session is no longer valid. Tap Connect to join again.";
                case ConnectionPhase.Full: return "This valley holds everyone it allows. Try Retry in a moment.";
                case ConnectionPhase.Unavailable: return "Cannot reach the server. Check the URL, then tap Retry.";
                default: return "";
            }
        }
    }
}
