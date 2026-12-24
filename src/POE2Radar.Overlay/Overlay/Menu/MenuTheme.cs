using Vortice.Mathematics;

namespace POE2Radar.Overlay.Menu;

/// <summary>Design tokens of the in-overlay settings menu. Colours come from <see cref="Skin"/> (the control panel's
/// palette, <c>Web/Panel/style.css</c> <c>:root</c>) so the menu looks like the rest of the app over the game:
/// near-black plates, one light blue for action/selection/focus, Jost titles, Fira Sans Condensed text. The menu keeps
/// its own structure (caps section headers with a diamond, sidebar, rows). All metrics are LOGICAL pixels — the menu
/// draws under a uniform scale transform (see <see cref="SettingsMenu"/>), so these never need per-DPI tweaking.</summary>
internal static class MenuTheme
{
    private static Color4 Hex(uint rgb, float a = 1f)
        => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, a);

    // ── Surfaces (style.css --steel / --plate / --plate-2 / --rivet / --rivet-2). ──
    public static readonly Color4 WindowBg = Skin.Steel.Fade(0.96f);
    public static readonly Color4 Panel = Skin.Plate;
    public static readonly Color4 Elevated = Skin.Plate2;
    public static readonly Color4 Border = Skin.Rivet;
    public static readonly Color4 Divider = Hex(0x232a30);
    public static readonly Color4 Edge = Skin.Edge;
    public static readonly Color4 Shadow = new(0f, 0f, 0f, 0.10f);

    // ── Text (--ivory / --ivory-2 / --mail). ──
    public static readonly Color4 TextPrimary = Skin.Ivory;
    public static readonly Color4 TextSecondary = Skin.Ivory2;
    public static readonly Color4 TextMuted = Skin.Mail;

    // ── Accent (--blue / --blue-light / --on-blue / --blue-plate). ──
    public static readonly Color4 Accent = Skin.Blue;
    public static readonly Color4 AccentLight = Hex(0xa0dceb);
    public static readonly Color4 OnAccent = Skin.OnBlue;
    public static readonly Color4 ActiveRowBg = Skin.Blue.Fade(0.13f);   // --blue-plate: blue ~13% over the plate

    // ── Status (--good / --wait / --bad). ──
    public static readonly Color4 Ok = Skin.Good;
    public static readonly Color4 Warn = Skin.Wait;
    public static readonly Color4 Danger = Skin.Bad;

    // ── Radii (--r / --r-card). ──
    public const float WindowRadius = 8f, CardRadius = 8f, ControlRadius = 4f;

    // ── Layout (logical px). ──
    public const float PanelW = 860f, PanelH = 560f;
    public const float HeaderH = 44f, SidebarW = 200f, SidebarItemH = 36f;
    public const float ContentPadX = 22f, ContentPadY = 14f;
    public const float RowH = 44f, RowHDesc = 52f;
    public const float ScrollbarW = 4f;

    // ── Fonts: the embedded ones OverlayPen loads (Assets/Fonts); Segoe UI when they failed to load.
    //    DirectWrite files "Fira Sans Condensed" under family "Fira Sans", stretch Condensed. ──
    public const string TitleFont = "Jost";
    public const string BodyFont = "Fira Sans";
    public const string FallbackFont = "Segoe UI";

    /// <summary>Colour swatch palette offered by the colour rows (no free-text input in phase 1); the current
    /// value is appended when it isn't one of these, so it is always visible/selected.</summary>
    public static readonly string[] Swatches =
    {
        "#FF3333", "#FF7300", "#FFD926", "#66FF99", "#3CDCFF", "#73A6FF",
        "#A64DFF", "#F259F2", "#FFFFFF", "#8A93A0", "#506482",
    };

    /// <summary>Parse <c>#RRGGBB</c> to a Color4 (opaque white on a malformed value).</summary>
    public static Color4 ParseHex(string? hex, float a = 1f)
    {
        if (hex is { Length: 7 } && hex[0] == '#' && uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out var v))
            return Hex(v, a);
        return new Color4(1f, 1f, 1f, a);
    }

    public static Color4 WithAlpha(Color4 c, float a) => new(c.R, c.G, c.B, a);
}
