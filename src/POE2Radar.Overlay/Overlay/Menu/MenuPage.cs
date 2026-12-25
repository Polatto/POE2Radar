using System.Globalization;
using POE2Radar.Overlay.Config;

namespace POE2Radar.Overlay.Menu;

/// <summary>What the settings menu needs from the app (implemented by <see cref="RadarApp"/>). Everything is called
/// on the render/main thread.</summary>
internal interface IMenuHost
{
    RadarSettings Settings { get; }
    /// <summary>A setting changed: schedule the debounced save (~500 ms after the last change).</summary>
    void MarkDirty();
    /// <summary>Bring up the control panel (PanelWindow; the browser when WebView2 is missing) — same as F3.</summary>
    void OpenControlPanel();
    void CloseMenu();
    /// <summary>Apply a dashboard-style atlas quick preset (citadels/deadly/bosses/towers/uniques) — additive.</summary>
    void ApplyAtlasPreset(string key, string label);
    void Toast(string text);
}

/// <summary>
/// One sidebar section of the settings menu. Pages are stateless immediate-mode drawers: each frame they read the
/// live <see cref="RadarSettings"/> and draw widgets; a widget returning "changed" writes the new value back.
/// <para><b>Write rule (copy-on-write):</b> top-level scalars are assigned directly (atomic); sub-objects (GroundItems,
/// HoverPrice, PriceCheck, MarketScout, Monoliths, CurrencyExchange, HpBars, Terrain, ExpeditionPlanner, Essences, Temple) are CLONED, edited, sanitized
/// with <see cref="SettingsLimits"/> and swapped in whole — the world/render threads never see a half-edited object, the
/// same pattern the HTTP API uses. Every write calls <see cref="IMenuHost.MarkDirty"/>.</para>
/// </summary>
internal abstract class MenuPage
{
    public abstract string Title { get; }
    public abstract void Draw(MenuUi ui, IMenuHost host);

    protected static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Toggle row for a <see cref="FeatureToggles"/> feature (same setter as the dashboard/hotkeys).</summary>
    protected static void Feature(MenuUi ui, IMenuHost host, string id, string title, string? desc = null)
    {
        if (FeatureToggles.TryGet(id) is not { } f) return;
        if (ui.Toggle(title, desc, f.Get(host.Settings), out var v))
        {
            f.Set(host.Settings, v);
            host.MarkDirty();
        }
    }

    // ── Copy-on-write editors (clone → edit → sanitize → swap). ──
    protected static void EditGround(IMenuHost h, Action<GroundItemSettings> e)
    { var c = h.Settings.GroundItems.Clone(); e(c); SettingsLimits.Sanitize(c); h.Settings.GroundItems = c; h.MarkDirty(); }
    protected static void EditHover(IMenuHost h, Action<HoverPriceSettings> e)
    { var c = h.Settings.HoverPrice.Clone(); e(c); SettingsLimits.Sanitize(c); h.Settings.HoverPrice = c; h.MarkDirty(); }
    protected static void EditPriceCheck(IMenuHost h, Action<PriceCheckSettings> e)
    { var c = h.Settings.PriceCheck.Clone(); e(c); SettingsLimits.Sanitize(c); h.Settings.PriceCheck = c; h.MarkDirty(); }
    protected static void EditScout(IMenuHost h, Action<MarketScoutSettings> e)
    { var c = h.Settings.MarketScout.Clone(); e(c); SettingsLimits.Sanitize(c); h.Settings.MarketScout = c; h.MarkDirty(); }
    protected static void EditMonoliths(IMenuHost h, Action<MonolithSettings> e)
    { var c = h.Settings.Monoliths.Clone(); e(c); SettingsLimits.Sanitize(c); h.Settings.Monoliths = c; h.MarkDirty(); }
    protected static void EditExchange(IMenuHost h, Action<CurrencyExchangeSettings> e)
    { var c = h.Settings.CurrencyExchange.Clone(); e(c); SettingsLimits.Sanitize(c); h.Settings.CurrencyExchange = c; h.MarkDirty(); }
    protected static void EditHpBars(IMenuHost h, Action<HpBarSettings> e)
    { var c = h.Settings.HpBars.Clone(); e(c); SettingsLimits.Sanitize(c); h.Settings.HpBars = c; h.MarkDirty(); }
    protected static void EditTerrain(IMenuHost h, Action<TerrainSettings> e)
    { var c = h.Settings.Terrain.Clone(); e(c); SettingsLimits.Sanitize(c); h.Settings.Terrain = c; h.MarkDirty(); }
    protected static void EditPlanner(IMenuHost h, Action<ExpeditionPlannerSettings> e)
    { var c = h.Settings.ExpeditionPlanner.Clone(); e(c); SettingsLimits.Sanitize(c); h.Settings.ExpeditionPlanner = c; h.MarkDirty(); }
    protected static void EditEssences(IMenuHost h, Action<EssenceSettings> e)
    { var c = h.Settings.Essences.Clone(); e(c); SettingsLimits.Sanitize(c); h.Settings.Essences = c; h.MarkDirty(); }
    /// <summary>Temple: nothing to clamp (the API swaps it in unclamped too); <c>Aim</c> falls back on an unknown goal.</summary>
    protected static void EditTemple(IMenuHost h, Action<TempleSettings> e)
    { var c = h.Settings.Temple.Clone(); e(c); h.Settings.Temple = c; h.MarkDirty(); }

    // ── Value formatters. ──
    protected static string Ex(float v) => v.ToString("0.#", Inv) + " ex";
    protected static string Int(float v) => ((int)MathF.Round(v)).ToString(Inv);
    protected static string Px(float v) => ((int)MathF.Round(v)).ToString(Inv) + " px";
    protected static string Pct(float v) => ((int)MathF.Round(v * 100f)).ToString(Inv) + "%";
    protected static string Dec2(float v) => v.ToString("0.00", Inv);
}
