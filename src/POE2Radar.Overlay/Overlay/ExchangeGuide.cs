using System.Globalization;
using POE2Radar.Core.Game;

namespace POE2Radar.Overlay;

/// <summary>One currency to trade in: how much of it, what that is worth, and whether it is the best one or the one open in the window now.</summary>
public sealed record ExchangeOption(string Currency, string Amount, string Worth, bool Best, bool Open);

/// <summary>What the renderer draws beside the Currency Exchange: what is being traded, the answer in a few words, and the currencies compared, best first.</summary>
/// <param name="Change">The open pair is not the best one: the answer is something to do, not a confirmation.</param>
public sealed record ExchangeGuideView(string Title, string Answer, string Why, bool Change, string AmountHead, IReadOnlyList<ExchangeOption> Options,
    IReadOnlyList<string> Notes, float X, float Y, bool Collapsed);

/// <summary>Turns the advice into words.</summary>
internal static class ExchangeGuide
{
    /// <summary>Gold the game asks for each unit received. Divine seen in the window on 2026-12-26; the open pair always uses the window's own number.</summary>
    private static readonly Dictionary<string, int> GoldEach = new() { [ExchangeAdvisor.Divine] = 800, [ExchangeAdvisor.Chaos] = 160, [ExchangeAdvisor.Exalted] = 120 };

    private static string N(long n) => n.ToString("N0", CultureInfo.InvariantCulture);
    private static string Short(string currency) => currency.EndsWith(" Orb", StringComparison.Ordinal) ? currency[..^4] : currency;
    private static string Percent(double v) => $"{Math.Max(1, Math.Round(v * 100)):0}%";

    /// <param name="goldEach">Gold per unit received in the open pair; 0 = not read.</param>
    /// <param name="waiting">The averages are still on their way.</param>
    /// <param name="loaded">There are averages to compare with.</param>
    public static ExchangeGuideView Build(ExchangeAdvice a, string open, double goldEach, bool waiting, bool loaded, float x, float y, bool collapsed)
    {
        var sell = a.Kind == ExchangeKind.Sell; var list = a.Choices; var notes = new List<string>(); var change = false; string answer, why;
        var title = a.Kind switch { ExchangeKind.Sell => "Selling", ExchangeKind.Buy => "Buying", _ => "Trading" } + $" {N(a.Quantity)} {(a.Kind == ExchangeKind.Swap ? $"{Short(a.Item)} for {Short(open)}" : a.Item)}";
        if (a.Kind == ExchangeKind.Swap)
        {
            var got = list[0].Amount;
            answer = got > 0 ? $"You get {N(got)} {Short(open)}" : "Nothing to receive yet";
            why = got <= 0 ? $"This does not reach one whole {Short(open)}." : a.Gain == 0 ? "" : Math.Abs(a.Gain) < 0.01 ? "The usual rate of the last hour."
                : $"The rate is {Percent(Math.Abs(a.Gain))} {(a.Gain > 0 ? "better" : "worse")} than the average of the last hour.";
            return new ExchangeGuideView(title, answer, why, false, "", [], [], x, y, collapsed);
        }

        double Gold(ExchangeChoice c) => c.Amount * (c.Open && goldEach > 0 ? goldEach : GoldEach[c.Currency]);
        var here = list.FirstOrDefault(c => c.Open); var others = string.Join(" or ", ExchangeAdvisor.Currencies.Where(c => c != open).Select(Short));
        if (list.Count == 0 || list[0].Amount <= 0)
        {
            answer = a.Enough > 1 ? "Sell more at once" : waiting ? "Looking up the prices" : "No price to compare";
            why = a.Enough > 1 ? $"It takes about {N(a.Enough)} together to get one whole coin." : waiting ? "" : loaded ? "Little or no trade in the last hour." : "The prices of the last hour did not load.";
        }
        else if (list.Count == 1 && here is not null)
        {
            answer = waiting || !loaded ? $"{(sell ? "You get" : "You pay")} {N(here.Amount)} {Short(open)}" : sell ? $"Only sells for {Short(open)}" : $"Only sold for {Short(open)}";
            why = waiting ? "Looking up the other currencies." : loaded ? $"Little or no trade for {others} in the last hour." : "The prices of the other currencies did not load.";
        }
        else
        {
            var best = list[0]; var name = Short(best.Currency); change = !best.Open;
            if (a.Tie && best.Open)
            {
                var next = list[1];
                answer = $"{name} or {Short(next.Currency)}, about the same";
                why = sell && Gold(next) >= Gold(best) * 2 ? $"But {name} takes far less gold." : sell && Gold(best) >= Gold(next) * 2 ? $"But {Short(next.Currency)} takes far less gold." : "No need to change.";
            }
            else if (best.Open)
            {
                answer = sell ? $"Keep selling for {name}" : $"Keep paying with {name}";
                why = sell ? double.IsInfinity(a.Gain) ? "" : $"It pays {Percent(a.Gain)} more than {Short(list[1].Currency)}." : $"It costs {Percent(a.Gain)} less than paying with {Short(list[1].Currency)}.";
            }
            else
            {
                answer = sell ? $"Sell for {name}" : $"Pay with {name}";
                why = here is null ? $"Nobody is taking {(sell ? "it for " : "")}{Short(open)} right now." : here.Amount <= 0 ? $"This does not reach one whole {Short(open)}."
                    : sell ? $"You get {Percent(a.Gain)} more than selling for {Short(open)}." : $"It costs {Percent(a.Gain)} less than paying with {Short(open)}.";
                if (sell && here is { Amount: > 0 } && Gold(best) >= Gold(here) * 2) notes.Add($"Gold: about {N((long)Gold(best))} instead of {N((long)Gold(here))}.");
            }
            if (list.Any(c => !c.Exact)) notes.Add("~ is the average price of the last hour.");
        }
        var rows = list.Where(c => c.Amount > 0 || c.Open).Select((c, i) => new ExchangeOption(Short(c.Currency), (c.Exact ? "" : "~") + N(c.Amount),
            c.Worth >= 1 || c.Worth == 0 ? $"{c.Worth.ToString("N2", CultureInfo.InvariantCulture)} div" : $"{c.Worth.ToString("0.###", CultureInfo.InvariantCulture)} div", i == 0 && c.Amount > 0, c.Open)).ToList();
        return new ExchangeGuideView(title, answer, why, change, sell ? "You get" : "You pay", rows, notes, x, y, collapsed);
    }
}
