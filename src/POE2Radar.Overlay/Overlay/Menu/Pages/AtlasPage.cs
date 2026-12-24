using POE2Radar.Overlay.Config;

namespace POE2Radar.Overlay.Menu;

/// <summary>ATLAS: the dashboard Atlas tab "Quick set" presets + the route and display options.</summary>
internal sealed class AtlasPage : MenuPage
{
    public override string Title => "Atlas";

    private static readonly string[] PresetLabels = { "★ Citadels", "☠ Deadly boss", "Bosses", "Towers", "Uniques" };

    public override void Draw(MenuUi ui, IMenuHost host)
    {
        var s = host.Settings;

        ui.SectionHeader("Quick presets");
        ui.Hint("Mark (and route to) the maps of the open Atlas that match the preset. They add to the current rules; remove rules on the Atlas page of the control panel.");
        var p = ui.ButtonStrip(PresetLabels);
        if (p >= 0) host.ApplyAtlasPreset(AtlasPresets.Keys[p], PresetLabels[p]);
        var active = (s.AtlasHighlightTags?.Count ?? 0) + (s.AtlasNavTags?.Count ?? 0) + (s.AtlasArrowTags?.Count ?? 0);
        ui.InfoRow("Active rules", "Ring + route + arrow (counted separately)", active.ToString(Inv));

        ui.SectionHeader("Routes");
        Feature(ui, host, "atlasShowRoute", "Routes", "The F10 route and the automatic routes on the Atlas");
        Feature(ui, host, "atlasAutoRoute", "Auto-route", "From the current map to each tracked (Nav) map");
        Feature(ui, host, "atlasNavNearestOnly", "Only to the nearest of each", "One route per marked map, to the one with the fewest steps");
        if (ui.Slider("atlas.arrowSpacing", "Arrow spacing", "Distance between the arrows along a route",
                s.AtlasRouteArrowSpacing, SettingsLimits.ArrowSpacingMin, SettingsLimits.ArrowSpacingMax, 0.5f, v => v.ToString("0.0", Inv), out var sp))
        { s.AtlasRouteArrowSpacing = SettingsLimits.AtlasRouteArrowSpacing(sp); host.MarkDirty(); }

        ui.SectionHeader("Display");
        Feature(ui, host, "atlasShowBiomeBorder", "Biome border", "Coloured border on the labels of tracked maps");
        Feature(ui, host, "atlasHideCompleted", "Hide completed maps", null);
        Feature(ui, host, "atlasHideAccessible", "Hide accessible maps", "Hides the maps you can run right now");
        Feature(ui, host, "atlasShowContentIcons", "Content icons", "Content art over tracked maps and in the fog");
        if (ui.Slider("atlas.iconSize", "Content icon size", null, s.AtlasContentIconSize,
                SettingsLimits.ContentIconMin, SettingsLimits.ContentIconMax, 1f, Px, out var isz))
        { s.AtlasContentIconSize = SettingsLimits.AtlasContentIconSize(isz); host.MarkDirty(); }
        Feature(ui, host, "atlasShowFogLabels", "Fog labels", "Map name (+ content) on unrevealed maps");
        if (ui.Slider("atlas.fogRadius", "Fog label radius", "In steps from an accessible map; 0 = all", s.AtlasFogLabelRadius,
                SettingsLimits.FogRadiusMin, SettingsLimits.FogRadiusMax, 1f, v => v < 0.5f ? "all" : Int(v), out var fr))
        { s.AtlasFogLabelRadius = SettingsLimits.AtlasFogLabelRadius((int)MathF.Round(fr)); host.MarkDirty(); }

        ui.Hint("Map table, colour groups and single rules: Atlas page of the control panel.");
    }
}
