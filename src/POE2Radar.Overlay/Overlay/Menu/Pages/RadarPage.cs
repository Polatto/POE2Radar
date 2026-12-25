namespace POE2Radar.Overlay.Menu;

/// <summary>RADAR: the control panel's map display options, game icons, frame rate and map alignment.</summary>
internal sealed class RadarPage : MenuPage
{
    public override string Title => "Radar";

    private static readonly string[] FpsLabels = { "Monitor", "30", "60", "120", "144" };
    private static readonly int[] FpsValues = { 0, 30, 60, 120, 144 };

    public override void Draw(MenuUi ui, IMenuHost host)
    {
        var s = host.Settings;

        ui.SectionHeader("Display");
        Feature(ui, host, "overlayEnabled", "Overlay visible", "Master switch: turns off all drawing (radar, atlas, prices, panels)");
        Feature(ui, host, "showMonsters", "Monster markers", "Monster dots on the radar");
        Feature(ui, host, "showTerrain", "Terrain", "The walkable terrain bitmap");
        Feature(ui, host, "showPlayerBlip", "Player blip", "Your position in the centre");
        Feature(ui, host, "alwaysMarkRareUnique", "Always mark rares & bosses", "Rares/uniques stay marked even without a rule (Hide still wins)");
        Feature(ui, host, "rememberRareUnique", "Remember rares & bosses", "Faded outline at their last known position");
        Feature(ui, host, "rememberFinds", "Mechanics from farther away", "Breach, Abyss, supply chest, strongbox, shrine and rare chests: marked before the game does and kept after you walk away");
        Feature(ui, host, "alwaysShowOverlay", "Show while the game is in the background", "Draw even when PoE2 isn't focused");
        Feature(ui, host, "hideJunk", "Hide junk entities", "Suppresses cosmetic / FX / daemon dots");
        Feature(ui, host, "showNavPaths", "Navigation paths", "A* routes to the selected targets");

        ui.SectionHeader("Icons");
        Feature(ui, host, "gameIcons", "Game icons", "Path of Exile 2's own art; off = the shapes from Icons and rules");
        if (ui.Slider("radar.gameIconScale", "Game icon size", null, s.GameIconScale,
                Config.SettingsLimits.GameIconScaleMin, Config.SettingsLimits.GameIconScaleMax, 0.05f, v => v.ToString("0.00", Inv) + "×", out var gs))
        { s.GameIconScale = Config.SettingsLimits.GameIconScale(gs); host.MarkDirty(); }
        Feature(ui, host, "showIconLabels", "Names next to the icons", "Each rule's text, such as Waypoint or Strongbox");

        ui.SectionHeader("Landmarks");
        Feature(ui, host, "useCuratedLandmarks", "Curated landmark names", "Community labels (boss / reward / exits)");
        Feature(ui, host, "mapBossLandmarks", "Map boss marker", "Marks the boss arena on endgame maps");
        Feature(ui, host, "styles.landmark.enabled", "Landmarks without a rule", "Default layer; landmarks with a Tile rule still show");

        ui.SectionHeader("Performance");
        var sel = Array.IndexOf(FpsValues, s.FpsCap);
        var fpsDesc = sel < 0 ? $"Now: {s.FpsCap} (set in the control panel). Monitor = its refresh rate" : "Fewer frames are lighter on the game";
        if (ui.Segmented("Frames per second", fpsDesc, FpsLabels, sel, out var pick) && pick >= 0)
        {
            s.FpsCap = Config.SettingsLimits.FpsCap(FpsValues[pick]);   // 0 = same as the monitor
            host.MarkDirty();
        }

        ui.SectionHeader("Program");
        Feature(ui, host, "autoUpdate", "Update when the radar opens", "Off, it only tells you when there is a new version");

        ui.SectionHeader("Alignment with the game's map");
        if (ui.Slider("radar.scaleMul", "Scale", "Only change this if the drawing is off from the map", s.ScaleMul, 0.5f, 2f, 0.01f, Dec2, out var sm))
        { s.ScaleMul = sm; host.MarkDirty(); }
        if (ui.Slider("radar.offX", "Offset X", null, s.OffX, -300f, 300f, 1f, Px, out var ox))
        { s.OffX = ox; host.MarkDirty(); }
        if (ui.Slider("radar.offY", "Offset Y", null, s.OffY, -300f, 300f, 1f, Px, out var oy))
        { s.OffY = oy; host.MarkDirty(); }
        if (ui.ButtonRow("Reset alignment", "Scale 1.00, offsets 0", "Reset"))
        {
            s.ScaleMul = 1f; s.OffX = 0f; s.OffY = 0f;
            host.MarkDirty();
        }
    }
}
