using POE2Radar.Core;
using POE2Radar.Core.Game;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace POE2Radar.Overlay.Diagnostics;

/// <summary>
/// Area recorder (setting <c>recordAreas</c>, Diagnostics page, off by default): while the player plays, it saves what each area is made of, so that
/// new objectives and broken map markers are found afterwards instead of one report per area. One file per area instance in <c>logs\areas\</c>
/// (gzipped JSON): the tile grid, every object with its icon and states over time, the rare and unique monsters, and the way walked.
/// Reads only, twice a second, on a thread and a reader of its own; other players are never written.
/// </summary>
public sealed class AreaRecorder : IDisposable
{
    public const int KeepFiles = 600;
    private const int StepMs = 500, SaveEveryMs = 15_000, MaxObjects = 6000, KeepInMemory = 40;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private sealed class Seen
    {
        public uint Id { get; init; }
        public string Meta { get; init; } = "";
        public string? Rarity { get; set; }
        public double[]? First { get; set; }          // seconds, x, y: the first time it had a position
        public double[]? Last { get; set; }
        public double T { get; init; }                // seconds: the first time it was there at all
        public bool Asleep { get; init; }             // it was first seen in the sleeping map
        public double Far { get; set; }               // the farthest from the player it was seen
        public double? Opened { get; set; }
        public double? Dead { get; set; }
        public List<object[]> Icons { get; } = new(); // [seconds, icon id], one per change
        public List<double[]> States { get; } = new();
    }

    private sealed class Area
    {
        public string File = "", Code = "", Name = "";
        public int Level, Width; public uint Seed;
        public DateTime Start;
        public string[] Paths = []; public ushort[] Cells = [];
        public readonly List<double[]> Visits = new();
        public readonly Dictionary<(uint, string), Seen> Objects = new();
        public readonly Dictionary<string, HashSet<uint>> Monsters = new();
        public readonly List<double[]> Track = new();
        public bool Full;
    }

    private readonly Poe2Live _live;
    private readonly Func<bool> _on;
    private readonly string _dir;
    private readonly ManualResetEventSlim _stop = new();
    private readonly Thread _thread;
    private readonly Dictionary<string, Area> _areas = new();   // this session's, by code and tile grid: going back to an area continues its file
    private readonly List<string> _order = new();
    private Area? _now; private nint _nowAt; private uint _nowSeq; private string _pending = ""; private long _savedAt; private string _lastError = "";
    private volatile string _current = ""; private volatile int _files;

    /// <summary>The area being recorded right now ("" = none) and how many files there are, for the panel.</summary>
    public (string Current, int Files) Status => (_current, _files);
    public string Folder => _dir;

    public AreaRecorder(Poe2Live live, Func<bool> on, string dir)
    {
        _live = live; _on = on; _dir = dir;
        _files = Files().Length;
        _thread = new Thread(Loop) { IsBackground = true, Name = "POE2Radar.AreaRecorder", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    private FileInfo[] Files() => Directory.Exists(_dir) ? new DirectoryInfo(_dir).GetFiles("*.json.gz") : [];

    private void Loop()
    {
        while (!_stop.Wait(StepMs))
        {
            try { if (_on()) Step(); else Leave(); }
            catch (Exception ex) { if (ex.Message != _lastError) Console.Error.WriteLine($"Area recorder: {_lastError = ex.Message}"); }
        }
        try { Leave(); } catch (Exception ex) { Console.Error.WriteLine($"Area recorder: {ex.Message}"); }
    }

    private void Step()
    {
        if (!_live.TryResolve(out _, out var at, out var player)) { Leave(); return; }
        var seq = _live.AreaHash(at);
        if (at != _nowAt || seq != _nowSeq) { Leave(); _nowAt = at; _nowSeq = seq; _pending = ""; }
        if (_now is null && !Enter(at)) return;
        var a = _now!; var t = Math.Round((DateTime.Now - a.Start).TotalSeconds, 1);
        a.Visits[^1][1] = t;
        var me = _live.PlayerGrid(player);
        if (me is { } p && (a.Track.Count == 0 || Math.Abs(a.Track[^1][1] - p.X) + Math.Abs(a.Track[^1][2] - p.Y) >= 12)) a.Track.Add([t, Math.Round(p.X), Math.Round(p.Y)]);
        foreach (var o in _live.RecordObjects(at, player)) Note(a, o, me, t);
        if (Environment.TickCount64 - _savedAt >= SaveEveryMs) Save(a);
    }

    /// <summary>Starts the file once the tile grid reads the same twice in a row (it fills up while the area loads).</summary>
    private bool Enter(nint at)
    {
        var code = _live.AreaCode(at);
        if (code.Length == 0 || _live.RecordTiles(at) is not { } g) return false;
        var key = code + "/" + Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(g.Cells.AsSpan())))[..16];
        if (key != _pending) { _pending = key; return false; }
        if (!_areas.TryGetValue(key, out var a))
        {
            var now = DateTime.Now;
            a = new Area { Start = now, Code = code, Name = _live.AreaName(at), Level = _live.AreaLevel(at), Seed = _live.AreaSeed(at), Width = g.Width, Paths = g.Paths, Cells = g.Cells,
                File = Path.Combine(_dir, $"{now:yyyyMMdd-HHmmss}_{string.Concat(code.Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c : '-'))}.json.gz") };
            _areas[key] = a; _order.Add(key);
            if (_order.Count > KeepInMemory) { _areas.Remove(_order[0]); _order.RemoveAt(0); }
        }
        var t = Math.Round((DateTime.Now - a.Start).TotalSeconds, 1);
        a.Visits.Add([t, t]);
        _now = a; _current = a.Name.Length > 0 ? a.Name : a.Code; _savedAt = Environment.TickCount64;
        return true;
    }

    private static void Note(Area a, Poe2Live.RecordedObject o, System.Numerics.Vector2? me, double t)
    {
        if (o.Metadata.Contains("WorldItem", StringComparison.Ordinal) || o.Metadata.Contains("/Pet", StringComparison.Ordinal)) return;
        if (o.Category == Poe2Live.EntityCategory.Monster && o.Rarity is not (Poe2Live.Rarity.Rare or Poe2Live.Rarity.Unique))
        {
            (a.Monsters.TryGetValue(o.Metadata, out var ids) ? ids : a.Monsters[o.Metadata] = new()).Add(o.Id);
            return;
        }
        if (!a.Objects.TryGetValue((o.Id, o.Metadata), out var s))
        {
            if (a.Objects.Count >= MaxObjects) { a.Full = true; return; }
            a.Objects[(o.Id, o.Metadata)] = s = new Seen { Id = o.Id, Meta = o.Metadata, T = t, Asleep = !o.Awake };
        }
        if (o.Rarity != Poe2Live.Rarity.NonMonster) s.Rarity = o.Rarity.ToString();
        if (o.Grid is { } g)
        {
            s.Last = [t, Math.Round(g.X), Math.Round(g.Y)]; s.First ??= s.Last;
            if (me is { } p) s.Far = Math.Max(s.Far, Math.Round(System.Numerics.Vector2.Distance(p, g)));
        }
        if (o.Icon.Length > 0 && (s.Icons.Count == 0 || (string)s.Icons[^1][1] != o.Icon) && s.Icons.Count < 50) s.Icons.Add([t, o.Icon]);
        if (o.State0 >= 0 && (s.States.Count == 0 || s.States[^1][1] != o.State0 || s.States[^1][2] != o.State1 || s.States[^1][3] != o.State2) && s.States.Count < 50)
            s.States.Add([t, o.State0, o.State1, o.State2]);
        if (o.Opened) s.Opened ??= t;
        if (o.HpMax > 0) s.Dead = o.Hp > 0 ? null : s.Dead ?? t;
    }

    private void Leave()
    {
        if (_now is { } a) { _now = null; _current = ""; Save(a); }
        _nowAt = 0;
    }

    private void Save(Area a)
    {
        _savedAt = Environment.TickCount64;
        Directory.CreateDirectory(_dir);
        var tmp = a.File + ".tmp";
        using (var gz = new GZipStream(File.Create(tmp), CompressionLevel.Optimal))
            JsonSerializer.Serialize(gz, new
            {
                v = 1, radar = Updater.Current, start = a.Start.ToString("yyyy-MM-dd HH:mm:ss"), a.Code, a.Name, a.Level, a.Seed, a.Visits, a.Full,
                tiles = new { a.Width, a.Paths, cells = Convert.ToBase64String(MemoryMarshal.AsBytes(a.Cells.AsSpan())) },
                objects = a.Objects.Values, monsters = a.Monsters.ToDictionary(m => m.Key, m => m.Value.Count), a.Track,
            }, Json);
        File.Move(tmp, a.File, true);
        var files = Files();
        foreach (var old in files.OrderByDescending(f => f.Name).Skip(KeepFiles)) try { old.Delete(); } catch (IOException) { }
        _files = Math.Min(files.Length, KeepFiles);
    }

    public void Dispose() { _stop.Set(); _thread.Join(3000); }
}
