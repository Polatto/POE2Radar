using System.Globalization;
using POE2Radar.Core.Game;

namespace POE2Radar.Overlay;

/// <summary>What the renderer draws beside a battle window of the Atlas.</summary>
public sealed record ArmyGuideView(IReadOnlyList<TempleLine> Lines, (float X, float Y, float W, float H) Window);

/// <summary>Turns the picks of <see cref="ArmyAdvisor"/> into words: what to place, and what to take out.</summary>
internal static class ArmyGuide
{
    private static string N(int n) => n.ToString("N0", CultureInfo.InvariantCulture);
    private static string List(IEnumerable<TroopStack> troops) => string.Join(" + ", troops.Select(t => $"{N(t.Count)} {t.Name}"));

    public static ArmyGuideView? Build(BattleView v)
    {
        if (v.Stock is null) return null;
        var lines = new List<TempleLine>(); void Say(TempleTone t, string s) => lines.Add(new TempleLine(t, s));
        var picks = ArmyAdvisor.Picks(v.Required, v.Stock, v.Enemy); var placed = v.Placed.GroupBy(t => t.Id).Select(g => g.First() with { Count = g.Sum(t => t.Count) }).ToList();
        if (picks.Count == 0)
        {
            Say(TempleTone.Title, "Not enough troops");
            Say(TempleTone.Text, $"All you have adds up to {N(v.Stock.Sum(t => t.Power * t.Count))} power. This battle asks for {N(v.Required)}.");
            return new ArmyGuideView(lines, v.Window);
        }
        bool Is(ArmyPick p) => p.Troops.Count == placed.Count && p.Troops.All(t => placed.Any(o => o.Id == t.Id && o.Count >= t.Count && (o.Count - t.Count) * t.Power <= v.Required / 20));
        var power = v.PlacedPower; var ready = picks.Take(2).FirstOrDefault(Is);
        if (ready is not null)
        {
            Say(TempleTone.Title, "Army ready");
            Say(TempleTone.Text, $"{List(placed)}: {N(power)} power, {N(v.Required)} required.");
            return new ArmyGuideView(lines, v.Window);
        }
        var best = picks[0];
        Say(TempleTone.Title, $"Place {List(best.Troops)}");
        Say(TempleTone.Text, $"{N(best.Power)} power, {N(v.Required)} required." + (best.Revives ? " They can come back after dying." : ""));
        if (placed.Where(o => best.Troops.All(t => t.Id != o.Id)).ToList() is { Count: > 0 } extra) Say(TempleTone.Warn, $"Take out the {string.Join(" and the ", extra.Select(t => t.Name))}.");
        if (picks.Count > 1) Say(TempleTone.Hint, $"Or {List(picks[1].Troops)} ({N(picks[1].Power)}).");
        return new ArmyGuideView(lines, v.Window);
    }
}
