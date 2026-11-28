#nullable enable
namespace StorybookFarm.Server;

// A ping is a short-lived waypoint every nearby client can see. It carries no world state: the
// position is the sender's server-owned session position (never a client-supplied coordinate),
// it expires on its own, and the cooldown is per session so four players cannot paint the map.
public static class PingRules
{
    public const int LifetimeMs = 3_000;
    public const int CooldownMs = 2_000;

    // Pings belong to the open world: a room has its own coordinate space on the client, so a
    // waypoint placed indoors could not be drawn where the sender meant it.
    public const string IndoorRefusal = "Step outside to place a waypoint.";

    public static string? Refusal(long lastPingAtUnixMs, long now) =>
        lastPingAtUnixMs > 0 && now - lastPingAtUnixMs < CooldownMs
            ? "Your last ping is still cooling down (" +
              (int)System.Math.Ceiling((CooldownMs - (now - lastPingAtUnixMs)) / 1000.0) + "s)."
            : null;

    public static bool Visible(long pingAtUnixMs, long now) =>
        pingAtUnixMs > 0 && now >= pingAtUnixMs && now - pingAtUnixMs < LifetimeMs;
}
