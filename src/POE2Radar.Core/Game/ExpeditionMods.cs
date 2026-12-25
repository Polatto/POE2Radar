using System.Globalization;
using System.Text.RegularExpressions;

namespace POE2Radar.Core.Game;

/// <summary>
/// What the map's own modifiers change in an expedition, from the texts on the screen (pure logic). A line only counts when ALL of it is a modifier as the
/// game writes it (poe2_stat_descriptions.json): the same scan also sees the chat, where people write about expeditions and remnants with numbers.
/// </summary>
/// <param name="MinRuneSlots">"Verisium Remnants have at least N Rune slots"; 0 = no such modifier.</param>
public sealed partial record ExpeditionMods(float RangePct, float RadiusPct, int MinRuneSlots, IReadOnlyList<string> Lines)
{
    /// <summary>Null when no modifier is on the screen: nothing was read, and the caller should look again.</summary>
    public static ExpeditionMods? Parse(IEnumerable<string> texts)
    {
        float range = 0, radius = 0; var slots = 0; var lines = new List<string>();
        foreach (var line in texts.SelectMany(t => Tag().Replace(t, "$1").Split('\n')).Select(l => l.Trim()).Distinct())
        {
            if (Explosive().Match(line) is { Success: true } e)
            {
                var pct = float.Parse(e.Groups[1].Value, CultureInfo.InvariantCulture) * (e.Groups[2].Value == "reduced" ? -1 : 1);
                if (e.Groups[3].Value == "Radius") radius += pct; else range += pct;
            }
            else if (RuneSlots().Match(line) is { Success: true } r) slots = Math.Max(slots, int.Parse(r.Groups[1].Value, CultureInfo.InvariantCulture));
            else continue;
            lines.Add(line);
        }
        return lines.Count == 0 ? null : new ExpeditionMods(range, radius, slots, lines);
    }

    /// <summary>"[ContainsExpedition|Expedition]" is read as "Expedition".</summary>
    [GeneratedRegex(@"\[(?:[^\]|]*\|)?([^\]]*)\]")] private static partial Regex Tag();
    [GeneratedRegex(@"^(\d{1,3}(?:\.\d+)?)% (increased|reduced) (?:Expedition )?Explosive (Placement Range|Radius)$")] private static partial Regex Explosive();
    [GeneratedRegex(@"^(?:All |A )?Verisium Remnants?(?: in Area)?(?: will)? have at least (\d{1,2}) Rune [Ss]lots$")] private static partial Regex RuneSlots();
}
