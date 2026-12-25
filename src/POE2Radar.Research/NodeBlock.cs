using System.Text;
using POE2Radar.Core;
using POE2Radar.Core.Game;

namespace POE2Radar.Research;

/// <summary>--node-block --grids "x,y;x,y;..." [--from 0x4C0 --to 0x620]: side-by-side qword dump of atlas node
/// elements by grid. Pointers into the element itself are shown as el+off; other pointers get a UTF-16 / wstring peek.</summary>
internal static class NodeBlock
{
    public static int Run(MemoryReader r, nint igs, string grids, int from, int to)
    {
        var atlas = new Poe2Atlas(r);
        var nodes = atlas.ReadNodes(igs);
        for (var w = 0; nodes.Count == 0 && w < 30; w++) { Thread.Sleep(100); nodes = atlas.ReadNodes(igs); }
        for (var w = 0; !atlas.AllTagsResolved && w < 200; w++) { Thread.Sleep(50); nodes = atlas.ReadNodes(igs); }
        var want = grids.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(g => { var p = g.Split(','); return (int.Parse(p[0]), int.Parse(p[1])); }).ToList();
        var sel = want.Select(g => nodes.FirstOrDefault(n => n.Grid == g)).Where(n => n.Element != 0).ToList();
        foreach (var n in sel)
            Console.WriteLine($"# ({n.GridX},{n.GridY}) {n.MapName} [{n.MapCode}] revealed={n.RevealedFlag} vis={(n.Visible ? 1 : 0)} state={n.State} tags=[{string.Join(",", n.Tags)}] el=0x{n.Element:X}");
        var bufs = sel.Select(n => { var b = new byte[to - from]; r.TryReadBytes(n.Element + from, b); return b; }).ToList();
        for (var off = 0; off < to - from; off += 8)
        {
            var vals = bufs.Select(b => BitConverter.ToInt64(b, off)).ToList();
            var same = vals.All(v => v == vals[0]);
            var sb = new StringBuilder($"+0x{from + off:X3} {(same ? " " : "*")}");
            for (var i = 0; i < sel.Count; i++) sb.Append("  ").Append(Fmt(r, sel[i].Element, vals[i]).PadRight(40));
            Console.WriteLine(sb.ToString());
        }
        return 0;
    }

    static bool Canon(long p) => p > 0x10000 && p < 0x7FFF_FFFF_FFFF;

    static string Fmt(MemoryReader r, nint el, long v)
    {
        if (v == 0) return "0";
        var d = v - (long)el;
        if (d is >= 0 and < 0x1000) return $"el+0x{d:X}";
        if (Canon(v))
        {
            var s = r.ReadStringUtf16((nint)v, 40);
            if (s.Length >= 3 && s.All(c => c >= 0x20 && c < 0x3000)) return $"P\"{s}\"";
            if (r.TryReadStruct<long>((nint)v, out var q) && Canon(q))
            {
                var s2 = r.ReadStringUtf16((nint)q, 40);
                if (s2.Length >= 3 && s2.All(c => c >= 0x20 && c < 0x3000)) return $"PP\"{s2}\"";
            }
            return $"0x{v:X}";
        }
        var lo = (int)(v & 0xFFFFFFFF); var hi = (int)(v >> 32);
        var txt = Encoding.Unicode.GetString(BitConverter.GetBytes(v));
        if (txt.All(c => c >= 0x20 && c < 0x7F)) return $"\"{txt}\"";
        float fl = BitConverter.Int32BitsToSingle(lo), fh = BitConverter.Int32BitsToSingle(hi);
        bool okF(float f) => f != 0 && Math.Abs(f) is > 1e-3f and < 1e6f;
        if (okF(fl) || okF(fh)) return $"{v:X16} ({lo},{hi}|{fl:G4},{fh:G4})";
        return $"{v:X16} ({lo},{hi})";
    }
}
