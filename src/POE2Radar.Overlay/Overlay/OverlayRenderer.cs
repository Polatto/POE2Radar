using System.Globalization;
using System.Numerics;
using POE2Radar.Core.Game;
using POE2Radar.Core.Pathfinding;
using POE2Radar.Overlay.Config;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using NumVec2 = System.Numerics.Vector2;
using GameVec2 = POE2Radar.Core.Game.Vector2;

namespace POE2Radar.Overlay;

/// <summary>
/// PoE2 radar overlay. When the large map is open, draws the walkable-terrain bitmap, entity
/// dots (enemies, NPCs, etc.), and the player blip, projected player-centered onto the map with
/// the same isometric math the PoE Radar plugin uses. Projection scale/offset are calibratable
/// at runtime (see <see cref="RadarApp"/>).
/// </summary>
public sealed class OverlayRenderer : IDisposable
{
    // Entity dot colors now live per-item in RadarSettings.Styles (these were the old hardcoded
    // values, preserved as the style defaults). Only the HUD/nav/landmark-label colors remain here.
    private static readonly Color4 ColPlayer  = new(0.30f, 0.95f, 1.00f, 1.00f);
    private static readonly Color4 ColOther   = new(0.70f, 0.70f, 0.70f, 0.60f);
    private static readonly Color4 ColText    = new(1f, 1f, 1f, 1f);
    private static readonly Color4 ColPanel   = new(0.05f, 0.05f, 0.05f, 0.78f);
    private static readonly Color4 ColLandmark = new(0.95f, 0.35f, 0.95f, 1f); // magenta — static tile landmarks
    private static readonly Color4 ColTargetMark = new(1f, 1f, 1f, 1f);          // active-target highlight in the legend
    private static readonly Color4 ColLowHp   = new(1.00f, 0.20f, 0.20f, 0.95f); // HP-bar fill when below 30% (rarity-independent)

    // Distinct, evenly-spread hues for per-landmark guidance paths / legend swatches.
    private static readonly Color4[] PathPalette =
    {
        new(0.20f, 0.90f, 0.40f, 1f), // green
        new(1.00f, 0.55f, 0.10f, 1f), // orange
        new(0.30f, 0.70f, 1.00f, 1f), // sky blue
        new(1.00f, 0.30f, 0.70f, 1f), // pink
        new(0.95f, 0.90f, 0.20f, 1f), // yellow
        new(0.60f, 0.40f, 1.00f, 1f), // violet
        new(0.20f, 1.00f, 0.85f, 1f), // teal
        new(1.00f, 0.40f, 0.40f, 1f), // salmon
    };

    /// <summary>The color a guidance path (and its legend swatch) draws in, by selection-order color slot.</summary>
    private static Color4 PathColor(int slot) => PathPalette[((slot % PathPalette.Length) + PathPalette.Length) % PathPalette.Length];

    /// <summary>
    /// Screen rectangles of the interactive navigation-menu widget, rebuilt every frame the widget
    /// draws (and cleared when the overlay isn't Active/InGame). RadarApp hit-tests pointer clicks
    /// against these to toggle the menu, pin a corner, or toggle a path target. Each entry pairs a
    /// rect with an Action string: <c>"menu-toggle"</c>, <c>"corner:TopLeft|TopRight|BottomLeft|
    /// BottomRight"</c>, or <c>"target:&lt;navTargetId&gt;"</c> (dropdown rows, only when expanded).
    /// </summary>
    public IReadOnlyList<(Vortice.RawRectF Rect, string Action)> LegendRowRects => _legendRowRects;
    private readonly List<(Vortice.RawRectF Rect, string Action)> _legendRowRects = new();

    private readonly OverlayWindow _window;
    private TerrainBitmap? _terrain;
    private AtlasIconCache? _atlasIcons;   // #5: decoded atlas content-icon bitmaps (lazy per render target)

    // Per-icon-name geometry, built lazily from the SVG IconLibrary and cached for the renderer's
    // lifetime. A name that can't be resolved/parsed is mapped to the Circle geometry so something
    // always draws; the cache may therefore point several keys at one instance (deduped on Dispose).
    private readonly Dictionary<string, ID2D1PathGeometry?> _geoCache = new(StringComparer.OrdinalIgnoreCase);

    private ID2D1SolidColorBrush? _bPlayer, _bOther, _bText, _bPanel, _bLandmark, _bRumour;
    private ID2D1SolidColorBrush? _bPath;  // recolored per route via SetColor
    private ID2D1SolidColorBrush? _bStyle; // scratch brush for config-driven icons / HP bars (recolored per draw)
    private IDWriteTextFormat? _tf;
    private IDWriteTextFormat? _tfSmall;   // atlas fog labels (small)
    private bool _ready;

    public OverlayRenderer(OverlayWindow window) { _window = window; }

    private void EnsureResources()
    {
        if (_ready) return;
        var rt = _window.RenderTarget;
        _bPlayer   = rt.CreateSolidColorBrush(ColPlayer);
        _bOther    = rt.CreateSolidColorBrush(ColOther);
        _bText     = rt.CreateSolidColorBrush(ColText);
        _bPanel    = rt.CreateSolidColorBrush(ColPanel);
        _bLandmark = rt.CreateSolidColorBrush(ColLandmark);
        _bRumour   = rt.CreateSolidColorBrush(new Color4(0.25f, 0.92f, 0.88f, 1f)); // teal: Expedition island-rumour fog labels
        _bPath     = rt.CreateSolidColorBrush(PathPalette[0]);
        _bStyle    = rt.CreateSolidColorBrush(ColText);
        _tf = _window.DWriteFactory.CreateTextFormat("Consolas", null, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, 12f, "en-us");
        _tfSmall = _window.DWriteFactory.CreateTextFormat("Consolas", null, FontWeight.Normal, FontStyle.Normal, FontStretch.Normal, 10f, "en-us");
        _atlasIcons = new AtlasIconCache();   // decode embedded atlas content PNGs once (#5)
        _ready = true;
    }

    public void Render(RenderContext ctx)
    {
        if (!_window.IsValid) return;
        EnsureResources();
        var rt = _window.RenderTarget;
        rt.BeginDraw();
        rt.Clear(new Color4(0f, 0f, 0f, 0f));
        rt.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;
        try
        {
            // Draw nothing unless PoE2 is the foreground window — so the overlay never shows
            // over other apps when you alt-tab. (The cleared frame above hides prior content.)
            var draw = ctx.Active && !ctx.OverlayHidden;   // master "Overlay visible" switch (toast still shows)
            if (draw && ctx.InGame && ctx.AtlasOpen)
            {
                // The Atlas screen is open: draw the highlight rings + off-screen arrows and the F10 route,
                // never the world radar/minimap (meaningless over the atlas).
                DrawAtlasBoats(rt, ctx);                   // Expedition boat -> unrevealed island links (under everything)
                DrawAtlasRoute(rt, ctx);                   // F10 route line + START/END markers (under the rings)
                DrawAtlas(rt, ctx);                        // tracked-map rings + off-screen arrows
                _legendRowRects.Clear();
            }
            else if (draw && ctx.InGame)
            {
                DrawNameplates(rt, ctx);                   // world-space HP bars over hostile mobs
                DrawItemLabels(rt, ctx);                   // priced unique drops over their loot icons
                if (ctx.Map.IsVisible)
                    DrawMap(rt, ctx);                      // terrain + dots + on-map path polylines
                else
                {
                    DrawPathsWorld(rt, ctx);               // ground waypoints + lines when the map is closed
                    DrawExpeditionGround(rt, ctx);         // Grand Expedition minimal layer (route, next point, rare chests)
                }

                // The navigation-menu widget is ALWAYS interactive in-game (map open or not). It
                // (re)builds _legendRowRects, so it must run last; nothing else touches those rects now.
                DrawNavMenu(rt, ctx);
            }
            else
            {
                _legendRowRects.Clear(); // not active/in-game: no stale click rects
            }

            // Rune-crafting reward prices: screen-space labels drawn on top of whatever's below (radar
            // or atlas), gated only on the panel being open (RuneLabels populated). No-op otherwise.
            if (draw && ctx.InGame)
            {
                DrawRuneforge(rt, ctx);
                DrawRitualRewards(rt, ctx);            // value chips on the ritual tribute-shop tiles (screen-space)
                DrawLootTags(rt, ctx);                 // value chips on the game's own loot tags (screen-space)
                DrawHoverPrice(rt, ctx);               // price chip beside the hovered item's tooltip (screen-space)
                DrawMonolithPanel(rt, ctx);            // nearby-monolith reward list (screen-space)
                DrawExpeditionPanel(rt, ctx);          // Grand Expedition plan order + totals (screen-space, left)
                DrawCurrencyExchange(rt, ctx);         // currency-exchange order-book depth panel (top-right, screen-space)
            }
            if (ctx.Active && ctx.Toast is { Length: > 0 } toast) DrawToast(rt, ctx, toast);
        }
        finally { rt.EndDraw(); }
        _window.Present();
    }

    /// <summary>The F10 atlas route: the shortest path (through the node connection graph) from the player's
    /// current node to the picked destination. Each canvas-space (relPos) waypoint is projected with the same
    /// atlas homography as the rings, then drawn as a connected polyline (dark underlay + bright cyan line for
    /// contrast over the busy atlas), with a node dot at each hop, a green START disc and a gold GOAL ring.
    /// Off-screen segments are simply clipped by Direct2D, so the route still reads when the destination has
    /// been panned off-screen. Drawn UNDER the highlight rings.</summary>
    private void DrawAtlasRoute(ID2D1RenderTarget rt, RenderContext ctx)
    {
        var start = ctx.AtlasStart; var end = ctx.AtlasEnd; var route = ctx.AtlasRoute;
        var autos = ctx.AtlasAutoRoutes; var current = ctx.AtlasCurrent;
        bool hasAuto = autos is { Count: > 0 };
        if (start is null && end is null && (route is null || route.Count == 0) && !hasAuto && current is null) return;
        float h0 = ctx.AtlasScale, h1 = ctx.AtlasShearX, h2 = ctx.AtlasOffX,
              h3 = ctx.AtlasShearY, h4 = ctx.AtlasScaleY, h5 = ctx.AtlasOffY,
              h6 = ctx.AtlasPersX, h7 = ctx.AtlasPersY;
        NumVec2 Proj(NumVec2 p) { var w = h6 * p.X + h7 * p.Y + 1f; if (MathF.Abs(w) < 1e-6f) w = 1f; return new NumVec2((h0 * p.X + h1 * p.Y + h2) / w, (h3 * p.X + h4 * p.Y + h5) / w); }
        // Off-screen (culled) atlas nodes report NOISY relPos, so segments touching them wobble and their
        // chevrons spin in random directions. Gate on projected screen position: draw a line only when a
        // segment is at least partly on-screen, and chevrons only when BOTH endpoints are on-screen (so the
        // arrow direction is trustworthy). W/H from the context; margins keep edge-crossing routes visible.
        float W = ctx.WindowWidth, H = ctx.WindowHeight;
        bool On(NumVec2 p, float m) => p.X >= -m && p.X <= W + m && p.Y >= -m && p.Y <= H + m;

        var dark = new Color4(0f, 0f, 0f, 0.6f);
        var bright = new Color4(0.235f, 0.86f, 1f, 0.95f);   // cyan
        var green = new Color4(0.43f, 0.91f, 0.53f, 1f);
        var gold = new Color4(0.878f, 0.702f, 0.255f, 1f);

        // ── Auto-routes (improvement 1): one polyline per tracked tile, in its rule colour, with a hop chip
        // at the target + directional chevrons (#4). Drawn UNDER the manual F10 route + the marks. ──
        if (hasAuto)
        {
            // #4 per-edge interleaving: routes from the accessible frontier share their first segments
            // constantly, so a shared edge gets each route's chevrons at a distinct phase slot — overlapping
            // colours stay visible instead of the last-drawn one overpainting. Keyed by canvas-space coords.
            var edgeRoutes = new Dictionary<(long, long, long, long), List<int>>();
            for (var ri = 0; ri < autos!.Count; ri++)
            {
                if (autos[ri].Points is not { Count: >= 2 } rp) continue;
                for (var i = 1; i < rp.Count; i++)
                {
                    var k = AtlasEdgeKey(rp[i - 1], rp[i]);
                    if (!edgeRoutes.TryGetValue(k, out var l)) edgeRoutes[k] = l = new List<int>();
                    l.Add(ri);
                }
            }
            float spacingMul = MathF.Max(1.5f, ctx.AtlasRouteArrowSpacing);
            const float chevron = 7f;
            float spacing = chevron * spacingMul;
            for (var ri = 0; ri < autos.Count; ri++)
            {
                var ar = autos[ri];
                if (ar.Points is not { Count: >= 2 } rp) continue;
                // Softer + thinner than the manual F10 route: auto-routes are ambient guides to every tracked
                // tile, so they shouldn't dominate the screen as a thick web. Lower alpha + lighter underlay.
                var col = string.IsNullOrEmpty(ar.Color) ? new Color4(0.235f, 0.86f, 1f, 0.65f) : ParseColor(ar.Color, 0.65f);
                var pts = new NumVec2[rp.Count];
                for (var i = 0; i < rp.Count; i++) pts[i] = Proj(rp[i]);
                for (var i = 1; i < pts.Length; i++)
                {
                    var a = pts[i - 1]; var b = pts[i];
                    if (!On(a, 64f) && !On(b, 64f)) continue;   // fully off-screen segment → skip (relPos is noise)
                    _bStyle!.Color = new Color4(0f, 0f, 0f, 0.4f); rt.DrawLine(a, b, _bStyle, 3f);
                    _bStyle.Color = col; rt.DrawLine(a, b, _bStyle, 1.75f);
                    if (!On(a, 0f) || !On(b, 0f)) continue;     // chevron direction only trustworthy fully on-screen
                    var key = AtlasEdgeKey(rp[i - 1], rp[i]);
                    float phase = 0.5f;
                    if (edgeRoutes.TryGetValue(key, out var sh) && sh.Count > 0)
                    {
                        var local = sh.IndexOf(ri); if (local < 0) local = 0;
                        phase = (local + 0.5f) / sh.Count;
                    }
                    var carry = spacing * phase;   // reset per segment so the phase is honoured on every edge
                    DrawAtlasChevrons(rt, a, b, col, chevron, spacing, ref carry);
                }
                // Hop-count chip at the target end (only when the target is on-screen).
                var tgt = pts[^1];
                if (On(tgt, 0f))
                {
                    // Left of the node, clear of the largest ring (Nearest-only focus ring + halo ≈ 20 px) and
                    // mirroring the map-name chip on the right — above the node it was cut by the focus ring.
                    string ht = ar.Hops.ToString();
                    float hw = ht.Length * 7.0f + 10f, hr = tgt.X - 24f;
                    rt.FillRectangle(new Vortice.RawRectF(hr - hw, tgt.Y - 9f, hr, tgt.Y + 8f), _bPanel!);
                    rt.DrawText(ht, _tf!, new Rect(hr - hw + 4f, tgt.Y - 9f, hr + 2f, tgt.Y + 8f), _bText!, DrawTextOptions.Clip);
                }
            }
        }

        if (route is { Count: >= 2 })
        {
            // Graph polyline: dark underlay then bright line (cheap outline for contrast over the atlas), hop dots.
            var pts = new NumVec2[route.Count];
            for (var i = 0; i < route.Count; i++) pts[i] = Proj(route[i]);
            float mspacing = 9f * MathF.Max(1.5f, ctx.AtlasRouteArrowSpacing);
            for (var i = 1; i < pts.Length; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                if (!On(a, 64f) && !On(b, 64f)) continue;   // fully off-screen segment → skip (relPos is noise)
                _bStyle!.Color = dark; rt.DrawLine(a, b, _bStyle, 7f);
                _bStyle.Color = bright; rt.DrawLine(a, b, _bStyle, 3.5f);
                if (!On(a, 0f) || !On(b, 0f)) continue;     // chevrons + hop dots only when fully on-screen
                if (i < pts.Length - 1) rt.DrawEllipse(new Ellipse(b, 4f, 4f), _bStyle, 2f);
                var carry = mspacing * 0.5f; DrawAtlasChevrons(rt, a, b, dark, 9f, mspacing, ref carry);
            }
        }
        else if (start is { } sa && end is { } eb)
        {
            // No graph path between the two — draw a direct dashed-ish straight line so the link is still shown.
            var a = Proj(sa); var b = Proj(eb);
            _bStyle!.Color = dark; rt.DrawLine(a, b, _bStyle, 6f);
            _bStyle.Color = gold; rt.DrawLine(a, b, _bStyle, 2.5f);
        }

        // START (green disc) + END (gold ring) markers — drawn whenever set, even before a path exists.
        if (start is { } s) { var p = Proj(s); _bStyle!.Color = green; rt.DrawEllipse(new Ellipse(p, 8f, 8f), _bStyle, 3f); rt.DrawEllipse(new Ellipse(p, 3f, 3f), _bStyle, 2f); }
        if (end is { } e) { var p = Proj(e); _bStyle!.Color = gold; rt.DrawEllipse(new Ellipse(p, 11f, 11f), _bStyle, 3f); rt.DrawEllipse(new Ellipse(p, 4f, 4f), _bStyle, 2f); }

        // "YOU ARE HERE" — the player's current atlas node (improvement 1): a cyan double-ring with a dark
        // outline + filled centre so it reads as the route origin regardless of the tile underneath.
        if (current is { } cur)
        {
            var p = Proj(cur);
            _bStyle!.Color = new Color4(0f, 0f, 0f, 0.7f); rt.DrawEllipse(new Ellipse(p, 11f, 11f), _bStyle, 4.5f);
            _bStyle.Color = new Color4(0.3f, 0.95f, 1f, 1f);
            rt.DrawEllipse(new Ellipse(p, 11f, 11f), _bStyle, 2.5f);
            rt.FillEllipse(new Ellipse(p, 3f, 3f), _bStyle);
        }
    }

    /// <summary>Expedition logbook boats: a semi-transparent teal line from each usable boat's node to every
    /// unrevealed island of its 16x16 grid block, a small anchor ring on the boat node, and the island's rumour in
    /// the teal rumour chip (skipped where the fog rumour label already shows it). Thickness follows the atlas
    /// zoom (AtlasScale = UIscale x zoom; ~0.57 at 1080p max zoom-out). Off-screen segments are skipped (culled
    /// nodes report noisy relPos).</summary>
    /// <summary>Liang–Barsky: clip segment a→b to the axis-aligned rect; false when it misses the rect.</summary>
    private static bool ClipSegment(NumVec2 a, NumVec2 b, float x0, float y0, float x1, float y1, out NumVec2 c0, out NumVec2 c1)
    {
        c0 = a; c1 = b;
        float dx = b.X - a.X, dy = b.Y - a.Y, t0 = 0f, t1 = 1f;
        bool Edge(float p, float q, ref float lo, ref float hi)
        {
            if (p == 0f) return q >= 0f;
            var r = q / p;
            if (p < 0f) { if (r > hi) return false; if (r > lo) lo = r; }
            else { if (r < lo) return false; if (r < hi) hi = r; }
            return true;
        }
        if (!Edge(-dx, a.X - x0, ref t0, ref t1) || !Edge(dx, x1 - a.X, ref t0, ref t1) ||
            !Edge(-dy, a.Y - y0, ref t0, ref t1) || !Edge(dy, y1 - a.Y, ref t0, ref t1)) return false;
        c0 = new NumVec2(a.X + t0 * dx, a.Y + t0 * dy);
        c1 = new NumVec2(a.X + t1 * dx, a.Y + t1 * dy);
        return true;
    }

    private void DrawAtlasBoats(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (ctx.AtlasBoats is not { Count: > 0 } boats) return;
        float h0 = ctx.AtlasScale, h1 = ctx.AtlasShearX, h2 = ctx.AtlasOffX,
              h3 = ctx.AtlasShearY, h4 = ctx.AtlasScaleY, h5 = ctx.AtlasOffY,
              h6 = ctx.AtlasPersX, h7 = ctx.AtlasPersY;
        NumVec2 Proj(NumVec2 p) { var w = h6 * p.X + h7 * p.Y + 1f; if (MathF.Abs(w) < 1e-6f) w = 1f; return new NumVec2((h0 * p.X + h1 * p.Y + h2) / w, (h3 * p.X + h4 * p.Y + h5) / w); }
        float W = ctx.WindowWidth, H = ctx.WindowHeight;
        bool On(NumVec2 p, float m) => p.X >= -m && p.X <= W + m && p.Y >= -m && p.Y <= H + m;
        bool Inside(NumVec2 p, float m) => p.X >= m && p.X <= W - m && p.Y >= m && p.Y <= H - m;
        const float EdgeMargin = 40f;
        float zs = Math.Clamp(MathF.Abs(h0) / 0.574f, 0.6f, 2.2f);   // zoom factor relative to 1080p max zoom-out
        float thick = 2f * zs, under = thick + 2f, ring = 7f * zs;
        var line = new Color4(0.25f, 0.92f, 0.88f, 0.55f);
        var shade = new Color4(0f, 0f, 0f, 0.35f);
        foreach (var b in boats)
        {
            var a = Proj(b.Anchor);
            // Off-screen atlas nodes' positions are unreliable (the game briefly overwrites their relPos), so
            // only draw a boat's links while the boat itself is comfortably inside the view, and only to
            // islands that are on screen too — near the edges the lines are hidden instead of flickering.
            if (!Inside(a, EdgeMargin)) continue;
            for (var i = 0; i < b.Islands.Count; i++)
            {
                var p = Proj(b.Islands[i]);
                // Clip the segment to the (margin-expanded) screen instead of culling on endpoints: a line whose
                // ends are both off-screen can still cross the view, and endpoint culling made such lines pop in
                // and out (flicker) as a pan moved an end across the margin. Clipping also keeps D2D away from
                // huge off-screen coordinates.
                if (!Inside(p, 0f)) continue;
                if (!ClipSegment(a, p, -64f, -64f, W + 64f, H + 64f, out var c0, out var c1)) continue;
                _bStyle!.Color = shade; rt.DrawLine(c0, c1, _bStyle, under);
                _bStyle.Color = line; rt.DrawLine(c0, c1, _bStyle, thick);
                if (On(p, 8f)) rt.FillEllipse(new Ellipse(p, 2.5f * zs, 2.5f * zs), _bStyle);
                var lbl = i < b.Labels.Count ? b.Labels[i] : null;
                if (lbl != null && On(p, 0f) && _tfSmall != null)
                {
                    float fw = lbl.Length * 5.6f + 6f;
                    float fx = p.X - fw * 0.5f, fy = p.Y + 7f;
                    rt.FillRectangle(new Vortice.RawRectF(fx - 2f, fy, fx + fw, fy + 14f), _bPanel!);
                    rt.DrawText(lbl, _tfSmall, new Rect(fx + 1f, fy, fw + 20f, 14f), _bRumour!, DrawTextOptions.None);
                }
            }
            if (!On(a, 16f)) continue;   // ring only when the boat's node itself is on screen
            _bStyle!.Color = new Color4(0f, 0f, 0f, 0.6f); rt.DrawEllipse(new Ellipse(a, ring, ring), _bStyle, thick + 2f);
            _bStyle.Color = new Color4(0.25f, 0.92f, 0.88f, 0.95f); rt.DrawEllipse(new Ellipse(a, ring, ring), _bStyle, thick);
        }
    }

    /// <summary>
    /// Atlas overlay: highlight atlas map nodes on the open Atlas screen. Each node's canvas-space
    /// position (RelativePos) is projected to screen via the atlas transform. Tracked/arrowed maps draw a
    /// ring in their rule colour; off-screen arrowed maps get an edge arrow pointing toward them.
    /// </summary>
    private void DrawAtlas(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (ctx.AtlasNodes is not { Count: > 0 } marks) return;
        float W = ctx.WindowWidth, H = ctx.WindowHeight;
        // Homography: w = h6·x + h7·y + 1; screen = (h0·x+h1·y+h2, h3·x+h4·y+h5) / w. (shear/persp 0 ⇒ affine)
        float h0 = ctx.AtlasScale, h1 = ctx.AtlasShearX, h2 = ctx.AtlasOffX,
              h3 = ctx.AtlasShearY, h4 = ctx.AtlasScaleY, h5 = ctx.AtlasOffY,
              h6 = ctx.AtlasPersX, h7 = ctx.AtlasPersY;
        float ccx = W * 0.5f, ccy = H * 0.5f;
        foreach (var n in marks)
        {
            var w = h6 * n.X + h7 * n.Y + 1f;
            if (MathF.Abs(w) < 1e-6f) continue;
            var sx = (h0 * n.X + h1 * n.Y + h2) / w;
            var sy = (h3 * n.X + h4 * n.Y + h5) / w;
            var onScreen = sx >= 0 && sx <= W && sy >= 0 && sy <= H;
            var col = string.IsNullOrEmpty(n.Color) ? new Color4(0.235f, 0.86f, 1f, 1f) : ParseColor(n.Color, 1f);
            // Nearest-only focus: the routed target is drawn larger with a white halo; the other (un-routed)
            // Nav targets are dimmed so it's obvious which one the single route leads to.
            var dim = n.Focus == 2;
            var focus = n.Focus == 1;
            if (dim) col = new Color4(col.R, col.G, col.B, 0.32f);

            // OFF-SCREEN: if this map has the arrow rule, draw an edge arrow pointing toward it; else skip.
            if (!onScreen)
            {
                if (n.Arrow || focus) DrawAtlasArrow(rt, sx, sy, ccx, ccy, W, H, col, n.Label, n.Focus);
                continue;
            }

            var c = new NumVec2(sx, sy);
            if (n.Selected || n.Arrow || n.Nav)
            {
                // ONE clean ring in the rule colour (Citadel gold / Boss red / …) + a small filled centre.
                // Biome (when enabled) is conveyed by the CENTRE-DOT colour rather than a second full ring,
                // so a tracked node reads as a single target instead of a stack of concentric rings. Primary
                // targets (ring/arrow rules) are drawn a touch larger than nav-only route endpoints.
                var r = focus ? 16f : dim ? 8f : (n.Selected || n.Arrow) ? 12f : 9f;
                if (focus)
                {
                    _bStyle!.Color = new Color4(1f, 1f, 1f, 0.9f);
                    rt.DrawEllipse(new Ellipse(c, r + 3.5f, r + 3.5f), _bStyle, 1.5f);
                }
                _bStyle!.Color = col;
                rt.DrawEllipse(new Ellipse(c, r, r), _bStyle, focus ? 4f : dim ? 1.5f : 2.5f);
                _bStyle.Color = ctx.AtlasBiomeBorder ? BiomeColor(n.Biome) : col;
                rt.FillEllipse(new Ellipse(c, 3f, 3f), _bStyle);
            }
            else if (ctx.AtlasDrawAll && n.IconType > 0) // DEBUG (AtlasDrawAll): content-tag element
            {
                _bStyle!.Color = new Color4(1f, 0.9f, 0.2f, 0.9f);
                rt.DrawEllipse(new Ellipse(c, 7f, 7f), _bStyle, 2f);
            }
            else if (ctx.AtlasDrawAll && n.Visited)
            {
                _bStyle!.Color = new Color4(1f, 0.2f, 1f, 1f);
                rt.DrawEllipse(new Ellipse(c, 16f, 16f), _bStyle, 3f);
                rt.DrawEllipse(new Ellipse(c, 8f, 8f), _bStyle, 2f);
            }
            else if (ctx.AtlasDrawAll)
            {
                _bStyle!.Color = n.HasContent ? new Color4(1f, 0.62f, 0.26f, 0.95f)
                               : new Color4(0.43f, 0.91f, 0.53f, 0.85f);
                rt.DrawEllipse(new Ellipse(c, 11f, 11f), _bStyle, 2f);
            }

            // #5 content icons: drawn in a row above the node, but ONLY on FOGGED nodes (the game already
            // renders its own content icons on revealed ones, so we'd double up). Tracked rings + icons can
            // co-exist on a fogged tracked node. ring radius below mirrors the ring drawn above.
            if (ctx.AtlasContentIcons && !n.Visible && n.ContentIcons is { Count: > 0 } && _atlasIcons != null)
            {
                float ringR = (n.Selected || n.Arrow) ? 12f : (n.Nav ? 9f : (ctx.AtlasDrawAll ? 11f : 0f));
                DrawAtlasContentIcons(rt, n.ContentIcons, sx, sy - ringR, ctx.AtlasContentIconSize);
            }

            // Fog label: small "Map · headline" text centred under a FOGGED node (local visible bit off). Skipped
            // when the node already carries the regular label chip (tracked/nav/arrow) so text never doubles up.
            if ((ctx.AtlasFogLabels || n.Rumour) && !n.Visible && n.Label == null && !string.IsNullOrEmpty(n.FogLabel) && _tfSmall != null)
            {
                var fl = n.FogLabel!;
                float fw = fl.Length * 5.6f + 6f;
                float fx = sx - fw * 0.5f, fy = sy + 7f;
                rt.FillRectangle(new Vortice.RawRectF(fx - 2f, fy, fx + fw, fy + 14f), _bPanel!);
                rt.DrawText(fl, _tfSmall, new Rect(fx + 1f, fy, fw + 20f, 14f), (n.Rumour ? _bRumour : _bText)!, DrawTextOptions.None);   // Rect = (x, y, W, H)
            }

            var label = n.Label ?? (ctx.AtlasDrawAll && n.IconType > 0 ? n.IconType.ToString() : null);
            if (label != null)
            {
                // Backing chip behind the label (improvement 2) so map names stay readable over the busy
                // atlas art. Width is estimated from the label length (Direct2D layout measuring is heavier
                // than it's worth here); the chip sits just right of the ring.
                float lx = sx + 24f, ly = sy - 9f;
                float lw = label.Length * 7.0f + 8f;
                rt.FillRectangle(new Vortice.RawRectF(lx - 4f, ly - 1f, lx + lw, ly + 17f), _bPanel!);
                rt.DrawText(label, _tf!, new Rect(lx, ly, lx + lw + 40f, ly + 18f), _bText!, DrawTextOptions.Clip);
            }
        }
    }

    /// <summary>Draw a centered row of content icons (#5) above a node. <paramref name="cx"/> is the node's
    /// screen X; <paramref name="topY"/> is the node ring's top — icons sit just above it. Square cells of
    /// <paramref name="iconH"/> px; only basenames present in the cache draw. A dark backing keeps the row
    /// readable over the busy atlas art. Called only for FOGGED nodes (the game draws its own on revealed ones).</summary>
    private void DrawAtlasContentIcons(ID2D1RenderTarget rt, IReadOnlyList<string> basenames, float cx, float topY, float iconH)
    {
        if (iconH < 6f) iconH = 6f;
        var cnt = 0;
        foreach (var bn in basenames) if (_atlasIcons!.Get(rt, bn) != null) cnt++;
        if (cnt == 0) return;
        const float gap = 3f;
        float totalW = cnt * iconH + (cnt - 1) * gap;
        float ix = cx - totalW * 0.5f;
        float iy = topY - iconH - 5f;
        rt.FillRectangle(new Vortice.RawRectF(ix - 3f, iy - 2f, ix + totalW + 3f, iy + iconH + 2f), _bPanel!);
        foreach (var bn in basenames)
        {
            var bmp = _atlasIcons!.Get(rt, bn);
            if (bmp == null) continue;
            // Vortice's Rect ctor is (x, y, WIDTH, HEIGHT) — NOT (left, top, right, bottom) — and this
            // overload's rect is the DESTINATION (whole bitmap drawn as source). The old call passed an
            // LTRB-shaped rect to the source-only overload with no destination, so the icon drew at the
            // screen origin at native size while sampling a garbage region → invisible (only the panel showed).
            rt.DrawBitmap(bmp, new Rect(ix, iy, iconH, iconH), 1f, BitmapInterpolationMode.Linear, (Rect?)null);
            ix += iconH + gap;
        }
    }

    /// <summary>Lay stroked arrowhead chevrons (a row of "&gt;" pointing a→b) at <paramref name="spacing"/>
    /// intervals along the segment (#4). <paramref name="carry"/> holds the leftover distance into the next
    /// segment so spacing stays even across a multi-segment route. Ported from the GameHelper2 Atlas plugin's
    /// DrawChevrons (filled triangles → stroked chevrons here, cheaper in Direct2D and reads the same).</summary>
    private void DrawAtlasChevrons(ID2D1RenderTarget rt, NumVec2 a, NumVec2 b, Color4 color, float size, float spacing, ref float carry)
    {
        var d = b - a;
        float len = d.Length();
        if (len < 1e-3f) { return; }
        var dir = d / len;
        var perp = new NumVec2(-dir.Y, dir.X);
        float half = size * 0.5f;
        _bStyle!.Color = color;
        float t = carry;
        while (t < len)
        {
            var p = a + dir * t;
            var tip = p + dir * half;
            var baseMid = p - dir * half;
            rt.DrawLine(tip, baseMid + perp * half, _bStyle, 1.5f);
            rt.DrawLine(tip, baseMid - perp * half, _bStyle, 1.5f);
            t += spacing;
        }
        carry = t - len;
    }

    /// <summary>Direction-independent key for a route edge (canvas-space endpoints rounded to int), so a
    /// segment shared by two routes hashes the same regardless of which way each route walks it (#4).</summary>
    private static (long, long, long, long) AtlasEdgeKey(NumVec2 a, NumVec2 b)
    {
        long ax = (long)MathF.Round(a.X), ay = (long)MathF.Round(a.Y);
        long bx = (long)MathF.Round(b.X), by = (long)MathF.Round(b.Y);
        bool aFirst = ax < bx || (ax == bx && ay <= by);
        return aFirst ? (ax, ay, bx, by) : (bx, by, ax, ay);
    }

    // Atlas biome index (0..12) → border colour (improvement 2). Order matches the dashboard BIOMES list:
    // Grass, Sand, Swamp, Forest, Snow, Stone, Volcanic, Coast, Cave, Vaal, Water, Desert, Special.
    private static readonly Color4[] BiomeColors =
    {
        new(0.45f, 0.78f, 0.36f, 1f), // 0 Grass
        new(0.85f, 0.74f, 0.36f, 1f), // 1 Sand
        new(0.40f, 0.62f, 0.35f, 1f), // 2 Swamp
        new(0.22f, 0.55f, 0.30f, 1f), // 3 Forest
        new(0.80f, 0.86f, 0.92f, 1f), // 4 Snow
        new(0.62f, 0.60f, 0.58f, 1f), // 5 Stone
        new(0.86f, 0.40f, 0.25f, 1f), // 6 Volcanic
        new(0.38f, 0.70f, 0.82f, 1f), // 7 Coast
        new(0.55f, 0.45f, 0.65f, 1f), // 8 Cave
        new(0.80f, 0.30f, 0.40f, 1f), // 9 Vaal
        new(0.30f, 0.55f, 0.85f, 1f), // 10 Water
        new(0.88f, 0.78f, 0.45f, 1f), // 11 Desert
        new(0.75f, 0.55f, 0.85f, 1f), // 12 Special
    };
    private static Color4 BiomeColor(int b) => (b >= 0 && b < BiomeColors.Length) ? BiomeColors[b] : new Color4(0.6f, 0.6f, 0.6f, 1f);

    /// <summary>Draw an edge arrow pointing from screen-centre toward an OFF-SCREEN atlas map (sx,sy), so
    /// you can pan toward high-value maps you can't zoom out far enough to see. Clamped to a screen-edge
    /// inset, coloured by the rule, labelled with the map/content.</summary>
    /// <para><paramref name="focus"/> (Nearest only): 1 = the routed target (1.6× arrow, white halo, "ROUTE"
    /// label), 2 = an un-routed Nav target (small, translucent — col already carries the low alpha — no label).</para>
    private void DrawAtlasArrow(ID2D1RenderTarget rt, float sx, float sy, float cx, float cy, float W, float H, Color4 col, string? label, int focus = 0)
    {
        float dx = sx - cx, dy = sy - cy;
        float len = MathF.Sqrt(dx * dx + dy * dy); if (len < 1f) return;
        float ux = dx / len, uy = dy / len;
        const float margin = 46f;
        float tX = MathF.Abs(ux) > 1e-4f ? (W * 0.5f - margin) / MathF.Abs(ux) : 1e9f;
        float tY = MathF.Abs(uy) > 1e-4f ? (H * 0.5f - margin) / MathF.Abs(uy) : 1e9f;
        float t = MathF.Min(tX, tY);
        float ex = cx + ux * t, ey = cy + uy * t;     // point on the inset screen edge
        float px = -uy, py = ux;                       // perpendicular
        float k = focus == 1 ? 1.6f : focus == 2 ? 0.65f : 1f;   // arrowhead scale
        var tip = new NumVec2(ex + ux * 11f * k, ey + uy * 11f * k);
        var bl = new NumVec2(ex - ux * 9f * k + px * 10f * k, ey - uy * 9f * k + py * 10f * k);
        var br = new NumVec2(ex - ux * 9f * k - px * 10f * k, ey - uy * 9f * k - py * 10f * k);
        float thick = focus == 1 ? 5f : focus == 2 ? 2.5f : 4f;
        if (focus == 1)
        {
            _bStyle!.Color = new Color4(1f, 1f, 1f, 0.85f);   // white halo under the routed arrow
            rt.DrawLine(tip, bl, _bStyle, thick + 3f);
            rt.DrawLine(tip, br, _bStyle, thick + 3f);
            rt.DrawLine(bl, br, _bStyle, thick + 3f);
        }
        _bStyle!.Color = col;
        rt.DrawLine(tip, bl, _bStyle, thick);
        rt.DrawLine(tip, br, _bStyle, thick);
        rt.DrawLine(bl, br, _bStyle, thick);           // close the arrowhead triangle
        if (focus == 2) return;                        // dimmed: no label chip (declutter)
        if (focus == 1 && label != null) label = "ROUTE: " + label;
        if (label != null)
        {
            // Pull the label fully on-screen (inset from the arrow toward centre) and back it with a chip so
            // it stays readable over the map art and doesn't clip off the edge like the bare text did.
            float lw = label.Length * 7.0f + 8f;
            float lx = ex - ux * 30f - lw * 0.5f, ly = ey - uy * 22f - 9f;
            lx = Math.Clamp(lx, 2f, W - lw - 2f);
            ly = Math.Clamp(ly, 2f, H - 20f);
            rt.FillRectangle(new Vortice.RawRectF(lx - 3f, ly - 1f, lx + lw, ly + 17f), _bPanel!);
            rt.DrawText(label, _tf!, new Rect(lx, ly, lx + lw + 40f, ly + 18f), _bText!, DrawTextOptions.Clip);
        }
    }

    /// <summary>
    /// World-space HP bars over monsters, projected via the camera WorldToScreen matrix. Drawn whether
    /// or not the big map is open (it's a heads-up combat overlay). HP bars are a MONSTER-ONLY concept,
    /// gated entirely by the per-rarity on/off toggles in Settings (HpBarNormal/Magic/Rare/Unique) — they
    /// are NOT a display-rule concern. The resolved rule is still consulted for two things: it must not be
    /// a Hide rule (no bars over hidden mobs), and the bar FILL follows the mob's dot color. Bar GEOMETRY
    /// (width/border/offset) is per-rarity from HpBars.
    /// </summary>
    private void DrawNameplates(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (ctx.CameraMatrix is not { } m || ctx.HpBarTargets is not { Count: > 0 } bars) return;
        float W = ctx.WindowWidth, H = ctx.WindowHeight;
        var hb = ctx.HpBars;
        var bh = hb.Height;
        // All the expensive per-entity decisions (rarity gate, rule resolve, colour parse) were done at
        // world rate in RadarApp.BuildHpSpecs; here we only project the LIVE position (refreshed this frame
        // so the bar tracks the moving mob) and fill. fill/border are pre-packed 0xAARRGGBB.
        foreach (var t in bars)
        {
            var w = t.World;
            var cw = w.X*m[3] + w.Y*m[7] + w.Z*m[11] + m[15];
            if (cw <= 0.0001f) continue;
            var cx = w.X*m[0] + w.Y*m[4] + w.Z*m[8] + m[12];
            var cy = w.X*m[1] + w.Y*m[5] + w.Z*m[9] + m[13];
            var sx = (cx/cw/2f + 0.5f) * W;
            var sy = (0.5f - cy/cw/2f) * H;
            if (sx < 0 || sx > W || sy < 0 || sy > H) continue;

            var bw = t.Width;
            var bx = sx - bw / 2f + hb.OffsetX;
            var by = sy + hb.OffsetY; // OffsetY is relative to the mob (negative = above)
            var barRect = new Vortice.RawRectF(bx, by, bx + bw, by + bh);
            rt.FillRectangle(barRect, _bPanel!);
            _bStyle!.Color = t.Frac < 0.3f ? ColLowHp : ColorFromU(t.Fill);
            rt.FillRectangle(new Vortice.RawRectF(bx, by, bx + bw * t.Frac, by + bh), _bStyle);
            if (t.BorderWidth > 0f)
            {
                _bStyle.Color = ColorFromU(t.Border);
                rt.DrawRectangle(barRect, _bStyle, t.BorderWidth);
            }
        }
    }

    /// <summary>
    /// Priced unique ground-item labels drawn over their in-world loot icons (projected via the camera
    /// WorldToScreen matrix, same as HP bars). Each label shows the resolved unique NAME (revealing
    /// unidentified uniques) + value on a backing panel; items above the value threshold get a gold
    /// border. Drawn whether the big map is open or not — it's a heads-up loot overlay.
    /// </summary>
    private void DrawItemLabels(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (ctx.CameraMatrix is not { } m || ctx.ItemLabels is not { Count: > 0 } labels) return;
        float W = ctx.WindowWidth, H = ctx.WindowHeight;
        foreach (var it in labels)
        {
            var w = it.World;
            var cw = w.X*m[3] + w.Y*m[7] + w.Z*m[11] + m[15];
            if (cw <= 0.0001f) continue;                       // behind the camera
            var cx = w.X*m[0] + w.Y*m[4] + w.Z*m[8] + m[12];
            var cy = w.X*m[1] + w.Y*m[5] + w.Z*m[9] + m[13];
            var sx = (cx/cw/2f + 0.5f) * W;
            var sy = (0.5f - cy/cw/2f) * H;
            if (sx < 0 || sx > W || sy < 0 || sy > H) continue;

            if (it.ShowName)
            {
                // UNIDENTIFIED unique: two stacked lines — resolved NAME over VALUE — on a backing panel
                // (the game hides the unID name, so we reveal it). Border when high-value.
                var text = $"{it.Name}\n{it.Value}";
                var halfW = MathF.Max(48f, 4.5f * MathF.Max(it.Name.Length, it.Value.Length + 3));
                const float halfH = 19f;
                var panel = new Vortice.RawRectF(sx - halfW, sy - halfH, sx + halfW, sy + halfH);
                rt.FillRectangle(panel, _bPanel!);
                if (it.Highlight) { _bStyle!.Color = ColItemHi; rt.DrawRectangle(panel, _bStyle, 2.5f); }
                _bStyle!.Color = it.Highlight ? ColItemHi : ColItemText;
                rt.DrawText(text, _tf!, new Rect(sx - halfW + 4f, sy - halfH + 2f, sx + halfW - 2f, sy + halfH - 1f),
                    _bStyle, DrawTextOptions.Clip);
            }
            else
            {
                // Identified uniques + runes/essences/currency/…: VALUE-only compact chip (the game already
                // shows the item's name on its loot tag). Border when high-value.
                var halfW = MathF.Max(26f, 4.5f * (it.Value.Length + 1));
                const float halfH = 11f;
                var panel = new Vortice.RawRectF(sx - halfW, sy - halfH, sx + halfW, sy + halfH);
                rt.FillRectangle(panel, _bPanel!);
                if (it.Highlight) { _bStyle!.Color = ColItemHi; rt.DrawRectangle(panel, _bStyle, 2f); }
                _bStyle!.Color = it.Highlight ? ColItemHi : ColItemText;
                rt.DrawText(it.Value, _tf!, new Rect(sx - halfW + 3f, sy - halfH + 1f, sx + halfW - 2f, sy + halfH),
                    _bStyle, DrawTextOptions.Clip);
            }
        }
    }

    private static readonly Color4 ColItemHi   = new(1.00f, 0.80f, 0.20f, 1.0f);  // gold — above-threshold name + border
    private static readonly Color4 ColItemText = new(0.92f, 0.92f, 0.92f, 1.0f);  // off-white — below-threshold label

    /// <summary>Rune-crafting reward prices: a small value box just outside the right edge of each visible
    /// reward row in the "Runeshape Combinations" panel. Rects are screen-space (already scaled in
    /// Poe2Runeforge); text + tier color are precomputed in RadarApp. Screen-space, so no world projection.</summary>
    private void DrawRuneforge(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (ctx.RuneLabels is not { Count: > 0 } labels) return;
        const float gap = 8f, boxH = 22f;
        foreach (var r in labels)
        {
            var boxW = Math.Max(96f, r.Text.Length * 7.5f + 10f);   // widen for the longer "… trade" chips
            var lx = r.X + r.W + gap;             // just past the row's right edge
            var cy = r.Y + r.H * 0.5f;            // vertically centered on the row
            var box = new Vortice.RawRectF(lx, cy - boxH * 0.5f, lx + boxW, cy + boxH * 0.5f);
            rt.FillRectangle(box, _bPanel!);
            _bStyle!.Color = ColorFromU(r.Color);
            rt.DrawText(r.Text, _tf!, new Rect(lx + 5f, cy - boxH * 0.5f + 2f, lx + boxW - 2f, cy + boxH * 0.5f - 1f),
                _bStyle, DrawTextOptions.Clip);
        }
    }

    /// <summary>Ritual tribute-shop reward values: a value chip centered on the bottom edge of each reward
    /// tile in the open shop. Rects are screen-space (already scaled in Poe2Live.ReadRitualRewards); text +
    /// tier color are precomputed in RadarApp. High-value rewards get a gold border. No world projection.</summary>
    private void DrawRitualRewards(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (ctx.RitualRewards is not { Count: > 0 } labels) return;
        const float boxH = 20f;
        foreach (var r in labels)
        {
            var boxW = MathF.Max(44f, 7.5f * (r.Text.Length + 1));
            var cx = r.X + r.W * 0.5f;
            var top = r.Y + r.H - boxH;            // sit on the tile's bottom edge
            var box = new Vortice.RawRectF(cx - boxW * 0.5f, top, cx + boxW * 0.5f, top + boxH);
            rt.FillRectangle(box, _bPanel!);
            if (r.Highlight) { _bStyle!.Color = ColItemHi; rt.DrawRectangle(box, _bStyle, 2f); }
            _bStyle!.Color = ColorFromU(r.Color);
            rt.DrawText(r.Text, _tf!, new Rect(box.Left + 3f, top + 1f, box.Right - 2f, top + boxH - 1f),
                _bStyle, DrawTextOptions.Clip);
        }
    }

    /// <summary>Value chips drawn ON the game's own loot tags. Each rect is the tag's LIVE screen rect
    /// (from Poe2Live.TryUiElementRect, re-read per frame in RadarApp) — game-computed, so the chip tracks
    /// the tag exactly with no world projection and no jitter. Covers items the game already names (currency,
    /// runes, essences, fragments, identified uniques); unidentified uniques use the world-projected reveal
    /// in DrawItemLabels. High-value matches get a gold border (same palette as the item labels).</summary>
    private void DrawLootTags(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (ctx.LootTags is not { Count: > 0 } labels) return;
        const float gap = 6f, boxH = 18f;
        foreach (var t in labels)
        {
            var lx = t.X + t.W + gap;             // just past the tag's right edge
            var cy = t.Y + t.H * 0.5f;            // vertically centered on the tag
            var boxW = MathF.Max(40f, 7.5f * (t.Value.Length + 1));
            var box = new Vortice.RawRectF(lx, cy - boxH * 0.5f, lx + boxW, cy + boxH * 0.5f);
            rt.FillRectangle(box, _bPanel!);
            if (t.Highlight) { _bStyle!.Color = ColItemHi; rt.DrawRectangle(box, _bStyle, 2f); }
            _bStyle!.Color = t.Highlight ? ColItemHi : ColItemText;
            rt.DrawText(t.Value, _tf!, new Rect(lx + 4f, cy - boxH * 0.5f + 1f, lx + boxW - 2f, cy + boxH * 0.5f - 1f),
                _bStyle, DrawTextOptions.Clip);
        }
    }

    /// <summary>Price bar for the item under the cursor: a single-line styled bar aligned to the game
    /// tooltip's content box (same left + width), drawn just below the tooltip. If the tooltip sits near the
    /// bottom of the screen the bar snaps to just ABOVE its top edge instead. Border/emphasis when highlighted.</summary>
    private void DrawHoverPrice(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (ctx.HoverPrice is not { } hp) return;
        const float rowH = 17f, gap = 3f, pad = 7f, charW = 7.3f;  // charW ≈ Consolas 12px advance
        var twoRow = !string.IsNullOrEmpty(hp.Sub);
        var chipH = (twoRow ? 2f * rowH : rowH) + 6f;
        // Chip width fits the longer line (monospace ⇒ width ≈ char count); wide enough for all the text.
        var maxLen = Math.Max(hp.Text.Length, hp.Sub.Length);
        var w = MathF.Max(56f, maxLen * charW + 2f * pad);

        // Anchor to the item icon: centre the chip on the slot, just below it; flip above if no room below,
        // and clamp inside the screen so it never runs off an edge.
        var x = hp.X + hp.W * 0.5f - w * 0.5f;
        x = Math.Clamp(x, 2f, ctx.WindowWidth - w - 2f);
        var y = hp.Y + hp.H + gap;
        if (y + chipH > ctx.WindowHeight - 2f) y = hp.Y - chipH - gap;
        if (y < 2f) y = 2f;

        var box = new Vortice.RawRectF(x, y, x + w, y + chipH);
        rt.FillRectangle(box, _bPanel!);
        _bStyle!.Color = hp.Highlight ? ColItemHi : ColItemText;
        rt.DrawRectangle(box, _bStyle, hp.Highlight ? 2f : 1f);
        // Row 1: stack total (emphasis colour). Row 2 (stacks only): per-unit, in dimmer white.
        rt.DrawText(hp.Text, _tf!, new Rect(x + pad, y + 3f, x + w - pad, y + rowH + 3f), _bStyle, DrawTextOptions.Clip);
        if (twoRow)
            rt.DrawText(hp.Sub, _tf!, new Rect(x + pad, y + rowH + 3f, x + w - pad, y + chipH - 2f), _bText!, DrawTextOptions.Clip);
    }

    /// <summary>Brief centred notice near the top of the screen (e.g. "Price unit: Divine" after the unit
    /// hotkey). RadarApp passes it only for ~1.6 s after the event.</summary>
    private void DrawToast(ID2D1RenderTarget rt, RenderContext ctx, string text)
    {
        const float h = 24f, charW = 7.3f, pad = 12f;
        var w = text.Length * charW + 2f * pad;
        var x = ctx.WindowWidth * 0.5f - w * 0.5f;
        var y = ctx.WindowHeight * 0.12f;
        var box = new Vortice.RawRectF(x, y, x + w, y + h);
        rt.FillRectangle(box, _bPanel!);
        _bStyle!.Color = ColItemHi;
        rt.DrawRectangle(box, _bStyle, 1.5f);
        rt.DrawText(text, _tf!, new Rect(x + pad, y + 4f, w, h - 4f), _bStyle, DrawTextOptions.Clip);
    }

    /// <summary>Unpack a 0xAARRGGBB color (precomputed in RadarApp.BuildHpSpecs) to a Color4 — no string
    /// parse or allocation, runs per bar per frame.</summary>
    private static Color4 ColorFromU(uint u)
        => new(((u >> 16) & 0xFF) / 255f, ((u >> 8) & 0xFF) / 255f, (u & 0xFF) / 255f, ((u >> 24) & 0xFF) / 255f);

    /// <summary>Runeshape-monolith map markers: an identity-coloured ring, same colour as its Monoliths-panel entry (no hole count, no reward/value
    /// text — that lives only in the Monoliths panel). Drawn on the big map (grid → screen via the same
    /// projection as entity dots / landmarks). Augments the generic POI dot with the monolith's value.</summary>
    private void DrawMonoliths(ID2D1RenderTarget rt, RenderContext ctx, NumVec2 player, NumVec2 center, float scale)
    {
        if (ctx.Monoliths is not { Count: > 0 } monos) return;
        foreach (var m in monos)
        {
            var p = Project(new NumVec2(m.Grid.X, m.Grid.Y), player, center, scale);
            _bStyle!.Color = ColorFromU(m.IdentColor);
            rt.DrawEllipse(new Ellipse(p, 9f, 9f), _bStyle, 2.4f);          // identity-coloured ring (== its panel entry)
            // No reward/value label on the map: the user wants that only in the Monoliths panel (DrawMonolithPanel).
        }
    }

    /// <summary>Essence crystals: a ring around the imprisoned rare(s), a value-coloured ring on the crystal and a
    /// compact "Essence: A, B, C (≈X ex)" label to its right.</summary>
    private void DrawEssences(ID2D1RenderTarget rt, RenderContext ctx, NumVec2 player, NumVec2 center, float scale)
    {
        if (ctx.Essences is not { Count: > 0 } ess) return;
        foreach (var m in ess)
        {
            _bStyle!.Color = ColorFromU(m.Color);
            foreach (var rg in m.RareGrids)
            {
                var rp = Project(new NumVec2(rg.X, rg.Y), player, center, scale);
                rt.DrawEllipse(new Ellipse(rp, 8f, 8f), _bStyle, 2f);
            }
            var p = Project(new NumVec2(m.Grid.X, m.Grid.Y), player, center, scale);
            rt.DrawEllipse(new Ellipse(p, 11f, 11f), _bStyle, 1.6f);
            // No essence-list text: the user wants just the map marking (ring + rule icon). m.Label kept for API/debug.
        }
    }

    private static readonly Color4 ColExpPlan = new(0.30f, 0.85f, 1f, 0.95f);     // cyan — planned chain / next explosive
    private static readonly Color4 ColExpDup = new(1f, 0.30f, 0.30f, 1f);
    private static readonly Color4 ColExpOk = new(0.40f, 0.90f, 0.40f, 1f);       // ✔ green
    private static readonly Color4 ColExpAct = new(1f, 0.82f, 0.20f, 1f);         // ⚠ / ↻ yellow — needs action
    private static readonly Color4 ColExpIgnore = new(0.62f, 0.62f, 0.62f, 0.85f); // grey — not in the plan

    private static Color4 ExpChestColor(ExpeditionTargetKind k) => k switch
    {
        ExpeditionTargetKind.CurrencyRare => new Color4(1f, 0.82f, 0.15f, 1f),    // gold
        ExpeditionTargetKind.Unique => new Color4(1f, 0.50f, 0.10f, 1f),          // unique orange
        ExpeditionTargetKind.Runes => new Color4(0.75f, 0.50f, 1f, 1f),           // violet
        ExpeditionTargetKind.Maps => new Color4(0.55f, 0.95f, 0.55f, 1f),         // green
        ExpeditionTargetKind.Currency => new Color4(0.95f, 0.92f, 0.65f, 1f),     // pale gold
        _ => new Color4(0.80f, 0.80f, 0.80f, 1f),                                  // generic grey
    };

    private static Color4 ExpDecisionColor(ExpeditionDecision d) => d switch
    {
        ExpeditionDecision.Ok => ColExpOk,
        ExpeditionDecision.Change or ExpeditionDecision.Reroll => ColExpAct,
        _ => ColExpIgnore,
    };

    /// <summary>Grand Expedition plan on the LARGE map (the only map the overlay projects onto): the full layer — see
    /// <see cref="DrawExpeditionLayer"/>.</summary>
    private void DrawExpeditionPlan(ID2D1RenderTarget rt, RenderContext ctx, NumVec2 player, NumVec2 center, float scale)
    {
        if (ctx.ExpeditionPlan is not { Phase: not ExpeditionPhase.Detonated } ep) return;
        DrawExpeditionLayer(rt, ctx, ep, g => Project(g, player, center, scale), full: true);
    }

    /// <summary>Large map CLOSED: the minimal planner layer (faint route, next explosive + its blast circle, rare-currency
    /// chests) projected onto the ground through the camera matrix — same projection/height as <see cref="DrawPathsWorld"/>.</summary>
    private void DrawExpeditionGround(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (ctx.ExpeditionPlan is not { Phase: not ExpeditionPhase.Detonated, ShowOnGround: true } ep || ctx.CameraMatrix is not { } m) return;
        float W = ctx.WindowWidth, H = ctx.WindowHeight;
        var z = ctx.PlayerWorld?.Z ?? 0f;
        NumVec2? P(NumVec2 g)
        {
            float wx = g.X * GridConstants.GridToWorld, wy = g.Y * GridConstants.GridToWorld;
            var cw = wx * m[3] + wy * m[7] + z * m[11] + m[15];
            if (cw <= 0.0001f) return null;
            var cxp = wx * m[0] + wy * m[4] + z * m[8] + m[12];
            var cyp = wx * m[1] + wy * m[5] + z * m[9] + m[13];
            return new NumVec2((cxp / cw / 2f + 0.5f) * W, (0.5f - cyp / cw / 2f) * H);
        }
        DrawExpeditionLayer(rt, ctx, ep, P, full: false);
    }

    /// <summary>The planner layer, by phase. Both views: faint thin route line (chain start → every remaining planned
    /// explosive, no numbers/discs), the NEXT explosive highlighted (disc + ring + chain number) and blast circles on the
    /// next <see cref="ExpeditionPlanView.NextCircles"/> points, rare-currency chests as a gold diamond (filled = covered
    /// by the plan, outline = missed). <paramref name="full"/> (large map) adds: in Preparation the other chest types as
    /// small type-coloured dots (no text) and every remnant's one-line decision tag; in Placement remnants shrink to small
    /// decision-coloured dots. Full details under a tag only for the remnant nearest the player (within
    /// <see cref="ExpeditionPlanView.DetailMaxDist"/>) or for all while the hold key is down. Chests/steps already inside a
    /// placed blast are gone. Pure drawing (no planner work).</summary>
    private void DrawExpeditionLayer(ID2D1RenderTarget rt, RenderContext ctx, ExpeditionPlanView ep, Func<NumVec2, NumVec2?> P, bool full)
    {
        var b = _bStyle!;
        var prep = ep.Phase == ExpeditionPhase.Preparation;

        // chests
        if (ep.ShowChests)
            foreach (var c in ep.Chests)
            {
                if (c.State == 2) continue;                                   // already inside a placed blast
                var rare = c.Kind == ExpeditionTargetKind.CurrencyRare;
                if (!rare && !(full && prep)) continue;
                if (P(c.Grid) is not { } p) continue;
                var col = ExpChestColor(c.Kind);
                if (rare)
                {
                    b.Color = new Color4(0f, 0f, 0f, 0.7f);
                    DrawIcon(rt, "Diamond", p, 8f, b, filled: true);
                    b.Color = col;
                    DrawIcon(rt, "Diamond", p, 6.5f, b, filled: c.State == 1);
                }
                else
                {
                    b.Color = WithAlpha(col, c.State == 1 ? 0.95f : 0.45f);
                    rt.FillEllipse(new Ellipse(p, 2.6f, 2.6f), b);
                }
            }

        // blast circles on the next N planned explosives
        void Circle(NumVec2 g, Color4 c, float width)
        {
            b.Color = c;
            const int seg = 28;
            var prev = P(g + new NumVec2(ep.Radius, 0));
            for (var i = 1; i <= seg; i++)
            {
                var a = i * MathF.Tau / seg;
                var cur = P(g + new NumVec2(MathF.Cos(a) * ep.Radius, MathF.Sin(a) * ep.Radius));
                if (prev is { } pp && cur is { } cc) rt.DrawLine(pp, cc, b, width);
                prev = cur;
            }
        }
        var nCircles = Math.Min(ep.NextCircles, ep.Steps.Count);
        for (var i = nCircles - 1; i >= 0; i--)
            Circle(ep.Steps[i].Grid, WithAlpha(ColExpPlan, i == 0 ? (prep ? 0.35f : 0.6f) : 0.22f), i == 0 ? 1.4f : 1f);

        // faint route line
        b.Color = WithAlpha(ColExpPlan, prep ? 0.22f : 0.38f);
        var from = P(ep.Start);
        foreach (var s in ep.Steps)
        {
            var sp = P(s.Grid);
            if (from is { } f && sp is { } t) rt.DrawLine(f, t, b, 1.2f);
            from = sp;
        }

        // the next explosive
        if (ep.Steps.Count > 0 && P(ep.Steps[0].Grid) is { } np)
        {
            var a = prep ? 0.6f : 1f;
            b.Color = new Color4(0f, 0f, 0f, 0.7f * a);
            rt.FillEllipse(new Ellipse(np, 10.5f, 10.5f), b);
            b.Color = WithAlpha(ColExpPlan, a);
            rt.FillEllipse(new Ellipse(np, 8.5f, 8.5f), b);
            rt.DrawEllipse(new Ellipse(np, 13.5f, 13.5f), b, 2f);
            b.Color = new Color4(0f, 0f, 0f, 1f);
            var txt = ep.Steps[0].Number.ToString(CultureInfo.InvariantCulture);
            rt.DrawText(txt, _tfSmall!, new Rect(np.X - (txt.Length > 1 ? 6f : 3f), np.Y - 6.5f, np.X + 10f, np.Y + 7f), b, DrawTextOptions.Clip);
        }

        if (!full) return;

        // remnants: one-line decision tag (Preparation) / small dot (Placement); details for the nearest or while held
        ExpeditionRemnantView? nearest = null;
        var nd = ep.DetailMaxDist;
        foreach (var r in ep.Remnants)
        {
            var d = NumVec2.Distance(r.Grid, ctx.PlayerGrid);
            if (d <= nd) { nd = d; nearest = r; }
        }
        const float charW = 6.7f, lineH = 14f;
        foreach (var r in ep.Remnants)
        {
            if (P(r.Grid) is not { } p) continue;
            var col = r.Missed ? ColExpDup : ExpDecisionColor(r.Decision);   // red = high-value remnant off the route
            var details = ctx.ExpeditionDetail || ReferenceEquals(r, nearest);
            if (!prep && !details && !r.Missed)
            {
                b.Color = new Color4(0f, 0f, 0f, 0.65f);
                rt.FillEllipse(new Ellipse(p, 5.5f, 5.5f), b);
                b.Color = col;
                rt.FillEllipse(new Ellipse(p, 4f, 4f), b);
                continue;
            }
            b.Color = col;
            rt.DrawEllipse(new Ellipse(p, 9f, 9f), b, r.Missed ? 2.6f : r.Decision == ExpeditionDecision.Ignore ? 1.2f : 2f);

            var nLines = details ? r.Details.Count : 0;
            var maxLen = r.Tag.Length;
            if (details) foreach (var l in r.Details) maxLen = Math.Max(maxLen, l.Length);
            float x = p.X + 13f, y = p.Y - 8f;
            rt.FillRectangle(new Vortice.RawRectF(x - 3f, y - 1f, x + maxLen * charW + 4f, y + 16f + nLines * lineH + 1f), _bPanel!);
            rt.DrawText(r.Tag, _tf!, new Rect(x, y, x + 520f, y + 16f), b, DrawTextOptions.Clip);
            if (!details) continue;
            _bText!.Color = ColText;
            var ly = y + 16f;
            foreach (var l in r.Details)
            {
                var brush = l.Contains("!dup", StringComparison.Ordinal) ? b : _bText;
                if (ReferenceEquals(brush, b)) b.Color = ColExpDup;
                rt.DrawText(l, _tfSmall!, new Rect(x + 4f, ly, x + 520f, ly + lineH), brush, DrawTextOptions.Clip);
                ly += lineH;
            }
        }
    }

    /// <summary>Screen-space Grand Expedition panel (left side), compact by default: the top line (phase · explosives
    /// used/total · next chain number · rare-currency chests covered) and below it only the remnants needing action
    /// (⚠ choose / ↻ reroll, yellow) and, in red, any high-value remnant the plan misses ("⚠ fora da rota"). Clicking the header (or the "full list" feature) switches to the full list (range,
    /// chest legend + counts, every remnant with details) — also served on the dashboard. Hidden once detonated.</summary>
    private void DrawExpeditionPanel(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (ctx.ExpeditionPlan is not { ShowPanel: true, Phase: not ExpeditionPhase.Detonated } ep) return;
        const float pad = 6f, lineH = 15f, charW = 7.2f;
        var lines = ep.FullList ? ep.FullLines : ep.ActionLines;
        var head = (ep.FullList ? "v " : "> ") + ep.Header;
        var maxLen = head.Length;
        foreach (var l in lines) maxLen = Math.Max(maxLen, l.Length);
        var w = Math.Clamp(maxLen * charW + 2f * pad, 260f, ep.FullList ? 720f : 520f);
        float x = 10f, y = MathF.Round(ctx.WindowHeight * 0.28f);
        var h = pad * 2f + lineH * (1 + lines.Count);
        rt.FillRectangle(new Vortice.RawRectF(x, y, x + w, y + h), _bPanel!);
        var cy = y + pad;
        _bStyle!.Color = ColExpPlan;
        rt.DrawText(head, _tf!, new Rect(x + pad, cy, x + w - pad, cy + lineH), _bStyle, DrawTextOptions.Clip);
        _legendRowRects.Add((new Vortice.RawRectF(x, y, x + w, cy + lineH), "exp-full"));
        cy += lineH;
        foreach (var line in lines)
        {
            ID2D1SolidColorBrush brush = _bText!;
            Color4? c = line.Contains("!dup", StringComparison.Ordinal) || line.StartsWith(RadarApp.ExpMissedPrefix, StringComparison.Ordinal) ? ColExpDup
                : line.Contains('⚠') || line.Contains('↻') ? ColExpAct
                : line.Contains('✔') ? ColExpOk
                : line.StartsWith("– ", StringComparison.Ordinal) || line.StartsWith("baús fora", StringComparison.Ordinal) ? ColExpIgnore
                : line.StartsWith("baús no plano", StringComparison.Ordinal) ? ExpChestColor(ExpeditionTargetKind.CurrencyRare)
                : null;
            if (c is { } cc) { _bStyle.Color = cc; brush = _bStyle; }
            rt.DrawText(line, _tf!, new Rect(x + pad, cy, x + w - pad, cy + lineH), brush, DrawTextOptions.Clip);
            cy += lineH;
        }
    }

    /// <summary>The nearby-monolith reward panel: a screen-space list (top-right) of the area's monoliths
    /// sorted by best value, each with its anchor + N + top priced rewards. Draws even with the big map
    /// closed (the values are read area-wide off the persistent devices).</summary>
    private void DrawMonolithPanel(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (!ctx.ShowMonolithPanel || ctx.Monoliths is not { Count: > 0 } monos) return;
        const float w = 248f, pad = 6f, lineH = 15f, headH = 17f, titleH = 18f;
        float x = ctx.WindowWidth - w - 10f, y = 90f;

        // Title bar doubles as a click target ("> "/"v " caret like the nav menu) — clicking it toggles
        // the collapsed state (persisted by RadarApp). Registered after DrawNavMenu's rect clear, so it
        // survives and is hit-tested for both clicks and the click-through gate.
        var collapsed = ctx.MonolithPanelCollapsed;
        var caret = collapsed ? "> " : "v ";

        if (collapsed)
        {
            // Collapsed: just the clickable header bar, keeping the count visible for quick reference.
            float ch = pad * 2f + titleH;
            rt.FillRectangle(new Vortice.RawRectF(x, y, x + w, y + ch), _bPanel!);
            rt.DrawText($"{caret}Monoliths ({monos.Count})", _tf!, new Rect(x + pad, y + pad, x + w - pad, y + pad + titleH), _bText!, DrawTextOptions.Clip);
            _legendRowRects.Add((new Vortice.RawRectF(x, y, x + w, y + ch), "mono-collapse"));
            return;
        }

        var list = monos.OrderByDescending(m => m.BestEx).Take(RadarApp.MonoPanelMax).ToList();

        float h = pad * 2f + titleH;
        foreach (var m in list)
        {
            var rows = 0; foreach (var r in m.Rewards) if ((r.Ex > 0 || r.Pending) && rows < 3) rows++;
            h += headH + lineH * rows;
        }
        rt.FillRectangle(new Vortice.RawRectF(x, y, x + w, y + h), _bPanel!);

        float cy = y + pad;
        rt.DrawText($"{caret}Monoliths ({monos.Count})", _tf!, new Rect(x + pad, cy, x + w - pad, cy + titleH), _bText!, DrawTextOptions.Clip);
        _legendRowRects.Add((new Vortice.RawRectF(x, cy, x + w, cy + titleH), "mono-collapse"));
        cy += titleH;
        foreach (var m in list)
        {
            _bStyle!.Color = ColorFromU(m.IdentColor);
            rt.DrawEllipse(new Ellipse(new NumVec2(x + pad + 5f, cy + headH * 0.5f), 5f, 5f), _bStyle, 2.2f); // same ring as on the map
            var hdr = m.BestEx > 0 ? $"{m.BestEx:F0}ex · {m.AnchorName} {m.Holes}h" : $"{m.AnchorName} {m.Holes}h";
            rt.DrawText(hdr, _tf!, new Rect(x + pad + 14f, cy, x + w - pad, cy + headH), _bStyle, DrawTextOptions.Clip);
            cy += headH;
            var shown = 0;
            foreach (var r in m.Rewards)
            {
                if ((r.Ex <= 0 && !r.Pending) || shown >= 3) continue;
                var row = r.Ex > 0 ? $"  {r.Ex,4:F0}  {r.Name}" + (r.Trade ? " (trade)" : "") : $"     …  {r.Name} (trade)";
                rt.DrawText(row, _tf!, new Rect(x + pad, cy, x + w - pad, cy + lineH), _bText!, DrawTextOptions.Clip);
                cy += lineH; shown++;
            }
        }
    }

    private static readonly Color4 ColExchangeRec = ColorFromU(0xFF66E066u);   // green — best ratio (top of book)
    private static readonly Color4 ColExchangeVol = ColorFromU(0xFFE6C84Du);   // amber — deepest tier (most volume)
    private static readonly Color4 ColExchangeDim = ColorFromU(0xFF9A9488u);   // warm grey — labels/secondary
    private static readonly Color4 ColExchangeFill = ColorFromU(0xFF8FE3FFu);  // cyan — the hero (your fill result)
    private static readonly Color4 ColExchangeGold = ColorFromU(0xFFC8A24Du);  // Kalguur gold — title accent rule
    private static readonly Color4 ColExchangeBar = ColorFromU(0xFF6E5A30u);   // muted bronze — depth bars

    /// <summary>The Currency Exchange "Sell Guide": a TOP-RIGHT panel (only while the exchange is open) that
    /// answers "what ratio do I list at to get the best return for what I'm selling?". The WANTED side is the
    /// RECEIVE ladder (your counterparties — what you get per unit sold); rows are best-ratio-first, shown as
    /// "list ≥ {ratio} → move up to {cumulative}". The best ratio (thin top — only a little fills there) is
    /// green; the deepest single tier (best ratio you can actually move size at) is amber. A one-line note
    /// shows the competition (other sellers, the OFFERED side's best). Screen-space; mirrors DrawRuneforge's
    /// brush/text reuse. NOTE: volume units (raw ListedCount vs ×Give/Get) pending in-game validation.</summary>
    private void DrawCurrencyExchange(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (!ctx.ExchangeOpen) return;
        // OFFERED = orders giving your have-item for your want-item = your actual SELL ladder (the ≤market
        // rows the game shows). WANTED = the opposite (buy) side. Both already in SELL units (RadarApp).
        var sell = ctx.ExchangeOffered ?? (IReadOnlyList<ExchangeRow>)Array.Empty<ExchangeRow>();
        var buy = ctx.ExchangeWanted ?? (IReadOnlyList<ExchangeRow>)Array.Empty<ExchangeRow>();
        if (sell.Count == 0) return;

        const float pad = 10f, rowH = 16f, titleH = 17f, subH = 14f, heroH = 18f, headH = 14f, sepH = 6f;
        const float w = 320f, tabW = 122f, tabH = 22f;
        // Pin to the exchange window: the card/tab sits just LEFT of the panel, top-aligned (fall back to the
        // top-right corner when the panel screen rect isn't available).
        bool pinned = ctx.ExchangePanelX > 1f;
        float anchorY = pinned ? ctx.ExchangePanelY : 10f;

        // Collapsed → a small "expand" tab; clicking it reopens (action "exchange-collapse").
        if (ctx.ExchangeCollapsed)
        {
            float tx = pinned ? Math.Max(4f, ctx.ExchangePanelX - tabW - 8f) : ctx.WindowWidth - tabW - 10f;
            var tab = new Vortice.RawRectF(tx, anchorY, tx + tabW, anchorY + tabH);
            rt.FillRectangle(tab, _bPanel!);
            _bStyle!.Color = ColExchangeGold;
            rt.FillRectangle(new Vortice.RawRectF(tx, anchorY + tabH - 2f, tx + tabW, anchorY + tabH), _bStyle);  // gold underline
            _bStyle.Color = ColExchangeFill;
            rt.DrawText("+ Sell Guide", _tf!, new Rect(tx + 7f, anchorY + 2f, tx + tabW - 4f, anchorY + tabH), _bStyle, DrawTextOptions.Clip);
            _legendRowRects.Add((tab, "exchange-collapse"));
            return;
        }

        const int maxRows = 6;
        var rowsShown = Math.Min(maxRows, sell.Count);
        var hasFill = ctx.ExchangeHaveQty > 0 && !string.IsNullOrEmpty(ctx.ExchangeFillNote);
        var top = sell[0];
        // The deepest tier (max marginal volume) gets the amber bar; scale all bars to the largest tier.
        var deepIdx = 0; long maxStock = 1;
        for (var i = 0; i < rowsShown; i++) if (sell[i].Stock > maxStock) { maxStock = sell[i].Stock; deepIdx = i; }

        float h = pad * 2f + titleH + subH + (hasFill ? heroH + sepH : 0f) + sepH + headH + rowH * rowsShown;
        float x = pinned ? Math.Max(4f, ctx.ExchangePanelX - w - 8f) : ctx.WindowWidth - w - 10f;
        float y = anchorY;
        rt.FillRectangle(new Vortice.RawRectF(x, y, x + w, y + h), _bPanel!);
        float lx = x + pad, rx = x + w - pad, cy = y + pad;

        // X close button (collapses to the tab), top-right of the card.
        float bx = x + w - 17f;
        _bStyle!.Color = ColExchangeDim;
        rt.DrawText("X", _tf!, new Rect(bx, y + 2f, x + w, y + 18f), _bStyle, DrawTextOptions.Clip);
        _legendRowRects.Add((new Vortice.RawRectF(bx - 3f, y + 2f, x + w, y + 19f), "exchange-collapse"));

        // Title + Kalguur-gold accent rule (the signature PoE touch); leave room for the X.
        rt.DrawText("Currency Exchange", _tf!, new Rect(lx, cy, bx - 4f, cy + titleH), _bText!, DrawTextOptions.Clip);
        cy += titleH;
        _bStyle.Color = ColExchangeGold;
        rt.FillRectangle(new Vortice.RawRectF(lx, cy + 1f, rx, cy + 2.5f), _bStyle);
        cy += 4f;

        // Subtitle: best sell/buy ratios + spread, at a glance (warm grey).
        _bStyle.Color = ColExchangeDim;
        string sub;
        if (buy.Count > 0 && buy[0].Ratio > 0 && top.Ratio > 0)
        {
            var spreadPct = Math.Abs(top.Ratio - buy[0].Ratio) / Math.Min(top.Ratio, buy[0].Ratio) * 100.0;
            sub = $"buy @ {top.Ratio:0.##}:1  ·  bid {buy[0].Ratio:0.##}:1  ·  spread {spreadPct:0.#}%";
        }
        else sub = $"buy @ {top.Ratio:0.##}:1";
        rt.DrawText(sub, _tf!, new Rect(lx, cy, rx, cy + subH), _bStyle, DrawTextOptions.Clip);
        cy += subH;

        // Hero — the recommended sale ratio for the user's quantity (cyan, the one bold element).
        if (hasFill)
        {
            cy += sepH;
            _bStyle.Color = ColExchangeFill;
            rt.DrawText(ctx.ExchangeFillNote!, _tf!, new Rect(lx, cy, rx, cy + heroH), _bStyle, DrawTextOptions.Clip);
            cy += heroH;
        }

        // Depth ladder header + bars (the signature). ratio | bar∝volume | cumulative.
        cy += sepH;
        _bStyle.Color = ColExchangeDim;
        rt.DrawText("rate", _tf!, new Rect(lx, cy, lx + 52f, cy + headH), _bStyle, DrawTextOptions.Clip);
        rt.DrawText("depth →", _tf!, new Rect(rx - 96f, cy, rx, cy + headH), _bStyle, DrawTextOptions.Clip);
        cy += headH;

        const float ratioW = 52f, cumW = 52f, barGap = 6f;
        float barX = lx + ratioW + barGap, barMaxW = rx - cumW - barGap - barX;
        for (var i = 0; i < rowsShown; i++)
        {
            var r = sell[i];
            var rowCol = i == 0 ? ColExchangeRec : i == deepIdx ? ColExchangeVol : ColText;
            // bar ∝ this tier's marginal volume; best=green, deepest=amber, else bronze.
            var bw = Math.Max(2f, (float)r.Stock / maxStock * barMaxW);
            _bStyle.Color = i == 0 ? ColExchangeRec : i == deepIdx ? ColExchangeVol : ColExchangeBar;
            rt.FillRectangle(new Vortice.RawRectF(barX, cy + 2f, barX + bw, cy + rowH - 2f), _bStyle);
            _bStyle.Color = rowCol;
            rt.DrawText($"{r.Ratio:0.##}:1", _tf!, new Rect(lx, cy, lx + ratioW, cy + rowH), _bStyle, DrawTextOptions.Clip);
            rt.DrawText(r.CumStock.ToString("N0"), _tf!, new Rect(rx - cumW, cy, rx, cy + rowH), _bStyle, DrawTextOptions.Clip);
            cy += rowH;
        }
    }

    /// <summary>
    /// Draw-only guidance routes rendered on the WORLD GROUND, shown when the big map is CLOSED.
    /// Each selected target's smoothed grid waypoints are converted to world space
    /// (grid × <see cref="GridConstants.GridToWorld"/>, at the player's world-Z plane) and projected
    /// via the camera WorldToScreen matrix — the same projection used for nameplates. Lines connect
    /// consecutive waypoints; a marker dot sits on each. Z is approximated by the player's height, so
    /// the line sits at the player's feet plane (it can float/sink on steep slopes — height TBD).
    /// </summary>
    private void DrawPathsWorld(ID2D1RenderTarget rt, RenderContext ctx)
    {
        if (!ctx.ShowNavPaths || ctx.CameraMatrix is not { } m || ctx.SelectedPaths.Count == 0) return;
        float W = ctx.WindowWidth, H = ctx.WindowHeight;

        // Ground plane height = the LIVE player feet Z (read this frame, not from the world-rate entity
        // list — the local player is filtered out of that). Paths sit at the player's feet.
        var z = ctx.PlayerWorld?.Z ?? 0f;

        // Project a ground-plane world point to screen; null when it's behind the camera.
        NumVec2? Proj(float wx, float wy)
        {
            var cw = wx * m[3] + wy * m[7] + z * m[11] + m[15];
            if (cw <= 0.0001f) return null;
            var cxp = wx * m[0] + wy * m[4] + z * m[8] + m[12];
            var cyp = wx * m[1] + wy * m[5] + z * m[9] + m[13];
            return new NumVec2((cxp / cw / 2f + 0.5f) * W, (0.5f - cyp / cw / 2f) * H);
        }

        // The line head is pinned to the player's LIVE world position every frame, so the first segment is
        // always (you → next waypoint) and tracks you smoothly between world-rate path updates.
        NumVec2? anchor = ctx.PlayerWorld is { } pw ? Proj(pw.X, pw.Y) : null;

        foreach (var path in ctx.SelectedPaths)
        {
            if (path.Points.Count == 0) continue;
            _bPath!.Color = PathColor(path.ColorSlot);

            NumVec2? prev = anchor;
            foreach (var (gx, gy) in path.Points)
            {
                float wx = gx * GridConstants.GridToWorld, wy = gy * GridConstants.GridToWorld;
                if (Proj(wx, wy) is not { } p) { prev = null; continue; } // waypoint behind camera — break the line
                if (prev is { } pr) rt.DrawLine(pr, p, _bPath, 3f);
                rt.FillEllipse(new Ellipse(p, 4f, 4f), _bPath);
                prev = p;
            }
        }
    }

    /// <summary>
    /// The unit-space (≈[-1,1], centered) path geometry for a named library icon, built once and cached.
    /// Each library path's <c>d</c> is parsed (<see cref="SvgPath"/>) and normalized from its viewBox into
    /// the unit space the old hardcoded geometries used, so <see cref="DrawIcon"/> can stamp it with the
    /// same scale+translate transform. Unknown/unparseable names fall back to "Circle".
    /// </summary>
    private ID2D1PathGeometry? GetGeometry(string? name)
    {
        name ??= "Circle";
        if (_geoCache.TryGetValue(name, out var cached)) return cached;

        var built = BuildGeometry(name);
        if (built is null && !name.Equals("Circle", StringComparison.OrdinalIgnoreCase))
            built = GetGeometry("Circle"); // shared fallback instance (deduped on Dispose)
        _geoCache[name] = built;
        return built;
    }

    private ID2D1PathGeometry? BuildGeometry(string name)
    {
        if (!IconLibrary.Map.TryGetValue(name, out var def)) return null;

        // viewBox → unit space: center on the viewBox, uniform-scale so the larger half-extent maps to 1
        // (aspect-preserving; a square 0 0 24 24 box puts an edge point at ±1, matching the old shapes).
        float cx = def.VbX + def.VbW / 2f, cy = def.VbY + def.VbH / 2f;
        float scale = 2f / MathF.Max(def.VbW, def.VbH);
        NumVec2 N(NumVec2 p) => new((p.X - cx) * scale, (p.Y - cy) * scale);

        var factory = (ID2D1Factory)_window.RenderTarget.Factory;
        var geo = factory.CreatePathGeometry();
        bool any = false;
        using (var sink = geo.Open())
        {
            foreach (var d in def.Paths)
                foreach (var fig in SvgPath.Parse(d))
                {
                    sink.BeginFigure(N(fig.Start), FigureBegin.Filled);
                    foreach (var seg in fig.Segs)
                    {
                        switch (seg.Kind)
                        {
                            case SvgPath.SegKind.Line: sink.AddLine(N(seg.End)); break;
                            case SvgPath.SegKind.Cubic: sink.AddBezier(new BezierSegment { Point1 = N(seg.C1), Point2 = N(seg.C2), Point3 = N(seg.End) }); break;
                            case SvgPath.SegKind.Quad: sink.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = N(seg.C1), Point2 = N(seg.End) }); break;
                        }
                    }
                    sink.EndFigure(fig.Closed ? FigureEnd.Closed : FigureEnd.Open);
                    any = true;
                }
            sink.Close();
        }
        if (any) return geo;
        geo.Dispose();
        return null;
    }

    /// <summary>Draw a named library icon at screen point p with radius r, by stamping its cached unit
    /// geometry via a per-call scale+translate transform.</summary>
    private void DrawIcon(ID2D1RenderTarget rt, string shape, NumVec2 p, float r, ID2D1SolidColorBrush brush, bool filled)
    {
        var geo = GetGeometry(shape);
        if (geo is null) return;
        var prev = rt.Transform;
        rt.Transform = new Matrix3x2(r, 0f, 0f, r, p.X, p.Y);
        if (filled) rt.FillGeometry(geo, brush); else rt.DrawGeometry(geo, brush, 1.5f / r);
        rt.Transform = prev;
    }

    /// <summary>Parse a <c>#RRGGBB</c> color + 0..1 opacity into a Color4 (falls back to opaque white).</summary>
    private static Color4 ParseColor(string hex, float opacity)
    {
        var a = Math.Clamp(opacity, 0f, 1f);
        if (hex is { Length: >= 7 } && hex[0] == '#'
            && byte.TryParse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r)
            && byte.TryParse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g)
            && byte.TryParse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            return new Color4(r / 255f, g / 255f, b / 255f, a);
        return new Color4(1f, 1f, 1f, a);
    }

    /// <summary>Clamp a 0..1 channel to a 0..255 byte (rounded).</summary>
    private static byte ToByte(float f) => (byte)Math.Clamp((int)MathF.Round(f * 255f), 0, 255);

    private void DrawMap(ID2D1RenderTarget rt, RenderContext ctx)
    {
        // MapCenter = window center + DefaultShift(0,-20) + Shift + manual offset.
        var center = new NumVec2(
            ctx.WindowWidth  * 0.5f + ctx.Map.ShiftX + ctx.OffsetX,
            ctx.WindowHeight * 0.5f + ctx.Map.ShiftY - 20f + ctx.OffsetY);
        var scale = ctx.Map.Zoom * (ctx.WindowHeight / 677f) * ctx.ScaleMul;
        var player = ctx.PlayerGrid;

        // Terrain bitmap, projected via the same affine grid→screen transform.
        if (ctx.ShowTerrain && ctx.Terrain is { } t)
        {
            _terrain ??= new TerrainBitmap(rt);
            var ci = ParseColor(ctx.TerrainStyle.InteriorColor, ctx.TerrainStyle.InteriorOpacity);
            var ce = ParseColor(ctx.TerrainStyle.EdgeColor, ctx.TerrainStyle.EdgeOpacity);
            var terrainStyle = new TerrainBitmap.TerrainStyle(
                ToByte(ci.B), ToByte(ci.G), ToByte(ci.R), ToByte(ci.A),
                ToByte(ce.B), ToByte(ce.G), ToByte(ce.R), ToByte(ce.A));
            _terrain.EnsureBuiltRaw(t.Walkable, t.Width, t.Height, ctx.AreaHash, inTransition: false, terrainStyle);
            if (_terrain.Bitmap is { } bmp)
            {
                var p00 = Project(new NumVec2(0, 0), player, center, scale);
                var p10 = Project(new NumVec2(t.Width, 0), player, center, scale);
                var p01 = Project(new NumVec2(0, t.Height), player, center, scale);
                var ex = (p10 - p00) / t.Width;
                var ey = (p01 - p00) / t.Height;
                var prev = rt.Transform;
                rt.Transform = new Matrix3x2(ex.X, ex.Y, ey.X, ey.Y, p00.X, p00.Y);
                rt.DrawBitmap(bmp, 1f, BitmapInterpolationMode.Linear, new Rect(0, 0, t.Width, t.Height));
                rt.Transform = prev;
            }
        }

        // Remembered rares/uniques (out of network range): drawn FIRST (under live markers) as a dimmed fill +
        // outline in the same shape/colour the live marker would use. Same rule decision as live (Hide wins;
        // no rule -> needs MarkRareUnique and uses the Monster Rare/Unique style); uniques keep a thin ring.
        if (ctx.ShowMonsters && ctx.RememberedRares is { Count: > 0 } remembered)
        {
            foreach (var e in remembered)
            {
                if (ctx.HideJunk && JunkFilter.IsJunk(e.Metadata)) continue;
                var rule = ctx.Resolve?.Invoke(e);
                if (rule is { Hide: true }) continue;
                if (rule is null && !ctx.MarkRareUnique) continue;
                var isUnique = e.Rarity == Poe2Live.Rarity.Unique;
                var st = isUnique ? ctx.Styles.MonsterUnique : ctx.Styles.MonsterRare;
                var shape = rule?.Shape ?? st.Shape;
                var color = rule?.Color ?? st.Color;
                var size = rule?.Size ?? st.Size;
                var p = Project(new NumVec2(e.Grid.X, e.Grid.Y), player, center, scale);
                _bStyle!.Color = ParseColor(color, 0.25f);
                DrawIcon(rt, shape, p, size, _bStyle, filled: true);
                _bStyle.Color = ParseColor(color, 0.85f);
                DrawIcon(rt, shape, p, size, _bStyle, filled: false);
                if (isUnique)
                {
                    _bStyle.Color = ParseColor(st.Color, 0.6f);
                    rt.DrawEllipse(new Ellipse(p, size + 3.5f, size + 3.5f), _bStyle, 1.2f);
                }
                if (rule is { Label.Length: > 0 })
                {
                    _bStyle.Color = ParseColor(rule.Color, 0.55f);
                    rt.DrawText(rule.Label, _tf!, new Rect(p.X + 7, p.Y - 7, p.X + 240, p.Y + 9), _bStyle, DrawTextOptions.Clip);
                }
            }
        }

        // Entity dots, decided by the UNIFIED display ruleset (single source of truth). Resolve picks
        // the first enabled rule that matches the entity (top-down, explicit precedence); null or a
        // Hide rule → not drawn; otherwise draw the rule's shape/color/size + optional label. (Junk is
        // still a pre-filter in Phase 1; the API serves every entity regardless for troubleshooting.)
        foreach (var e in ctx.Entities)
        {
            if (e.Category == Poe2Live.EntityCategory.Monster && (!e.IsAlive || !ctx.ShowMonsters)) continue;
            if (ctx.HideJunk && JunkFilter.IsJunk(e.Metadata)) continue;

            var rule = ctx.Resolve?.Invoke(e);
            if (rule is { Hide: true }) continue;
            // AlwaysMarkRareUnique: alive hostile rares/uniques stay marked even when no enabled rule draws them.
            var rareMark = ctx.MarkRareUnique && Web.DisplayRules.IsRareOrUniqueMonster(e);
            if (rule is null && !rareMark) continue;

            var p = Project(new NumVec2(e.Grid.X, e.Grid.Y), player, center, scale);
            var isUnique = e.Rarity == Poe2Live.Rarity.Unique;
            if (rule is null)
            {
                // Fallback: the Monster·Rare / Monster·Unique icon style (its Enabled flag ignored — "always").
                var st = isUnique ? ctx.Styles.MonsterUnique : ctx.Styles.MonsterRare;
                _bStyle!.Color = ParseColor(st.Color, Math.Max(st.Opacity, 0.85f));
                DrawIcon(rt, st.Shape, p, st.Size, _bStyle, filled: true);
            }
            else
            {
                _bStyle!.Color = ParseColor(rule.Color, rule.Opacity);
                DrawIcon(rt, rule.Shape, p, rule.Size, _bStyle, filled: true);
                if (!string.IsNullOrEmpty(rule.Label))
                    rt.DrawText(rule.Label, _tf!, new Rect(p.X + 7, p.Y - 7, p.X + 240, p.Y + 9), _bStyle, DrawTextOptions.Clip);
            }
            // Rarity ring: always on uniques (boss marker), and on rares restyled by a non-rarity rule (e.g. a
            // mechanic rule) so a rare never looks like a plain mob. Colour = the Monster·Rare/Unique style colour.
            if (rareMark && (isUnique || (rule != null && string.IsNullOrEmpty(rule.Rarity))))
            {
                var st = isUnique ? ctx.Styles.MonsterUnique : ctx.Styles.MonsterRare;
                var rad = (rule?.Size ?? st.Size) + 3f;
                _bStyle!.Color = new Color4(0f, 0f, 0f, 0.6f);
                rt.DrawEllipse(new Ellipse(p, rad, rad), _bStyle, 3.2f);
                _bStyle.Color = ParseColor(st.Color, 1f);
                rt.DrawEllipse(new Ellipse(p, rad, rad), _bStyle, 1.8f);
                if (isUnique) rt.DrawEllipse(new Ellipse(p, rad + 3.5f, rad + 3.5f), _bStyle, 1.4f);
            }
        }

        // Static tile landmarks (boss arena, treasure, …). Each is styled by its matching "Tile"
        // display rule (unified ruleset) when one applies — shape/color/size/label, or hidden; with no
        // matching tile rule it falls back to the default Landmark style. The layer draws when the
        // default style is enabled OR a tile resolver is wired (so tile rules work even if the default
        // landmark icon is turned off).
        var lmStyle = ctx.Styles.Landmark;
        if (lmStyle.Enabled || ctx.ResolveTile != null)
        {
            var defColor = ParseColor(lmStyle.Color, lmStyle.Opacity);
            foreach (var lm in ctx.Landmarks)
            {
                var tr = ctx.ResolveTile?.Invoke(lm.Path);
                if (tr is { Hide: true }) continue;                 // a tile rule hides this landmark
                if (tr is null && !lmStyle.Enabled) continue;       // no rule + default layer off → skip
                var shape = tr?.Shape ?? lmStyle.Shape;
                var color = tr != null ? ParseColor(tr.Color, tr.Opacity) : defColor;
                var size  = tr?.Size ?? lmStyle.Size;
                var p = Project(new NumVec2(lm.Center.X, lm.Center.Y), player, center, scale);
                _bStyle!.Color = color;
                DrawIcon(rt, shape, p, size, _bStyle, filled: true);
                // Rule label wins; else curated friendly label (if enabled); else the derived name.
                var label = tr?.Label is { Length: > 0 } rl ? rl
                          : (ctx.UseCuratedLandmarks && lm.CuratedName is { } c ? c : lm.Name);
                rt.DrawText(label, _tf!, new Rect(p.X + 7, p.Y - 7, p.X + 240, p.Y + 9), _bStyle, DrawTextOptions.Clip);
            }
        }

        // Draw-only guidance routes: one full smoothed A* polyline per selected landmark, each in its
        // own legend color (precomputed by RadarApp). Drawn whenever a target is selected (selecting =
        // intent to navigate); not gated on ShowPath.
        DrawPaths(rt, ctx, player, center, scale);

        // Runeshape monoliths: value-coloured ring + N badge + value/reward label.
        DrawMonoliths(rt, ctx, player, center, scale);
        DrawEssences(rt, ctx, player, center, scale);
        DrawExpeditionPlan(rt, ctx, player, center, scale);   // Grand Expedition explosive-chain plan

        // Player blip on top (toggleable — some prefer no self-marker).
        if (ctx.ShowPlayerBlip)
            rt.FillEllipse(new Ellipse(center, 5f, 5f), _bPlayer!);
    }

    /// <summary>
    /// Draw-only guidance routes. Each selected landmark gets its own smoothed walkable A* polyline
    /// (grid → screen), drawn in that landmark's legend color (<see cref="PathColor"/>). Routes are
    /// precomputed per-target by RadarApp; here we just project and stroke them.
    /// </summary>
    private void DrawPaths(ID2D1RenderTarget rt, RenderContext ctx, NumVec2 player, NumVec2 center, float scale)
    {
        if (!ctx.ShowNavPaths) return;
        foreach (var path in ctx.SelectedPaths)
        {
            if (path.Points.Count < 1) continue;
            _bPath!.Color = PathColor(path.ColorSlot);
            // Anchor the line head at the live player marker (center) so the route stays attached to the
            // player every frame, even between world-rate cursor updates / replans.
            NumVec2? prev = center;
            foreach (var (gx, gy) in path.Points)
            {
                var p = Project(new NumVec2(gx, gy), player, center, scale);
                if (prev is { } pr) rt.DrawLine(pr, p, _bPath, 2.4f);
                prev = p;
            }
        }
    }

    // ── Navigation-menu widget geometry (all in client/device pixels at 96 DPI). ──
    private const float NavPad = 6f, NavRowH = 18f, NavHeaderH = 22f, NavSwatch = 10f, NavPanelW = 230f;
    private const float NavMargin = 6f;                 // gap from the screen edge when pinned
    // ASCII corner buttons (Consolas lacks reliable ↖↗↙↘ glyphs, so we use these per spec).
    private static readonly (string Label, string Corner)[] NavCorners =
    {
        ("[TL]", "TopLeft"), ("[TR]", "TopRight"), ("[BL]", "BottomLeft"), ("[BR]", "BottomRight"),
    };

    /// <summary>
    /// The collapsible, corner-pinnable "POE2Radar" navigation menu. Always drawn (map open or not)
    /// while the overlay is Active + InGame; replaces the old status line AND the bottom-left legend.
    ///
    /// <para>COLLAPSED: a "POE2Radar" chip plus four corner buttons (<c>[TL] [TR] [BL] [BR]</c>).
    /// EXPANDED: the navigation targets (ctx.Legend) under the chip — a colored swatch + curated name
    /// per row; selected rows show a filled swatch in their route color + a highlight, unselected rows
    /// a dim outline swatch. No hotkey-hint line.</para>
    ///
    /// <para>Pinned via <see cref="RenderContext.NavMenuCorner"/>. The panel is anchored at the chosen
    /// corner and CLAMPED so the whole expanded dropdown stays on-screen: <c>*Right</c> right-aligns,
    /// <c>Bottom*</c> grows upward (chip pinned to the bottom edge, rows stacked above it). Every
    /// clickable rect is recorded into <see cref="LegendRowRects"/> with its Action string.</para>
    /// </summary>
    private void DrawNavMenu(ID2D1RenderTarget rt, RenderContext ctx)
    {
        _legendRowRects.Clear();

        var expanded = ctx.NavMenuExpanded;
        var rowCount = expanded ? ctx.Legend.Count : 0;
        var panelW   = NavPanelW;
        var panelH   = NavHeaderH + rowCount * NavRowH + NavPad * 2;

        // Anchor at the chosen corner, then clamp so the whole panel (incl. dropdown) is on-screen.
        var corner   = ctx.NavMenuCorner;
        var isRight  = corner is "TopRight" or "BottomRight";
        var isBottom = corner is "BottomLeft" or "BottomRight";

        var left = isRight ? ctx.WindowWidth - NavMargin - panelW : NavMargin;
        var top  = isBottom ? ctx.WindowHeight - NavMargin - panelH : NavMargin;
        // Clamp into the window in case it's narrower/shorter than the panel.
        left = Math.Clamp(left, NavMargin, Math.Max(NavMargin, ctx.WindowWidth  - NavMargin - panelW));
        top  = Math.Clamp(top,  NavMargin, Math.Max(NavMargin, ctx.WindowHeight - NavMargin - panelH));

        rt.FillRectangle(new Vortice.RawRectF(left, top, left + panelW, top + panelH), _bPanel!);

        // Header row: when pinned to a Bottom corner the dropdown grows UPWARD, so the chip sits at
        // the BOTTOM of the panel and rows stack above it; otherwise the chip is at the top.
        var headerY = isBottom && expanded ? top + panelH - NavPad - NavHeaderH : top + NavPad;

        // "POE2Radar" chip (click → toggle dropdown). Sized to its text so the corner buttons sit after it.
        const string chip = "POE2Radar";
        var chipW = chip.Length * 7.3f + 8f;
        var chipRect = new Vortice.RawRectF(left + NavPad, headerY, left + NavPad + chipW, headerY + NavHeaderH - 2f);
        rt.FillRectangle(chipRect, _bPanel!);
        rt.DrawRectangle(chipRect, _bPlayer!, 1f);
        rt.DrawText((expanded ? "v " : "> ") + chip, _tf!,
            new Rect(chipRect.Left + 4f, headerY + 2f, chipRect.Right, headerY + NavHeaderH), _bText!, DrawTextOptions.Clip);
        _legendRowRects.Add((chipRect, "menu-toggle"));

        // Four corner buttons after the chip. The one matching the current corner is highlighted.
        var bx = chipRect.Right + 6f;
        foreach (var (label, c) in NavCorners)
        {
            var bw = label.Length * 7.3f + 4f;
            var bRect = new Vortice.RawRectF(bx, headerY, bx + bw, headerY + NavHeaderH - 2f);
            var sel = c == corner;
            rt.DrawText(label, _tf!, new Rect(bRect.Left, headerY + 2f, bRect.Right + 6f, headerY + NavHeaderH),
                sel ? _bPlayer! : _bOther!, DrawTextOptions.Clip);
            _legendRowRects.Add((bRect, "corner:" + c));
            bx += bw + 4f;
        }

        if (!expanded) return;

        // Dropdown rows. For Bottom corners the chip is at the bottom, so rows fill from the panel top.
        var rowTop = isBottom ? top + NavPad : headerY + NavHeaderH;
        var y = rowTop;
        foreach (var row in ctx.Legend)
        {
            var rowRect = new Vortice.RawRectF(left, y, left + panelW, y + NavRowH);
            _legendRowRects.Add((rowRect, "target:" + row.Target.Id)); // click → TogglePathTarget(id)

            // Swatch: selected rows fill with their selection-order route color (matches DrawPaths);
            // unselected rows get just a dim outline so the click target is still visible.
            var swatchRect = new Vortice.RawRectF(left + NavPad, y + 3f, left + NavPad + NavSwatch, y + 3f + NavSwatch);
            if (row.IsSelected)
            {
                _bPath!.Color = PathColor(row.ColorSlot);
                rt.FillRectangle(swatchRect, _bPath);
            }
            else
            {
                _bPath!.Color = WithAlpha(_bOther!.Color, 0.45f);
                rt.DrawRectangle(swatchRect, _bPath, 1f);
            }

            // Selected rows get a "> " marker + the highlight color. Entity POIs get a "*" prefix so
            // they're distinguishable from tile landmarks at a glance. Name is already prettified/curated.
            var prefix = row.IsSelected ? "> " : (row.Target.IsEntity ? "* " : "  ");
            var text = prefix + row.Target.Name;
            var textBrush = row.IsSelected ? _bPlayer! : (row.Target.IsEntity ? _bLandmark! : _bText!);
            rt.DrawText(text, _tf!, new Rect(left + NavPad + NavSwatch + 5f, y, left + panelW - 4f, y + NavRowH), textBrush, DrawTextOptions.Clip);
            y += NavRowH;
        }
    }

    private static Color4 WithAlpha(Color4 c, float a) => new(c.R, c.G, c.B, a);

    private static NumVec2 Project(NumVec2 cell, NumVec2 player, NumVec2 center, float scale)
    {
        var d = cell - player;
        var md = MapProjection.GridDeltaToMapDelta(new GameVec2 { X = d.X, Y = d.Y }, scale);
        return new NumVec2(center.X + md.X, center.Y + md.Y);
    }

    public void Dispose()
    {
        _bPlayer?.Dispose(); _bOther?.Dispose(); _bText?.Dispose(); _bPanel?.Dispose(); _bLandmark?.Dispose(); _bRumour?.Dispose();
        _bPath?.Dispose(); _bStyle?.Dispose();
        foreach (var geo in _geoCache.Values.Where(g => g is not null).Distinct()) geo!.Dispose();
        _geoCache.Clear();
        _tf?.Dispose();
        _tfSmall?.Dispose();
        _terrain?.Dispose();
        _atlasIcons?.Dispose();
    }
}
