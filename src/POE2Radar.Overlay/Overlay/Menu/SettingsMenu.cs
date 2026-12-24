using System.Numerics;
using Vortice;
using Vortice.Direct2D1;
using Vortice.DirectWrite;

namespace POE2Radar.Overlay.Menu;

/// <summary>
/// The in-overlay settings menu (Ctrl+F12): a centred panel with a header (title, "Control panel", close), a
/// left sidebar of sections and a scrollable content column drawn by one <see cref="MenuPage"/> per section.
/// <para><b>Threading:</b> everything runs on the render/main thread. <see cref="RadarApp"/> forwards the overlay
/// window's mouse messages (<see cref="QueueClick"/>/<see cref="QueueWheel"/>/<see cref="QueueRelease"/>), polls the
/// cursor + button each frame (<see cref="UpdateInput"/>), and passes the menu to the renderer via
/// <c>RenderContext.Menu</c>; <see cref="Draw"/> is called LAST by <c>OverlayRenderer.Render</c> (before the toast).</para>
/// <para><b>Input capture:</b> the overlay stays click-through except while the cursor is inside the panel rect drawn
/// last frame (<see cref="WantsMouse"/>) or a drag is in progress — RadarApp.UpdateClickThrough folds that in. The
/// window keeps WS_EX_NOACTIVATE, so PoE2 never loses focus (no keyboard input in phase 1).</para>
/// <para><b>Phase-2 seam (focus only while typing):</b> a future text field would call a host hook that clears
/// WS_EX_NOACTIVATE + activates the overlay while the field has focus and restores both on commit/Esc/click-away;
/// nothing else in this class depends on the window being non-activating.</para>
/// </summary>
public sealed class SettingsMenu : IDisposable
{
    internal MenuState State { get; } = new();
    private readonly IMenuHost _host;
    private readonly MenuUi _ui;
    private readonly MenuPage[] _pages =
    {
        new RadarPage(), new AtlasPage(), new HideoutsPage(), new ExpeditionPage(), new TemplePage(),
        new ItemValuePage(), new HpTerrainPage(), new HotkeysPage(),
    };

    internal SettingsMenu(IMenuHost host, IDWriteFactory dwrite)
    {
        _host = host;
        _ui = new MenuUi(dwrite);
    }

    public bool Open => State.Open;

    public void SetOpen(bool open)
    {
        if (State.Open == open) return;
        State.Open = open;
        State.ResetInteraction();
    }

    // ── Input forwarding (overlay window procedure → menu; client pixels). ──
    public void QueueClick(int x, int y) => State.PendingClick = new Vector2(x, y);
    public void QueueWheel(int delta) => State.PendingWheel += delta;
    public void QueueRelease() => State.PendingRelease = true;

    /// <summary>Per-frame poll: cursor (client px) and the left-button state.</summary>
    public void UpdateInput(float clientX, float clientY, bool leftDown)
    {
        State.MouseClient = new Vector2(clientX, clientY);
        State.MouseDown = leftDown;
    }

    /// <summary>The overlay must capture the mouse: cursor inside the panel, or a drag (slider/scrollbar/header) owns it.</summary>
    public bool WantsMouse(float clientX, float clientY) => State.Open && (State.PanelContains(clientX, clientY) || State.ActiveId != null);

    /// <summary>A click at these client coords belongs to the menu (so it must not reach the nav widget).</summary>
    public bool OwnsClick(int clientX, int clientY) => State.Open && State.PanelContains(clientX, clientY);

    /// <param name="fonts">The embedded fonts (<c>OverlayPen.Fonts</c>), so the menu uses the app's Jost / Fira Sans Condensed.</param>
    public void Draw(ID2D1RenderTarget rt, int winW, int winH, IDWriteFontCollection? fonts)
    {
        try { DrawCore(rt, winW, winH, fonts); }
        catch (Exception ex)
        {
            _ui.Abort();
            State.HasPanel = false;
            if (!_errorLogged) { _errorLogged = true; Console.Error.WriteLine($"[menu] draw failed: {ex}"); }
        }
    }

    private bool _errorLogged;

    /// <summary>"Radar Plus" next to the mark in the in-game menu (CLAUDE.md: the full name would cover the game).</summary>
    private const string Title = "Radar Plus";

    private void DrawCore(ID2D1RenderTarget rt, int winW, int winH, IDWriteFontCollection? fonts)
    {
        // Uniform scale: 1.0 up to 1440p, grows on 4K-class heights. Everything below is logical px.
        var scale = Math.Clamp(winH / 1440f, 1f, 2f);
        float lw = winW / scale, lh = winH / scale;
        float pw = MathF.Min(MenuTheme.PanelW, lw - 16f), ph = MathF.Min(MenuTheme.PanelH, lh - 16f);
        if (pw < 420f || ph < 260f) { State.HasPanel = false; State.PendingClick = null; return; }

        _ui.Begin(rt, State, scale, fonts);

        // Header drag moves the panel (offset from the centred position; clamped on-screen).
        if (_ui.IsActive("menu.header") && _ui.MouseDown) State.PanelOffset = _ui.Mouse - State.DragAnchor;
        float cx = (lw - pw) * 0.5f, cy = (lh - ph) * 0.5f;
        var px = Math.Clamp(cx + State.PanelOffset.X, 0f, lw - pw);
        var py = Math.Clamp(cy + State.PanelOffset.Y, 0f, lh - ph);
        State.PanelOffset = new Vector2(px - cx, py - cy);
        var panel = new RawRectF(px, py, px + pw, py + ph);

        // ── Window: faux shadow, background, border. ──
        for (var i = 1; i <= 4; i++)
            _ui.FillRound(new RawRectF(panel.Left - i * 2f, panel.Top - i * 2f + 3f, panel.Right + i * 2f, panel.Bottom + i * 2f + 3f),
                MenuTheme.WindowRadius + i * 2f, MenuTheme.Shadow);
        _ui.FillRound(panel, MenuTheme.WindowRadius, MenuTheme.WindowBg);

        // ── Sidebar (drawn before the header so the header's divider sits on top). ──
        var side = new RawRectF(px + 1f, py + MenuTheme.HeaderH, px + MenuTheme.SidebarW, py + ph - 1f);
        _ui.Fill(side, MenuTheme.Panel);
        _ui.Line(new Vector2(side.Right, side.Top), new Vector2(side.Right, side.Bottom), MenuTheme.Divider);
        var iy = side.Top + 10f;
        for (var i = 0; i < _pages.Length; i++)
        {
            var item = new RawRectF(side.Left + 8f, iy, side.Right - 8f, iy + MenuTheme.SidebarItemH);
            var on = State.Section == i;
            if (on)
            {
                _ui.FillRound(item, MenuTheme.ControlRadius, MenuTheme.ActiveRowBg);
                _ui.Fill(new RawRectF(item.Left, item.Top + 6f, item.Left + 3f, item.Bottom - 6f), MenuTheme.Accent);
            }
            else if (_ui.Hover(item)) _ui.FillRound(item, MenuTheme.ControlRadius, MenuTheme.Elevated);
            _ui.Text(_pages[i].Title, on ? MenuUi.Font.BodyStrong : MenuUi.Font.Body,
                new RawRectF(item.Left + 16f, item.Top, item.Right - 6f, item.Bottom), on ? MenuTheme.TextPrimary : MenuTheme.TextSecondary);
            if (!on && _ui.Pressed(item)) State.Section = i;
            iy += MenuTheme.SidebarItemH + 2f;
        }
        // Sidebar footer hint.
        var hintH = 58f;
        var hy = side.Bottom - hintH - 10f;
        if (hy > iy + 8f)
        {
            _ui.Line(new Vector2(side.Left + 14f, hy - 8f), new Vector2(side.Right - 14f, hy - 8f), MenuTheme.Divider);
            _ui.WrapText("Rules, landmarks and diagnostics: in the control panel (F12).\nCtrl+F12 or Esc closes.", side.Left + 14f, hy,
                side.Right - side.Left - 28f, MenuTheme.TextMuted);
        }

        // ── Header: diamond + title, "Control panel", close [×]; the rest of the bar drags the panel. ──
        var header = new RawRectF(px, py, px + pw, py + MenuTheme.HeaderH);
        _ui.Diamond(new Vector2(px + 20f, py + MenuTheme.HeaderH * 0.5f), 9f, MenuTheme.Accent);
        _ui.Text(Title, MenuUi.Font.Title, new RawRectF(px + 34f, py, px + 200f, py + MenuTheme.HeaderH), MenuTheme.TextPrimary);
        var titleW = _ui.Measure(Title, MenuUi.Font.Title);
        _ui.Text("settings", MenuUi.Font.Desc, new RawRectF(px + 42f + titleW, py + 2f, px + 360f, py + MenuTheme.HeaderH), MenuTheme.TextMuted);

        var close = new RawRectF(panel.Right - 40f, py + 8f, panel.Right - 12f, py + 36f);
        var closeHot = _ui.Hover(close);
        if (closeHot) _ui.FillRound(close, MenuTheme.ControlRadius, MenuTheme.Elevated);
        var cc = new Vector2((close.Left + close.Right) * 0.5f, (close.Top + close.Bottom) * 0.5f);
        var xc = closeHot ? MenuTheme.Danger : MenuTheme.TextMuted;
        _ui.Line(cc + new Vector2(-5f, -5f), cc + new Vector2(5f, 5f), xc, 1.6f);
        _ui.Line(cc + new Vector2(-5f, 5f), cc + new Vector2(5f, -5f), xc, 1.6f);
        var closed = _ui.Pressed(close);

        const string browser = "Control panel";   // the same window bare F12 brings up (PanelWindow)
        var bw = _ui.ButtonWidth(browser);
        if (_ui.Button(new RawRectF(close.Left - 10f - bw, py + 7f, close.Left - 10f, py + 37f), browser)) _host.OpenControlPanel();

        if (_ui.PressedDrag(header, "menu.header")) State.DragAnchor = _ui.Mouse - State.PanelOffset;
        _ui.Line(new Vector2(px, header.Bottom - 0.5f), new Vector2(px + pw, header.Bottom - 0.5f), MenuTheme.Divider);

        // ── Content. ──
        var sec = Math.Clamp(State.Section, 0, _pages.Length - 1);
        State.Section = sec;
        var content = new RawRectF(side.Right + 1f, header.Bottom, panel.Right - 1f, panel.Bottom - 1f);
        _ui.BeginContent(content, State.Scroll[sec]);
        _pages[sec].Draw(_ui, _host);
        State.Scroll[sec] = _ui.EndContent(State.Scroll[sec]);

        _ui.StrokeRound(panel, MenuTheme.WindowRadius, MenuTheme.Border);
        _ui.ConsumeClick();   // a click on empty panel background is swallowed (never reaches the nav widget)
        _ui.End();

        State.PanelClient = new RawRectF(panel.Left * scale, panel.Top * scale, panel.Right * scale, panel.Bottom * scale);
        State.HasPanel = true;

        if (closed) _host.CloseMenu();
    }

    public void Dispose() => _ui.Dispose();
}
