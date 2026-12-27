namespace POE2Radar.Core.Game;

/// <summary>Names of the affinities of the unique jewel Pale Sovereign's Demand. The item keeps only a number (1 = the first one), which is also what the trade
/// site calls that affinity ("explicit.stat_2541588780|6" = Greater Leadership). Taken from the site's stat list on 2026-12-27.</summary>
public static class Affinities
{
    private static readonly string[] Outer = ["Molten", "Glacial", "Fulmination", "Entropy", "Impact", "Leadership", "Vitae", "Anima", "Resilience", "Elusion", "Aegis", "Menace", "Agility", "Influence", "Assault", "Arcana", "Defiance", "Wasting", "Bewitchment"];
    private static readonly string[] Moderate = ["Molten", "Scorching", "Infernal", "Glacial", "Arctic", "Gelid", "Fulmination", "Static", "Charged", "Entropy", "Viscera", "Lancing", "Subdual", "Crushing", "Osteomancy", "Root", "Leadership", "Horde", "Bond", "Adjuration", "Vitae", "Thirst", "Hunger", "Sanguimancy", "Anima", "Welling", "Satiety", "Resilience", "Elusion", "Aegis", "Initiative", "Marksman", "Reaper", "Skulking", "Agility", "Tumble", "Alacrity", "Influence", "Vigour", "Morale", "Enhancement", "Bastion", "Berserk", "Flow", "Boast", "Monument", "Siege", "Slinger", "Idolatry", "Principle", "Dispersion", "Insulation", "Conduction", "Order", "Virulence", "Anemia", "Bewitchment", "Ruination", "Liturgy"];

    /// <summary>"Grants Greater Leadership Affinity", or null when the modifier isn't one of the three or the number is newer than this list.</summary>
    public static string? Line(string modId, IReadOnlyList<int> values)
    {
        foreach (var tier in (string[])["Lesser", "Moderate", "Greater"])
            if (modId.StartsWith($"UniqueConquerorJewel{tier}Affinity", StringComparison.Ordinal) && values.Count == 1 && (tier == "Moderate" ? Moderate : Outer) is var names && values[0] >= 1 && values[0] <= names.Length)
                return $"Grants {tier} {names[values[0] - 1]} Affinity";
        return null;
    }
}
