using POE2Radar.Overlay.Config;

namespace POE2Radar.Overlay.Menu;

/// <summary>HP / TERRAIN: monster health bars per rarity + the terrain colours. Colours use the swatch palette (free
/// hex input is phase 2).</summary>
internal sealed class HpTerrainPage : MenuPage
{
    public override string Title => "HP / Terrain";

    private enum Rarity { Normal, Magic, Rare, Unique }

    public override void Draw(MenuUi ui, IMenuHost host)
    {
        var s = host.Settings;

        foreach (var r in new[] { Rarity.Normal, Rarity.Magic, Rarity.Rare, Rarity.Unique })
        {
            var hb = s.HpBars;
            var (label, featureId, width, border, color) = r switch
            {
                Rarity.Normal => ("Normal", "hpBarNormal", hb.WidthNormal, hb.BorderNormal, hb.BorderColorNormal),
                Rarity.Magic => ("Magic", "hpBarMagic", hb.WidthMagic, hb.BorderMagic, hb.BorderColorMagic),
                Rarity.Rare => ("Rare", "hpBarRare", hb.WidthRare, hb.BorderRare, hb.BorderColorRare),
                _ => ("Unique", "hpBarUnique", hb.WidthUnique, hb.BorderUnique, hb.BorderColorUnique),
            };
            ui.SectionHeader("Health bars · " + label);
            Feature(ui, host, featureId, "Show bar", "Health bar over monsters of this rarity");
            if (ui.Slider("hp.w." + r, "Width", null, width, SettingsLimits.HpWidthMin, 200f, 1f, Px, out var w))
                EditHpBars(host, c => { switch (r) { case Rarity.Normal: c.WidthNormal = w; break; case Rarity.Magic: c.WidthMagic = w; break; case Rarity.Rare: c.WidthRare = w; break; default: c.WidthUnique = w; break; } });
            if (ui.Slider("hp.b." + r, "Border width", "0 = no border", border, SettingsLimits.HpBorderMin, SettingsLimits.HpBorderMax, 0.5f, v => v.ToString("0.#", Inv) + " px", out var b))
                EditHpBars(host, c => { switch (r) { case Rarity.Normal: c.BorderNormal = b; break; case Rarity.Magic: c.BorderMagic = b; break; case Rarity.Rare: c.BorderRare = b; break; default: c.BorderUnique = b; break; } });
            if (ui.Swatches("Border colour", null, color, out var col))
                EditHpBars(host, c => { switch (r) { case Rarity.Normal: c.BorderColorNormal = col; break; case Rarity.Magic: c.BorderColorMagic = col; break; case Rarity.Rare: c.BorderColorRare = col; break; default: c.BorderColorUnique = col; break; } });
        }

        var h = s.HpBars;
        ui.SectionHeader("Health bars · general");
        ui.Hint("The fill follows the monster icon's colour. A negative Y offset = above the monster.");
        if (ui.Slider("hp.height", "Height", null, h.Height, SettingsLimits.HpHeightMin, SettingsLimits.HpHeightMax, 1f, Px, out var hh))
            EditHpBars(host, c => c.Height = hh);
        if (ui.Slider("hp.offX", "Offset X", null, h.OffsetX, SettingsLimits.HpOffsetMin, SettingsLimits.HpOffsetMax, 1f, Px, out var hx))
            EditHpBars(host, c => c.OffsetX = hx);
        if (ui.Slider("hp.offY", "Offset Y", null, h.OffsetY, SettingsLimits.HpOffsetMin, SettingsLimits.HpOffsetMax, 1f, Px, out var hy))
            EditHpBars(host, c => c.OffsetY = hy);

        var t = s.Terrain;
        ui.SectionHeader("Terrain");
        if (ui.Swatches("Interior fill", "Layer over the walkable cells", t.InteriorColor, out var ic))
            EditTerrain(host, c => c.InteriorColor = ic);
        if (ui.Slider("tr.interiorOp", "Interior opacity", null, t.InteriorOpacity, 0f, 1f, 0.01f, Pct, out var io))
            EditTerrain(host, c => c.InteriorOpacity = io);
        if (ui.Swatches("Wall edge", "Outline of the rooms", t.EdgeColor, out var ec))
            EditTerrain(host, c => c.EdgeColor = ec);
        if (ui.Slider("tr.edgeOp", "Edge opacity", null, t.EdgeOpacity, 0f, 1f, 0.01f, Pct, out var eo))
            EditTerrain(host, c => c.EdgeOpacity = eo);
        ui.Hint("Changes rebuild the terrain bitmap. To hide it use \"Terrain\" on the Radar page.");
    }
}
