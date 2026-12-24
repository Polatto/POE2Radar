using System.Numerics;
using Vortice;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace POE2Radar.Overlay.Menu;

/// <summary>
/// Immediate-mode widget layer of the settings menu. Every widget call DRAWS itself and HIT-TESTS the pending
/// input in the same pass, against the rect it just drew (so what you see is exactly what you click):
/// <list type="bullet">
/// <item>A click is the WM_LBUTTONDOWN the overlay window received since the last frame (<see cref="MenuState.PendingClick"/>);
///   the first widget whose rect contains it consumes it (<see cref="Pressed"/>), so overlapping widgets never double-fire.</item>
/// <item>Drags (sliders, scrollbar, header) claim <see cref="MenuState.ActiveId"/> on press and follow the POLLED cursor
///   while the POLLED button is down; release (poll or WM_LBUTTONUP) ends them in <see cref="End"/>.</item>
/// <item>Hover is the polled cursor; nothing hovers while a drag owns the mouse.</item>
/// </list>
/// All coordinates are LOGICAL px: <see cref="Begin"/> installs a uniform scale transform and converts the client-pixel
/// input to logical space. Content widgets lay out top-to-bottom from <see cref="Y"/> inside the scroll region opened by
/// <see cref="BeginContent"/> and only accept input inside its clip.
/// </summary>
internal sealed class MenuUi : IDisposable
{
    private readonly IDWriteFactory _dw;
    private ID2D1SolidColorBrush? _brush;
    private IDWriteTextFormat? _fTitle, _fBody, _fBodyStrong, _fDesc, _fCaps, _fValue, _fCenter, _fCenterStrong, _fWrap, _fKey;
    private IDWriteInlineObject? _ellipsisBody, _ellipsisDesc;
    private readonly Dictionary<(string, int), float> _measure = new();
    private readonly Dictionary<(string, int), float> _wrapHeight = new();
    private readonly Dictionary<string, (IDWriteTextLayout Layout, float Width)> _capsLayouts = new();

    private ID2D1RenderTarget _rt = null!;
    private MenuState _st = null!;
    private Matrix3x2 _base = Matrix3x2.Identity;

    /// <summary>Cursor in logical px.</summary>
    public Vector2 Mouse { get; private set; }
    private Vector2? _click;          // pending click in logical px (null = none / consumed)
    private float _wheel;             // pending wheel delta (consumed by the scroll region under the cursor)

    // Content (scroll region) state.
    private RawRectF _clip;
    private bool _hasClip;
    private RawRectF _area;
    private bool _firstSection;
    /// <summary>Left / right edges of the content column (logical px).</summary>
    public float X0 { get; private set; }
    public float X1 { get; private set; }
    /// <summary>Layout cursor: top of the next content widget (logical px).</summary>
    public float Y { get; set; }

    public MenuUi(IDWriteFactory dw) { _dw = dw; }

    // ───────────────────────────── frame ─────────────────────────────

    /// <param name="fonts">The embedded font collection (<see cref="OverlayPen.Fonts"/>); null = system fonts. Read once,
    /// when the text formats are first built.</param>
    public void Begin(ID2D1RenderTarget rt, MenuState st, float scale, IDWriteFontCollection? fonts)
    {
        _rt = rt; _st = st;
        EnsureResources(fonts);
        _base = Matrix3x2.CreateScale(scale);
        rt.Transform = _base;
        Mouse = st.MouseClient / scale;
        _click = st.PendingClick is { } c ? c / scale : null;
        _wheel = st.PendingWheel;
        st.PendingClick = null;
        st.PendingWheel = 0f;
        _hasClip = false;
    }

    public void End()
    {
        // A drag ends when the button is no longer held (polled) or a WM_LBUTTONUP arrived. Runs after every widget
        // had its chance this frame, so a quick click (down+up between two frames) still applied its value on press.
        if (!_st.MouseDown || _st.PendingRelease) _st.ActiveId = null;
        _st.PendingRelease = false;
        _rt.Transform = Matrix3x2.Identity;
    }

    /// <summary>Error recovery: undo an open clip + the scale transform so the rest of the frame (and EndDraw) stays sane.</summary>
    public void Abort()
    {
        if (_rt is null || _st is null) return;
        AbortCore();
    }

    private void AbortCore()
    {
        if (_hasClip) { _rt.PopAxisAlignedClip(); _hasClip = false; }
        _st.ActiveId = null;
        _rt.Transform = Matrix3x2.Identity;
    }

    public bool IsActive(string id) => _st.ActiveId == id;
    public bool MouseDown => _st.MouseDown;

    // ───────────────────────────── input ─────────────────────────────

    private static bool In(RawRectF r, Vector2 p) => p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
    private bool InClip(Vector2 p) => !_hasClip || In(_clip, p);

    /// <summary>Cursor over <paramref name="r"/> (and inside the current clip), with no drag in progress.</summary>
    public bool Hover(RawRectF r) => _st.ActiveId == null && InClip(Mouse) && In(r, Mouse);

    /// <summary>The pending click landed in <paramref name="r"/> (inside the current clip): consume it and return true.</summary>
    public bool Pressed(RawRectF r)
    {
        if (_click is not { } c || !InClip(c) || !In(r, c)) return false;
        _click = null;
        return true;
    }

    /// <summary>Like <see cref="Pressed"/> but also starts a drag owned by <paramref name="id"/>.</summary>
    public bool PressedDrag(RawRectF r, string id)
    {
        if (!Pressed(r)) return false;
        _st.ActiveId = id;
        return true;
    }

    /// <summary>Pending click position (logical px) without consuming it.</summary>
    public Vector2? PeekClick => _click;

    /// <summary>Swallow any click not consumed by a widget (e.g. on empty panel background).</summary>
    public void ConsumeClick() => _click = null;

    // ───────────────────────────── primitives ─────────────────────────────

    public void Fill(RawRectF r, Color4 c) { _brush!.Color = c; _rt.FillRectangle(r, _brush); }

    public void FillRound(RawRectF r, float rad, Color4 c)
    {
        _brush!.Color = c;
        _rt.FillRoundedRectangle(new RoundedRectangle { Rect = r, RadiusX = rad, RadiusY = rad }, _brush);
    }

    public void StrokeRound(RawRectF r, float rad, Color4 c, float w = 1f)
    {
        _brush!.Color = c;
        // Half-pixel inset so a 1px stroke lands on whole pixels instead of smearing over two.
        var h = w * 0.5f;
        _rt.DrawRoundedRectangle(new RoundedRectangle { Rect = new RawRectF(r.Left + h, r.Top + h, r.Right - h, r.Bottom - h), RadiusX = rad, RadiusY = rad }, _brush, w);
    }

    public void Line(Vector2 a, Vector2 b, Color4 c, float w = 1f) { _brush!.Color = c; _rt.DrawLine(a, b, _brush, w); }

    public void Circle(Vector2 c, float r, Color4 col) { _brush!.Color = col; _rt.FillEllipse(new Ellipse(c, r, r), _brush); }
    public void Ring(Vector2 c, float r, Color4 col, float w) { _brush!.Color = col; _rt.DrawEllipse(new Ellipse(c, r, r), _brush, w); }

    /// <summary>A small rotated square (the theme's diamond ornament), <paramref name="size"/> = side length.</summary>
    public void Diamond(Vector2 center, float size, Color4 c)
    {
        _brush!.Color = c;
        var h = size * 0.5f;
        _rt.Transform = Matrix3x2.CreateRotation(MathF.PI / 4f) * Matrix3x2.CreateTranslation(center) * _base;
        _rt.FillRectangle(new RawRectF(-h, -h, h, h), _brush);
        _rt.Transform = _base;
    }

    /// <summary>1px horizontal line whose alpha fades from <paramref name="c"/> to 0 (drawn as short segments).</summary>
    public void FadeLine(float x0, float x1, float y, Color4 c)
    {
        if (x1 <= x0) return;
        const int n = 24;
        var step = (x1 - x0) / n;
        for (var i = 0; i < n; i++)
        {
            var a = c.A * (1f - i / (float)n);
            Line(new Vector2(x0 + i * step, y), new Vector2(x0 + (i + 1) * step, y), new Color4(c.R, c.G, c.B, a));
        }
    }

    public enum Font { Title, Body, BodyStrong, Desc, Value, Center, CenterStrong, Key }

    private IDWriteTextFormat Fmt(Font f) => f switch
    {
        Font.Title => _fTitle!, Font.BodyStrong => _fBodyStrong!, Font.Desc => _fDesc!, Font.Value => _fValue!,
        Font.Center => _fCenter!, Font.CenterStrong => _fCenterStrong!, Font.Key => _fKey!, _ => _fBody!,
    };

    /// <summary>Single-line text in <paramref name="r"/> (clipped, ellipsis-trimmed for Body/Desc). Formats are
    /// vertically centred in the rect.</summary>
    public void Text(string s, Font f, RawRectF r, Color4 c)
    {
        if (string.IsNullOrEmpty(s) || r.Right <= r.Left) return;
        _brush!.Color = c;
        _rt.DrawText(s, Fmt(f), new Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top), _brush, DrawTextOptions.Clip);
    }

    /// <summary>Width of <paramref name="s"/> in font <paramref name="f"/>, measured with a DirectWrite layout (cached).</summary>
    public float Measure(string s, Font f)
    {
        if (string.IsNullOrEmpty(s)) return 0f;
        var key = (s, (int)f);
        if (_measure.TryGetValue(key, out var w)) return w;
        if (_measure.Count > 4000) _measure.Clear();
        using (var l = _dw.CreateTextLayout(s, Fmt(f), 4000f, 100f))
            w = l.Metrics.WidthIncludingTrailingWhitespace;
        _measure[key] = w;
        return w;
    }

    /// <summary>Height of wrapped muted text at width <paramref name="width"/> (cached).</summary>
    private float WrapHeight(string s, float width)
    {
        var key = (s, (int)width);
        if (_wrapHeight.TryGetValue(key, out var h)) return h;
        if (_wrapHeight.Count > 1000) _wrapHeight.Clear();
        using (var l = _dw.CreateTextLayout(s, _fWrap!, width, 2000f))
            h = l.Metrics.Height;
        _wrapHeight[key] = h;
        return h;
    }

    /// <summary>Wrapped muted text block at (x, y), returns its height.</summary>
    public float WrapText(string s, float x, float y, float width, Color4 c)
    {
        var h = WrapHeight(s, width);
        _brush!.Color = c;
        _rt.DrawText(s, _fWrap!, new Rect(x, y, width, h + 2f), _brush, DrawTextOptions.Clip);
        return h;
    }

    /// <summary>Upper-case, letter-spaced section caption at (x, y); returns its width.</summary>
    public float Caps(string s, float x, float y, Color4 c)
    {
        if (!_capsLayouts.TryGetValue(s, out var e))
        {
            var text = s.ToUpperInvariant();
            var layout = _dw.CreateTextLayout(text, _fCaps!, 2000f, 20f);
            try
            {
                using var l1 = layout.QueryInterface<IDWriteTextLayout1>();
                l1.SetCharacterSpacing(0f, 1.6f, 0f, new TextRange(0, (uint)text.Length));
            }
            catch { /* letter spacing is cosmetic — plain caps if IDWriteTextLayout1 is unavailable */ }
            e = (layout, layout.Metrics.WidthIncludingTrailingWhitespace);
            _capsLayouts[s] = e;
        }
        _brush!.Color = c;
        _rt.DrawTextLayout(new Vector2(x, y), e.Layout, _brush);
        return e.Width;
    }

    // ───────────────────────────── scroll region ─────────────────────────────

    /// <summary>Open the scrollable content column in <paramref name="area"/>; widgets then lay out from <see cref="Y"/>.</summary>
    public void BeginContent(RawRectF area, float scroll)
    {
        _area = area;
        _clip = area;
        _hasClip = true;
        _rt.PushAxisAlignedClip(area, AntialiasMode.Aliased);
        X0 = area.Left + MenuTheme.ContentPadX;
        X1 = area.Right - MenuTheme.ContentPadX - 6f;
        Y = area.Top + MenuTheme.ContentPadY - scroll;
        _firstSection = true;
    }

    /// <summary>Close the content column: apply the wheel, clamp the scroll, draw + drive the thin scrollbar.</summary>
    public float EndContent(float scroll)
    {
        var contentH = Y + scroll - _area.Top + MenuTheme.ContentPadY;
        var viewH = _area.Bottom - _area.Top;
        var maxScroll = MathF.Max(0f, contentH - viewH);
        if (_wheel != 0f && In(_area, Mouse)) { scroll -= _wheel / 120f * 56f; _wheel = 0f; }

        _rt.PopAxisAlignedClip();
        _hasClip = false;

        if (maxScroll > 0f)
        {
            var trackTop = _area.Top + 6f; var trackBot = _area.Bottom - 6f;
            var trackH = trackBot - trackTop;
            var thumbH = MathF.Max(28f, trackH * viewH / contentH);
            var x = _area.Right - 8f;
            var hit = new RawRectF(x - 6f, trackTop, x + MenuTheme.ScrollbarW + 4f, trackBot);
            if (PressedDrag(hit, "scrollbar")) { _st.DragAnchor = Mouse; _st.DragStartValue = scroll; }
            if (IsActive("scrollbar") && _st.MouseDown)
                scroll = _st.DragStartValue + (Mouse.Y - _st.DragAnchor.Y) * (maxScroll / MathF.Max(1f, trackH - thumbH));
            scroll = Math.Clamp(scroll, 0f, maxScroll);
            var thumbTop = trackTop + (trackH - thumbH) * (scroll / maxScroll);
            var hot = IsActive("scrollbar") || Hover(hit);
            FillRound(new RawRectF(x, trackTop, x + MenuTheme.ScrollbarW, trackBot), 2f, MenuTheme.WithAlpha(MenuTheme.Divider, 0.6f));
            FillRound(new RawRectF(x, thumbTop, x + MenuTheme.ScrollbarW, thumbTop + thumbH), 2f, hot ? MenuTheme.Accent : MenuTheme.Border);
        }
        else scroll = 0f;
        return scroll;
    }

    // ───────────────────────────── widgets ─────────────────────────────

    /// <summary>Caps section header: copper diamond + letter-spaced caption + a 1px copper line fading out.</summary>
    public void SectionHeader(string text)
    {
        if (!_firstSection) Y += 14f;
        _firstSection = false;
        var cy = Y + 11f;
        Diamond(new Vector2(X0 + 4f, cy), 8f, MenuTheme.Accent);
        var w = Caps(text, X0 + 16f, Y + 3f, MenuTheme.AccentLight);
        FadeLine(X0 + 16f + w + 10f, X1, cy + 0.5f, MenuTheme.WithAlpha(MenuTheme.Accent, 0.55f));
        Y += 30f;
    }

    /// <summary>A muted, wrapped hint paragraph in the content column.</summary>
    public void Hint(string text)
    {
        var h = WrapText(text, X0, Y + 4f, X1 - X0, MenuTheme.TextMuted);
        Y += h + 10f;
    }

    /// <summary>Lay out one settings row: title (+ optional muted 1-line description) left, a control column of
    /// <paramref name="ctlW"/> on the right, 1px divider under it. Returns the hovered state; <paramref name="ctl"/> is
    /// the control column (full row height), <paramref name="row"/> the whole row.</summary>
    public bool Row(string title, string? desc, float ctlW, out RawRectF ctl, out RawRectF row, bool interactive = true)
    {
        var h = desc is null ? MenuTheme.RowH : MenuTheme.RowHDesc;
        row = new RawRectF(X0 - 8f, Y, X1 + 4f, Y + h);
        var hov = interactive && Hover(row);
        if (hov) FillRound(row, MenuTheme.ControlRadius, MenuTheme.WithAlpha(MenuTheme.Elevated, 0.55f));
        var textR = X1 - ctlW - 14f;
        if (desc is null)
            Text(title, Font.Body, new RawRectF(X0, Y, textR, Y + h), hov ? MenuTheme.TextPrimary : MenuTheme.TextSecondary);
        else
        {
            Text(title, Font.Body, new RawRectF(X0, Y + 6f, textR, Y + 27f), hov ? MenuTheme.TextPrimary : MenuTheme.TextSecondary);
            Text(desc, Font.Desc, new RawRectF(X0, Y + 27f, textR, Y + h - 6f), MenuTheme.TextMuted);
        }
        Line(new Vector2(X0, Y + h - 0.5f), new Vector2(X1, Y + h - 0.5f), MenuTheme.Divider);
        ctl = new RawRectF(X1 - ctlW, Y, X1, Y + h);
        Y += h;
        return hov;
    }

    /// <summary>On/off row with a 38×22 pill. The whole row is clickable. Returns true when toggled this frame.</summary>
    public bool Toggle(string title, string? desc, bool value, out bool newValue, bool enabled = true)
    {
        var hov = Row(title, desc, 38f, out var ctl, out var row, enabled);
        newValue = value;
        var cy = (ctl.Top + ctl.Bottom) * 0.5f;
        Pill(new RawRectF(ctl.Right - 38f, cy - 11f, ctl.Right, cy + 11f), value, hov, enabled);
        if (enabled && Pressed(row)) { newValue = !value; return true; }
        return false;
    }

    /// <summary>The 38×22 toggle pill (draw only — callers hit-test the row).</summary>
    public void Pill(RawRectF p, bool on, bool hov, bool enabled = true)
    {
        var a = enabled ? 1f : 0.45f;
        // Same as the panel's .switch: steel + edge when off, solid blue with an on-blue knob when on.
        FillRound(p, 11f, MenuTheme.WithAlpha(on ? MenuTheme.Accent : MenuTheme.WindowBg, a));
        StrokeRound(p, 11f, MenuTheme.WithAlpha(on ? MenuTheme.Accent : (hov ? MenuTheme.TextMuted : MenuTheme.Edge), a));
        var cy = (p.Top + p.Bottom) * 0.5f;
        var kx = on ? p.Right - 11f : p.Left + 11f;
        Circle(new Vector2(kx, cy), 7f, MenuTheme.WithAlpha(on ? MenuTheme.OnAccent : MenuTheme.TextMuted, a));
    }

    /// <summary>Horizontal slider row: 4px track, copper fill, 14px knob, right-aligned value. <paramref name="step"/>
    /// snaps the value; a value outside [min,max] pins the knob but is only changed by user interaction.</summary>
    public bool Slider(string id, string title, string? desc, float value, float min, float max, float step,
                       Func<float, string> format, out float newValue)
    {
        const float valueW = 70f;
        var hov = Row(title, desc, 290f, out var ctl, out _);
        var cy = (ctl.Top + ctl.Bottom) * 0.5f;
        float tl = ctl.Left + 8f, tr = ctl.Right - valueW - 12f;
        var hit = new RawRectF(tl - 9f, cy - 13f, tr + 9f, cy + 13f);
        newValue = value;

        float FromX(float x)
        {
            var t = Math.Clamp((x - tl) / MathF.Max(1f, tr - tl), 0f, 1f);
            var v = min + t * (max - min);
            if (step > 0f) v = min + MathF.Round((v - min) / step) * step;
            v = Math.Clamp(v, min, max);
            return MathF.Round(v * 1000f) / 1000f;   // kill float noise from the snap (0.30000001 → 0.3)
        }

        var press = _click;   // the press position (consumed below) — the knob jumps to where the user clicked
        if (PressedDrag(hit, id)) newValue = FromX(press!.Value.X);
        else if (IsActive(id) && _st.MouseDown) newValue = FromX(Mouse.X);

        var active = IsActive(id);
        var shown = active ? newValue : value;
        var t = max > min ? Math.Clamp((shown - min) / (max - min), 0f, 1f) : 0f;
        var kx = tl + t * (tr - tl);
        FillRound(new RawRectF(tl, cy - 2f, tr, cy + 2f), 2f, MenuTheme.Border);
        FillRound(new RawRectF(tl, cy - 2f, kx, cy + 2f), 2f, MenuTheme.Accent);
        var hot = active || (hov && Hover(hit));
        if (hot) Circle(new Vector2(kx, cy), 11f, MenuTheme.WithAlpha(MenuTheme.Accent, 0.22f));
        Circle(new Vector2(kx, cy), 7f, hot ? MenuTheme.AccentLight : MenuTheme.Accent);
        Text(format(shown), Font.Value, new RawRectF(ctl.Right - valueW, ctl.Top, ctl.Right, ctl.Bottom), MenuTheme.TextPrimary);
        return MathF.Abs(newValue - value) > 1e-6f;
    }

    /// <summary>Segmented chip group (≤5 options). Returns true when a different option was picked.</summary>
    public bool Segmented(string title, string? desc, IReadOnlyList<string> labels, int selected, out int picked)
    {
        var widths = new float[labels.Count];
        float total = 0f;
        for (var i = 0; i < labels.Count; i++) { widths[i] = MathF.Max(44f, Measure(labels[i], Font.Center) + 22f); total += widths[i]; }
        Row(title, desc, total, out var ctl, out _, interactive: false);
        var cy = (ctl.Top + ctl.Bottom) * 0.5f;
        var box = new RawRectF(ctl.Right - total, cy - 14f, ctl.Right, cy + 14f);
        FillRound(box, MenuTheme.ControlRadius, MenuTheme.WindowBg);
        StrokeRound(box, MenuTheme.ControlRadius, MenuTheme.Border);
        picked = selected;
        var x = box.Left;
        for (var i = 0; i < labels.Count; i++)
        {
            var seg = new RawRectF(x, box.Top, x + widths[i], box.Bottom);
            var on = i == selected;
            if (on)
            {
                FillRound(seg, MenuTheme.ControlRadius, MenuTheme.ActiveRowBg);
                StrokeRound(seg, MenuTheme.ControlRadius, MenuTheme.Accent);
            }
            else if (Hover(seg)) FillRound(new RawRectF(seg.Left + 1f, seg.Top + 1f, seg.Right - 1f, seg.Bottom - 1f), MenuTheme.ControlRadius, MenuTheme.Elevated);
            Text(labels[i], Font.Center, seg, on ? MenuTheme.AccentLight : MenuTheme.TextSecondary);
            if (!on && Pressed(seg)) picked = i;
            x += widths[i];
        }
        return picked != selected;
    }

    /// <summary>Colour row: a swatch strip from <see cref="MenuTheme.Swatches"/> (+ the current value when it isn't
    /// in the palette). Returns true when a different swatch was picked.</summary>
    public bool Swatches(string title, string? desc, string current, out string picked)
    {
        var list = new List<string>(MenuTheme.Swatches);
        if (!list.Exists(c => string.Equals(c, current, StringComparison.OrdinalIgnoreCase))) list.Add(current.ToUpperInvariant());
        const float sz = 18f, gap = 6f;
        var w = list.Count * (sz + gap) - gap + 4f;
        Row(title, desc, w, out var ctl, out _, interactive: false);
        var cy = (ctl.Top + ctl.Bottom) * 0.5f;
        picked = current;
        var x = ctl.Right - w + 2f;
        foreach (var hex in list)
        {
            var r = new RawRectF(x, cy - sz / 2f, x + sz, cy + sz / 2f);
            var on = string.Equals(hex, current, StringComparison.OrdinalIgnoreCase);
            FillRound(r, 3f, MenuTheme.ParseHex(hex));
            if (on) StrokeRound(new RawRectF(r.Left - 3f, r.Top - 3f, r.Right + 3f, r.Bottom + 3f), 4f, MenuTheme.AccentLight, 1.5f);
            else if (Hover(r)) StrokeRound(new RawRectF(r.Left - 2f, r.Top - 2f, r.Right + 2f, r.Bottom + 2f), 4f, MenuTheme.TextMuted);
            else StrokeRound(r, 3f, MenuTheme.WithAlpha(MenuTheme.Border, 0.9f));
            if (!on && Pressed(r)) picked = hex;
            x += sz + gap;
        }
        return !string.Equals(picked, current, StringComparison.Ordinal);
    }

    /// <summary>Multi-toggle chips flowing over the content width. Returns the index clicked this frame, or -1.</summary>
    public int Chips(IReadOnlyList<string> labels, Func<int, bool> isOn)
    {
        const float h = 28f, gapX = 8f, gapY = 8f;
        float x = X0, y = Y + 4f;
        var clicked = -1;
        for (var i = 0; i < labels.Count; i++)
        {
            var w = Measure(labels[i], Font.Center) + 24f;
            if (x + w > X1 && x > X0) { x = X0; y += h + gapY; }
            var r = new RawRectF(x, y, x + w, y + h);
            var on = isOn(i);
            var hov = Hover(r);
            FillRound(r, 14f, on ? MenuTheme.ActiveRowBg : (hov ? MenuTheme.Elevated : MenuTheme.WindowBg));
            StrokeRound(r, 14f, on ? MenuTheme.Accent : (hov ? MenuTheme.TextMuted : MenuTheme.Border));
            Text(labels[i], Font.Center, r, on ? MenuTheme.AccentLight : MenuTheme.TextSecondary);
            if (Pressed(r)) clicked = i;
            x += w + gapX;
        }
        Y = y + h + 12f;
        return clicked;
    }

    /// <summary>A push button in <paramref name="r"/>. Primary = copper. Returns true when clicked.</summary>
    public bool Button(RawRectF r, string label, bool primary = false, bool enabled = true)
    {
        var hov = enabled && Hover(r);
        if (primary)
        {
            FillRound(r, MenuTheme.ControlRadius, MenuTheme.WithAlpha(hov ? MenuTheme.AccentLight : MenuTheme.Accent, enabled ? 1f : 0.4f));
            StrokeRound(r, MenuTheme.ControlRadius, MenuTheme.WithAlpha(MenuTheme.Accent, enabled ? 1f : 0.4f));
        }
        else
        {
            if (hov) FillRound(r, MenuTheme.ControlRadius, MenuTheme.Elevated);
            StrokeRound(r, MenuTheme.ControlRadius, hov ? MenuTheme.TextMuted : MenuTheme.Border);
        }
        Text(label, primary ? Font.CenterStrong : Font.Center, r, !enabled ? MenuTheme.TextMuted : primary ? MenuTheme.OnAccent : MenuTheme.TextPrimary);
        return enabled && Pressed(r);
    }

    public float ButtonWidth(string label) => Measure(label, Font.Center) + 28f;

    /// <summary>Row whose control is a button. Returns true when the button was clicked.</summary>
    public bool ButtonRow(string title, string? desc, string label, bool primary = false, bool enabled = true)
    {
        var w = ButtonWidth(label);
        Row(title, desc, w, out var ctl, out _, interactive: false);
        var cy = (ctl.Top + ctl.Bottom) * 0.5f;
        return Button(new RawRectF(ctl.Right - w, cy - 16f, ctl.Right, cy + 16f), label, primary, enabled);
    }

    /// <summary>A row of buttons flowing over the content width. Returns the index clicked, or -1.</summary>
    public int ButtonStrip(IReadOnlyList<string> labels)
    {
        const float h = 32f, gap = 8f;
        float x = X0, y = Y + 4f;
        var clicked = -1;
        for (var i = 0; i < labels.Count; i++)
        {
            var w = ButtonWidth(labels[i]);
            if (x + w > X1 && x > X0) { x = X0; y += h + gap; }
            if (Button(new RawRectF(x, y, x + w, y + h), labels[i])) clicked = i;
            x += w + gap;
        }
        Y = y + h + 12f;
        return clicked;
    }

    /// <summary>A keycap (key-binding label) right-aligned at <paramref name="right"/>, vertically centred on
    /// <paramref name="cy"/>. Returns its width.</summary>
    public float Keycap(float right, float cy, string text, bool dim = false)
    {
        var w = MathF.Max(28f, Measure(text, Font.Key) + 16f);
        var r = new RawRectF(right - w, cy - 12f, right, cy + 12f);
        FillRound(new RawRectF(r.Left, r.Top + 2f, r.Right, r.Bottom + 2f), MenuTheme.ControlRadius, MenuTheme.WithAlpha(MenuTheme.Divider, 0.9f));
        FillRound(r, MenuTheme.ControlRadius, MenuTheme.Elevated);
        StrokeRound(r, MenuTheme.ControlRadius, MenuTheme.Border);
        Text(text, Font.Key, r, dim ? MenuTheme.TextMuted : MenuTheme.TextPrimary);
        return w;
    }

    /// <summary>Read-only row: title (+ description) left, a value text right.</summary>
    public void InfoRow(string title, string? desc, string value, Color4? color = null)
    {
        var w = MathF.Min(MathF.Max(40f, Measure(value, Font.Value) + 4f), (X1 - X0) * 0.55f);
        Row(title, desc, w, out var ctl, out _, interactive: false);
        Text(value, Font.Value, ctl, color ?? MenuTheme.TextSecondary);
    }

    // ───────────────────────────── resources ─────────────────────────────

    private IDWriteFontCollection? _fonts;

    /// <summary>Jost (titles) / Fira Sans Condensed (text) from the embedded collection, as OverlayPen builds them;
    /// Segoe UI when the embedded fonts failed to load.</summary>
    private IDWriteTextFormat MakeFormat(string family, FontWeight weight, float size, TextAlignment align,
                                         ParagraphAlignment para = ParagraphAlignment.Center)
    {
        var stretch = family == MenuTheme.TitleFont ? FontStretch.Normal : FontStretch.Condensed;
        var f = _fonts is null
            ? _dw.CreateTextFormat(MenuTheme.FallbackFont, null!, weight, FontStyle.Normal, FontStretch.Normal, size, "en-us")
            : _dw.CreateTextFormat(family, _fonts, weight, FontStyle.Normal, stretch, size, "en-us");
        f.TextAlignment = align;
        f.ParagraphAlignment = para;
        f.WordWrapping = WordWrapping.NoWrap;
        return f;
    }

    private void EnsureResources(IDWriteFontCollection? fonts)
    {
        _brush ??= _rt.CreateSolidColorBrush(MenuTheme.TextPrimary);
        if (_fBody is not null) return;
        _fonts = fonts;
        _fTitle = MakeFormat(MenuTheme.TitleFont, FontWeight.SemiBold, 19f, TextAlignment.Leading);
        _fBody = MakeFormat(MenuTheme.BodyFont, FontWeight.Normal, 15.5f, TextAlignment.Leading);
        _fBodyStrong = MakeFormat(MenuTheme.BodyFont, FontWeight.SemiBold, 15.5f, TextAlignment.Leading);
        _fDesc = MakeFormat(MenuTheme.BodyFont, FontWeight.Normal, 13f, TextAlignment.Leading);
        _fCaps = MakeFormat(MenuTheme.TitleFont, FontWeight.SemiBold, 12f, TextAlignment.Leading, ParagraphAlignment.Near);
        _fValue = MakeFormat(MenuTheme.BodyFont, FontWeight.SemiBold, 14.5f, TextAlignment.Trailing);
        _fCenter = MakeFormat(MenuTheme.BodyFont, FontWeight.Normal, 14f, TextAlignment.Center);
        _fCenterStrong = MakeFormat(MenuTheme.BodyFont, FontWeight.SemiBold, 14f, TextAlignment.Center);
        _fKey = MakeFormat(MenuTheme.BodyFont, FontWeight.SemiBold, 13.5f, TextAlignment.Center);
        _fWrap = MakeFormat(MenuTheme.BodyFont, FontWeight.Normal, 13.5f, TextAlignment.Leading, ParagraphAlignment.Near);
        _fWrap.WordWrapping = WordWrapping.Wrap;
        // Ellipsis trimming on the left-column texts so a long title/description never runs into the control.
        var trim = new Trimming { Granularity = TrimmingGranularity.Character };
        _ellipsisBody = _dw.CreateEllipsisTrimmingSign(_fBody);
        _fBody.SetTrimming(trim, _ellipsisBody);
        _ellipsisDesc = _dw.CreateEllipsisTrimmingSign(_fDesc);
        _fDesc.SetTrimming(trim, _ellipsisDesc);
    }

    public void Dispose()
    {
        foreach (var e in _capsLayouts.Values) e.Layout.Dispose();
        _capsLayouts.Clear();
        _ellipsisBody?.Dispose(); _ellipsisDesc?.Dispose();
        _fTitle?.Dispose(); _fBody?.Dispose(); _fBodyStrong?.Dispose(); _fDesc?.Dispose(); _fCaps?.Dispose();
        _fValue?.Dispose(); _fCenter?.Dispose(); _fCenterStrong?.Dispose(); _fKey?.Dispose(); _fWrap?.Dispose();
        _brush?.Dispose();
    }
}
