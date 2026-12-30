using System.IO.Compression;
using System.Reflection;
using System.Text.Json;

namespace POE2Radar.Core.Game;

/// <summary>
/// Finds the campaign's objectives by the shape of their room, for the rooms no single tile gives away. The game builds an area out of rooms, each
/// with a plan that says which kind of tile goes where; <c>room_plans.json.gz</c> has the plan of every room that holds an objective (built from the
/// installed game by <c>tools/room-plans/regenerate.py</c>). A room can be turned and mirrored. ✓ 2026-12-30, 15 areas of act 2: the rooms that were there
/// scored 0.86 to 1.00, the best place for one that was not scored 0.61 (0.82 for a sister of the room that was there, see <see cref="Overlap"/>), and the point was within one grid unit of the object seen live. Pure logic.
/// </summary>
public static class RoomPlans
{
    /// <summary><paramref name="Point"/> and the rectangle are in grid units.</summary>
    public readonly record struct Hit(string Label, string Room, System.Numerics.Vector2 Point, float Left, float Top, float Right, float Bottom, double Score)
    {
        public bool Holds(System.Numerics.Vector2 p) => p.X >= Left && p.X <= Right && p.Y >= Top && p.Y <= Bottom;
    }

    private const double Enough = 0.80;           // of the plan's weight: neighbours, dunes and overlays cover some of the room's border
    private const double Clear = 0.04;            // another place this close to the best score: no telling which
    private const int TileCells = Poe2.Terrain.TileGridCells;
    private sealed record Plan(int Act, string Room, string Label, int W, int X, int Y, int[] Cells);
    private sealed record Data(List<string>[] Tiles, Plan[] Plans);
    private static readonly Lazy<(Dictionary<string, int> Kind, Plan[] Plans)> All = new(Load);

    private static (Dictionary<string, int>, Plan[]) Load()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("room_plans.json.gz");
        if (s is null) return (new(), []);
        using var z = new GZipStream(s, CompressionMode.Decompress);
        var d = JsonSerializer.Deserialize<Data>(z, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var kind = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var k = 0; k < d.Tiles.Length; k++) foreach (var t in d.Tiles[k]) kind["Metadata/Terrain/" + t] = k;
        return (kind, d.Plans);
    }

    /// <summary>The act of a campaign area code ("G2_10_1" → 2), 0 for anything else.</summary>
    public static int ActOf(string areaCode) => areaCode.Length > 3 && areaCode[0] is 'G' or 'g' && char.IsAsciiDigit(areaCode[1]) && areaCode[2] == '_' ? areaCode[1] - '0' : 0;

    /// <summary>The objectives of a loaded area. <paramref name="cells"/> has the index into <paramref name="paths"/> of every tile, row by row
    /// (<see cref="Poe2Live.RecordTiles"/>). <paramref name="act"/> 0 tries every plan (tests only).</summary>
    public static List<Hit> Find(int act, int width, IReadOnlyList<string> paths, ushort[] cells)
    {
        var hits = new List<Hit>();
        var (kindOf, plans) = All.Value;
        int n = cells.Length, height = width > 0 ? n / width : 0;
        if (height == 0) return hits;
        var ofPath = paths.Select(p => kindOf.GetValueOrDefault(p, 0)).ToArray();   // 0 = plain: ground fill is in no tile list
        var grid = new int[n]; var seen = new Dictionary<int, int>();
        for (var i = 0; i < n; i++) { grid[i] = ofPath[cells[i]]; seen[grid[i]] = seen.GetValueOrDefault(grid[i]) + 1; }

        foreach (var plan in plans)
        {
            if (act != 0 && plan.Act != act) continue;
            // A rare kind says more than a common one: each tile weighs the logarithm of how rare its kind is in this map.
            int w = plan.W, h = plan.Cells.Length / w; double total = 0, missing = 0;
            var need = new List<(int X, int Y, int Kind, double Weight)>();
            for (var i = 0; i < plan.Cells.Length; i++)
            {
                if (plan.Cells[i] is not (>= 0 and var k)) continue;
                var there = seen.GetValueOrDefault(k); var weight = -Math.Log(Math.Max(there, 0.5) / n);
                total += weight; if (there == 0) missing += weight; else need.Add((i % w, i / w, k, weight));
            }
            var mayLose = total * (1 - Enough) - missing;
            if (total <= 0 || mayLose < 0) continue;
            need.Sort((a, b) => b.Weight.CompareTo(a.Weight));

            var fits = new List<Hit>();
            for (var turn = 0; turn < 8; turn++)
            {
                var (tw, th) = turn % 2 == 0 ? (w, h) : (h, w);
                var at = need.Select(c => { var (x, y) = Turn(c.X + 0.5f, c.Y + 0.5f, w, h, turn); return (X: (int)x, Y: (int)y, c.Kind, c.Weight); }).ToArray();
                var (px, py) = Turn(plan.X / (float)TileCells, plan.Y / (float)TileCells, w, h, turn);
                for (var oy = -1; oy <= height - th + 1; oy++)
                    for (var ox = -1; ox <= width - tw + 1; ox++)
                    {
                        var lost = 0.0;
                        foreach (var c in at)
                        {
                            int x = ox + c.X, y = oy + c.Y;
                            if (x >= 0 && y >= 0 && x < width && y < height && grid[y * width + x] == c.Kind) continue;
                            if ((lost += c.Weight) > mayLose) break;
                        }
                        if (lost > mayLose) continue;
                        fits.Add(new Hit(plan.Label, plan.Room, new((ox + px) * TileCells, (oy + py) * TileCells), ox * TileCells, oy * TileCells, (ox + tw) * TileCells, (oy + th) * TileCells, 1 - (missing + lost) / total));
                    }
            }
            if (fits.Count == 0) continue;
            var found = fits.MaxBy(f => f.Score);
            if (fits.Exists(f => f.Score > found.Score - Clear && System.Numerics.Vector2.Distance(f.Point, found.Point) > 2 * TileCells)) continue;
            var same = hits.FindIndex(o => o.Label == found.Label && System.Numerics.Vector2.Distance(o.Point, found.Point) < 4 * TileCells);   // variants of one room
            if (same < 0) hits.Add(found); else if (found.Score > hits[same].Score) hits[same] = found;
        }
        // Two rooms never share a place: a sister room (the same one reversed) can fit well enough where the true one is.
        return hits.Where(h => !hits.Exists(o => o.Room != h.Room && o.Score > h.Score && Overlap(o, h) > 0.5)).ToList();
    }

    /// <summary>How much of the smaller room the other one covers, 0 to 1.</summary>
    private static double Overlap(in Hit a, in Hit b)
    {
        double w = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left), h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        return w <= 0 || h <= 0 ? 0 : w * h / Math.Min((a.Right - a.Left) * (a.Bottom - a.Top), (b.Right - b.Left) * (b.Bottom - b.Top));
    }

    /// <summary>A point of the plan after the turn: 0 to 3 quarter turns, 4 to 7 the same on the mirrored plan.</summary>
    private static (float X, float Y) Turn(float x, float y, int w, int h, int turn)
    {
        if (turn >= 4) x = w - x;
        for (var i = 0; i < turn % 4; i++) { (x, y) = (h - y, x); (w, h) = (h, w); }
        return (x, y);
    }
}
