using System.Text.RegularExpressions;

namespace POE2Radar.Overlay.Config;

/// <summary>
/// The validation / clamping rules for user-editable settings, shared by every writer: the HTTP API
/// (<c>Web/ApiServer.ApplySettings</c> + its <c>TryParse*</c> sub-object parsers) and the in-overlay settings
/// menu (<c>Overlay/Menu</c>). Keep the ranges HERE so both paths can never drift apart. The API behaviour is
/// exactly what it was before the extraction (same ranges, same fallbacks).
/// <para>The <c>Sanitize*</c> helpers clamp a sub-object IN PLACE — call them on a fresh/cloned instance before
/// swapping it into <see cref="RadarSettings"/> (copy-on-write: the render thread may be reading the live one).</para>
/// </summary>
internal static class SettingsLimits
{
    public static readonly Regex HexColor = new("^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    /// <summary>Return <paramref name="c"/> upper-cased if it's a valid #RRGGBB, else <paramref name="fallback"/>.</summary>
    public static string ValidHexOr(string? c, string fallback)
        => c != null && HexColor.IsMatch(c) ? c.ToUpperInvariant() : fallback;

    // ── Top-level scalars (ApplySettings). ──
    public const int ClusterGapMin = 0, ClusterGapMax = 64;
    public static int LandmarkClusterGap(int n) => Math.Clamp(n, ClusterGapMin, ClusterGapMax);

    /// <summary>FPS cap: 0 (or less) = auto-match the monitor, otherwise clamped to the fixed range.</summary>
    public const int FpsMin = 15, FpsMax = 360;
    public static int FpsCap(int n) => n <= 0 ? 0 : Math.Clamp(n, FpsMin, FpsMax);

    public const float GameIconScaleMin = 0.5f, GameIconScaleMax = 2.5f;
    public static float GameIconScale(float f) => Math.Clamp(f, GameIconScaleMin, GameIconScaleMax);

    public const float ContentIconMin = 12f, ContentIconMax = 64f;
    public static float AtlasContentIconSize(float f) => Math.Clamp(f, ContentIconMin, ContentIconMax);
    public const int FogRadiusMin = 0, FogRadiusMax = 100;
    public static int AtlasFogLabelRadius(int n) => Math.Clamp(n, FogRadiusMin, FogRadiusMax);
    public const float ArrowSpacingMin = 1.5f, ArrowSpacingMax = 18f;
    public static float AtlasRouteArrowSpacing(float f) => Math.Clamp(f, ArrowSpacingMin, ArrowSpacingMax);

    // ── Monster HP bars. ──
    public const float HpHeightMin = 1f, HpHeightMax = 30f;
    public const float HpOffsetMin = -200f, HpOffsetMax = 200f;
    public const float HpWidthMin = 4f, HpWidthMax = 400f;
    public const float HpBorderMin = 0f, HpBorderMax = 20f;

    public static void Sanitize(HpBarSettings p)
    {
        p.Height = Math.Clamp(p.Height, HpHeightMin, HpHeightMax);
        p.OffsetX = Math.Clamp(p.OffsetX, HpOffsetMin, HpOffsetMax);
        p.OffsetY = Math.Clamp(p.OffsetY, HpOffsetMin, HpOffsetMax);
        p.WidthNormal = Math.Clamp(p.WidthNormal, HpWidthMin, HpWidthMax);
        p.WidthMagic = Math.Clamp(p.WidthMagic, HpWidthMin, HpWidthMax);
        p.WidthRare = Math.Clamp(p.WidthRare, HpWidthMin, HpWidthMax);
        p.WidthUnique = Math.Clamp(p.WidthUnique, HpWidthMin, HpWidthMax);
        p.BorderNormal = Math.Clamp(p.BorderNormal, HpBorderMin, HpBorderMax);
        p.BorderMagic = Math.Clamp(p.BorderMagic, HpBorderMin, HpBorderMax);
        p.BorderRare = Math.Clamp(p.BorderRare, HpBorderMin, HpBorderMax);
        p.BorderUnique = Math.Clamp(p.BorderUnique, HpBorderMin, HpBorderMax);
        p.BorderColorNormal = ValidHexOr(p.BorderColorNormal, "#FF3333");
        p.BorderColorMagic = ValidHexOr(p.BorderColorMagic, "#73A6FF");
        p.BorderColorRare = ValidHexOr(p.BorderColorRare, "#FFD926");
        p.BorderColorUnique = ValidHexOr(p.BorderColorUnique, "#FF7300");
    }

    // ── Walkable terrain. ──
    public static void Sanitize(TerrainSettings p)
    {
        p.InteriorColor = ValidHexOr(p.InteriorColor, "#506482");
        p.EdgeColor = ValidHexOr(p.EdgeColor, "#3CDCFF");
        p.InteriorOpacity = Math.Clamp(p.InteriorOpacity, 0f, 1f);
        p.EdgeOpacity = Math.Clamp(p.EdgeOpacity, 0f, 1f);
    }

    // ── Grand Expedition planner. ──
    public const int NextCirclesMin = 0, NextCirclesMax = 5;
    public const int ExplosivesMin = 0, ExplosivesMax = 100;
    public const float ExtraPctMin = -90f, ExtraPctMax = 500f;
    public const float DetailDistMin = 0f, DetailDistMax = 1000f;

    public static void Sanitize(ExpeditionPlannerSettings p)
    {
        p.BaseRange = Math.Clamp(p.BaseRange, 20f, 1000f);
        p.BaseRadius = Math.Clamp(p.BaseRadius, 5f, 300f);
        p.MapRange = Math.Clamp(p.MapRange, 20f, 1000f);
        p.MapRadius = Math.Clamp(p.MapRadius, 5f, 300f);
        p.ExtraRangePct = Math.Clamp(p.ExtraRangePct, ExtraPctMin, ExtraPctMax);
        p.ExtraRadiusPct = Math.Clamp(p.ExtraRadiusPct, ExtraPctMin, ExtraPctMax);
        p.DefaultExplosives = Math.Clamp(p.DefaultExplosives, ExplosivesMin, ExplosivesMax);
        p.MapExplosives = Math.Clamp(p.MapExplosives, ExplosivesMin, ExplosivesMax);
        p.TierWeight = Math.Clamp(p.TierWeight, 0f, 5f);
        p.MatchTolerance = Math.Clamp(p.MatchTolerance, 5f, 200f);
        p.OverlapPenalty = Math.Clamp(p.OverlapPenalty, 0f, 20f);
        static float F(float v, float lo, float hi, float def) => float.IsFinite(v) ? Math.Clamp(v, lo, hi) : def;
        p.NextCircles = Math.Clamp(p.NextCircles, NextCirclesMin, NextCirclesMax);
        p.DetailMaxDist = F(p.DetailMaxDist, DetailDistMin, DetailDistMax, 80f);
        p.ChangeMinGainPct = F(p.ChangeMinGainPct, 0f, 1000f, 15f);
        p.RerollCostMultiple = F(p.RerollCostMultiple, 0f, 100f, 2f);
        p.RerollAggressiveCostMultiple = F(p.RerollAggressiveCostMultiple, 0f, 1000f, 8f);
        p.RerollMaxPerMap = Math.Clamp(p.RerollMaxPerMap, 0, 99);
        p.RerollMaxPerMapAggressive = Math.Clamp(p.RerollMaxPerMapAggressive, 0, 99);
        p.FallbackVerisiumEx = F(p.FallbackVerisiumEx, 0f, 100000f, 20f);
        p.FallbackExPerDiv = F(p.FallbackExPerDiv, 1f, 100000f, 355f);
        p.RemnantWeightPerDiv = F(p.RemnantWeightPerDiv, 0f, 1000f, 20f);
        p.HighValueDiv = F(p.HighValueDiv, 0f, 1000f, 1f);
        p.ReplanChestMinWeight = F(p.ReplanChestMinWeight, 0f, 1000f, 6f);
        p.RerollMinHoles = Math.Clamp(p.RerollMinHoles, 0, 12);
        p.RerollKeepTier = Math.Clamp(p.RerollKeepTier, 1, 6);
        p.Weights ??= new ExpeditionTargetWeights();
        var w = p.Weights;
        static float W(float v) => float.IsFinite(v) ? Math.Clamp(v, 0f, 100f) : 1f;
        w.CurrencyRare = W(w.CurrencyRare); w.Unique = W(w.Unique); w.Runes = W(w.Runes); w.Maps = W(w.Maps);
        w.Currency = W(w.Currency); w.Generic = W(w.Generic); w.Marker = W(w.Marker); w.Relic = W(w.Relic);
    }

    // ── Monoliths. ──
    public static void Sanitize(MonolithSettings p)
    {
        p.HighlightMinEx = Math.Max(0, p.HighlightMinEx);
        p.MinRewardEx = Math.Max(0, p.MinRewardEx);
        p.MinValueEx = Math.Max(0, p.MinValueEx);
        p.PanelMaxDistance = Math.Max(0, p.PanelMaxDistance);
    }

    // ── Ground items. ──
    public const int MinQuantityMin = 0, MinQuantityMax = 100000;
    public const int MaxGroundCategories = 32;

    public static void Sanitize(GroundItemSettings p)
    {
        p.HighlightMinEx = Math.Max(0, p.HighlightMinEx);
        p.UniqueMinEx = Math.Max(0, p.UniqueMinEx);
        p.CurrencyMinEx = Math.Max(0, p.CurrencyMinEx);
        p.OtherMinEx = Math.Max(0, p.OtherMinEx);
        p.MinQuantity = Math.Clamp(p.MinQuantity, MinQuantityMin, MinQuantityMax);
        p.League = (p.League ?? "").Trim();
        p.Categories = (p.Categories ?? new())
            .Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxGroundCategories).ToList();
    }

    // ── Hover price. ──
    public static void Sanitize(HoverPriceSettings p)
    {
        p.HighlightMinEx = Math.Max(0, p.HighlightMinEx);
        p.PriceUnit = Pricing.PriceBook.NormalizeUnit(p.PriceUnit);
        if (p.UnitHotkey < 0 || p.UnitHotkey > 0xFE) p.UnitHotkey = 0x7A;
    }

    // ── Price check, regex menu, market scout. ──
    public const double PriceScaleMin = 0.7, PriceScaleMax = 1.6;
    public static void Sanitize(PriceCheckSettings p)
    {
        p.Hotkey = p.Hotkey is < 0 or > 0xFE ? 0x71 : p.Hotkey;
        p.Scale = Math.Clamp(p.Scale, PriceScaleMin, PriceScaleMax);
        p.AccountName = (p.AccountName ?? "").Trim();
        if (p.Listing is not ("securable" or "available" or "online" or "any")) p.Listing = "available";
    }

    public static void Sanitize(RegexMenuSettings p)
        => p.Hotkey = p.Hotkey is < 0 or > 0xFE ? 0x75 : p.Hotkey;

    public const int ScoutVolumeMin = 5, ScoutVolumeMax = 100;
    public static void Sanitize(MarketScoutSettings p)
        => p.Volume = Math.Clamp(p.Volume, ScoutVolumeMin, ScoutVolumeMax);

    // ── Currency exchange. ──
    public const int ExchangeRowsMin = 1, ExchangeRowsMax = 64;
    public static void Sanitize(CurrencyExchangeSettings p)
        => p.MaxRows = Math.Clamp(p.MaxRows, ExchangeRowsMin, ExchangeRowsMax);

    // ── Essences (written via FeatureToggles / the menu; no API sub-object parser). ──
    public static void Sanitize(EssenceSettings p)
        => p.HighlightMinEx = Math.Max(0, p.HighlightMinEx);
}
