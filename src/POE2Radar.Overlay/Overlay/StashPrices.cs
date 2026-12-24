using POE2Radar.Core.Game;
using POE2Radar.Overlay.Pricing;

namespace POE2Radar.Overlay;

/// <summary>The price of one item, on its slot. No <see cref="Text"/> = only the frame (slots too small for a label).</summary>
public readonly record struct StashLabel(float X, float Y, float W, float H, string Text, bool Highlight);

/// <summary>What one open window shows: a label per item worth it, and the strip with the total.</summary>
public sealed record StashPrices(bool Right, string Title, IReadOnlyList<string> Lines, IReadOnlyList<StashLabel> Labels)
{
    /// <summary>The exchange rate and the Chaos Orb's own listing differ by a hair: 0.97 counts as 1.</summary>
    private const double Hair = 0.97;

    /// <summary>Labels the currency of a window. The two floors are in chaos and count ONE unit, not the stack; without the chaos rate there is no
    /// floor and no frame. Gear is left out: its price depends on the mods (that is the price check). Null = nothing priced here.</summary>
    public static StashPrices? Build(Poe2Live.StashView view, PriceBook book, double showFrom, double frameFrom, float minSlot, Func<int, bool> unsure)
    {
        var rate = book.HaveChaos ? book.ExPerChaos : 0;
        var labels = new List<StashLabel>(); var all = new List<(string Name, int Stack, double Total)>(); var hidden = 0; double hiddenEx = 0;
        foreach (var it in view.Items)
        {
            if (it.Rarity is Poe2Live.Rarity.Magic or Poe2Live.Rarity.Rare or Poe2Live.Rarity.Unique || book.TryByName(it.Name) is not { Exalted: > 0 } p) continue;
            all.Add((p.Name, it.Stack, p.Exalted * it.Stack));
            var frame = rate > 0 && frameFrom > 0 && p.Exalted >= frameFrom * rate * Hair;
            if (!frame && rate > 0 && p.Exalted < showFrom * rate * Hair) { hidden++; hiddenEx += p.Exalted * it.Stack; continue; }
            if (it.W < minSlot && !frame) continue;
            labels.Add(new StashLabel(it.X, it.Y, it.W, it.H, it.W < minSlot ? "" : book.FormatShort(p.Exalted, p.Name) + (unsure(p.Quantity) ? "?" : ""), frame));
        }
        if (all.Count == 0) return null;
        // The same thing in two slots is one line: "Worth most" names three different things.
        var most = all.GroupBy(a => a.Name).Select(g => (Name: g.Key, Stack: g.Sum(a => a.Stack), Total: g.Sum(a => a.Total))).OrderByDescending(g => g.Total).Take(3).ToList();
        var lines = new List<string> { (most.Count > 1 ? "Worth most: " : "") + string.Join(", ", most.Select(m => $"{(m.Stack > 1 ? m.Stack + " " : "")}{m.Name} {book.FormatShort(m.Total, m.Name)}")) };
        if (hidden > 0) lines.Add($"{hidden} without a label, under {showFrom:0.##} chaos each ({book.Format(hiddenEx)} in all)");
        return new StashPrices(view.Title == "Inventory", $"{view.Title}: {book.Format(all.Sum(a => a.Total))} in total", lines, labels);
    }
}
