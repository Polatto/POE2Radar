using System.Globalization;

namespace POE2Radar.Core.Game;

/// <summary>Average price of the last full hour: how many of a currency one item trades for, and how much was traded, in divine.</summary>
public readonly record struct ExchangeRate(double PerItem, double Volume);

/// <summary>The hour's averages. <see cref="Divine"/> = what one of each currency is worth in divine.</summary>
public sealed record ExchangeRates(IReadOnlyDictionary<(string Item, string Currency), ExchangeRate> Rates, IReadOnlyDictionary<string, double> Divine);

/// <summary>What the player has in the window. <see cref="Best"/>: want units for one have unit at the best order that can be taken now,
/// 0 = nobody is offering, below 0 = the orders have not loaded.</summary>
public readonly record struct ExchangeOrder(string Want, string Have, int WantQty, int HaveQty, double Best);

/// <summary><see cref="Exact"/>: from orders seen in the game, not the hour's average.</summary>
public sealed record ExchangeChoice(string Currency, long Amount, double Worth, bool Exact, bool Open);

public enum ExchangeKind { Sell, Buy, Swap }

/// <summary>Best first. <see cref="Tie"/>: the first ones are too close to call. <see cref="Gain"/>: how much better the best is than the open one (or than
/// the next, when the open one is the best). <see cref="Enough"/>: with nothing to receive yet, how many to sell together.</summary>
public sealed record ExchangeAdvice(ExchangeKind Kind, string Item, long Quantity, IReadOnlyList<ExchangeChoice> Choices, bool Tie, double Gain, long Enough = 0);

/// <summary>
/// Which currency to sell an item for, or buy it with. Orders only move whole units, so it counts what the player's quantity really gets: one item worth 3.8
/// divine gets 3. The open pair uses the orders on screen; the others, the average of the last hour. Pure logic.
/// Measured on 2026-12-26 over 24 hours: a currency 10% ahead is still ahead an hour later in 95% of cases or more, one 2% ahead in little more than half.
/// </summary>
public static class ExchangeAdvisor
{
    public const string Divine = "Divine Orb", Chaos = "Chaos Orb", Exalted = "Exalted Orb";
    public static readonly string[] Currencies = { Divine, Chaos, Exalted };
    /// <summary>Closer than this, the hour's average can't tell which one is better.</summary>
    public const double Close = 0.03;
    /// <summary>Divine traded in the hour for an average to count.</summary>
    public const double MinVolume = 10;
    /// <summary>And its share of the item's biggest market. A side market trades at prices few can get: on 2026-12-26 Omen of Whittling averaged 2.94 divine
    /// in Exalted over 305 divine traded, and 3.8 in Divine and Chaos over 92,000.</summary>
    public const double MinShare = 0.1;
    /// <summary>An order on screen this many times away from the average is a misreading or a joke, not a price.</summary>
    public const double Absurd = 4;

    /// <param name="seen">Best order seen lately for a pair (want, have), as want units for one have unit; null = not seen.</param>
    /// <returns>Null when there is nothing to say: a side not chosen, or neither side is a currency.</returns>
    public static ExchangeAdvice? Advise(ExchangeOrder o, ExchangeRates? rates, Func<string, string, double?> seen)
    {
        bool want = Array.IndexOf(Currencies, o.Want) >= 0, have = Array.IndexOf(Currencies, o.Have) >= 0;
        if (o.Want.Length == 0 || o.Have.Length == 0 || o.Want == o.Have || (!want && !have)) return null;
        double Value(string c) => c == Divine ? 1 : rates is not null && rates.Divine.TryGetValue(c, out var v) ? v : 0;
        if (want && have)
        {
            var q = Math.Max(1, o.HaveQty); var got = Whole(q * o.Best);
            var usual = Value(o.Have) > 0 && Value(o.Want) > 0 ? Value(o.Have) / Value(o.Want) : 0;
            return new ExchangeAdvice(ExchangeKind.Swap, o.Have, q, [new ExchangeChoice(o.Want, got, got * Value(o.Want), true, true)], false, usual > 0 && o.Best > 0 ? o.Best / usual - 1 : 0);
        }

        var sell = want; var item = sell ? o.Have : o.Want; var open = sell ? o.Want : o.Have;
        // Buying with only the "I Have" side filled in: what that money gets.
        long n = Math.Max(1, sell ? o.HaveQty : o.WantQty > 0 ? o.WantQty : Whole(o.HaveQty * o.Best));
        var list = new List<ExchangeChoice>(); long enough = 0; var biggest = 0.0;
        if (rates is not null) foreach (var c in Currencies) if (rates.Rates.TryGetValue((item, c), out var r)) biggest = Math.Max(biggest, r.Volume);
        foreach (var c in Currencies)
        {
            if (c == open && o.Best == 0) continue;
            var live = c == open ? o.Best > 0 ? o.Best : (double?)null : seen(sell ? c : item, sell ? item : c);
            if (live is > 0 && rates is not null && rates.Rates.TryGetValue((item, c), out var usual) && usual.Volume >= MinVolume
                && (sell ? live.Value : 1 / live.Value) / usual.PerItem is < 1 / Absurd or > Absurd) live = null;
            double per; var exact = live is > 0;
            if (exact) per = sell ? live!.Value : 1 / live!.Value;                       // how many of the currency for one item
            else if (rates is not null && rates.Rates.TryGetValue((item, c), out var r) && r.Volume >= Math.Max(MinVolume, biggest * MinShare)) per = r.PerItem;
            else continue;
            var amount = sell ? Whole(n * per) : -Whole(-n * per);
            if (amount <= 0) { var need = (long)Math.Ceiling(1 / per); enough = enough == 0 ? need : Math.Min(enough, need); if (c != open) continue; }
            if (c != open && Value(c) <= 0) continue;                                    // can't be compared
            list.Add(new ExchangeChoice(c, amount, amount * Value(c), exact, c == open));
        }
        list = (sell ? list.OrderByDescending(c => c.Worth) : list.OrderBy(c => c.Worth)).ToList();
        double Ahead(ExchangeChoice a, ExchangeChoice b) => sell ? b.Worth > 0 ? a.Worth / b.Worth - 1 : double.PositiveInfinity : b.Worth > 0 ? 1 - a.Worth / b.Worth : 0;
        if (list.Count == 0 || list[0].Amount <= 0) return new ExchangeAdvice(sell ? ExchangeKind.Sell : ExchangeKind.Buy, item, n, list, false, 0, enough);

        var at = list.FindIndex(c => c.Open); var tie = false;
        if (at > 0 && Ahead(list[0], list[at]) < Close) { var mine = list[at]; list.RemoveAt(at); list.Insert(0, mine); tie = true; }   // not worth changing for
        else if (at <= 0 && list.Count > 1 && Ahead(list[0], list[1]) < Close) tie = true;
        var than = list.Find(c => c.Open && c != list[0]) ?? (list.Count > 1 ? list[1] : null);
        return new ExchangeAdvice(sell ? ExchangeKind.Sell : ExchangeKind.Buy, item, n, list, tie, than is null ? 0 : Ahead(list[0], than));
    }

    /// <summary>Rounded down, forgiving the last digits of a division (3 × 1/3 is one).</summary>
    private static long Whole(double v) => (long)Math.Floor(v + 1e-6);
}
