namespace POE2Radar.Core.Game;

public sealed partial class Poe2Live
{
    private nint _worldScreen;

    /// <summary>The battle window open on the World screen (null when there is none, or when it asks for no army power). The windows and the
    /// troop slots are found by element name and art, never by a child index. The troops' numbers come from the game's own table, which every
    /// portrait and every stock entry points at, so a balance patch needs nothing here. World thread.</summary>
    public BattleView? ReadBattle(nint inGameState, float winW, float winH)
    {
        if (!UiVisible(_worldScreen) || ReadStdWString(_worldScreen + Poe2.UiElement.Name) != Poe2.Battle.WorldScreen)
        {
            _worldScreen = NamedChild(Ptr(inGameState + Poe2.InGameState.UiRoot), Poe2.Battle.WorldScreen, 400);
            if (_worldScreen == 0) return null;
        }
        if (!ChildSpan(_worldScreen, out var f, out var n)) return null;
        for (long i = n - 1; i >= 0; i--)      // the last one is drawn on top
        {
            var window = Ptr(f + (nint)(i * 8));
            if (!UiVisible(window) || !ChildSpan(window, out var bf, out var bn) || bn > 8) continue;
            for (long k = 0; k < bn; k++)
            {
                var body = Ptr(bf + (nint)(k * 8));
                if (!UiVisible(body) || NamedChild(body, Poe2.Battle.FactionLabel) == 0) continue;
                var ask = FindArt(body, Poe2.Battle.RequiredArt, 4); if (ask == 0) break;
                var icon = FindArt(ask, Poe2.Battle.PowerArt, 5); var required = -1;     // the supplies it may also ask for have another icon
                if (icon != 0 && ChildSpan(Ptr(icon + Poe2.UiElement.Parent), out var rf, out var rn))
                    for (long j = 0; j < rn && required < 0; j++) required = Digits(ReadStdWString(Ptr(rf + (nint)(j * 8)) + Poe2.UiElement.Text));
                if (required <= 0 || !TryUiElementRect(window, winW, winH, out var x, out var y, out var w, out var h)) break;
                var army = NamedChild(NamedChild(_worldScreen, Poe2.Battle.ArmyParent), Poe2.Battle.Army);
                return new BattleView(required, ReadSlots(FindArt(body, Poe2.Battle.EnemySlotsArt, 5)), ReadSlots(FindArt(army, Poe2.Battle.SlotsArt, 2)), ReadStock(army), (x, y, w, h));
            }
        }
        return null;
    }

    /// <summary>The visible element at or under <paramref name="el"/> drawn with this art, or 0.</summary>
    private nint FindArt(nint el, string art, int depth)
    {
        if (!UiVisible(el)) return 0;
        if (Ptr(el + Poe2.Battle.Art) is var p && p != 0 && Ptr(p + 8) is var s && s != 0 && _reader.ReadStringUtf16(s, 160).Contains(art, StringComparison.Ordinal)) return el;
        if (depth == 0 || !ChildSpan(el, out var f, out var n) || n > 64) return 0;
        for (long i = 0; i < n; i++) if (FindArt(Ptr(f + (nint)(i * 8)), art, depth - 1) is var hit && hit != 0) return hit;
        return 0;
    }

    private List<TroopStack> ReadSlots(nint slots)
    {
        var list = new List<TroopStack>();
        if (slots != 0 && ChildSpan(slots, out var f, out var n))
            for (long i = 0; i < n && i < 16; i++)
                if (Child(Ptr(f + (nint)(i * 8)), 0) is var face && UiVisible(face) && _reader.TryReadStruct<int>(face + Poe2.Battle.PortraitCount, out var count)
                    && ReadTroop(Ptr(face + Poe2.Battle.PortraitTroop), count) is { } t) list.Add(t);
        return list;
    }

    /// <summary>Every troop the player owns, or null when the list was not where it should be.</summary>
    private List<TroopStack>? ReadStock(nint army)
    {
        var box = army == 0 ? 0 : Ptr(army + Poe2.Battle.ArmyStock); if (box == 0) return null;
        nint first = Ptr(box + Poe2.Battle.StockVec), last = Ptr(box + Poe2.Battle.StockVec + 8); var bytes = (long)last - first;
        if (first == 0 || bytes <= 0 || bytes % Poe2.Battle.StockStride != 0 || bytes > 300 * Poe2.Battle.StockStride) return null;
        var list = new List<TroopStack>();
        for (var at = first; at < last; at += Poe2.Battle.StockStride)
        {
            if (!_reader.TryReadStruct<int>(at + Poe2.Battle.StockCount, out var count) || count < 0) return null;
            if (count == 0) continue;
            if (ReadTroop(Ptr(at), count) is not { } t) return null;
            list.Add(t);
        }
        return list;
    }

    private TroopStack? ReadTroop(nint row, int count)
    {
        if (row == 0 || count is <= 0 or > 1_000_000) return null;
        string Str(nint at) { var s = at == 0 ? "" : _reader.ReadStringUtf16(at, 80); var end = s.IndexOf('\0'); return end < 0 ? s : s[..end]; }
        List<string> Names(int vec)
        {
            var names = new List<string>();
            if (_reader.TryReadStruct<long>(row + vec, out var n) && n is > 0 and <= 12 && Ptr(row + vec + 8) is var p && p != 0)
                for (var i = 0; i < n; i++) names.Add(Str(Ptr(Ptr(p + i * 16))));
            return names;
        }
        var unit = Ptr(row + Poe2.Battle.TroopUnit); var id = Str(Ptr(row)); var name = Str(Ptr(row + Poe2.Battle.TroopName));
        if (unit == 0 || name.Length == 0 || !id.Contains('/') || !_reader.TryReadStruct<int>(row + Poe2.Battle.TroopPower, out var power) || power is < 1 or > 10_000
            || !_reader.TryReadStruct<int>(unit + Poe2.Battle.UnitLife, out var life) || life < 1 || !_reader.TryReadStruct<int>(unit + Poe2.Battle.UnitDamage, out var damage)) return null;
        // A Veteran or Elite shares the Regular's numbers in the table: 50% and 100% more life, damage and power (patch 1.0.0c).
        var half = Str(Ptr(Ptr(row + Poe2.Battle.TroopRank))) switch { "Veteran" => 3, "Elite" => 4, _ => 2 };
        return new TroopStack(id, half switch { 3 => "Veteran ", 4 => "Elite ", _ => "" } + name, power * half / 2, life * half / 2, damage * half / 2, Names(Poe2.Battle.TroopTraits), Names(Poe2.Battle.TroopTags), count);
    }
}
