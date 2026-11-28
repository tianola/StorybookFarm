using StorybookFarm.Protocol;
using Xunit;

namespace StorybookFarm.Tests;

// M3 social layer: barter offers are ephemeral, balanced on both sides, and never dupe an item.
public sealed class TradeTests
{
    private static ActionReply Act(TestWorld w, string token, FarmAction action)
    {
        action.commandId = Guid.NewGuid().ToString();
        return TestWorld.Good(w.Farm.Act(token, action));
    }

    private static FarmAction Offer(string target, string item, int amount, string wantItem = "", int wantAmount = 0) =>
        new()
        {
            action = "tradeOffer", target = target, item = item, amount = amount,
            wantItem = wantItem, wantAmount = wantAmount
        };

    private static PlayerSnapshot Player(FarmSnapshot farm, string name) =>
        farm.players.Single(player => player.name == name);

    private static int Count(PlayerSnapshot player, string item) =>
        player.items.Where(slot => slot.item == item).Sum(slot => slot.count);

    [Fact]
    public void Barter_moves_both_halves_once_and_clears_the_offer()
    {
        var w = new TestWorld();
        var anla = w.Player("Anla");
        var boro = w.Player("Boro");

        var offer = Act(w, anla.token, Offer("Boro", "fiber", 1, "crop", 1));
        Assert.True(offer.ok);
        var pending = Assert.Single(offer.farm.trades);
        Assert.Equal("Anla", pending.from);
        Assert.Equal("Boro", pending.to);
        Assert.Equal("fiber", pending.giveItem);
        Assert.Equal("crop", pending.wantItem);
        Assert.InRange(pending.secondsLeft, 1, 60);

        var accept = Act(w, boro.token, new FarmAction { action = "tradeAccept", target = "Anla" });
        Assert.True(accept.ok);
        Assert.Contains("Anla", accept.message);
        Assert.Empty(accept.farm.trades);

        var after = w.Snapshot(anla.token);
        Assert.Equal(1, Count(Player(after, "Anla"), "fiber"));
        Assert.Equal(2, Count(Player(after, "Anla"), "crop"));
        Assert.Equal(3, Count(Player(after, "Boro"), "fiber"));
        Assert.Equal(0, Count(Player(after, "Boro"), "crop"));
    }

    [Fact]
    public void Offer_requires_being_within_reach_of_the_partner()
    {
        var w = new TestWorld();
        var anla = w.Player("Anla");
        var boro = w.Player("Boro");
        // Far enough to break the 4.5 m trade reach, close enough that the 15 s idle prune does
        // not drop the session mid-walk.
        w.Walk(boro.token, 12, 0);

        var offer = Act(w, anla.token, Offer("Boro", "fiber", 1));
        Assert.False(offer.ok);
        Assert.Contains("Walk up to Boro", offer.message);
        Assert.Empty(w.Snapshot(anla.token).trades);
    }

    [Fact]
    public void Cannot_offer_more_than_you_carry()
    {
        var w = new TestWorld();
        var anla = w.Player("Anla");
        w.Player("Boro");

        var offer = Act(w, anla.token, Offer("Boro", "fiber", 5));
        Assert.False(offer.ok);
        Assert.Contains("not carrying", offer.message);
    }

    [Fact]
    public void Offer_expires_so_a_stale_card_cannot_be_accepted()
    {
        var w = new TestWorld();
        var anla = w.Player("Anla");
        var boro = w.Player("Boro");
        Assert.True(Act(w, anla.token, Offer("Boro", "fiber", 1)).ok);

        // Poll while the clock runs, exactly as a connected client would: the offer expires but
        // neither session idles out.
        for (var second = 0; second < 61; second++)
        {
            w.Clock.Advance(1);
            w.Snapshot(anla.token);
            w.Snapshot(boro.token);
        }
        var accept = Act(w, boro.token, new FarmAction { action = "tradeAccept", target = "Anla" });
        Assert.False(accept.ok);
        Assert.Contains("expired", accept.message);
        Assert.Equal(2, Count(Player(w.Snapshot(anla.token), "Anla"), "fiber"));
    }

    [Fact]
    public void Decline_removes_the_offer_without_moving_anything()
    {
        var w = new TestWorld();
        var anla = w.Player("Anla");
        var boro = w.Player("Boro");
        Assert.True(Act(w, anla.token, Offer("Boro", "fiber", 1)).ok);

        var decline = Act(w, boro.token, new FarmAction { action = "tradeDecline", target = "Anla" });
        Assert.True(decline.ok);
        Assert.Empty(decline.farm.trades);
        Assert.Equal(2, Count(Player(w.Snapshot(anla.token), "Anla"), "fiber"));
    }

    [Fact]
    public void A_gift_needs_no_item_in_return()
    {
        var w = new TestWorld();
        var anla = w.Player("Anla");
        var boro = w.Player("Boro");
        var offer = Act(w, anla.token, Offer("Boro", "crop", 1));
        Assert.True(offer.ok);
        Assert.Equal(0, offer.farm.trades[0].wantCount);

        var accept = Act(w, boro.token, new FarmAction { action = "tradeAccept", target = "Anla" });
        Assert.True(accept.ok);
        var after = w.Snapshot(boro.token);
        Assert.Equal(0, Count(Player(after, "Anla"), "crop"));
        Assert.Equal(2, Count(Player(after, "Boro"), "crop"));
    }

    [Fact]
    public void A_player_cannot_trade_with_themselves()
    {
        var w = new TestWorld();
        var anla = w.Player("Anla");
        var offer = Act(w, anla.token, Offer("Anla", "fiber", 1));
        Assert.False(offer.ok);
    }

    [Fact]
    public void Trading_with_a_departed_player_fails_and_leaves_the_pack_alone()
    {
        var w = new TestWorld();
        var anla = w.Player("Anla");
        var boro = w.Player("Boro");
        Assert.True(Act(w, anla.token, Offer("Boro", "fiber", 1)).ok);
        TestWorld.Good(w.Farm.Leave(boro.token));

        var accept = Act(w, anla.token, new FarmAction { action = "tradeAccept", target = "Boro" });
        Assert.False(accept.ok);
        Assert.Equal(2, Count(Player(w.Snapshot(anla.token), "Anla"), "fiber"));
    }

    [Fact]
    public void Emote_is_recorded_for_the_snapshot_and_unknown_emotes_are_rejected()
    {
        var w = new TestWorld();
        var anla = w.Player("Anla");
        var emote = Act(w, anla.token, new FarmAction { action = "emote", emote = "wave" });
        Assert.True(emote.ok);
        Assert.Contains("waves", emote.message);
        var me = Player(w.Snapshot(anla.token), "Anla");
        Assert.Equal("wave", me.emote);
        Assert.True(me.emoteAtUnixMs > 0);

        var bad = w.Farm.Act(anla.token, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "emote", emote = "moonwalk"
        });
        Assert.Equal(400, bad.StatusCode);
    }
}
