using System.Text.RegularExpressions;
using POE2Radar.Core.Game;
using POE2Radar.Overlay.Config;

namespace POE2Radar.Overlay.Menu;

/// <summary>
/// The dashboard's Atlas "Quick set" presets, ported to C# for the in-overlay menu. The dashboard computes them
/// client-side (DashboardHtml.cs: <c>atlasFilterRows</c> + <c>catContent</c>/<c>catMap</c> + <c>CATCOL</c> +
/// <c>ATLAS_PRESETS</c>) over the /api/atlas lists; this mirrors that exactly — KEEP THE TWO IN SYNC — and feeds the
/// result to the same <c>RadarApp.SetAtlasHighlight</c> that POST /api/atlas-highlight calls. Pure logic (no reads).
/// </summary>
internal static class AtlasPresets
{
    public static readonly string[] Keys = { "citadels", "deadly", "bosses", "towers", "uniques" };

    private readonly record struct Row(string Title, string Cat);
    private readonly record struct Preset(Func<Row, bool> Match, bool Track, bool Nav, bool Arrow);

    private static readonly Dictionary<string, Preset> Presets = new()
    {
        ["citadels"] = new(r => r.Cat == "Citadel" || Has(r.Title, "citadel"), true, true, true),
        ["deadly"] = new(r => Has(r.Title, "deadly"), true, true, false),
        ["bosses"] = new(r => Has(r.Title, "boss"), true, false, false),
        ["towers"] = new(r => r.Cat == "Tower" || Has(r.Title, "tower"), true, true, false),
        ["uniques"] = new(r => r.Cat == "Unique" || Has(r.Title, "unique"), true, true, false),
    };

    // Per-category ring colour (dashboard CATCOL); unknown → #3ca0ff.
    private static readonly Dictionary<string, string> CatColor = new()
    {
        ["Boss"] = "#e0533a", ["Mechanic"] = "#3ca0ff", ["Influence"] = "#a06cff", ["Hidden"] = "#ff5db1",
        ["Citadel"] = "#e0b341", ["Tower"] = "#2fb6a8", ["Temple"] = "#d98a2b", ["Vaal"] = "#c0395a",
        ["Unique"] = "#c678dd", ["Merchant"] = "#5aa9e6", ["Map"] = "#8a93a0", ["Type"] = "#d98a2b", ["Island"] = "#40ebe0",
    };

    private static bool Has(string s, string sub) => s.Contains(sub, StringComparison.OrdinalIgnoreCase);

    private static string CatContent(string t)
    {
        if (Regex.IsMatch(t, @"not shown|\[dnt\]", RegexOptions.IgnoreCase)) return "Hidden";
        if (Has(t, "boss")) return "Boss";
        if (Has(t, "influence")) return "Influence";
        return "Mechanic";
    }

    private static string CatMap(string t)
        => Has(t, "citadel") ? "Citadel" : Has(t, "tower") ? "Tower" : Has(t, "temple") ? "Temple" : Has(t, "vaal") ? "Vaal" : "Map";

    /// <summary>The dashboard's unified filter rows (Kind / Type / Content / Map) from the live atlas nodes — the
    /// same groupings RadarApp.AtlasJson serves as allKinds / allDataTags / allTags / allMaps.</summary>
    private static List<Row> Rows(IReadOnlyList<Poe2Atlas.AtlasNodeLive> nodes)
    {
        var rows = new List<Row>();
        foreach (var k in nodes.Where(n => !string.IsNullOrEmpty(n.Kind) && n.Kind != "Normal").Select(n => n.Kind).Distinct())
            rows.Add(new Row(k, k));
        if (nodes.Any(n => n.IsExpeditionIsland))
            rows.Add(new Row(Poe2Atlas.AtlasNodeLive.ExpeditionIslandTag, Poe2Atlas.AtlasNodeLive.ExpeditionIslandTag));
        foreach (var t in nodes.SelectMany(n =>
                     (string.IsNullOrEmpty(n.MapType) || n.MapType == "normal" ? Enumerable.Empty<string>() : new[] { n.MapType })
                     .Concat(n.MapDataTags ?? Array.Empty<string>())).Distinct())
            rows.Add(new Row(t, "Type"));
        foreach (var t in nodes.SelectMany(n => n.Tags).Distinct())
            rows.Add(new Row(t, CatContent(t)));
        foreach (var g in nodes.Where(n => !string.IsNullOrEmpty(n.MapName)).GroupBy(n => n.RuleName))
            rows.Add(new Row(g.Key, g.First().IsExpeditionArea ? "Island" : CatMap(g.Key)));
        return rows;
    }

    /// <summary>Merge preset <paramref name="key"/> (applied to <paramref name="nodes"/>) into the CURRENT rules —
    /// additive, like the dashboard button — and return the full rule list for SetAtlasHighlight plus how many
    /// rows the preset matched. Existing rules keep their colours and flags.</summary>
    public static List<(string tag, string color, bool track, bool nav, bool arrow)> Merge(
        string key, IReadOnlyList<Poe2Atlas.AtlasNodeLive> nodes, RadarSettings s, out int matched)
    {
        matched = 0;
        var order = new List<string>();
        var map = new Dictionary<string, (string Color, bool Track, bool Nav, bool Arrow)>(StringComparer.OrdinalIgnoreCase);
        void Touch(string tag, string color, bool tr, bool nv, bool ar)
        {
            if (!map.TryGetValue(tag, out var e)) { order.Add(tag); e = (color, false, false, false); }
            map[tag] = (string.IsNullOrEmpty(e.Color) ? color : e.Color, e.Track || tr, e.Nav || nv, e.Arrow || ar);
        }
        var colors = s.AtlasHighlightColors ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string ColorOf(string t) => colors.TryGetValue(t, out var c) ? c : "";
        foreach (var t in s.AtlasHighlightTags ?? new()) Touch(t, ColorOf(t), true, false, false);
        foreach (var t in s.AtlasNavTags ?? new()) Touch(t, ColorOf(t), false, true, false);
        foreach (var t in s.AtlasArrowTags ?? new()) Touch(t, ColorOf(t), false, false, true);

        if (Presets.TryGetValue(key, out var p))
            foreach (var r in Rows(nodes).Where(p.Match))
            {
                matched++;
                Touch(r.Title, CatColor.TryGetValue(r.Cat, out var c) ? c : "#3ca0ff", p.Track, p.Nav, p.Arrow);
            }

        return order.Select(t => (t, map[t].Color, map[t].Track, map[t].Nav, map[t].Arrow)).ToList();
    }
}
