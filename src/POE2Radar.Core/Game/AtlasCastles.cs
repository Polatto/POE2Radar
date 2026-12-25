using System.Text.Json;

namespace POE2Radar.Core.Game;

/// <summary>One faction-war castle of Conquerors of Wraeclast, from the public list GGG serves (index 0..99).</summary>
public sealed record AtlasCastle(int Index, int BlockX, int BlockY, string Faction, double Strength, IReadOnlyList<int> Neighbours)
{
    /// <summary>Where to point before the castle's node is loaded: the middle of its 16x16 block (the 12 seen sat 5 to 11 into it).</summary>
    public (int X, int Y) Middle => ((BlockX << Poe2.AtlasRegionButton.BlockShift) + 8, (BlockY << Poe2.AtlasRegionButton.BlockShift) + 8);
}

/// <summary>A castle to mark: <see cref="Node"/> is its loaded node's index, or -1 when only the block is known.</summary>
public readonly record struct CastleTarget(AtlasCastle Castle, (int X, int Y) Grid, int Node, double Distance);

/// <summary>
/// The 100 faction castles on the Atlas. The game loads a castle's node only near where you have been, so the enemy ones are missing from memory;
/// GGG's list has all of them, with block_x/block_y = the atlas grid &gt;&gt; 4 (✓ live 2026-12-25: 12 of 12 loaded castles sit in a listed block).
/// The map's own name ("Karui Castle", Conquerors_Castle_KaruiPvP) is the building's STYLE, not who holds it: only the list knows the owner.
/// </summary>
public static class AtlasCastles
{
    public static readonly string[] Factions = ["Ezomyte", "Karui", "Maraketh"];

    /// <summary>A castle of the faction war. The campaign ones (Rathmire, Morukoa, Lazarin) have no "PvP" in the id.</summary>
    public static bool IsCastle(string code) => code.StartsWith("Conquerors_Castle_", StringComparison.Ordinal) && code.EndsWith("PvP", StringComparison.Ordinal);

    /// <summary>Read GGG's list. Entries without a block or a known faction are left out; anything that is not the list gives an empty result.</summary>
    public static IReadOnlyList<AtlasCastle> Parse(string json)
    {
        var list = new List<AtlasCastle>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return list;
            foreach (var c in data.EnumerateArray())
            {
                if (c.ValueKind != JsonValueKind.Object || Int(c, "index") is not { } index || Int(c, "block_x") is not { } x || Int(c, "block_y") is not { } y) continue;
                var faction = c.TryGetProperty("faction", out var f) && f.ValueKind == JsonValueKind.String ? Factions.FirstOrDefault(k => k == f.GetString()) : null;
                if (faction == null) continue;
                var near = new List<int>();
                if (c.TryGetProperty("adjacent_castle_indices", out var adj) && adj.ValueKind == JsonValueKind.Array)
                    foreach (var a in adj.EnumerateArray()) if (a.ValueKind == JsonValueKind.Number && a.TryGetInt32(out var i)) near.Add(i);
                var strength = c.TryGetProperty("relative_strength", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetDouble() : 1;
                list.Add(new AtlasCastle(index, x, y, faction, Math.Clamp(strength, 0, 1), near));
            }
        }
        catch (JsonException) { list.Clear(); }
        return list;
        static int? Int(JsonElement o, string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;
    }

    /// <summary>The player's faction: whoever holds the castles the Atlas shows as completed (✓ live: 10 of 10 were the player's own). Null when
    /// none is loaded.</summary>
    public static string? FactionOf(IReadOnlyList<Poe2Atlas.AtlasNodeLive> nodes, IReadOnlyList<AtlasCastle> castles)
    {
        var byBlock = ByBlock(castles);
        return nodes.Where(n => n.Completed && IsCastle(n.MapCode) && byBlock.ContainsKey(n.Block)).GroupBy(n => byBlock[n.Block].Faction)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
    }

    /// <summary>The faction read before, kept with its league: a new league starts without one.</summary>
    public static string Remember(string league, string faction) => $"{league}|{faction}";
    public static string? Seen(string? saved, string league)
        => saved?.LastIndexOf('|') is int i and > 0 && saved[..i] == league && Factions.Contains(saved[(i + 1)..]) ? saved[(i + 1)..] : null;

    /// <summary>Castles held by the other factions (all of them when the player's is not known), nearest first, measured from the maps the player can
    /// open now.</summary>
    public static List<CastleTarget> Enemies(IReadOnlyList<Poe2Atlas.AtlasNodeLive> nodes, IReadOnlyList<AtlasCastle> castles, string? faction)
    {
        var loaded = new Dictionary<(int X, int Y), int>();
        var open = new List<(int X, int Y)>();
        for (var i = 0; i < nodes.Count; i++)
        {
            if (IsCastle(nodes[i].MapCode)) loaded.TryAdd(nodes[i].Block, i);
            if (nodes[i].Accessible) open.Add(nodes[i].Grid);
        }
        var list = new List<CastleTarget>();
        foreach (var c in castles)
        {
            if (c.Faction == faction) continue;
            var node = loaded.GetValueOrDefault((c.BlockX, c.BlockY), -1);
            var at = node >= 0 ? nodes[node].Grid : c.Middle;
            var best = double.MaxValue;
            foreach (var o in open) { double dx = o.X - at.X, dy = o.Y - at.Y, d = dx * dx + dy * dy; if (d < best) best = d; }
            list.Add(new CastleTarget(c, at, node, best == double.MaxValue ? double.MaxValue : Math.Sqrt(best)));
        }
        return [.. list.OrderBy(t => t.Distance).ThenBy(t => t.Castle.Index)];
    }

    private static Dictionary<(int X, int Y), AtlasCastle> ByBlock(IReadOnlyList<AtlasCastle> castles)
    {
        var d = new Dictionary<(int X, int Y), AtlasCastle>();
        foreach (var c in castles) d.TryAdd((c.BlockX, c.BlockY), c);
        return d;
    }
}
