
namespace POE2Radar.Core.Game;

/// <summary>What the area recorder (Diagnostics, <c>recordAreas</c>) reads: the whole tile grid and every object of both entity maps,
/// including the ones without a position. Those matter: the game keeps an objective's map icon ("G2_10_1_RashidaActive", then
/// "...Inactive" once it is done) on an object that has no Render, far away, so the radar's own walk never sees it (✓ live 2026-12-30).
/// Call it on a reader of its own: it uses the per-entity caches.</summary>
public sealed partial class Poe2Live
{
    /// <summary><paramref name="Grid"/> is null when the object has no position. States are the first three of its StateMachine, -1 = none.</summary>
    public readonly record struct RecordedObject(uint Id, bool Awake, EntityCategory Category, string Metadata, System.Numerics.Vector2? Grid, Rarity Rarity,
        string Icon, long State0, long State1, long State2, bool Opened, int Hp, int HpMax);

    /// <summary>The area's seed as Client.txt prints it ("Generating level ... with seed N").</summary>
    public uint AreaSeed(nint areaInstance) => _reader.TryReadStruct<uint>(areaInstance + Poe2.AreaInstance.Seed, out var s) ? s : 0;

    public List<RecordedObject> RecordObjects(nint areaInstance, nint localPlayer)
    {
        if (areaInstance != _entCacheKey) Entities(areaInstance, localPlayer);   // clears the caches of the area before
        var found = new List<RecordedObject>(256);
        var awake = areaInstance + ResolveAwakeOffset(areaInstance, localPlayer);
        WalkRecorded(awake, true, localPlayer, found);
        WalkRecorded(awake + (Poe2.AreaInstance.SleepingEntities - Poe2.AreaInstance.AwakeEntities), false, localPlayer, found);
        return found;
    }

    private void WalkRecorded(nint map, bool awake, nint localPlayer, List<RecordedObject> found)
    {
        var head = Ptr(map);
        if (head == 0 || !_reader.TryReadStruct<int>(map + 8, out var size) || size is <= 0 or > 100000) return;
        _entQueue.Clear(); _entVisited.Clear();
        _entQueue.Enqueue(Ptr(head + Poe2.StdMapNode.Parent));
        while (_entQueue.Count > 0 && _entVisited.Count < 200000)
        {
            var node = _entQueue.Dequeue();
            if (node == 0 || node == head || !_entVisited.Add(node) || _reader.TryReadBytes(node, _nodeBuf) < _nodeBuf.Length || _nodeBuf[Poe2.StdMapNode.IsNil] != 0) continue;
            var id = BitConverter.ToUInt32(_nodeBuf, Poe2.StdMapNode.KeyId);
            var entity = (nint)BitConverter.ToInt64(_nodeBuf, Poe2.StdMapNode.ValueEntityPtr);
            _entQueue.Enqueue((nint)BitConverter.ToInt64(_nodeBuf, Poe2.StdMapNode.Left));
            _entQueue.Enqueue((nint)BitConverter.ToInt64(_nodeBuf, Poe2.StdMapNode.Right));
            if (entity == 0 || entity == localPlayer || id >= Poe2.EntityList.VisualIdThreshold) continue;
            if (_idAt.TryGetValue(entity, out var before) && before != id) EvictEntity(entity);
            _idAt[entity] = id;

            var cat = Categorize(entity);
            var meta = _meta.GetValueOrDefault(entity, "");
            if (cat == EntityCategory.Player || meta.Length == 0) continue;   // other people are nobody's business
            var fighter = cat == EntityCategory.Monster;
            var (hp, hpMax) = fighter ? ReadHp(entity) : (0, 0);
            var grid = EntityWorld(entity) is { } w && (w.X != 0f || w.Y != 0f) ? new System.Numerics.Vector2(w.X / Poe2.WorldToGridRatio, w.Y / Poe2.WorldToGridRatio) : (System.Numerics.Vector2?)null;
            found.Add(new RecordedObject(id, awake, cat, meta, grid, fighter || cat == EntityCategory.Chest ? ReadRarity(entity) : Rarity.NonMonster,
                fighter ? "" : IconNow(entity), fighter ? -1 : State(entity, 0), fighter ? -1 : State(entity, 1), fighter ? -1 : State(entity, 2),
                cat == EntityCategory.Chest && ReadChestOpened(entity), hp, hpMax));
        }
    }

    /// <summary>The whole tile grid: the width in tiles, the distinct tile paths and, per tile, the index of its path (row by row from y = 0).
    /// Null while the area is loading.</summary>
    public (int Width, string[] Paths, ushort[] Cells)? RecordTiles(nint areaInstance)
    {
        if (!TryTileTable(areaInstance + ResolveTerrainOffset(areaInstance), out var width, out var first, out var count) || count % width != 0) return null;
        var bytes = new byte[count * Poe2.TileStructureSize];
        if (_reader.TryReadBytes(first, bytes) < bytes.Length) return null;
        var paths = new List<string>(); var byPath = new Dictionary<string, ushort>(StringComparer.Ordinal); var byFile = new Dictionary<nint, ushort>();
        var cells = new ushort[count];
        for (var i = 0; i < cells.Length; i++)
        {
            var file = (nint)BitConverter.ToInt64(bytes, i * Poe2.TileStructureSize + Poe2.TileStructure.TgtFilePtr);
            if (!byFile.TryGetValue(file, out var index))
            {
                var path = file == 0 ? "" : ReadStdWString(file + Poe2.TgtFileStruct.TgtPath);
                if (!byPath.TryGetValue(path, out index))
                {
                    if (paths.Count == ushort.MaxValue) return null;
                    byPath[path] = index = (ushort)paths.Count; paths.Add(path);
                }
                byFile[file] = index;
            }
            cells[i] = index;
        }
        return ((int)width, paths.ToArray(), cells);
    }

    // A name that says nothing gives way to the room's own.
    private static readonly HashSet<string> VagueNames = new(StringComparer.OrdinalIgnoreCase) { "Boss", "Bosses", "Arena", "Chest", "Unknown 2", "Rares", "MausoleumBoss_ArenaFloor" };

    /// <summary>Adds the objectives known by the shape of their room (<see cref="RoomPlans"/>). When the table already marks the room, its name stays
    /// (it knows the reward) and the mark moves to where the objective really is.</summary>
    private void AddRooms(List<Landmark> marks, nint areaInstance)
    {
        var code = AreaCode(areaInstance); var act = RoomPlans.ActOf(code);
        if (act == 0 || RecordTiles(areaInstance) is not { } g) return;
        var taken = new HashSet<int>();
        foreach (var hit in RoomPlans.Find(act, g.Width, g.Paths, g.Cells, code)) Place(marks, taken, hit, Curated(code, RoomPath(hit)));
    }

    private static string RoomPath(in RoomPlans.Hit hit) => $"Metadata/Terrain/Rooms/{hit.Room}.tdt";

    /// <summary>Puts one room among the marks. <paramref name="taken"/>: marks already given to a room, or added by one (a room can hold two
    /// objectives). <paramref name="renamed"/>: the name the user gave it, if any. Pure logic.</summary>
    public static void Place(List<Landmark> marks, HashSet<int> taken, RoomPlans.Hit hit, string? renamed)
    {
        var known = -1;
        for (var i = 0; i < marks.Count; i++)
            if (!taken.Contains(i) && marks[i].CuratedName is { } name && hit.Holds(marks[i].Center) && LandmarkLook.For(marks[i].Path, name).Icon != LandmarkLook.Exit
                && (known < 0 || System.Numerics.Vector2.Distance(marks[i].Center, hit.Point) < System.Numerics.Vector2.Distance(marks[known].Center, hit.Point))) known = i;
        taken.Add(known < 0 ? marks.Count : known);
        if (known < 0) marks.Add(new Landmark(hit.Label, RoomPath(hit), hit.Point, 1, renamed ?? hit.Label));
        else marks[known] = marks[known] with { Center = hit.Point, CuratedName = renamed ?? (VagueNames.Contains(marks[known].CuratedName!) ? hit.Label : marks[known].CuratedName) };
    }
}
