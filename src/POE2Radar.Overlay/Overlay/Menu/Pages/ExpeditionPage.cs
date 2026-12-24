using POE2Radar.Overlay.Config;

namespace POE2Radar.Overlay.Menu;

/// <summary>EXPEDITION: atlas island rumours / boat links + the Grand Expedition planner's simple switches and small
/// numbers (the tuning weights/reroll economics stay in radar_settings.json) + essence crystals.</summary>
internal sealed class ExpeditionPage : MenuPage
{
    public override string Title => "Expedition";

    public override void Draw(MenuUi ui, IMenuHost host)
    {
        var s = host.Settings;

        ui.SectionHeader("Atlas");
        Feature(ui, host, "atlasShowRumours", "Island rumours", "Map name + rumour (teal) on islands in the fog");
        Feature(ui, host, "atlasShowBoatLinks", "Boat → islands", "A line from each boat to the unrevealed islands it reveals");

        var ep = s.ExpeditionPlanner;
        ui.SectionHeader("Grand Expedition planner");
        if (ui.Toggle("Planner", "Plans the explosive chain on the map", ep.Enabled, out var v)) EditPlanner(host, c => c.Enabled = v);
        if (ui.Toggle("Plan panel", "Order + totals on screen", ep.ShowPanel, out v)) EditPlanner(host, c => c.ShowPanel = v);
        if (ui.Toggle("Full list in the panel", "Off = top line + remnants that need action", ep.PanelFullList, out v)) EditPlanner(host, c => c.PanelFullList = v);
        if (ui.Toggle("Chests by type", "Reward chests as coloured dots on the map", ep.ShowChests, out v)) EditPlanner(host, c => c.ShowChests = v);
        if (ui.Toggle("Ground guide", "Map closed: route, next point and rare chests on the ground", ep.ShowOnGround, out v)) EditPlanner(host, c => c.ShowOnGround = v);
        if (ui.Toggle("Hide after detonation", "The \"detonated\" phase hides everything from the planner", ep.HideAfterDetonation, out v)) EditPlanner(host, c => c.HideAfterDetonation = v);
        if (ui.Toggle("Freeze route", "Keep the plan steady while placing explosives", ep.FreezeRoute, out v)) EditPlanner(host, c => c.FreezeRoute = v);
        if (ui.Toggle("Terrain rules", "Explosives only on walkable cells", ep.UseTerrain, out v)) EditPlanner(host, c => c.UseTerrain = v);
        if (ui.Toggle("Read map mods", "Explosive range / radius % from the map's mods", ep.AutoMapMods, out v)) EditPlanner(host, c => c.AutoMapMods = v);
        if (ui.Slider("exp.nextCircles", "Blast circles", "Radius drawn on the next N explosives", ep.NextCircles,
                SettingsLimits.NextCirclesMin, SettingsLimits.NextCirclesMax, 1f, Int, out var nc))
            EditPlanner(host, c => c.NextCircles = (int)MathF.Round(nc));
        if (ui.Slider("exp.explosives", "Explosives (default)", "Used when the HUD counter can't be read", ep.DefaultExplosives,
                SettingsLimits.ExplosivesMin, 40f, 1f, Int, out var de))
            EditPlanner(host, c => c.DefaultExplosives = (int)MathF.Round(de));
        if (ui.Slider("exp.extraRange", "Extra range", "Added to the map's mods (logbook/atlas)", ep.ExtraRangePct, -50f, 200f, 5f, v2 => Int(v2) + "%", out var er))
            EditPlanner(host, c => c.ExtraRangePct = er);
        if (ui.Slider("exp.extraRadius", "Extra radius", "Added to the map's mods", ep.ExtraRadiusPct, -50f, 200f, 5f, v2 => Int(v2) + "%", out var erd))
            EditPlanner(host, c => c.ExtraRadiusPct = erd);
        if (ui.Slider("exp.detailDist", "Detail distance", "The nearest remnant within this shows its details (grid)", ep.DetailMaxDist,
                SettingsLimits.DetailDistMin, 300f, 5f, Int, out var dd))
            EditPlanner(host, c => c.DetailMaxDist = dd);
        if (ui.ButtonRow("Replan now", "Drops the frozen plan (explosives already placed stay)", "Replan", primary: true))
        {
            ExpeditionPlannerSettings.RequestReplan();
            host.Toast("Expedition: replanning");
        }

        var es = s.Essences;
        ui.SectionHeader("Essence crystals");
        if (ui.Toggle("Essence labels", "Imprisoned essences + value on the map", es.Enabled, out v)) EditEssences(host, c => c.Enabled = v);
        if (ui.Toggle("Ring the imprisoned rare", null, es.HighlightRare, out v)) EditEssences(host, c => c.HighlightRare = v);
    }
}
