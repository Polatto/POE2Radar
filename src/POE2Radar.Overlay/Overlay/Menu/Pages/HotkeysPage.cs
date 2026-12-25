using POE2Radar.Overlay.Config;

namespace POE2Radar.Overlay.Menu;

/// <summary>HOTKEYS: every <see cref="FeatureToggles"/> feature with its on/off switch and its current binding as a
/// keycap (capturing/rebinding a key is phase 2 — use the control panel), plus the built-in keys read-only.</summary>
internal sealed class HotkeysPage : MenuPage
{
    public override string Title => "Hotkeys";

    public override void Draw(MenuUi ui, IMenuHost host)
    {
        var s = host.Settings;

        ui.SectionHeader("Built-in keys");
        var unitVk = s.HoverPrice?.UnitHotkey ?? 0;
        Builtin(ui, "Ctrl+F12", "Open / close this menu", "Esc also closes it");
        Builtin(ui, "F3", "Open the control panel", null);
        if (s.PriceCheck is { Enabled: true, Hotkey: > 0 } pc) Builtin(ui, FeatureToggles.VkName(pc.Hotkey), "Price check", "The item under the mouse, on the trade site");
        Builtin(ui, "F5", "Route to the nearest target", null);
        if (s.RegexMenu is { Enabled: true, Hotkey: > 0 } rx) Builtin(ui, FeatureToggles.VkName(rx.Hotkey), "Regex menu", "Copies one of your saved searches");
        Builtin(ui, "F7", "Clear routes", null);
        Builtin(ui, "F9", "Quit the overlay", null);
        Builtin(ui, "F10", "Atlas: pick a route on the tile under the cursor", null);
        if (unitVk > 0) Builtin(ui, FeatureToggles.VkName(unitVk), "Cycle the price currency", "Every price chip on screen");

        ui.Hint("To bind or change a feature's key use the Hotkeys page of the control panel (key capture comes in phase 2).");

        var binds = s.ToggleHotkeys ?? new List<ToggleHotkey>();   // replaced wholesale by the API → safe to read
        string? group = null;
        foreach (var f in FeatureToggles.All)
        {
            if (f.Group != group)
            {
                group = f.Group;
                ui.SectionHeader(group);
            }
            var b = binds.FirstOrDefault(h => string.Equals(h.FeatureId, f.Id, StringComparison.OrdinalIgnoreCase));
            var key = b is null ? "—" : FeatureToggles.ComboName(b);
            var keyW = MathF.Max(28f, ui.Measure(key, MenuUi.Font.Key) + 16f);

            if (f.IsAction)
            {
                const string label = "Run";
                var bw = ui.ButtonWidth(label);
                ui.Row(f.Name, Desc(f), bw + 12f + keyW, out var ctl, out _, interactive: false);
                var cy = (ctl.Top + ctl.Bottom) * 0.5f;
                ui.Keycap(ctl.Left + keyW, cy, key, dim: b is null);
                if (ui.Button(new Vortice.RawRectF(ctl.Right - bw, cy - 15f, ctl.Right, cy + 15f), label))
                {
                    f.Set(s, true);   // one-shot action: nothing to persist
                    host.Toast(f.Name);
                }
            }
            else if (f.IsHold || !f.ApiWritable)
            {
                // Keyboard-only features (hold keys): state shown read-only.
                var state = f.IsHold ? "hold" : f.Get(s) ? "ON" : "OFF";
                var sw = MathF.Max(60f, ui.Measure(state, MenuUi.Font.Value) + 6f);
                ui.Row(f.Name, f.IsHold ? "Keyboard only (hold the key)" : "Keyboard only (its bound key)", sw + 12f + keyW, out var ctl, out _, interactive: false);
                var cy = (ctl.Top + ctl.Bottom) * 0.5f;
                ui.Keycap(ctl.Left + keyW, cy, key, dim: b is null);
                ui.Text(state, MenuUi.Font.Value, new Vortice.RawRectF(ctl.Right - sw, ctl.Top, ctl.Right, ctl.Bottom),
                        f.IsHold ? MenuTheme.TextMuted : f.Get(s) ? MenuTheme.Ok : MenuTheme.TextMuted);
            }
            else
            {
                // Toggle row with the keycap just left of the pill.
                var hov = ui.Row(f.Name, Desc(f), 38f + 14f + keyW, out var ctl, out var row);
                var cy = (ctl.Top + ctl.Bottom) * 0.5f;
                ui.Keycap(ctl.Left + keyW, cy, key, dim: b is null);
                var on = f.Get(s);
                ui.Pill(new Vortice.RawRectF(ctl.Right - 38f, cy - 11f, ctl.Right, cy + 11f), on, hov);
                if (ui.Pressed(row))
                {
                    f.Set(s, !on);
                    host.MarkDirty();
                }
            }
        }
    }

    private static string? Desc(FeatureToggles.Feature f) => string.IsNullOrEmpty(f.Description) ? null : f.Description;

    private static void Builtin(MenuUi ui, string key, string title, string? desc)
    {
        var keyW = MathF.Max(28f, ui.Measure(key, MenuUi.Font.Key) + 16f);
        ui.Row(title, desc, keyW, out var ctl, out _, interactive: false);
        ui.Keycap(ctl.Right, (ctl.Top + ctl.Bottom) * 0.5f, key);
    }
}
