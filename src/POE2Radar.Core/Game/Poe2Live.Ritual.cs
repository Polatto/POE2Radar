namespace POE2Radar.Core.Game;

public sealed partial class Poe2Live
{
    /// <summary>One offered reward of the Ritual Favours window: the item's identity (uniques price by <see cref="Art"/>, everything else
    /// by the base <see cref="Name"/>), its tile's SCREEN rect, and what the game asks for it. <see cref="Cost"/> is the number the tooltip
    /// shows right now: the price, or the fee to defer while the hourglass is on; <see cref="FullCost"/> is always the price.</summary>
    public readonly record struct RitualReward(Rarity Rarity, string? Art, string? Name, bool Identified, float X, float Y, float W, float H,
        int Stack = 1, int Cost = 0, int FullCost = 0, bool Deferred = false);

    /// <summary>The open Favours window. Rects are screen pixels; a button that isn't there has no width.
    /// <see cref="Tribute"/> / <see cref="Rerolls"/>: -1 when not read.</summary>
    public sealed record RitualView(IReadOnlyList<RitualReward> Rewards, int Tribute, int Rerolls, bool Deferring,
        (float X, float Y, float W, float H) Window, (float X, float Y, float W, float H) RerollButton,
        (float X, float Y, float W, float H) DeferButton, (float X, float Y, float W, float H) KingButton);

    private nint _ritualWindow;

    public List<RitualReward> ReadRitualRewards(nint inGameState, float winW, float winH)
        => ReadRitual(inGameState, winW, winH) is { } v ? new(v.Rewards) : new();

    /// <summary>Read the Favours window (null when closed). It is the visible UiRoot child that holds the hourglass button, which the
    /// game names; the buttons and texts are found by name and content, never by a child index. World thread.</summary>
    public RitualView? ReadRitual(nint inGameState, float winW, float winH)
    {
        if (!UiVisible(_ritualWindow) || NamedChild(_ritualWindow, Poe2.Ritual.DeferButton) == 0)
        {
            _ritualWindow = 0;
            var root = Ptr(inGameState + Poe2.InGameState.UiRoot);
            if (root == 0 || !ChildSpan(root, out var rf, out var rn)) return null;
            for (long i = 0; i < rn && _ritualWindow == 0; i++)
                if (Ptr(rf + (nint)(i * 8)) is var el && UiVisible(el) && NamedChild(el, Poe2.Ritual.DeferButton) != 0) _ritualWindow = el;
            if (_ritualWindow == 0) return null;
        }
        var window = _ritualWindow;
        if (!ChildSpan(window, out var f, out var n)) return null;
        (float X, float Y, float W, float H) Rect(nint el) => el != 0 && TryUiElementRect(el, winW, winH, out var x, out var y, out var w, out var h) ? (x, y, w, h) : default;

        int tribute = -1, rerolls = -1; nint dice = 0, grid = 0; var most = 0;
        for (long i = 0; i < n; i++)
        {
            var el = Ptr(f + (nint)(i * 8));
            if (!UiVisible(el) || !ChildSpan(el, out var cf, out var cn)) continue;
            var items = 0;
            for (long k = 0; k < cn && k < 200; k++)
            {
                var kid = Ptr(cf + (nint)(k * 8));
                if (TileItem(kid) != 0) { items++; continue; }
                if (items > 0) continue;
                var text = ReadStdWString(kid + Poe2.UiElement.Text);
                if (text.Length is 0 or > 40) continue;
                if (char.IsAsciiDigit(text[0]) && text.EndsWith("Tribute", StringComparison.Ordinal)) tribute = Digits(text);   // "2.203 Tribute"; a failed defer leaves "Deferring Failed: Insufficient Tribute" behind
                else if (cn == 1 && text.Length <= 2 && text.All(char.IsAsciiDigit)) { rerolls = Digits(text); dice = el; }
            }
            if (items > most) { most = items; grid = el; }
        }

        var rewards = new List<RitualReward>(); int fees = 0, prices = 0;
        if (grid != 0 && ChildSpan(grid, out var gf, out var gn))
            for (long i = 0; i < gn; i++)
            {
                var tile = Ptr(gf + (nint)(i * 8)); var item = TileItem(tile);
                if (item == 0 || !TryUiElementRect(tile, winW, winH, out var x, out var y, out var w, out var h)) continue;
                var (rarity, art, identified, name) = ReadIdentityFromItem(item);
                var stack = 0; if (ResolveComponent(item, "Stack") is var sc && sc != 0) _reader.TryReadStruct(sc + Poe2.StackComponent.Count, out stack);
                int cost = 0, full = 0; var deferred = false;
                if (Ptr(tile + Poe2.Ritual.TileCost) is var c && c != 0 && _reader.TryReadStruct<ushort>(c + Poe2.Ritual.CostNow, out var now) && _reader.TryReadStruct<ushort>(c + Poe2.Ritual.CostFull, out var price))
                {
                    deferred = now == Poe2.Ritual.CostDeferred;
                    if (!deferred) { cost = now; full = price; }
                    if (cost > 0) { if (cost * 2 < full) fees++; else prices++; }   // the hourglass turns every cost into a fee (a tenth); one item that came back after a defer can be under half by itself
                }
                rewards.Add(new RitualReward(rarity, art, name, identified, x, y, w, h, Math.Max(1, stack), cost, full, deferred));
            }
        return new RitualView(rewards, tribute, rerolls, fees > prices, Rect(window), Rect(dice), Rect(NamedChild(window, Poe2.Ritual.DeferButton)), Rect(NamedChild(window, Poe2.Ritual.KingButton)));
    }

    /// <summary>The visible direct child with this element name, or 0.</summary>
    private nint NamedChild(nint el, string name, int most = 64)
    {
        if (el == 0 || !ChildSpan(el, out var f, out var n) || n > most) return 0;
        for (long i = 0; i < n; i++)
            if (Ptr(f + (nint)(i * 8)) is var c && UiVisible(c) && ReadStdWString(c + Poe2.UiElement.Name) == name) return c;
        return 0;
    }

    private static int Digits(string s)
    {
        var v = 0L; var any = false;
        foreach (var c in s) if (char.IsAsciiDigit(c)) { v = v * 10 + (c - '0'); any = true; if (v > 10_000_000) return -1; }
        return any ? (int)v : -1;
    }
}
