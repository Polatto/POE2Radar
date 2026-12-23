using System.Text;
using System.Text.RegularExpressions;
using POE2Radar.Core;
using POE2Radar.Core.Game;

namespace POE2Radar.Research;

/// <summary>--fog-census: what do UNREVEALED (RevealedFlag==0) atlas nodes expose vs revealed ones?
/// Reads every node via the Core path, plus raw: +0x3D8 owner wstring, +0x3F8 reward row, +0x598 wstring.</summary>
internal static class FogCensus
{
    static readonly Regex Owner = new(@"^[^\s#]{2,32}#\d{3,5}$", RegexOptions.Compiled);

    public static int Run(MemoryReader r, nint igs, string outPath)
    {
        var atlas = new Poe2Atlas(r);
        var nodes = atlas.ReadNodes(igs);
        for (var w = 0; nodes.Count == 0 && w < 30; w++) { Thread.Sleep(100); nodes = atlas.ReadNodes(igs); }
        for (var w = 0; !atlas.AllTagsResolved && w < 200; w++) { Thread.Sleep(50); nodes = atlas.ReadNodes(igs); }
        if (nodes.Count == 0) { Console.Error.WriteLine("no atlas nodes (is the Atlas open?)"); return 1; }

        var rows = new List<(Poe2Atlas.AtlasNodeLive n, string owner, string rewId, string rewTxt, string s598)>();
        foreach (var n in nodes)
        {
            var owner = WStr(r, n.Element + Poe2.AtlasNode.PlayerHideoutOwner);
            if (!Owner.IsMatch(owner)) owner = "";
            string rid = "", rtx = "";
            if (r.TryReadStruct<nint>(n.Element + Poe2.AtlasNode.PlayerHideoutReward, out var row) && Canon(row))
            {
                rid = RowStr(r, row, 0x00); rtx = RowStr(r, row, 0x1E);
            }
            var s598 = WStr(r, n.Element + 0x598);
            if (!Owner.IsMatch(s598)) s598 = "";
            rows.Add((n, owner, rid, rtx, s598));
        }

        void Census(string label, IEnumerable<(Poe2Atlas.AtlasNodeLive n, string owner, string rewId, string rewTxt, string s598)> set)
        {
            var l = set.ToList();
            Console.WriteLine($"  {label,-12} n={l.Count,5}  name={l.Count(x => x.n.MapName != "")}  code={l.Count(x => x.n.MapCode != "")}"
                + $"  tags={l.Count(x => x.n.Tags.Count > 0)}  contentPtr={l.Count(x => x.n.Content != 0)}  rumour={l.Count(x => x.n.Rumour != "")}"
                + $"  owner3D8={l.Count(x => x.owner != "")}  reward3F8={l.Count(x => x.rewId != "")}  name598={l.Count(x => x.s598 != "")}"
                + $"  visibleBit={l.Count(x => x.n.Visible)}  accessible={l.Count(x => x.n.Accessible)}  completed={l.Count(x => x.n.Completed)}");
        }
        Console.WriteLine($"nodes={nodes.Count} allTags={atlas.AllTagsResolved}");
        Census("unrevealed", rows.Where(x => !x.n.Revealed));
        Census("revealed", rows.Where(x => x.n.Revealed));
        Census("unrev+fogBit", rows.Where(x => !x.n.Revealed && x.n.Fogged));

        Console.WriteLine("\n== PlayerAtlasHideout / owner / reward hits (all nodes)");
        foreach (var x in rows.Where(x => x.owner != "" || x.rewId != "" || x.n.MapCode.Contains("PlayerAtlasHideout") || x.n.EndgameRowId.Contains("PlayerAtlasHideout")))
            Console.WriteLine($"  ({x.n.GridX},{x.n.GridY}) revealed={x.n.RevealedFlag} vis={(x.n.Visible ? 1 : 0)} state={x.n.State} {x.n.MapName} [{x.n.MapCode}/{x.n.EndgameRowId}] tags=[{string.Join(",", x.n.Tags)}] owner=\"{x.owner}\" reward={x.rewId}/\"{x.rewTxt}\" el=0x{x.n.Element:X}");

        Console.WriteLine("\n== +0x598 name hits");
        foreach (var x in rows.Where(x => x.s598 != ""))
            Console.WriteLine($"  ({x.n.GridX},{x.n.GridY}) revealed={x.n.RevealedFlag} vis={(x.n.Visible ? 1 : 0)} state={x.n.State} {x.n.MapName} [{x.n.MapCode}] tags=[{string.Join(",", x.n.Tags)}] s598=\"{x.s598}\"");

        Console.WriteLine("\n== tag census: unrevealed vs revealed");
        var tagU = rows.Where(x => !x.n.Revealed).SelectMany(x => x.n.Tags).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
        var tagR = rows.Where(x => x.n.Revealed).SelectMany(x => x.n.Tags).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
        foreach (var t in tagU.Keys.Union(tagR.Keys).OrderByDescending(t => tagU.GetValueOrDefault(t)))
            Console.WriteLine($"  unrev={tagU.GetValueOrDefault(t),4} rev={tagR.GetValueOrDefault(t),4}  {t}");

        // Unrevealed nodes with tags: are they near revealed ones? (Chebyshev distance to nearest revealed)
        var rev = rows.Where(x => x.n.Revealed).Select(x => (x.n.GridX, x.n.GridY)).ToList();
        int Dist(int gx, int gy) => rev.Count == 0 ? -1 : rev.Min(p => Math.Max(Math.Abs(p.GridX - gx), Math.Abs(p.GridY - gy)));
        Console.WriteLine("\n== unrevealed: tagged-share by distance to nearest revealed node");
        foreach (var g in rows.Where(x => !x.n.Revealed).GroupBy(x => Math.Min(Dist(x.n.GridX, x.n.GridY) / 5, 8)).OrderBy(g => g.Key))
            Console.WriteLine($"  d={g.Key * 5,2}+  n={g.Count(),4}  tagged={g.Count(x => x.n.Tags.Count > 0),4}  named={g.Count(x => x.n.MapName != ""),4}  visBit={g.Count(x => x.n.Visible),4}");

        var sb = new StringBuilder("gx\tgy\trevealed\tvisible\tstate\tdist\tname\tcode\trowId\ttags\towner\treward\ts598\trumour\tel\n");
        foreach (var x in rows.OrderBy(x => x.n.Revealed).ThenBy(x => x.n.GridX).ThenBy(x => x.n.GridY))
            sb.Append($"{x.n.GridX}\t{x.n.GridY}\t{x.n.RevealedFlag}\t{(x.n.Visible ? 1 : 0)}\t{x.n.State}\t{Dist(x.n.GridX, x.n.GridY)}\t{x.n.MapName}\t{x.n.MapCode}\t{x.n.EndgameRowId}\t{string.Join(",", x.n.Tags)}\t{x.owner}\t{x.rewTxt}\t{x.s598}\t{x.n.Rumour}\t0x{x.n.Element:X}\n");
        File.WriteAllText(outPath, sb.ToString());
        Console.WriteLine($"\nper-node TSV -> {outPath}");
        return 0;
    }

    static bool Canon(nint p) => p > 0x10000 && p < 0x7FFF_FFFF_FFFF;

    static string RowStr(MemoryReader r, nint row, int off)
    {
        if (!r.TryReadStruct<nint>(row + off, out var sp) || !Canon(sp)) return "";
        var s = r.ReadStringUtf16(sp, 96);
        return s.Length is >= 2 and <= 95 && s.All(c => c >= 0x20) ? s.Trim() : "";
    }

    static string WStr(MemoryReader r, nint addr)
    {
        Span<byte> b = stackalloc byte[0x20];
        if (r.TryReadBytes(addr, b) < 0x20) return "";
        var size = BitConverter.ToInt64(b[0x10..]);
        var cap = BitConverter.ToInt64(b[0x18..]);
        if (size <= 0 || size > 64 || cap < size || cap > 0x10000) return "";
        string s;
        if (cap >= 8) { var p = (nint)BitConverter.ToInt64(b); if (!Canon(p)) return ""; s = r.ReadStringUtf16(p, (int)size); }
        else s = Encoding.Unicode.GetString(b[..(int)(size * 2)]);
        var z = s.IndexOf('\0'); if (z >= 0) s = s[..z];
        return s;
    }
}
