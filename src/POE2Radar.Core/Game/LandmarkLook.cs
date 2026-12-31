using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace POE2Radar.Core.Game;

/// <summary>
/// What a tile landmark is, told from its curated label first and its tile file second, and with it the game icon it draws with and how its name
/// is written: "Kabala (+2 Passive)" = a boss called Kabala, with "+2 Passive" beside it in a quieter colour. Pure logic.
/// </summary>
public static class LandmarkLook
{
    /// <summary><paramref name="Icon"/> is a MinimapIcons.dat id, null when nothing says what the place is. <paramref name="Main"/>: a boss or a
    /// reward, drawn a little larger than an exit.</summary>
    public sealed record Look(string? Icon, string Name, string Detail, bool Main);

    public const string Exit = "Entrance", Boss = "ConquerorsBossActive", Reward = "RewardGenericItems", Gems = "RewardGems", Currency = "RewardCurrency",
        Bench = "CraftingBenchIcon", Person = "FacePerson", Objective = "QuestObject", Waypoint = "Waypoint";

    private static readonly ConcurrentDictionary<(string, string), Look> Known = new();
    private static readonly Lazy<HashSet<string>> Zones = new(() => ZoneGuide.Shared.Names.Select(Plain).Where(n => n.Length > 3).ToHashSet(StringComparer.Ordinal));

    public static Look For(string path, string label) => Known.GetOrAdd((path, label), static k => Decide(k.Item1, k.Item2));

    private static Look Decide(string path, string label)
    {
        var (name, detail) = Split(label.Trim());
        var file = Path.GetFileNameWithoutExtension(path);
        bool Says(params string[] words) => words.Any(w => Regex.IsMatch(label, $@"\b{w}s?\b", RegexOptions.IgnoreCase));   // whole words: Crowbell is no bell, Torbik no orb
        bool Tile(params string[] words) => words.Any(w => file.Contains(w, StringComparison.OrdinalIgnoreCase));

        // The label was written by someone who knows the place, so it decides first. An exit is called by the area it leads to.
        if (Zones.Value.Contains(Plain(name)) || Says("exit", "entrance", "stairs", "transition")) return new(Exit, name, detail, false);
        if (Says("no reward", "no loot")) return new(null, name, detail, false);
        if (Says("waypoint")) return new(Waypoint, name, detail, false);
        if (Says("survivor")) return new(Person, name, detail, true);
        if (Says("boss", "arena", "rare fight", "rare monster") || detail.Length > 0 && Tile("boss", "arena")) return new(Boss, name, detail, true);
        if (Says("bench")) return new(Bench, name, detail, true);
        if (Says("vendor", "sells")) return new(Person, name, detail, true);
        if (Says("gem", "spirit")) return new(Gems, name, detail, true);
        if (Says("orb", "jeweller", "jeweller's", "bell", "currency")) return new(Currency, name, detail, true);
        if (detail.Length > 0 || Says("chest", "loot", "vault", "trove", "riches", "unique", "reward", "cache")) return new(Reward, name, detail, true);
        if (Tile("boss", "arena")) return new(Boss, name, detail, true);
        if (Says("quest", "lever", "generator", "seal", "altar", "idol", "medallion", "mechanism", "crystal", "beacon", "forge", "mechanic", "buff")) return new(Objective, name, detail, true);
        if (Tile("transition", "entrance", "exit", "stairs")) return new(Exit, name, detail, false);
        return new(null, name, detail, false);
    }

    /// <summary>"Boss - Rashida" → Rashida (the icon says boss); "Kabala (+2 Passive)" → Kabala, "+2 Passive"; "Bell - Currency" → Bell, "Currency".</summary>
    private static (string Name, string Detail) Split(string label)
    {
        foreach (var lead in new[] { "Boss - ", "Quest - " })
            if (label.Length > lead.Length && label.StartsWith(lead, StringComparison.OrdinalIgnoreCase)) label = label[lead.Length..];
        var open = label.IndexOf('(');
        if (open > 0 && label.EndsWith(')')) return (label[..open].TrimEnd(), label[(open + 1)..^1].Trim());
        var dash = label.IndexOf(" - ", StringComparison.Ordinal);
        return dash > 0 ? (label[..dash].TrimEnd(), label[(dash + 3)..].Trim()) : (label, "");
    }

    /// <summary>Letters only, without the article: the table and the game do not agree on "The", apostrophes and spaces.</summary>
    private static string Plain(string s)
    {
        s = s.Trim();
        if (s.StartsWith("The ", StringComparison.OrdinalIgnoreCase)) s = s[4..];
        return string.Concat(s.Where(char.IsLetter)).ToLowerInvariant();
    }
}
