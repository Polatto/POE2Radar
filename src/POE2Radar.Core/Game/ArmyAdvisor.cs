namespace POE2Radar.Core.Game;

/// <summary>A kind of troop and how many of it. <see cref="Power"/>, <see cref="Life"/> and <see cref="Damage"/> are for one unit; <see cref="Traits"/>
/// and <see cref="Tags"/> are the game's ids ("BlocksRanged", "NeverRemoved"; "Human", "Ranged").</summary>
public sealed record TroopStack(string Id, string Name, int Power, int Life, int Damage, IReadOnlyList<string> Traits, IReadOnlyList<string> Tags, int Count);

/// <summary>The open battle window: the power it asks for, the enemy, what is placed in the army and everything owned (null = not read).</summary>
public sealed record BattleView(int Required, IReadOnlyList<TroopStack> Enemy, IReadOnlyList<TroopStack> Placed, IReadOnlyList<TroopStack>? Stock, (float X, float Y, float W, float H) Window)
{
    public int PlacedPower => Placed.Sum(t => t.Power * t.Count);
}

/// <summary>Troops to place. <see cref="Revives"/>: it has a chance to come back to the army after dying.</summary>
public sealed record ArmyPick(IReadOnlyList<TroopStack> Troops, bool Revives)
{
    public int Power => Troops.Sum(t => t.Power * t.Count);
}

/// <summary>
/// The smallest army a battle lets in, for the player who kills the enemy troops alone: enemy power follows the armies you bring (players' finding, GGG
/// does not document it), so every point above the minimum makes the next battles harder. Of one kind of troop, the one that dies least.
/// </summary>
public static class ArmyAdvisor
{
    public const string Undying = "NeverRemoved", Martyr = "AlwaysRemoved";

    /// <summary>Best first; empty when everything owned together does not reach the required power.</summary>
    public static IReadOnlyList<ArmyPick> Picks(int required, IReadOnlyList<TroopStack> owned, IReadOnlyList<TroopStack> enemy)
    {
        var order = owned.Where(t => t.Count > 0 && t.Power > 0)
            .OrderByDescending(t => t.Traits.Contains(Undying)).ThenBy(t => t.Traits.Contains(Martyr)).ThenByDescending(t => Toughness(t, enemy)).ThenBy(t => t.Id, StringComparer.Ordinal).ToList();
        var picks = order.Select(t => t with { Count = (required + t.Power - 1) / t.Power }).Where(t => owned.First(o => o.Id == t.Id).Count >= t.Count)
            .Select(t => new ArmyPick([t], t.Traits.Contains(Undying))).ToList();
        if (picks.Count > 0) return picks;
        // No kind reaches it alone: everything of the best one, then of the next.
        var mix = new List<TroopStack>(); var left = required;
        foreach (var t in order)
        {
            var take = Math.Min(t.Count, (left + t.Power - 1) / t.Power);
            mix.Add(t with { Count = take }); left -= take * t.Power;
            if (left <= 0) return [new ArmyPick(mix, mix.All(m => m.Traits.Contains(Undying)))];
        }
        return [];
    }

    /// <summary>Life per point of power, over the share of this enemy's damage that gets through.</summary>
    public static double Toughness(TroopStack t, IReadOnlyList<TroopStack> enemy)
    {
        double all = 0, taken = 0;
        foreach (var e in enemy)
        {
            var hit = (double)e.Damage * e.Count * (e.Traits.Contains("HitsTwice") ? 2 : 1); all += hit;
            var physical = !e.Traits.Any(x => x is "DamageFire" or "DamageLightning" or "DamageCold" or "UnholyMagic");
            if (e.Traits.Contains("UnholyMagic") && t.Traits.Contains("ImmunityUndeadMagic")) hit = 0;
            if (e.Tags.Contains("Ranged") && t.Traits.Contains("BlocksRanged")) hit *= 0.25;
            if (physical && t.Traits.Contains("Sturdy")) hit *= 0.5;
            if (physical && t.Traits.Contains("Intangible")) hit *= 0.1;
            foreach (var x in e.Traits) if (x.StartsWith("Effective", StringComparison.Ordinal) && t.Tags.Any(g => x["Effective".Length..].TrimEnd('s') == g)) hit *= 2;   // "EffectiveHumans" against a "Human"
            taken += hit;
        }
        return (double)t.Life / t.Power / (all > 0 ? Math.Max(taken / all, 0.01) : 1);
    }
}
