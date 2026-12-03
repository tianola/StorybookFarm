using System;
using System.Collections.Generic;

namespace StorybookFarm.Protocol
{

// Shared between the server's authored encounters and the client's seeded region generator.
// The generator may shift a center slightly to keep a seed inside world bounds, but starts from
// these bearings and reaches so scenery and playable content stay in the same part of the valley.
public readonly struct WorldRegionAnchor
{
    public string Id { get; }
    public float BearingDegrees { get; }
    public float Distance { get; }
    public float Spread { get; }
    public float Radius { get; }
    public float X => MathF.Cos(BearingDegrees * MathF.PI / 180f) * Distance;
    public float Z => MathF.Sin(BearingDegrees * MathF.PI / 180f) * Distance;

    public WorldRegionAnchor(string id, float bearingDegrees, float distance, float spread, float radius)
    {
        Id = id;
        BearingDegrees = bearingDegrees;
        Distance = distance;
        Spread = spread;
        Radius = radius;
    }
}

public static class WorldRegionAnchors
{
    public static readonly WorldRegionAnchor Wood = new("Wood", 208f, 196f, 70f, 58f);
    public static readonly WorldRegionAnchor Grotto = new("Grotto", 58f, 206f, 68f, 52f);
    public static readonly WorldRegionAnchor Coast = new("Coast", 316f, 198f, 66f, 62f);
    public static readonly WorldRegionAnchor Meadow = new("Meadow", 118f, 192f, 66f, 55f);
    public static readonly WorldRegionAnchor Highlands = new("Highlands", 268f, 224f, 72f, 64f);
    public static readonly WorldRegionAnchor Ruins = new("Ruins", 8f, 210f, 64f, 54f);
    public static readonly WorldRegionAnchor Pinewood = new("Pinewood", 96f, 206f, 68f, 60f);
    public static readonly WorldRegionAnchor Marsh = new("Marsh", 31f, 236f, 62f, 50f);
    public static readonly WorldRegionAnchor Badlands = new("Badlands", 320f, 250f, 66f, 56f);

    public static IReadOnlyList<WorldRegionAnchor> All { get; } = new[]
    {
        Wood, Grotto, Coast, Meadow, Highlands, Ruins, Pinewood, Marsh, Badlands
    };

    public static WorldRegionAnchor For(string id)
    {
        foreach (var anchor in All)
            if (string.Equals(anchor.Id, id, StringComparison.Ordinal)) return anchor;
        throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown world region.");
    }
}
}
