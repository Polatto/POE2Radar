using POE2Radar.Core.Game;

namespace POE2Radar.Overlay;

public enum TempleTone { Title, Name, Text, Hint, Warn, Head }
/// <summary>What stands for a room or a medallion in the panel: its art in the temple sheet, or a Path's corridors.</summary>
public readonly record struct TempleMark(string? Icon, TempleSide Exits = TempleSide.None)
{
    public bool Any => Icon != null || Exits != TempleSide.None;
    public static TempleMark Of(TempleCard c) => c.Room == TempleRoom.Path ? new(null, c.Exits) : Of(c.Room);
    public static TempleMark Of(TempleRoom r) => new(GameIcons.Temple.Has(r.ToString()) ? r.ToString() : null);
    public static TempleMark Of(TempleMedallion m) => m.Kind == TempleMedal.Uromoti && Of(m.Room) is { Any: true } room ? room   // the game draws the room on it
        : new(GameIcons.Temple.Has(m.Kind.ToString()) ? m.Kind.ToString() : null);
}
/// <summary>One line of the temple panel. <see cref="Next"/> draws the arrow of the step to do now before it.</summary>
public readonly record struct TempleLine(TempleTone Tone, string Text, TempleMark Mark = default, bool Next = false);
public enum TempleSpot { EmptyCell, Room, Card, Medallion }
/// <summary>Where the step to do now points at, in screen pixels: the card or medallion to take, and the cell it goes on.
/// Only that step is marked: placing it replans the rest, so a number on a later one would change under the player.</summary>
public readonly record struct TempleArrow(float X, float Y, TempleSpot Spot);
/// <summary>What the renderer draws over the Temple Console. <see cref="RightEdge"/> = left edge of the game's own right column.</summary>
public sealed record TempleGuideView(IReadOnlyList<TempleLine> Lines, IReadOnlyList<TempleArrow> Arrows, float RightEdge, bool ShowPanel);

/// <summary>Turns a temple reading and its plan into the arrows and sentences shown over the game (text ported from Cavaleiros do Redondo).</summary>
internal static class TempleGuide
{
    public static TempleGuideView Build(Poe2Live.TempleView v, TemplePlan plan, TempleGoal goal, bool fullTree, bool showPanel)
    {
        var lines = new List<TempleLine>(); var arrows = new List<TempleArrow>();
        void Say(TempleTone t, string s, TempleMark mark = default, bool next = false) => lines.Add(new TempleLine(t, s, mark, next));
        var run = plan.Run; var console = run?.Advice != null;
        var now = plan.Uses.Where(u => u.Now).ToList(); var total = plan.Steps.Count + now.Count;
        var onlyCards = now.Count == 0 && plan.Steps.All(s => s.Medallion < 0);

        Say(TempleTone.Title, console ? "Console do Architect" : total > 0 ? onlyCards ? "Coloque nesta ordem" : "Faça nesta ordem" : v.Cards.Count > 0 ? "Nada a colocar agora" : "Nenhuma carta na mão");
        Say(TempleTone.Hint, $"{goal switch { TempleGoal.Atziri => "Atziri Farm", TempleGoal.Leveling => "Leveling", _ => "Currency Farm" }}, salas até {(fullTree ? "IV" : "III")}");
        if (run != null)
        {
            var (go, mind) = ThisRun(run, plan.Steps.Count > 0);
            Say(TempleTone.Text, go);
            if (run.LosesKey) Say(TempleTone.Warn, "A chave está ligada e a Atziri não: se rodar agora, a chave cai.");
            Say(TempleTone.Hint, mind);
        }
        if (plan.Full) Say(TempleTone.Warn, "Medalhões em 6 de 6: o próximo que cair se perde.");

        var next = true;                                     // until the first step is written
        void Step(string name, string why, TempleMark mark, int card, int medallion, int cell)
        {
            Say(TempleTone.Name, name, mark, next); Say(TempleTone.Text, why);
            if (!next) return;
            next = false;
            if (card >= 0 && card < v.CardRects.Count && v.CardRects[card] is { W: > 0 } c) arrows.Add(new TempleArrow(c.X + c.W, c.Y + c.H / 2, TempleSpot.Card));
            if (medallion >= 0 && medallion < v.MedallionRects.Count && v.MedallionRects[medallion] is { W: > 0 } m) arrows.Add(new TempleArrow(m.X, m.Y, TempleSpot.Medallion));
            if (cell < 0 || v.Entry[cell] is not { Y: > 0 } at) return;
            arrows.Add(v.Board[cell].Empty ? new TempleArrow(at.X, at.Y, TempleSpot.EmptyCell) : new TempleArrow(at.X, at.Y - v.CellHalfHeight, TempleSpot.Room));
        }
        foreach (var s in plan.Steps)
            if (s.Card >= 0) Step(CardName(v.Cards[s.Card]), Why(s, goal), TempleMark.Of(v.Cards[s.Card]), s.Card, -1, s.Cell);
            else Step($"Uromoti's: {TempleNames.Card(s.Room)}", Why(s, goal), TempleMark.Of(s.Room), -1, s.Medallion, s.Cell);
        foreach (var u in now)
            Step(Medal(v.Medallions[u.Medallion].Kind), UseText(u, v.Medallions[u.Medallion].Kind), TempleMark.Of(v.Medallions[u.Medallion]), -1, u.Medallion, u.Cell);

        if (console)
        {
            var marked = plan.Steps.Select(s => s.Card).ToHashSet();
            var rest = v.Cards.Select((c, k) => (c, k)).Where(x => !marked.Contains(x.k)).ToList();
            if (rest.Count > 0) Say(TempleTone.Head, "Cartas do console");
            foreach (var (c, k) in rest)
                Say(TempleTone.Text, $"{CardName(c)}: {run!.Advice![k] switch { TempleRole.Key => "primeiro, é a chave da Atziri", TempleRole.NearLine => "cofre, vai perto da linha", TempleRole.Corner => "sem uso na corrida, vai no canto", _ => "não reconheci esta carta" }}", TempleMark.Of(c));
        }
        else if (plan.Left.Count > 0)
        {
            Say(TempleTone.Head, $"Deixe de fora ({plan.Left.Count})");
            foreach (var g in plan.Left.Select(l => (Name: CardName(v.Cards[l.Card]), Why: LeftText(l.Why, goal), Mark: TempleMark.Of(v.Cards[l.Card]))).GroupBy(x => x))
                Say(TempleTone.Text, $"{g.Key.Name}{(g.Count() > 1 ? $" ({g.Count()})" : "")}: {g.Key.Why}", g.Key.Mark);
        }
        var kept = plan.Uses.Where(u => !u.Now).ToList();
        if (kept.Count > 0)
        {
            Say(TempleTone.Head, $"Medalhões ({v.Medallions.Count} de 6)");
            foreach (var g in kept.Select(u => (Name: MedalOf(v.Medallions[u.Medallion]), What: UseText(u, v.Medallions[u.Medallion].Kind), Mark: TempleMark.Of(v.Medallions[u.Medallion]))).GroupBy(x => x))
                Say(TempleTone.Text, $"{g.Key.Name}{(g.Count() > 1 ? $" ({g.Count()})" : "")}: {g.Key.What}", g.Key.Mark);
        }
        if (total > 0) Say(TempleTone.Hint, goal switch
        {
            TempleGoal.Atziri => "A ordem é estimativa: a queda das salas é sorteio.",
            TempleGoal.Leveling => "A ordem é estimativa, pelo XP que cada sala dá.",
            _ => $"A ordem é estimativa, com preços de {TemplePlanner.PricesFrom}.",
        });
        return new TempleGuideView(lines, arrows, v.MedallionsPanel.W > 0 ? v.MedallionsPanel.X : float.MaxValue, showPanel);
    }

    private static string CardName(TempleCard c) => c.Room == TempleRoom.Unknown ? "Carta" : TempleNames.Card(c.Room);

    private static string Medal(TempleMedal m) => m == TempleMedal.Unknown ? "Medalhão" : m + "'s";
    private static string MedalOf(TempleMedallion m) => m.Kind == TempleMedal.Uromoti && m.Room != TempleRoom.None ? $"Uromoti's, {TempleNames.Card(m.Room)}" : Medal(m.Kind);

    private static string LeftText(TempleSkip why, TempleGoal goal) => why switch
    {
        TempleSkip.Unknown => "não reconheci esta carta",
        TempleSkip.OtherRule => "o guia ainda não cobre esta carta",
        _ when goal == TempleGoal.Atziri => "não ajuda a chegar na Atziri",
        TempleSkip.Path when goal == TempleGoal.Leveling => "não encaixa no templo agora",
        TempleSkip.Path => "não abre casa melhor agora",
        _ => "não melhora o templo agora",
    };

    private static string UseText(TempleUse u, TempleMedal kind) => u.Hold switch
    {
        TempleHold.Unknown => "não reconheci, veja no jogo qual é",
        TempleHold.NotWorth => "guarde, não melhora o templo agora",
        TempleHold.ConsoleOnly => "guarde para o console do Architect",
        TempleHold.NothingLeft => "guarde para uma mão ruim",
        TempleHold.TempleOpen => "só no console de fora, antes da próxima run",
        _ => kind switch
        {
            TempleMedal.Quipolatl => $"{TempleNames.Placed(u.Room, u.Tier - 1)} sobe para {TempleNames.Tier(u.Tier)}",
            TempleMedal.Juatalotli => $"{TempleNames.Placed(u.Room, u.Tier)} não cai no próximo fechamento",
            TempleMedal.Puhuarte => u.Swap == 1 ? "Por último: troca a carta que sobrou" : $"Por último: troca as {u.Swap} cartas que sobraram",
            TempleMedal.Estazunti => "Antes de escolher: uma Restricted Room a mais neste console",
            TempleMedal.Hayoxi => "se quiser, troca uma carta sem uso por outra",
            TempleMedal.Zantipi => "se quiser, antes de abrir: +1 modificador de Waystone por 10 templos",
            _ => "",
        },
    };

    private static string Why(TempleStep s, TempleGoal goal)
    {
        switch (s.Role)
        {
            case TempleRole.Line: return "Caminho desta run";
            case TempleRole.Next: return "Já adianta a próxima run";
            case TempleRole.Bait: return "Isca: cai no lugar da linha";
            case TempleRole.Key: return "A chave, na casa com o caminho mais curto";
            case TempleRole.NearLine: return "Cofre perto da linha: saqueia na run da Atziri";
            case TempleRole.Corner: return "No canto: a próxima chave cai perto da linha";
        }
        var parts = s.Rises.Select(r => r.Turned ? $"Garrison vira {TempleNames.Family(r.Room)}"
            // One source says the Alchemy Lab stops at II: until checked in game, its III is "should".
            : $"{TempleNames.Family(r.Room)} {(r.Room == TempleRoom.AlchemyLab && r.Tier >= 3 ? "deve subir" : "sobe")} para {TempleNames.Tier(r.Tier)}").ToList();
        if (s.Room == TempleRoom.Path) return parts.Count > 0 ? $"Leva a energia: {string.Join(", ", parts)}" : goal == TempleGoal.Leveling ? "Abre espaço para mais salas" : "Abre casa boa perto do corredor";
        if (s.Enters > 1) parts.Insert(0, $"Já entra no {TempleNames.Tier(s.Enters)}");
        else if (s.Tier > 1) parts.Insert(0, $"Chega ao {TempleNames.Tier(s.Tier)} com as outras cartas");
        if (parts.Count > 0) return string.Join(". ", parts);
        if (s.Room == TempleRoom.TreasureVault) return "Um baú a mais nesta run";
        if (goal == TempleGoal.Leveling)
            return s.Room switch
            {
                TempleRoom.SynthfleshLab => "Todo monstro dá mais XP",
                TempleRoom.Garrison => "Mais monstros no templo",
                TempleRoom.Commander or TempleRoom.Armoury or TempleRoom.Generator => "Monstros mais fortes, que dão mais XP",
                _ => "Mais uma sala com monstros",
            };
        if (s.Room == TempleRoom.Generator) return "Leva energia aos Paths em volta";
        return s.Links > 1 ? "Segura as salas vizinhas no fechamento" : "Isca: pode cair no lugar de uma sala boa";
    }

    private static (string Go, string Mind) ThisRun(TempleRun r, bool marked)
    {
        string Missing(string until) => r.Missing == 0 ? $"A linha já chega {until}." : r.Missing >= 99 ? $"Ainda não vejo caminho {until}." : $"{(r.Missing == 1 ? "Falta 1 carta" : $"Faltam {r.Missing} cartas")} para a linha chegar {until}.";
        var door = r.Clear > 1 ? $" Limpe umas {r.Clear} salas para a porta abrir." : "";
        switch (r.Stage)
        {
            case TempleStage.KeyConsole or TempleStage.Console when marked: return ("Ponha a carta na casa da seta.", "Depois clique na próxima carta.");
            case TempleStage.KeyConsole: return ("Comece pela chave: a Royal Access Chamber.", "Entre as casas verdes, a melhor é a de caminho mais curto até a linha.");
            case TempleStage.Console: return ("A chave já está no templo.", "Cofre vai perto da linha, e o resto vai no canto.");
            case TempleStage.Architect: return (Missing("no Architect") + (r.Missing == 0 ? " Mate e ponha a chave pelo console dele." : ""), "Ele só libera a chave com o templo no nível 75 ou mais." + door);
            default: return (Missing("na chave e na Atziri") + (r.Missing > 0 ? " Não rode para matar chefe ainda." : ""), "Passe na chave primeiro, não mate o Architect e pegue o Atziri's Medallion." + door);
        }
    }
}
