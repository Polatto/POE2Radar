namespace POE2Radar.Overlay.Menu;

/// <summary>TEMPLE: the Temple Console guide (<c>temple.*</c>) — same rows as the control panel's Temple page.</summary>
internal sealed class TemplePage : MenuPage
{
    public override string Title => "Temple";

    // Core.Game.TempleGoal names → control panel labels.
    private static readonly string[] GoalIds = { "Currency", "Atziri", "Leveling" };
    private static readonly string[] GoalLabels = { "Currency Farm", "Atziri Farm", "Leveling" };

    public override void Draw(MenuUi ui, IMenuHost host)
    {
        var t = host.Settings.Temple;

        ui.SectionHeader("Temple guide");
        ui.Hint("Tells you where to place each card when you open the Temple Console.");
        Feature(ui, host, "temple.enabled", "Temple guide", "An arrow shows the next card or Medallion and the cell it goes on");
        Feature(ui, host, "temple.showPanel", "Panel with the reasons", "Shows every step; off = only the arrows");
        var sel = Array.IndexOf(GoalIds, t.Aim.ToString());
        if (ui.Segmented("Temple goal", "Currency rooms, the path to Atziri, or XP rooms", GoalLabels, sel, out var g) && g >= 0)
            EditTemple(host, c => c.Goal = GoalIds[g]);
        Feature(ui, host, "temple.fullTree", "Full temple tree", "Every Temple Point of the Atlas taken: rooms go up to IV");
    }
}
