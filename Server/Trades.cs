#nullable enable
using System;
using System.Collections.Generic;

namespace StorybookFarm.Server;

// A barter offer is per-connection state: it lives on the recipient's session, so it disappears
// with either party and never reaches the world file. Coins are a shared farm purse in this game,
// so a trade moves items only.
public sealed class TradeOffer
{
    public string FromId { get; init; } = string.Empty;
    public string FromName { get; init; } = string.Empty;
    public string GiveItem { get; init; } = string.Empty;
    public int GiveCount { get; init; }
    // An empty WantItem with a zero count is a gift: nothing is asked in return.
    public string WantItem { get; init; } = string.Empty;
    public int WantCount { get; init; }
    public long ExpiresAtUnixMs { get; init; }
}

public static class TradeRules
{
    // Same reach as a melee swing: close enough that both players can see each other's bubble.
    public const float Range = 4.5f;
    public const int ExpirySeconds = 60;
    public const int MaxStack = 999;

    public static bool InRange(PlayerSession a, PlayerSession b) =>
        string.Equals(a.InteriorId, b.InteriorId, StringComparison.Ordinal) &&
        GameWorld.Distance(a.X, a.Z, b.X, b.Z) <= Range;

    public static void DropExpired(PlayerSession session, long now) =>
        session.Offers.RemoveAll(offer => offer.ExpiresAtUnixMs <= now);

    public static TradeOffer? Find(PlayerSession recipient, string? fromId, long now)
    {
        DropExpired(recipient, now);
        return fromId is null ? null : recipient.Offers.Find(offer => offer.FromId == fromId);
    }

    // One outstanding offer per sender keeps the recipient's card unambiguous.
    public static void Remember(PlayerSession recipient, TradeOffer offer)
    {
        recipient.Offers.RemoveAll(existing => existing.FromId == offer.FromId);
        recipient.Offers.Add(offer);
    }

    public static void Drop(PlayerSession recipient, string fromId) =>
        recipient.Offers.RemoveAll(offer => offer.FromId == fromId);

    public static void Clear(PlayerSession session) => session.Offers.Clear();
}
