namespace POE2Radar.Core.Game;

/// <summary>
/// Atlas grid → canvas position (relPos). The 1.0 Atlas is a plane seen in PERSPECTIVE and relPos is already projected, so grid → relPos is a
/// homography (✓ live 2026-12-25: 3728 of 3873 nodes within 5%, 18 px median error on screen; a plain linear map fits only one patch of it).
/// Two things follow. A grid position the game has not loaded can still be placed. And a node BEHIND the camera (W &lt; 0, 847 of 3873 in that
/// read) has a relPos that points the wrong way: 822 were mirrored, the other 25 were not, so relPos is no use there and the grid is.
/// Fitted from the nodes in view on every rebuild, so there is no camera to find in memory and nothing to recalibrate after a patch.
/// </summary>
public sealed class AtlasPlane
{
    private readonly double[] _h;            // row-major 3x3, on the shifted grid, sign fixed so W > 0 in view
    private readonly double _gx, _gy;
    private AtlasPlane(double[] h, double gx, double gy) { _h = h; _gx = gx; _gy = gy; }

    /// <summary>Canvas position of a grid point. <c>W</c> &lt;= 0 means behind the camera: X/Y are mirrored through the vanishing point.</summary>
    public (float X, float Y, bool Behind) At(double gridX, double gridY)
    {
        double a = gridX - _gx, b = gridY - _gy, w = _h[6] * a + _h[7] * b + 1;
        if (Math.Abs(w) < 1e-6) w = w < 0 ? -1e-6 : 1e-6;
        return ((float)((_h[0] * a + _h[1] * b + _h[2]) / w), (float)((_h[3] * a + _h[4] * b + _h[5]) / w), w < 0);
    }

    /// <summary>Where to draw a node: its own relPos while it is ahead of the camera, the position worked out from the grid when it is behind.</summary>
    public (float X, float Y, bool Behind) Place((int X, int Y) grid, float relX, float relY)
    {
        var p = At(grid.X, grid.Y);
        return p.Behind ? p : (relX, relY, false);
    }

    /// <summary>Fit from the nodes inside the view (canvas units, 0..viewW × 0..viewH); null when too few of them agree. A few nodes that fall in
    /// view by mistake (mirrored from behind the camera) are dropped as outliers.</summary>
    public static AtlasPlane? Fit(IReadOnlyList<(int GridX, int GridY, float X, float Y)> nodes, float viewW, float viewH)
    {
        var near = new List<(int GridX, int GridY, float X, float Y)>();
        for (var margin = 0f; margin <= 1f && near.Count < 24; margin += 0.5f)
        {
            near.Clear();
            foreach (var n in nodes)
                if (n.X >= -viewW * margin && n.X <= viewW * (1 + margin) && n.Y >= -viewH * margin && n.Y <= viewH * (1 + margin)) near.Add(n);
        }
        if (near.Count < 8) return null;
        // Start from the densest neighbourhood of the grid: mirrored nodes come from far away on it.
        double gx = Median(near.Select(n => (double)n.GridX)), gy = Median(near.Select(n => (double)n.GridY));
        var spread = Math.Max(4, Median(near.Select(n => Math.Max(Math.Abs(n.GridX - gx), Math.Abs(n.GridY - gy)))));
        var use = near.Where(n => Math.Max(Math.Abs(n.GridX - gx), Math.Abs(n.GridY - gy)) <= spread * 3).ToList();
        double[]? h = null;
        for (var pass = 0; pass < 6; pass++)
        {
            if (use.Count < 8) return null;
            h = Solve(use, gx, gy);
            if (h == null) return null;
            var errors = near.Select(n => Error(h, n, gx, gy)).ToList();
            var limit = Math.Max(45, 4 * Median(use.Select(n => Error(h, n, gx, gy))));
            use = near.Where((_, i) => errors[i] <= limit).ToList();
        }
        // The view has to agree with the fit; otherwise no answer is better than a wrong arrow.
        return h != null && use.Count >= 8 && use.Count >= near.Count * 0.6 && Median(use.Select(n => Error(h, n, gx, gy))) < 100 ? new AtlasPlane(h, gx, gy) : null;
    }

    private static double Error(double[] h, (int GridX, int GridY, float X, float Y) n, double gx, double gy)
    {
        double a = n.GridX - gx, b = n.GridY - gy, w = h[6] * a + h[7] * b + 1;
        if (w <= 1e-6) return double.MaxValue;
        return Math.Max(Math.Abs((h[0] * a + h[1] * b + h[2]) / w - n.X), Math.Abs((h[3] * a + h[4] * b + h[5]) / w - n.Y));
    }

    /// <summary>Least squares with h[8] = 1 (the origin is the middle of the view, never on the horizon). Canvas units are scaled to stay near 1.</summary>
    private static double[]? Solve(List<(int GridX, int GridY, float X, float Y)> nodes, double gx, double gy)
    {
        const double S = 1000, G = 16;
        var m = new double[8, 9]; var r = new double[8];
        void Add(double v)
        {
            for (var i = 0; i < 8; i++) { for (var j = 0; j < 8; j++) m[i, j] += r[i] * r[j]; m[i, 8] += r[i] * v; }
        }
        foreach (var n in nodes)
        {
            double a = (n.GridX - gx) / G, b = (n.GridY - gy) / G, u = n.X / S, v = n.Y / S;
            r[0] = a; r[1] = b; r[2] = 1; r[3] = r[4] = r[5] = 0; r[6] = -u * a; r[7] = -u * b; Add(u);
            r[0] = r[1] = r[2] = 0; r[3] = a; r[4] = b; r[5] = 1; r[6] = -v * a; r[7] = -v * b; Add(v);
        }
        for (var c = 0; c < 8; c++)
        {
            var p = c; for (var i = c + 1; i < 8; i++) if (Math.Abs(m[i, c]) > Math.Abs(m[p, c])) p = i;
            if (Math.Abs(m[p, c]) < 1e-9) return null;
            if (p != c) for (var j = c; j < 9; j++) (m[c, j], m[p, j]) = (m[p, j], m[c, j]);
            for (var i = 0; i < 8; i++)
            {
                if (i == c) continue;
                var f = m[i, c] / m[c, c]; if (f == 0) continue;
                for (var j = c; j < 9; j++) m[i, j] -= f * m[c, j];
            }
        }
        double H(int i) => m[i, 8] / m[i, i];
        return [H(0) * S / G, H(1) * S / G, H(2) * S, H(3) * S / G, H(4) * S / G, H(5) * S, H(6) / G, H(7) / G];
    }

    private static double Median(IEnumerable<double> values)
    {
        var l = values.OrderBy(v => v).ToList();
        return l.Count == 0 ? 0 : l[l.Count / 2];
    }
}
