#nullable enable
using System;
using System.Collections.Generic;

namespace StorybookFarm.Server;

// Emotes are presentation only: the server records who played which one and when so every client
// draws the same bubble, but nothing about the world changes.
public sealed record EmoteDef(string Id, string Verb, string Label);

public static class EmoteCatalog
{
    // How long a client should keep the bubble up. Shared so the rule is not duplicated per client.
    public const int DisplaySeconds = 4;

    public static readonly EmoteDef[] All =
    {
        new("wave", "waves", "Wave"),
        new("bow", "bows", "Bow"),
        new("cheer", "cheers", "Cheer"),
        new("dance", "dances", "Dance"),
        new("laugh", "laughs", "Laugh"),
        new("shrug", "shrugs", "Shrug")
    };

    private static readonly Dictionary<string, EmoteDef> Index =
        All.ToDictionary(def => def.Id, StringComparer.Ordinal);

    public static EmoteDef? Find(string? id) =>
        id is not null && Index.TryGetValue(id, out var def) ? def : null;

    public static string Line(string name, string emoteId) =>
        Find(emoteId) is { } def ? name + " " + def.Verb + "." : name + " moves.";
}
