#nullable enable
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

// Every interaction that is not one of the six farm beds. Like FarmRules it is a pure function of
// the current world plus one command: mutate a copy, save it, then publish it.
public static class GameRules
{
    public const long WorkCooldownMs = 120_000;
    public const long RobberyCooldownMs = 60_000;
    public const int GasRefuelCost = 12;
    public const int RobCoins = 15;

    public static readonly string[] KnownActions =
    {
        "gather", "craft", "eat", "eatBest", "heal", "drink", "wash", "sleep", "equip",
        "attack", "strike", "buyVehicle", "mount", "dismount", "refuel", "repair",
        "work", "payFine", "rob", "sellItem", "sellAll", "buyItem", "togglePvp",
        "acceptQuest", "turnInQuest", "enter", "exitInterior", "store", "takeItem",
        "emote", "ping", "tradeOffer", "tradeAccept", "tradeDecline", "coax", "feed", "buyHome"
    };

    // Outdoors-only verbs. Inside a room the server answers with a readable refusal instead of
    // silently doing something the player cannot see from there.
    private static readonly HashSet<string> IndoorForbidden = new(StringComparer.Ordinal)
    {
        "gather", "attack", "strike", "rob", "buyVehicle", "mount", "refuel", "repair", "togglePvp",
        "coax", "feed", "buyHome"
    };

    private static readonly HashSet<string> WorldActions = new(KnownActions, StringComparer.Ordinal);

    public static bool IsWorldAction(string? action) => action is not null && WorldActions.Contains(action);

    public static string? Validate(FarmAction? request)
    {
        if (request is null || !Guid.TryParse(request.commandId, out var id) || id == Guid.Empty)
            return "A nonempty GUID commandId is required.";
        if (!IsWorldAction(request.action)) return "Unknown action.";
        switch (request.action)
        {
            case "gather":
                return request.nodeId >= 0 && request.nodeId < GameWorld.Nodes.Length ? null : "Unknown gathering node.";
            case "craft":
                return RecipeCatalog.Find(request.recipe) is null ? "Unknown recipe." : null;
            case "eat":
            case "equip":
            case "sellItem":
            case "buyItem":
                return string.IsNullOrWhiteSpace(request.item) ? "An item is required." : null;
            case "attack":
                return request.enemyId >= 0 && request.enemyId < GameWorld.Enemies.Length ? null : "Unknown enemy.";
            case "coax":
            case "feed":
                return WildlifeCatalog.Find(request.animalId) is null ? "Unknown animal." : null;
            case "strike":
                return string.IsNullOrWhiteSpace(request.target) ? "A target player is required." : null;
            case "acceptQuest":
            case "turnInQuest":
                return QuestCatalog.Find(request.questId) is null ? "Unknown quest." : null;
            case "enter":
                return InteriorCatalog.Find(request.interiorId) is null ? "Unknown interior." : null;
            case "store":
            case "takeItem":
                if (string.IsNullOrWhiteSpace(request.containerId)) return "A container is required.";
                if (string.IsNullOrWhiteSpace(request.item)) return "An item is required.";
                if (request.amount < 0) return "Amount cannot be negative.";
                return null;
            case "exitInterior":
            case "buyHome":
                return null;
            case "emote":
                return EmoteCatalog.Find(request.emote) is null ? "Unknown emote." : null;
            case "ping":
                return null;
            case "tradeOffer":
                if (string.IsNullOrWhiteSpace(request.target)) return "A player to trade with is required.";
                if (string.IsNullOrWhiteSpace(request.item)) return "An item to give is required.";
                if (request.amount < 0) return "The amount cannot be negative.";
                if (request.wantAmount < 0) return "The requested amount cannot be negative.";
                if (!string.IsNullOrWhiteSpace(request.wantItem) && request.wantAmount == 0)
                    return "Say how many you want in return.";
                return null;
            case "tradeAccept":
            case "tradeDecline":
                return string.IsNullOrWhiteSpace(request.target) ? "A trade partner is required." : null;
            case "buyVehicle":
                return GameWorld.Vehicle(request.vehicle) is null ? "Unknown vehicle." : null;
            case "heal":
            case "eatBest":
            case "drink":
            case "wash":
            case "sleep":
            case "sellAll":
            case "mount":
            case "dismount":
            case "refuel":
            case "repair":
            case "work":
            case "payFine":
            case "rob":
            case "togglePvp":
                return null;
            default:
                return "Unknown action.";
        }
    }

    public static CommandOutcome Apply(FarmData current, PlayerSession session, FarmAction request,
        IEnumerable<PlayerSession> sessions, IEnemyPositions? enemies, long now, out FarmData candidate)
    {
        candidate = current;
        if (!current.Profiles.TryGetValue(session.Name, out var stored))
            stored = ProfileData.Create(session.Name, now);
        var time = WorldClock.At(current.WorldStartUnixMs, now);
        var profile = ProfileRules.Survival(stored, now, time.Season, time.Night);
        var collapsed = false;
        if (profile.Health <= 0 || stored.Health <= 0)
        {
            Collapse(session);
            profile = profile with
            {
                Health = 60,
                Hunger = Math.Max(profile.Hunger, 50),
                Thirst = Math.Max(profile.Thirst, 50),
                Fatigue = Math.Max(profile.Fatigue, 60),
                Injury = "none"
            };
            collapsed = true;
        }
        var revived = profile;

        var next = current.Copy();
        var coins = next.Coins;
        var message = string.Empty;
        var ok = true;

        var indoorKind = InteriorCatalog.Find(session.InteriorId)?.Kind;
        if (session.InteriorId is not null && IndoorForbidden.Contains(request.action) &&
            !(request.action == "attack" && indoorKind == "dungeon"))
        {
            return Refuse(current, revived, collapsed, "You are indoors. Step outside to do that.", out candidate);
        }

        switch (request.action)
        {
            case "gather":
                ok = Gather(ref profile, next, request, session, now, time, out message);
                break;
            case "coax":
                ok = Coax(ref profile, next, request, session, sessions, now, time, out message);
                break;
            case "feed":
                ok = Feed(ref profile, next, request, session, sessions, now, time, out message);
                break;
            case "craft":
                ok = Craft(ref profile, request, session, now, next.HomeTier, out message);
                break;
            case "eat":
            case "eatBest":
                ok = Eat(ref profile, request, out message);
                break;
            case "heal":
                ok = Heal(ref profile, request, out message);
                break;
            case "drink":
                ok = Drink(ref profile, request, session, out message);
                break;
            case "wash":
                ok = Wash(ref profile, session, out message);
                break;
            case "sleep":
                ok = Sleep(ref profile, session, next.HomeTier, out message);
                break;
            case "equip":
                ok = Equip(ref profile, request, out message);
                break;
            case "attack":
                ok = Attack(ref profile, request, next, session, now, enemies, out message, out var xpGain, out var coinGain);
                if (ok) { coins += coinGain; profile = ProfileRules.AddXp(profile, "combat", xpGain); }
                break;
            case "strike":
                ok = Strike(ref profile, request, next, session, sessions, now, out message);
                break;
            case "buyVehicle":
                ok = BuyVehicle(ref profile, request, ref coins, session, now, out message);
                break;
            case "mount":
                ok = Mount(ref profile, session, out message);
                break;
            case "dismount":
                ok = Dismount(ref profile, session, out message);
                break;
            case "refuel":
                ok = Refuel(ref profile, session, ref coins, out message);
                break;
            case "repair":
                ok = Repair(ref profile, session, ref coins, out message);
                break;
            case "work":
                ok = Work(ref profile, session, ref coins, now, time.Hour, out message);
                break;
            case "payFine":
                ok = PayFine(ref profile, session, ref coins, now, out message);
                break;
            case "rob":
                ok = Rob(ref profile, session, ref coins, now, out message);
                break;
            case "sellItem":
            case "sellAll":
                ok = SellGoods(ref profile, request, session, ref coins, time.Hour, time.Season, out message);
                break;
            case "buyItem":
                ok = BuyItem(ref profile, request, session, ref coins, time.Hour, out message);
                break;
            case "togglePvp":
                ok = TogglePvp(ref profile, session, out message);
                break;
            case "acceptQuest":
                ok = AcceptQuest(ref profile, request, session, time, now, out message);
                break;
            case "turnInQuest":
                ok = TurnInQuest(ref profile, request, session, ref coins, time, now, out message);
                break;
            case "enter":
            {
                var room = InteriorCatalog.Find(request.interiorId)!;
                var refusal = HomeRules.EntryRefusal(next, room, profile.Name);
                if (refusal is not null)
                {
                    return Refuse(current, revived, collapsed, refusal, out candidate);
                }
                if (room.KeyItem is not null && !Inventory.Has(profile.Items, room.KeyItem))
                {
                    return Refuse(current, revived, collapsed, "The door is sealed. You need the " +
                        ItemCatalog.Get(room.KeyItem).Name + ".", out candidate);
                }
                ok = InteriorRules.TryEnter(room, session, time.Hour, out message);
                // A vehicle cannot come inside, so it is parked at the door and no longer ridden.
                if (ok) profile = profile with
                {
                    Mounted = false, VehicleX = room.ExitX, VehicleZ = room.ExitZ
                };
                break;
            }
            case "exitInterior":
                ok = InteriorRules.TryExit(session, out message);
                break;
            case "buyHome":
            {
                ok = HomeRules.TryBuyCabin(next, profile.Name, session.X, session.Z, ref coins, out var deeded, out message);
                if (ok) next = deeded;
                break;
            }
            case "store":
            {
                ok = ContainerRules.Store(next, ref profile, session, request, out var withStored, out message);
                if (ok) next = withStored;
                break;
            }
            case "takeItem":
            {
                ok = ContainerRules.Take(next, ref profile, session, request, out var taken, out message);
                if (ok) next = taken;
                break;
            }
            case "emote":
                ok = Emote(session, request, now, out message);
                break;
            case "ping":
                ok = Ping(session, now, out message);
                break;
            case "tradeOffer":
                ok = OfferTrade(profile, session, sessions, request, now, out message);
                break;
            case "tradeAccept":
                ok = AcceptTrade(ref profile, session, next, sessions, request, now, out message);
                break;
            case "tradeDecline":
                ok = DeclineTrade(session, sessions, request, now, out message);
                break;
            default:
                return new CommandOutcome(false, "Unknown action.");
        }

        if (!ok) return Refuse(current, revived, collapsed, message, out candidate);

        var profiles = new Dictionary<string, ProfileData>(next.Profiles, StringComparer.Ordinal)
        {
            [profile.Name] = profile
        };
        candidate = next with
        {
            Coins = coins,
            Profiles = profiles,
            Revision = checked(current.Revision + 1)
        };
        return new CommandOutcome(true, collapsed ? CollapseNote + message : message);
    }

    private const string CollapseNote = "You collapsed and woke at the homestead. ";

    // What a collapse does to the connection: back at the homestead, on foot, vehicle restored.
    public static void Collapse(PlayerSession session)
    {
        session.Respawn();
        session.Fuel = 100;
        session.VehicleHealth = 100;
        session.TransportMounted = false;
    }

    // A refused command changes nothing, except that a collapse it found is kept: the revived
    // profile is saved so the next command starts from 60 health instead of collapsing again.
    private static CommandOutcome Refuse(FarmData current, ProfileData revived, bool collapsed, string message,
        out FarmData candidate)
    {
        if (!collapsed)
        {
            candidate = current;
            return new CommandOutcome(false, message);
        }
        var profiles = new Dictionary<string, ProfileData>(current.Profiles, StringComparer.Ordinal)
        {
            [revived.Name] = revived
        };
        candidate = current.Copy() with { Profiles = profiles, Revision = checked(current.Revision + 1) };
        return new CommandOutcome(false, CollapseNote + message, Commits: true);
    }

    // ---- gathering ----

    private static bool Gather(ref ProfileData profile, FarmData next, FarmAction request, PlayerSession session,
        long now, WorldTime time, out string message)
    {
        var def = GameWorld.Node(request.nodeId);
        if (GameWorld.Distance(session.X, session.Z, def.X, def.Z) > GameWorld.GatherRadius)
        {
            message = "Walk closer to " + def.Label + ".";
            return false;
        }
        var node = next.Nodes.FirstOrDefault(entry => entry.Id == def.Id);
        if (node is null || node.ReadyAtUnixMs > now)
        {
            message = def.Label + " is still recovering.";
            return false;
        }
        if (def.Tool is not null && !Inventory.HasTool(profile.Items, def.Tool))
        {
            message = def.Tool switch
            {
                "tree" => "You need an axe to fell " + def.Label + ".",
                "ore" => "You need a pickaxe to work " + def.Label + ".",
                "fish" => "You need a fishing rod to fish here.",
                _ => "You need the right tool."
            };
            return false;
        }
        var skill = ProfileRules.SkillLevel(profile, "gathering");
        var amount = Math.Clamp(def.Min + (skill - 1) / 4, def.Min, def.Max);
        var tool = def.Tool is null ? null : Inventory.BestTool(profile.Items, def.Tool);
        if (tool is not null && ProfileRules.StatFor(profile, tool, "tool") >= 1.55f) amount++;
        if (time.Season == 3 && def.Kind is "berry" or "mushroom") amount = Math.Max(1, amount - 1);
        if (!ProfileRules.CanCarry(profile, def.Item, amount))
        {
            message = "Your pack is full. Sell or craft something first.";
            return false;
        }

        profile = profile with { Items = Inventory.Add(profile.Items, def.Item, amount) };
        profile = ProfileRules.AddXp(profile, "gathering", 8 + def.Max);
        profile = QuestRules.Advance(profile, "gather", def.Item, amount);
        profile = QuestRules.Advance(profile, "gatherNode", def.Id.ToString(), amount);
        next.Nodes[Array.FindIndex(next.Nodes, entry => entry.Id == def.Id)] =
            node with { ReadyAtUnixMs = now + def.RespawnMs };
        message = "Gathered " + amount + " " + ItemCatalog.Get(def.Item).Name + ".";
        return true;
    }

    // An animal gives nothing to somebody who chased it there. The player has to be within
    // touching distance and standing still, which is also the only state in which the animal has
    // not already backed away, so the rule and what the player sees agree.
    private static bool Coax(ref ProfileData profile, FarmData next, FarmAction request,
        PlayerSession session, IEnumerable<PlayerSession> sessions, long now, WorldTime time,
        out string message)
    {
        var def = WildlifeCatalog.Find(request.animalId);
        if (def is null) { message = "Unknown animal."; return false; }
        var seen = WildlifeCatalog.Where(def, next, time, now, sessions);
        // Being startled is named first: an animal that is giving ground is always out of reach
        // too, and "stop walking" is the thing the player can act on.
        if (seen.Startled)
        {
            message = def.Label + " backs away while you are moving. Stand still and wait.";
            return false;
        }
        if (GameWorld.Distance(session.X, session.Z, seen.X, seen.Z) > WildlifeCatalog.CoaxRadius)
        {
            message = def.Label + " is out of reach. Walk nearer, then stop.";
            return false;
        }
        if (def.Gift is null)
        {
            message = def.Label + " lets you near, and that is all it has for you.";
            return false;
        }
        var animal = next.Wildlife.FirstOrDefault(entry => entry.Id == def.Id);
        if (animal is null || animal.ReadyAtUnixMs > now)
        {
            message = def.Label + " has nothing to spare yet.";
            return false;
        }
        if (!WildlifeCatalog.CanGive(def, animal, time.Season, now))
        {
            message = def.Label + " is too cold and hungry to lay. Scatter some feed for her.";
            return false;
        }
        var skill = ProfileRules.SkillLevel(profile, "gathering");
        var bonus = WildlifeCatalog.CareBonus(def, animal, now);
        var amount = Math.Clamp(def.GiftMin + (skill - 1) / 5, def.GiftMin, def.GiftMax) + bonus;
        if (!ProfileRules.CanCarry(profile, def.Gift, amount))
        {
            message = "Your pack is full. Sell or craft something first.";
            return false;
        }
        profile = profile with { Items = Inventory.Add(profile.Items, def.Gift, amount) };
        profile = ProfileRules.AddXp(profile, "gathering", 10 + def.GiftMax * 2);
        profile = QuestRules.Advance(profile, "gather", def.Gift, amount);
        next.Wildlife[Array.FindIndex(next.Wildlife, entry => entry.Id == def.Id)] =
            animal with { ReadyAtUnixMs = now + WildlifeCatalog.RestMs(def, animal, now) };
        message = def.Label + " trusts you: " + amount + " " + ItemCatalog.Get(def.Gift).Name +
                  (bonus > 0 ? " (well fed)." : ".");
        return true;
    }

    // Scattering feed does not need the animal to come to hand, only to be in the yard within a
    // throw. One crate of garden produce, or a handful of berries, keeps a hen fed for a day.
    private static bool Feed(ref ProfileData profile, FarmData next, FarmAction request,
        PlayerSession session, IEnumerable<PlayerSession> sessions, long now, WorldTime time,
        out string message)
    {
        var def = WildlifeCatalog.Find(request.animalId);
        if (def is null) { message = "Unknown animal."; return false; }
        if (!WildlifeCatalog.IsLivestock(def))
        {
            message = def.Label + " finds its own food.";
            return false;
        }
        var seen = WildlifeCatalog.Where(def, next, time, now, sessions);
        if (GameWorld.Distance(session.X, session.Z, seen.X, seen.Z) > WildlifeCatalog.FeedRadius)
        {
            message = def.Label + " is too far away to feed.";
            return false;
        }
        var index = Array.FindIndex(next.Wildlife, entry => entry.Id == def.Id);
        if (index < 0) { message = "Unknown animal."; return false; }
        var animal = next.Wildlife[index];
        if (WildlifeCatalog.Fed(animal, now))
        {
            message = def.Label + " is still full from the last feed.";
            return false;
        }
        string? feed = null;
        if (!string.IsNullOrWhiteSpace(request.item))
        {
            if (Array.IndexOf(WildlifeCatalog.Feed, request.item) < 0)
            {
                message = def.Label + " will not eat that. Hens take garden produce or berries.";
                return false;
            }
            if (Inventory.Has(profile.Items, request.item)) feed = request.item;
        }
        else
        {
            var carried = profile.Items;
            feed = WildlifeCatalog.Feed.FirstOrDefault(id => Inventory.Has(carried, id));
        }
        if (feed is null)
        {
            message = "You have no feed. Bring garden produce or berries.";
            return false;
        }
        profile = profile with { Items = Inventory.Add(profile.Items, feed, -1) };
        profile = ProfileRules.AddXp(profile, "gathering", 4);
        next.Wildlife[index] = animal with { FedUntilUnixMs = now + WildlifeCatalog.FedMs };
        message = "You scatter " + ItemCatalog.Get(feed).Name.ToLowerInvariant() + " for " + def.Label +
                  ". She is fed for the day.";
        return true;
    }

    // ---- crafting ----

    private static bool Craft(ref ProfileData profile, FarmAction request, PlayerSession session, long now, int homeTier, out string message)
    {
        var recipe = RecipeCatalog.Find(request.recipe);
        if (recipe is null) { message = "Unknown recipe."; return false; }
        if (!AtStation(recipe.Station, session))
        {
            message = recipe.Station switch
            {
                "workbench" => "Stand at the homestead workbench to craft this.",
                "forge" => "Stand at the city forge to craft this.",
                "hearth" => "Cook at a hearth: the cottage or the inn.",
                _ => "Move closer to a station."
            };
            return false;
        }
        if (!Inventory.HasAll(profile.Items, recipe.Cost))
        {
            var carried = new Dictionary<string, int>(profile.Items, StringComparer.Ordinal);
            message = "You are missing: " + string.Join(", ", recipe.Cost
                .Where(cost => !Inventory.Has(carried, cost.Key, cost.Value))
                .Select(cost => (cost.Value - Inventory.Count(carried, cost.Key)) + " " + ItemCatalog.Get(cost.Key).Name));
            return false;
        }
        // A better cottage cooks better and, at the top, in bigger batches. Only its own hearth counts.
        var cottageFire = recipe.Station == "hearth" && InteriorCatalog.Find(session.InteriorId)?.Id == HomeRules.CottageId;
        var outputCount = recipe.OutputCount + (cottageFire ? HomeRules.ExtraPortions(homeTier) : 0);
        if (!ProfileRules.CanCarry(profile, recipe.Output, outputCount))
        {
            message = "Your pack is full.";
            return false;
        }

        var precision = Math.Clamp(request.precision < 0 ? .55f : request.precision, 0, 1);
        var effective = Math.Min(1f, precision * (1 - recipe.Difficulty * .25f) + (cottageFire ? HomeRules.CookQuality(homeTier) : 0f));
        var tier = Quality.Tier(effective);
        var items = Inventory.Take(profile.Items, recipe.Cost);
        items = Inventory.Add(items, recipe.Output, outputCount);
        var quality = new Dictionary<string, float>(profile.Quality, StringComparer.Ordinal);
        var best = quality.TryGetValue(recipe.Output, out var previous) ? Math.Max(previous, effective) : effective;
        quality[recipe.Output] = best;
        profile = profile with { Items = items, Quality = quality };
        profile = ProfileRules.AddXp(profile, "crafting", 10 + (int)(recipe.Difficulty * 20));
        profile = QuestRules.Advance(profile, "craft", recipe.Output, 1);
        message = "Crafted " + Quality.Label(tier) + " " + recipe.Name + " (precision " + (int)(precision * 100) + "%).";
        return true;
    }

    private static bool AtStation(string station, PlayerSession session)
    {
        if (station == "hand") return true;
        // A cooking fire is a home or inn fixture, not a point in the open world.
        if (station == "hearth") return (InRoomKind(session, "home") || InRoomKind(session, "rest")) && NearFixture(session, "hearth");
        if (NearFixture(session, station)) return true;
        var poi = station == "forge" ? GameWorld.Point("forge") : GameWorld.Point("workbench");
        return GameWorld.Distance(session.X, session.Z, poi.X, poi.Z) <= poi.Radius + .5f;
    }

    // Interior stations are fixtures, and they only count inside their own room.
    private static bool NearFixture(PlayerSession session, string kind)
    {
        var room = InteriorCatalog.Find(session.InteriorId);
        if (room is null) return false;
        foreach (var fixture in room.Fixtures)
        {
            if (fixture.Kind != kind) continue;
            if (GameWorld.Distance(session.X, session.Z,
                    InteriorCatalog.FixtureX(room, fixture), InteriorCatalog.FixtureZ(room, fixture)) <= fixture.Radius + .6f)
                return true;
        }
        return false;
    }

    private static bool InRoomKind(PlayerSession session, string kind) =>
        InteriorCatalog.Find(session.InteriorId)?.Kind == kind;

    // ---- survival ----

    private static bool Eat(ref ProfileData profile, FarmAction request, out string message)
    {
        var id = request.action == "eatBest" ? BestFood(profile) : request.item;
        if (id is null || !Inventory.Has(profile.Items, id))
        {
            message = "You have no food.";
            return false;
        }
        var def = ItemCatalog.Get(id);
        if (def.Category != "food" && def.Heal <= 0)
        {
            message = def.Name + " is not edible.";
            return false;
        }
        profile = profile with
        {
            Items = Inventory.Add(profile.Items, id, -1),
            Hunger = Math.Min(100, profile.Hunger + def.Nutrition),
            Thirst = Math.Min(100, profile.Thirst + def.Hydration),
            Health = Math.Min(100, profile.Health + def.Heal)
        };
        message = "Ate " + def.Name + ". Hunger " + (int)profile.Hunger + ".";
        return true;
    }

    private static string? BestFood(ProfileData profile)
    {
        string? best = null;
        var score = 0f;
        foreach (var pair in profile.Items)
        {
            if (pair.Value <= 0) continue;
            var def = ItemCatalog.Get(pair.Key);
            if (def.Category != "food") continue;
            if (def.Nutrition + def.Hydration > score) { score = def.Nutrition + def.Hydration; best = def.Id; }
        }
        return best;
    }

    private static bool Heal(ref ProfileData profile, FarmAction request, out string message)
    {
        var needed = profile.Injury switch
        {
            "bleeding" => "bandage",
            "fracture" => "splint",
            "poison" => "antibiotic",
            _ => null
        };
        var id = request.item;
        if (string.IsNullOrWhiteSpace(id) || !Inventory.Has(profile.Items, id))
            id = needed ?? (Inventory.Has(profile.Items, "bandage") ? "bandage" : null);
        if (id is null || !ItemCatalog.IsMedical(id))
        {
            message = needed is null ? "You have no medicine." : "You need a " + needed + " for that wound.";
            return false;
        }
        var def = ItemCatalog.Get(id);
        var heals = needed is null || id == needed;
        profile = profile with
        {
            Items = Inventory.Add(profile.Items, id, -1),
            Health = Math.Min(100, profile.Health + (heals ? def.Heal : def.Heal / 2)),
            Injury = heals ? "none" : profile.Injury
        };
        message = "Treated with " + def.Name + ". Health " + profile.Health + ".";
        return true;
    }

    private static bool Drink(ref ProfileData profile, FarmAction request, PlayerSession session, out string message)
    {
        if (!string.IsNullOrWhiteSpace(request.item) && Inventory.Has(profile.Items, request.item!) &&
            ItemCatalog.Get(request.item!).Hydration > 0)
        {
            var def = ItemCatalog.Get(request.item!);
            profile = profile with
            {
                Items = Inventory.Add(profile.Items, def.Id, -1),
                Thirst = Math.Min(100, profile.Thirst + def.Hydration)
            };
            message = "Drank " + def.Name + ".";
            return true;
        }
        var well = GameWorld.Point("well");
        var atSource = GameWorld.Distance(session.X, session.Z, well.X, well.Z) <= well.Radius + .5f ||
                       NearFixture(session, "hearth");
        if (!atSource)
        {
            message = "Find the village well, a hearth, or a drink in your pack.";
            return false;
        }
        profile = profile with { Thirst = 100 };
        message = "Drank your fill. Thirst restored.";
        return true;
    }

    private static bool Wash(ref ProfileData profile, PlayerSession session, out string message)
    {
        var well = GameWorld.Point("well");
        if (GameWorld.Distance(session.X, session.Z, well.X, well.Z) > well.Radius + .5f &&
            !NearFixture(session, "hearth"))
        {
            message = "Wash at the village well or a hearth.";
            return false;
        }
        profile = profile with { Hygiene = 100 };
        message = "Washed up. Hygiene restored.";
        return true;
    }

    private static bool Sleep(ref ProfileData profile, PlayerSession session, int homeTier, out string message)
    {
        var bed = GameWorld.Point("bed");
        if (GameWorld.Distance(session.X, session.Z, bed.X, bed.Z) > bed.Radius + .5f &&
            !NearFixture(session, "bed") && !NearFixture(session, "cot"))
        {
            message = "Sleep in a bed or on a clinic cot.";
            return false;
        }
        // Only the cottage's own bed carries the home's level; the clinic cot and the inn do not.
        var sleepRoom = InteriorCatalog.Find(session.InteriorId)?.Id;
        var healing = sleepRoom == HomeRules.CottageId ? HomeRules.SleepHealing(homeTier)
            : sleepRoom == HomeRules.CabinId ? HomeRules.CabinSleepHealing
            : HomeRules.SleepHealing(0);
        profile = profile with
        {
            Fatigue = 100,
            Health = Math.Min(100, profile.Health + healing),
            Hunger = Math.Max(0, profile.Hunger - 4),
            Thirst = Math.Max(0, profile.Thirst - 6),
            Hygiene = Math.Max(0, profile.Hygiene - 5)
        };
        message = "Slept until rested. Fatigue restored.";
        return true;
    }

    private static bool Equip(ref ProfileData profile, FarmAction request, out string message)
    {
        var id = request.item;
        if (id is null || !Inventory.Has(profile.Items, id))
        {
            message = "You do not carry that.";
            return false;
        }
        var def = ItemCatalog.Get(id);
        switch (def.Category)
        {
            case "tool":
                profile = profile with { Tool = id };
                message = "Equipped " + def.Name + ".";
                return true;
            case "weapon":
                profile = profile with { Weapon = id };
                message = "Equipped " + def.Name + ".";
                return true;
            case "armor":
                profile = profile with { Armor = id, Outfit = ProfileRules.OutfitForArmor(id) };
                message = "Equipped " + def.Name + ".";
                return true;
            default:
                message = def.Name + " cannot be equipped.";
                return false;
        }
    }

    // ---- combat ----

    private static bool Attack(ref ProfileData profile, FarmAction request, FarmData next, PlayerSession session,
        long now, IEnemyPositions? enemies, out string message, out int xpGain, out int coinGain)
    {
        xpGain = 0;
        coinGain = 0;
        var def = GameWorld.Enemy(request.enemyId);
        // A beast that has given chase is no longer where it was placed: reach is measured
        // against the body the player can see, not against the authored spawn point.
        var (enemyX, enemyZ) = enemies?.Position(def.Id) ?? (def.X, def.Z);
        if (GameWorld.Distance(session.X, session.Z, enemyX, enemyZ) > def.Radius + 2f)
        {
            message = "Move closer to the " + def.Name + ".";
            return false;
        }
        var index = Array.FindIndex(next.Enemies, entry => entry.Id == def.Id);
        var enemy = next.Enemies[index];
        if (enemy.RespawnAtUnixMs > now)
        {
            message = def.Name + " is already down.";
            return false;
        }
        if (now - session.LastSwingUnixMs < CombatRules.SwingMs)
        {
            message = "Not yet: recover from the last swing.";
            return false;
        }
        session.LastSwingUnixMs = now;
        // Being struck always turns a beast onto its attacker, even from outside its sight cone.
        enemies?.Alert(def.Id, session, now);
        // A cleared spawn comes back at full health once its timer elapses.
        var current = enemy.Health > 0 ? enemy.Health : def.Health;

        var damage = ProfileRules.AttackPower(profile);
        var health = current - damage;
        if (health <= 0)
        {
            next.Enemies[index] = enemy with { Health = 0, RespawnAtUnixMs = now + def.RespawnMs };
            if (ProfileRules.CanCarry(profile, def.Loot, def.LootCount))
                profile = profile with { Items = Inventory.Add(profile.Items, def.Loot, def.LootCount) };
            profile = QuestRules.Advance(profile, "defeat", def.Kind, 1);
            coinGain = def.Coins;
            xpGain = def.Xp;
            message = (def.Boss ? "You felled " + def.Name + "!" : "Defeated " + def.Name + ".") +
                      " Loot: " + def.LootCount + " " + ItemCatalog.Get(def.Loot).Name + ", " + def.Coins + " coins.";
            return true;
        }

        next.Enemies[index] = enemy with { Health = health, RespawnAtUnixMs = 0 };
        var retaliation = (int)Math.Max(1,
            def.Damage * (0.75f + (1f - health / (float)def.Health) * .5f) * CombatRules.RetaliationShare);
        profile = ProfileRules.Damage(profile, retaliation, def.Damage >= 12 ? "bleeding" : null);
        message = "Hit " + def.Name + " for " + damage + ". It strikes back for " + retaliation +
                  " (" + health + " HP left).";
        return true;
    }

    private static bool Strike(ref ProfileData profile, FarmAction request, FarmData next, PlayerSession attacker,
        IEnumerable<PlayerSession> sessions, long now, out string message)
    {
        if (!profile.Pvp)
        {
            message = "Enable PvP outside the village first.";
            return false;
        }
        if (GameWorld.InSafeZone(attacker.X, attacker.Z))
        {
            message = "No violence inside the village.";
            return false;
        }
        var victim = sessions.FirstOrDefault(other => other.Id == request.target);
        if (victim is null || victim == attacker)
        {
            message = "That player is no longer here.";
            return false;
        }
        if (!next.Profiles.TryGetValue(victim.Name, out var storedVictim))
        {
            message = "That player is no longer here.";
            return false;
        }
        var time = WorldClock.At(next.WorldStartUnixMs, now);
        var victimProfile = ProfileRules.Survival(storedVictim, now, time.Season, time.Night);
        if (!victimProfile.Pvp)
        {
            message = victim.Name + " is not flagged for PvP.";
            return false;
        }
        if (GameWorld.InSafeZone(victim.X, victim.Z))
        {
            message = victim.Name + " is safe inside the village.";
            return false;
        }
        if (GameWorld.Distance(attacker.X, attacker.Z, victim.X, victim.Z) > GameWorld.EnemyRadius)
        {
            message = "Move closer to " + victim.Name + ".";
            return false;
        }
        var damage = ProfileRules.AttackPower(profile);
        victimProfile = ProfileRules.Damage(victimProfile, damage, "bleeding");
        var downed = victimProfile.Health <= 0;
        if (downed)
        {
            victim.Respawn();
            victimProfile = victimProfile with { Health = 50, Injury = "none" };
        }
        next.Profiles[victim.Name] = victimProfile;
        message = "Struck " + victim.Name + " for " + damage + (downed ? ". They are down!" : ".");
        return true;
    }

    // ---- vehicles ----

    private static bool BuyVehicle(ref ProfileData profile, FarmAction request, ref int coins, PlayerSession session,
        long now, out string message)
    {
        var def = GameWorld.Vehicle(request.vehicle);
        if (def is null) { message = "Unknown vehicle."; return false; }
        var dealer = GameWorld.Point("dealer");
        if (GameWorld.Distance(session.X, session.Z, dealer.X, dealer.Z) > dealer.Radius + .5f)
        {
            message = "Visit the city dealership.";
            return false;
        }
        if (coins < def.Price) { message = def.Name + " costs " + def.Price + " coins."; return false; }
        if (profile.Vehicle is not null) { message = "You already own a " + (GameWorld.Vehicle(profile.Vehicle)?.Name ?? profile.Vehicle) + "."; return false; }
        coins -= def.Price;
        profile = profile with
        {
            Vehicle = def.Id, Mounted = false, Fuel = 100, VehicleHealth = 100,
            VehicleX = session.X, VehicleZ = session.Z
        };
        session.SyncVehicle(def.Id, false, 100, 100);
        message = "Bought a " + def.Name + ".";
        return true;
    }

    private static bool Mount(ref ProfileData profile, PlayerSession session, out string message)
    {
        if (profile.Vehicle is null) { message = "You do not own a vehicle."; return false; }
        session.SyncVehicle(profile.Vehicle, true, session.Fuel, session.VehicleHealth);
        profile = profile with
        {
            Mounted = true, Fuel = session.Fuel, VehicleHealth = session.VehicleHealth,
            VehicleX = session.X, VehicleZ = session.Z
        };
        message = "Mounted the " + (GameWorld.Vehicle(profile.Vehicle)?.Name ?? "vehicle") + ".";
        return true;
    }

    private static bool Dismount(ref ProfileData profile, PlayerSession session, out string message)
    {
        if (!session.TransportMounted) { message = "You are on foot."; return false; }
        profile = profile with
        {
            Mounted = false, Fuel = session.Fuel, VehicleHealth = session.VehicleHealth,
            VehicleX = session.X, VehicleZ = session.Z
        };
        session.SyncVehicle(profile.Vehicle, false, session.Fuel, session.VehicleHealth);
        message = "Dismounted.";
        return true;
    }

    private static bool Refuel(ref ProfileData profile, PlayerSession session, ref int coins, out string message)
    {
        if (!session.TransportMounted) { message = "Mount your vehicle at the pump."; return false; }
        var gas = GameWorld.Point("gas");
        if (GameWorld.Distance(session.X, session.Z, gas.X, gas.Z) > gas.Radius + .5f)
        {
            message = "Refuel at the city gas station.";
            return false;
        }
        if (coins < GasRefuelCost) { message = "A refill costs " + GasRefuelCost + " coins."; return false; }
        coins -= GasRefuelCost;
        session.Fuel = 100;
        profile = profile with { Fuel = 100 };
        message = "Tank filled.";
        return true;
    }

    private static bool Repair(ref ProfileData profile, PlayerSession session, ref int coins, out string message)
    {
        if (!session.TransportMounted) { message = "Mount your vehicle for repairs."; return false; }
        var gas = GameWorld.Point("gas");
        if (GameWorld.Distance(session.X, session.Z, gas.X, gas.Z) > gas.Radius + .5f)
        {
            message = "Repairs happen at the city gas station.";
            return false;
        }
        var cost = 15 + (int)Math.Ceiling((100 - session.VehicleHealth) * .8);
        if (coins < cost) { message = "Repairs cost " + cost + " coins."; return false; }
        coins -= cost;
        session.VehicleHealth = 100;
        profile = profile with { VehicleHealth = 100 };
        message = "Vehicle repaired.";
        return true;
    }

    // ---- jobs and law ----

    private static bool Work(ref ProfileData profile, PlayerSession session, ref int coins, long now,
        float hour, out string message)
    {
        if (!Rhythm.ShiftOpen(hour))
        {
            message = "The office runs shifts " + Rhythm.ShiftHoursLabel + ".";
            return false;
        }
        var office = GameWorld.Point("office");
        if (GameWorld.Distance(session.X, session.Z, office.X, office.Z) > office.Radius + .5f &&
            !(InRoomKind(session, "work") && NearFixture(session, "counter")))
        {
            message = "Clock in at the city office tower.";
            return false;
        }
        if (now - profile.LastWorkUnixMs < WorkCooldownMs)
        {
            var wait = (int)Math.Ceiling((WorkCooldownMs - (now - profile.LastWorkUnixMs)) / 1000.0);
            message = "The shift roster is full. Come back in " + wait + "s.";
            return false;
        }
        var pay = 22 + ProfileRules.SkillLevel(profile, "labor") * 3;
        coins += pay;
        profile = profile with { LastWorkUnixMs = now };
        profile = ProfileRules.AddXp(profile, "labor", 12);
        profile = QuestRules.Advance(profile, "work", "", 1);
        message = "Finished a shift. Earned " + pay + " coins.";
        return true;
    }

    private static bool PayFine(ref ProfileData profile, PlayerSession session, ref int coins, long now, out string message)
    {
        var police = GameWorld.Point("police");
        if (GameWorld.Distance(session.X, session.Z, police.X, police.Z) > police.Radius + .5f &&
            !(InRoomKind(session, "law") && NearFixture(session, "counter")))
        {
            message = "Pay fines at the police station.";
            return false;
        }
        var stars = ProfileRules.WantedStars(profile, now);
        if (stars == 0) { message = "You have no fines to pay."; return false; }
        var cost = stars * 40;
        if (coins < cost) { message = "Your fine is " + cost + " coins."; return false; }
        coins -= cost;
        profile = profile with { Wanted = 0 };
        message = "Paid " + cost + " coins. Record cleared.";
        return true;
    }

    private static bool Rob(ref ProfileData profile, PlayerSession session, ref int coins, long now, out string message)
    {
        var market = GameWorld.Point("market");
        if (GameWorld.Distance(session.X, session.Z, market.X, market.Z) > market.Radius + .5f)
        {
            message = "Nothing to rob here.";
            return false;
        }
        var sinceCrime = now - profile.LastCrimeUnixMs;
        if (profile.LastCrimeUnixMs > 0 && sinceCrime < RobberyCooldownMs)
        {
            var remaining = Math.Max(0, RobberyCooldownMs - Math.Max(0, sinceCrime));
            message = "The stall has gone quiet. Wait " + (int)Math.Ceiling(remaining / 1000.0) + "s before trying again.";
            return false;
        }
        coins += RobCoins;
        var stars = Math.Min(5, ProfileRules.WantedStars(profile, now) + 2);
        profile = profile with { Wanted = stars, LastCrimeUnixMs = now };
        message = "You pocket " + RobCoins + " coins. Wanted level " + stars + ".";
        return true;
    }

    private static bool TogglePvp(ref ProfileData profile, PlayerSession session, out string message)
    {
        if (session.InteriorId is not null)
        {
            message = "PvP cannot be toggled indoors.";
            return false;
        }
        if (GameWorld.InSafeZone(session.X, session.Z))
        {
            message = "PvP cannot be enabled inside the village.";
            return false;
        }
        profile = profile with { Pvp = !profile.Pvp };
        message = profile.Pvp ? "PvP enabled." : "PvP disabled.";
        return true;
    }

    // ---- quests ----

    private static bool AcceptQuest(ref ProfileData profile, FarmAction request, PlayerSession session,
        WorldTime time, long now, out string message)
    {
        var quest = QuestCatalog.Find(request.questId)!;
        var giver = NpcCatalog.Find(quest.GiverId);
        if (giver is null) { message = "The quest giver is missing."; return false; }
        // The daily rhythm owns the stage: the giver is met on their scheduled post, and the
        // chore board only publishes its rotation-of-the-day.
        var post = Rhythm.Stage(giver, time);
        if (GameWorld.Distance(session.X, session.Z, post.X, post.Z) > NpcCatalog.TalkRadius + .5f)
        {
            message = "Find " + giver.Name + " at " + giver.Place + ".";
            return false;
        }
        // WorldTime.Day counts from 0 on the world's first dawn; the authored rotation is 1-based.
        if (quest.Daily && !Rhythm.IsOfferedToday(quest, time.Day + 1))
        {
            message = "The board swaps chores at each dawn. Today it offers '"
                + Rhythm.BoardLabel(time.Day + 1) + "'.";
            return false;
        }
        if (profile.Quests is not null && profile.Quests.ContainsKey(quest.Id))
        {
            message = "You have already taken this task.";
            return false;
        }
        if (quest.PrerequisiteId is not null)
        {
            var met = profile.Quests is not null &&
                      profile.Quests.TryGetValue(quest.PrerequisiteId, out var prior) &&
                      prior is not null && prior.Status == QuestStatus.Completed;
            if (!met)
            {
                var priorQuest = QuestCatalog.Find(quest.PrerequisiteId);
                message = priorQuest is null
                    ? "You are not ready for this task."
                    : "Finish '" + priorQuest.Title + "' first.";
                return false;
            }
        }
        profile = QuestRules.Accept(profile, quest, now);
        message = "Accepted '" + quest.Title + "'. " + QuestRules.ObjectiveLine(quest) + ".";
        return true;
    }

    private static bool TurnInQuest(ref ProfileData profile, FarmAction request, PlayerSession session,
        ref int coins, WorldTime time, long now, out string message)
    {
        var quest = QuestCatalog.Find(request.questId)!;
        var giver = NpcCatalog.Find(quest.GiverId);
        if (giver is null) { message = "The quest giver is missing."; return false; }
        var post = Rhythm.Stage(giver, time);
        if (GameWorld.Distance(session.X, session.Z, post.X, post.Z) > NpcCatalog.TalkRadius + .5f)
        {
            message = "Return to " + giver.Name + " at " + giver.Place + ".";
            return false;
        }
        if (profile.Quests is null || !profile.Quests.TryGetValue(quest.Id, out var progress) ||
            progress is null || progress.Status != QuestStatus.Active)
        {
            message = "You have not taken this task.";
            return false;
        }
        if (!QuestRules.IsComplete(quest, progress))
        {
            message = "Not finished yet: " + QuestRules.ProgressLabel(quest, progress) + ".";
            return false;
        }
        if (!CanCarryRewards(profile, quest))
        {
            message = "Make room in your pack for the reward first.";
            return false;
        }
        profile = QuestRules.Complete(profile, quest, now);
        coins += quest.RewardCoins;
        var items = profile.Items;
        foreach (var pair in quest.RewardItems) items = Inventory.Add(items, pair.Key, pair.Value);
        profile = profile with { Items = items };
        profile = ProfileRules.AddXp(profile, "questing", quest.RewardXp);
        message = "Quest complete: '" + quest.Title + "'. " + QuestRules.RewardLabel(quest) + ".";
        return true;
    }

    private static bool CanCarryRewards(ProfileData profile, QuestDef quest)
    {
        var weight = 0f;
        foreach (var pair in quest.RewardItems) weight += ItemCatalog.Get(pair.Key).Weight * pair.Value;
        return ProfileRules.CarryWeight(profile) + weight <= ProfileRules.Capacity(profile) + .001f;
    }

    // ---- trading ----

    private static bool SellGoods(ref ProfileData profile, FarmAction request, PlayerSession session,
        ref int coins, float hour, int season, out string message)
    {
        if (!TradeWindow(session, hour, out message)) return false;
        var items = new Dictionary<string, int>(profile.Items, StringComparer.Ordinal);
        var total = 0;
        var sold = 0;
        if (request.action == "sellItem")
        {
            var id = request.item;
            if (id is null || !Inventory.Has(items, id)) { message = "You have none to sell."; return false; }
            var count = request.amount > 0 ? Math.Min(request.amount, Inventory.Count(items, id)) : Inventory.Count(items, id);
            total = FarmRules.ApplyDemand(
                (int)Math.Round(ItemCatalog.Get(id).Value * count * ProfileRules.StatFor(profile, id, "value")), season, id);
            items = Inventory.Add(items, id, -count);
            sold = count;
            message = "Sold " + count + " " + ItemCatalog.Get(id).Name + " for " + total + " coins.";
        }
        else
        {
            var keep = new HashSet<string>(StringComparer.Ordinal)
                { profile.Tool, profile.Weapon, profile.Armor, ItemCatalog.None, ItemCatalog.Fists };
            foreach (var pair in items.ToArray())
            {
                if (keep.Contains(pair.Key) || !ItemCatalog.IsSellable(pair.Key)) continue;
                var count = pair.Value;
                total += FarmRules.ApplyDemand(
                    (int)Math.Round(ItemCatalog.Get(pair.Key).Value * count * ProfileRules.StatFor(profile, pair.Key, "value")),
                    season, pair.Key);
                sold += count;
                items.Remove(pair.Key);
            }
            message = sold == 0 ? "Nothing in your pack is worth selling." : "Sold " + sold + " goods for " + total + " coins.";
        }
        if (sold == 0) return false;
        coins += total;
        profile = profile with { Items = items };
        profile = ProfileRules.AddXp(profile, "labor", 3);
        return true;
    }

    // The rhythm owns the trade windows: the market stall keeps farmer hours, and the store
    // counter keeps the shop room's own open hours. Position rules stay in AtTradeCounter.
    private static bool TradeWindow(PlayerSession session, float hour, out string message)
    {
        if (GameWorld.Distance(session.X, session.Z, FarmRules.MarketX, FarmRules.MarketZ) <= FarmRules.MarketRadius + .5f)
        {
            if (Rhythm.MarketOpen(hour)) { message = string.Empty; return true; }
            message = "The market stall is closed; it trades " + Rhythm.MarketHoursLabel + ".";
            return false;
        }
        var room = InteriorCatalog.Find("shop");
        if (room is not null && InRoomKind(session, "trade") && NearFixture(session, "counter"))
        {
            if (InteriorCatalog.IsOpen(room, hour)) { message = string.Empty; return true; }
            message = "The store is closed. It opens " + InteriorCatalog.HoursLabel(room) + ".";
            return false;
        }
        message = "Sell goods at the market stall or a shop counter.";
        return false;
    }

    private static bool AtTradeCounter(PlayerSession session) =>
        GameWorld.Distance(session.X, session.Z, FarmRules.MarketX, FarmRules.MarketZ) <= FarmRules.MarketRadius + .5f ||
        (InRoomKind(session, "trade") && NearFixture(session, "counter"));

    private static bool BuyItem(ref ProfileData profile, FarmAction request, PlayerSession session,
        ref int coins, float hour, out string message)
    {
        if (!TradeWindow(session, hour, out message)) return false;
        var id = request.item;
        if (id is null || !ItemCatalog.Exists(id)) { message = "Unknown item."; return false; }
        var def = ItemCatalog.Get(id);
        if (profile.Vehicle == id) { message = "Buy vehicles at the dealership."; return false; }
        var count = request.amount > 0 ? Math.Min(request.amount, 10) : 1;
        var cost = def.Value * count;
        if (coins < cost) { message = def.Name + " costs " + cost + " coins."; return false; }
        if (!ProfileRules.CanCarry(profile, id, count)) { message = "Your pack is full."; return false; }
        coins -= cost;
        profile = profile with { Items = Inventory.Add(profile.Items, id, count) };
        message = "Bought " + count + " " + def.Name + " for " + cost + " coins.";
        return true;
    }

    // ---- social: emotes and barter ----

    private static bool Emote(PlayerSession session, FarmAction request, long now, out string message)
    {
        var def = EmoteCatalog.Find(request.emote);
        if (def is null) { message = "Unknown emote."; return false; }
        // One bubble at a time: a new emote replaces the previous one instead of queueing.
        session.ShowEmote(def.Id, now);
        message = EmoteCatalog.Line(session.Name, def.Id);
        return true;
    }

    // The waypoint is placed where the server already thinks the player stands, so the client
    // cannot mark a spot it has not walked to.
    private static bool Ping(PlayerSession session, long now, out string message)
    {
        if (session.InteriorId is not null)
        {
            message = PingRules.IndoorRefusal;
            return false;
        }
        var refusal = PingRules.Refusal(session.PingAtUnixMs, now);
        if (!string.IsNullOrEmpty(refusal))
        {
            message = refusal;
            return false;
        }
        session.ShowPing(session.X, session.Z, now);
        message = "Pinged the map.";
        return true;
    }

    // An offer names both halves of the exchange, so the recipient never has to guess what they
    // are agreeing to. It is remembered on the recipient's session and expires on its own.
    private static bool OfferTrade(ProfileData profile, PlayerSession session,
        IEnumerable<PlayerSession> sessions, FarmAction request, long now, out string message)
    {
        var recipient = FindPlayer(sessions, session, request.target);
        if (recipient is null) { message = "That player is no longer here."; return false; }
        if (!TradeRules.InRange(session, recipient))
        {
            message = "Walk up to " + recipient.Name + " to trade.";
            return false;
        }
        var id = request.item;
        if (id is null || !ItemCatalog.Exists(id)) { message = "Unknown item."; return false; }
        var count = request.amount > 0 ? request.amount : 1;
        if (count > TradeRules.MaxStack) { message = "That is more than one trade can carry."; return false; }
        if (!Inventory.Has(profile.Items, id, count)) { message = "You are not carrying that many."; return false; }
        if (IsEquipped(profile, id)) { message = "Unequip " + ItemCatalog.Get(id).Name + " first."; return false; }

        var wantId = request.wantItem;
        var wantCount = request.wantAmount;
        if (string.IsNullOrWhiteSpace(wantId)) { wantId = string.Empty; wantCount = 0; }
        else
        {
            if (!ItemCatalog.Exists(wantId)) { message = "Unknown item in the request."; return false; }
            if (wantCount <= 0) wantCount = 1;
            if (wantCount > TradeRules.MaxStack) { message = "That is more than one trade can carry."; return false; }
            if (wantId == id && wantCount >= count)
            {
                message = "That trade asks for at least as much as it gives.";
                return false;
            }
        }

        TradeRules.Remember(recipient, new TradeOffer
        {
            FromId = session.Id,
            FromName = session.Name,
            GiveItem = id,
            GiveCount = count,
            WantItem = wantId,
            WantCount = wantCount,
            ExpiresAtUnixMs = now + TradeRules.ExpirySeconds * 1000L
        });
        message = wantCount == 0
            ? "Offered " + count + " " + ItemCatalog.Get(id).Name + " to " + recipient.Name + "."
            : "Offered " + count + " " + ItemCatalog.Get(id).Name + " to " + recipient.Name + " for " +
              wantCount + " " + ItemCatalog.Get(wantId).Name + ".";
        return true;
    }

    private static bool AcceptTrade(ref ProfileData profile, PlayerSession session, FarmData next,
        IEnumerable<PlayerSession> sessions, FarmAction request, long now, out string message)
    {
        var sender = FindPlayer(sessions, session, request.target);
        if (sender is null) { message = "That player is no longer here."; return false; }
        var offer = TradeRules.Find(session, sender.Id, now);
        if (offer is null)
        {
            message = "That offer expired. Ask " + sender.Name + " to send it again.";
            return false;
        }
        if (!TradeRules.InRange(session, sender))
        {
            message = "Walk up to " + sender.Name + " to trade.";
            return false;
        }
        if (!next.Profiles.TryGetValue(sender.Name, out var senderProfile))
        {
            message = "That player is no longer here.";
            return false;
        }

        var giveName = ItemCatalog.Get(offer.GiveItem).Name;
        var wantName = offer.WantCount > 0 ? ItemCatalog.Get(offer.WantItem).Name : string.Empty;
        if (!Inventory.Has(senderProfile.Items, offer.GiveItem, offer.GiveCount))
        {
            TradeRules.Drop(session, sender.Id);
            message = sender.Name + " no longer has " + giveName + ".";
            return false;
        }
        if (offer.WantCount > 0 && !Inventory.Has(profile.Items, offer.WantItem, offer.WantCount))
        {
            TradeRules.Drop(session, sender.Id);
            message = "You no longer have " + wantName + ".";
            return false;
        }
        if (IsEquipped(senderProfile, offer.GiveItem) ||
            (offer.WantCount > 0 && IsEquipped(profile, offer.WantItem)))
        {
            message = "Unequip that item first.";
            return false;
        }

        // Both packs must end up under capacity: handing items over frees the space the incoming
        // ones need, so the check runs on the post-trade inventories, not the current ones.
        var senderItems = Inventory.Add(senderProfile.Items, offer.GiveItem, -offer.GiveCount);
        if (offer.WantCount > 0) senderItems = Inventory.Add(senderItems, offer.WantItem, offer.WantCount);
        var recipientItems = profile.Items;
        if (offer.WantCount > 0) recipientItems = Inventory.Add(recipientItems, offer.WantItem, -offer.WantCount);
        recipientItems = Inventory.Add(recipientItems, offer.GiveItem, offer.GiveCount);
        if (Inventory.Weight(senderItems) > ProfileRules.Capacity(senderProfile) + .001f)
        {
            message = sender.Name + " cannot carry that much.";
            return false;
        }
        if (Inventory.Weight(recipientItems) > ProfileRules.Capacity(profile) + .001f)
        {
            message = "Your pack cannot carry that much.";
            return false;
        }

        next.Profiles[sender.Name] = senderProfile with { Items = senderItems };
        profile = profile with { Items = recipientItems };
        TradeRules.Drop(session, sender.Id);
        message = offer.WantCount == 0
            ? "Received " + offer.GiveCount + " " + giveName + " from " + sender.Name + "."
            : "Traded " + offer.WantCount + " " + wantName + " for " + offer.GiveCount + " " + giveName +
              " with " + sender.Name + ".";
        return true;
    }

    private static bool DeclineTrade(PlayerSession session, IEnumerable<PlayerSession> sessions,
        FarmAction request, long now, out string message)
    {
        var sender = FindPlayer(sessions, session, request.target);
        if (sender is null) { message = "That player is no longer here."; return false; }
        if (TradeRules.Find(session, sender.Id, now) is null)
        {
            message = "There is no offer from " + sender.Name + ".";
            return false;
        }
        TradeRules.Drop(session, sender.Id);
        message = "Declined " + sender.Name + "'s offer.";
        return true;
    }

    private static PlayerSession? FindPlayer(IEnumerable<PlayerSession> sessions, PlayerSession self, string? nameOrId) =>
        sessions.FirstOrDefault(other => other != self &&
            (other.Id == nameOrId ||
             string.Equals(other.Name, nameOrId?.Trim(), StringComparison.OrdinalIgnoreCase)));

    private static bool IsEquipped(ProfileData profile, string id) =>
        id == profile.Tool || id == profile.Weapon || id == profile.Armor;
}
