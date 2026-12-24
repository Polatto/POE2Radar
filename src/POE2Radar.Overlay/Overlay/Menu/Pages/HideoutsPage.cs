namespace POE2Radar.Overlay.Menu;

/// <summary>HIDEOUTS: public player hideouts on the Atlas. The reward table (amounts, stars) and the text filter need
/// typing (phase 2) and stay in the control panel; here they are summarised read-only.</summary>
internal sealed class HideoutsPage : MenuPage
{
    public override string Title => "Hideouts";

    public override void Draw(MenuUi ui, IMenuHost host)
    {
        var s = host.Settings;
        ui.SectionHeader("Player hideouts");
        Feature(ui, host, "atlasShowPlayerHideouts", "Mark player hideouts", "Ring + \"Owner · Reward\" + off-screen arrow");
        Feature(ui, host, "atlasHideoutOthers", "Any other reward", "Divine, Chaos, Mageblood, currency and unique rewards not in the table");

        var rules = s.AtlasHideoutRewards;   // replaced wholesale by the API, never mutated → safe to read
        var shown = rules?.Count(r => r.Show) ?? 0;
        var starred = rules?.Count(r => r.Show && r.Star) ?? 0;
        ui.InfoRow("Reward table", "Edit amounts and stars in the control panel", $"{shown} shown · {starred} ★", MenuTheme.AccentLight);
        var filter = string.IsNullOrWhiteSpace(s.AtlasHideoutRewardFilter) ? "(all)" : s.AtlasHideoutRewardFilter;
        ui.InfoRow("Reward filter", "Read-only here", filter);
        ui.InfoRow("Unticked hideouts", "Hideouts you unticked in the control panel", (s.AtlasHideoutUnselected?.Count ?? 0).ToString(Inv));
        ui.Hint("Which rewards to show, minimum amounts and highlighted (★) ones: Atlas › Hideouts in the control panel (F12).");
    }
}
