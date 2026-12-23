using System.Globalization;
using POE2Radar.Core.Game;

namespace POE2Radar.Overlay;

/// <summary>What the renderer draws for the Ritual guide: the text panel beside the window and one arrow, on what to click now
/// (<see cref="ArrowDown"/>: it sits above a button; otherwise on the corner of an item, pointing into it).</summary>
public sealed record RitualGuideView(IReadOnlyList<TempleLine> Lines, float ArrowX, float ArrowY, bool ArrowDown, (float X, float Y, float W, float H) Window);

/// <summary>Turns the Favours window and its plan into one suggested next step (the title says it is a suggestion): a title, why, and what comes after.</summary>
internal static class RitualGuide
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    private static string N(int n) => n.ToString("N0", Pt);

    /// <summary>False when the tribute, or the cost of something worth stopping for, was not read (a patch moved the fields): with half a
    /// reading the plan would say to reroll over the best item, so there is no guide at all.</summary>
    public static bool Readable(Poe2Live.RitualView v, IReadOnlyList<double?> values)
        => v.Tribute >= 0 && !v.Rewards.Where((r, k) => !r.Deferred && r.Cost == 0 && r.FullCost == 0 && values[k] >= RitualPlanner.Worth).Any();

    /// <param name="names">Name shown for each reward.</param>
    /// <param name="values">Value of each stack in divine; null = no price.</param>
    /// <param name="price">Divine → text in the chosen currency.</param>
    public static RitualGuideView Build(Poe2Live.RitualView v, IReadOnlyList<string> names, IReadOnlyList<double?> values, RitualPlan plan, double fee, Func<double, string> price)
    {
        var lines = new List<TempleLine>();
        void Say(TempleTone t, string s) => lines.Add(new TempleLine(t, s));
        var step = plan.Steps[0]; var king = v.KingButton.W > 0;
        string Worth(int k) => $"Vale {price(values[k]!.Value)}";
        var cost = step.Offer < 0 ? 0 : v.Deferring ? v.Rewards[step.Offer].FullCost : v.Rewards[step.Offer].Cost;   // a deferred item that came back asks a little less than its full price
        var target = step.Offer >= 0 ? (v.Rewards[step.Offer].X, v.Rewards[step.Offer].Y, v.Rewards[step.Offer].W, v.Rewards[step.Offer].H) : step.Act switch
        { RitualAct.Reroll => v.RerollButton, RitualAct.King => v.KingButton, _ => default };
        var button = step.Offer < 0;

        switch (step.Act)
        {
            case RitualAct.Take:
                Say(TempleTone.Title, $"Sugestão: pega {names[step.Offer]}");
                Say(TempleTone.Text, $"{Worth(step.Offer)} e custa {N(cost)} de tributo.");
                break;
            case RitualAct.Defer:
                Say(TempleTone.Title, $"Sugestão: adia {names[step.Offer]}");
                Say(TempleTone.Text, $"{Worth(step.Offer)} e custa {N(cost)}. Adiar sai por {(v.Deferring ? "" : "uns ")}{N(v.Deferring ? v.Rewards[step.Offer].Cost : (int)Math.Ceiling(cost * fee))}.");
                break;
            case RitualAct.Spend:
                Say(TempleTone.Title, $"Sugestão: pega {names[step.Offer]}");
                Say(TempleTone.Text, king ? $"{Worth(step.Offer)} por {N(cost)} de tributo: rende mais que o rei." : $"{Worth(step.Offer)} por {N(cost)}. Neste mapa o rei não recebe tributo.");
                break;
            case RitualAct.Reroll:
                Say(TempleTone.Title, v.Rerolls < 0 ? "Sugestão: rerola, se ainda der" : "Sugestão: rerola");
                Say(TempleTone.Text, $"Nada de 1 divine ou mais para pegar. Custa 1.000 e sobram {N(step.Left)}.");
                break;
            case RitualAct.King:
                Say(TempleTone.Title, "Sugestão: manda o tributo pro rei");
                Say(TempleTone.Text, (v.Rerolls == 0 ? "Acabaram os rerolls" : $"O reroll custa 1.000, e você tem {N(v.Tribute)}") + ". O que sobra se perde ao sair do mapa.");
                break;
            default:
                Say(TempleTone.Title, "Nada mais a pegar");
                Say(TempleTone.Text, king ? "O tributo acabou." : "Neste mapa o rei não recebe tributo.");
                break;
        }
        // The hourglass changes what a click on an item does, so it can be the thing to click first.
        if (step.Act == RitualAct.Defer && !v.Deferring) { target = v.DeferButton; button = true; Say(TempleTone.Text, "Clica na ampulheta e depois no item."); }
        else if (step.Act is RitualAct.Take or RitualAct.Spend && v.Deferring) { target = v.DeferButton; button = true; Say(TempleTone.Warn, "A ampulheta está ligada: clica nela antes, senão o item é adiado."); }

        if (plan.Steps.Count > 1)
        {
            var next = plan.Steps[1];
            Say(TempleTone.Hint, "Depois: " + next.Act switch
            {
                RitualAct.Take or RitualAct.Spend => $"pega {names[next.Offer]}",
                RitualAct.Defer => $"adia {names[next.Offer]}",
                RitualAct.Reroll => "rerola",
                RitualAct.King => "manda o resto pro rei",
                _ => "nada mais a pegar",
            } + ".");
        }
        if (plan.Missed >= 0) Say(TempleTone.Warn, $"{names[plan.Missed]} vale {price(values[plan.Missed]!.Value)}, mas falta tributo até para adiar.");
        var blind = v.Rewards.Select((r, k) => (r, k)).Count(x => !x.r.Deferred && values[x.k] is null);
        if (blind > 0) Say(TempleTone.Warn, blind == 1 ? "Um item está sem preço: olha ele antes." : $"{blind} itens estão sem preço: olha eles antes.");
        return new RitualGuideView(lines, button ? target.Item1 + target.Item3 * 0.5f : target.Item1, target.Item3 > 0 ? target.Item2 : -1f, button, v.Window);
    }
}
