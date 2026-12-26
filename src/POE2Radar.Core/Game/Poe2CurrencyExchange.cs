using System.Collections.Generic;

namespace POE2Radar.Core.Game;

/// <summary>
/// Reads the in-game Currency Exchange (Kalguur market) order book so the overlay can show depth + recommend
/// a sell ratio. The panel is a UI element — a direct child of GameUi — holding two inline <c>std::vector</c>
/// headers: <see cref="Poe2Offsets.CurrencyExchange.WantedStockVec"/> ("I Want" side) and
/// <see cref="Poe2Offsets.CurrencyExchange.OfferedStockVec"/> ("I Have" side). Each points to a heap array of
/// stride-0x10 <see cref="StockEntry"/> records. The vector HEADERS are stable inline in the panel; only their
/// begin/end churn as orders fill, so we read them LIVE (no stale-pointer race).
///
/// <para>Layout cross-referenced 1:1 from the PoE1 ExileApi <c>CurrencyExchangePanel</c> (via the user's POEMCP
/// live-eval) and validated live in PoE2 2026-06-29. Ratio = Get/Give (derived, not stored). The final entry
/// of each side is the <c>{Get=0,Give=0,ListedCount=n}</c> "everything-below" rest bucket.</para>
///
/// <para>The panel is found among GameUi's visible children as the one whose two item buttons are its own children. The stock vectors
/// alone were not enough: another window has something shaped like them. After a patch: Research <c>--exchange-panel3</c>, then <c>--eldump</c>.</para>
/// </summary>
public sealed class Poe2CurrencyExchange
{
    private readonly MemoryReader _reader;
    private nint _panel; // cached panel element (0 = closed / unresolved)

    public Poe2CurrencyExchange(MemoryReader reader) => _reader = reader;

    /// <summary>One order-book row: amounts the order receives/gives + listed stock. Ratio is Get/Give.</summary>
    public readonly record struct StockEntry(int Get, int Give, int ListedCount)
    {
        public double Ratio => Give != 0 ? Get / (double)Give : 0.0;
        public bool IsRest => Get == 0 && Give == 0; // the "< rest" everything-below bucket
    }

    /// <summary>The two sides of the live book. <see cref="Open"/> is false when the exchange isn't on screen.
    /// <see cref="HaveQty"/> is the "I Have" quantity the user is selling (0 if not readable).</summary>
    public sealed class Book
    {
        public static readonly Book Closed = new(System.Array.Empty<StockEntry>(), System.Array.Empty<StockEntry>(), false, 0, 0);
        public Book(IReadOnlyList<StockEntry> offered, IReadOnlyList<StockEntry> wanted, bool open, int haveQty, nint panel, string want = "", string have = "", int wantQty = 0, int gold = 0, double market = 0)
        { Offered = offered; Wanted = wanted; Open = open; HaveQty = haveQty; PanelAddr = panel; Want = want; Have = have; WantQty = wantQty; Gold = gold; Market = market; }
        /// <summary>Item names as the window shows them; "" while that side is not chosen.</summary>
        public string Want { get; }
        public string Have { get; }
        public int WantQty { get; }
        /// <summary>What the order costs in gold; 0 when not shown.</summary>
        public int Gold { get; }
        /// <summary>Want units received for one have unit at the best order that can be taken now; 0 = nobody is offering, -1 = the lists have not loaded.</summary>
        public double Best { get { var b = Offered.Count + Wanted.Count == 0 ? -1.0 : 0.0; foreach (var e in Offered) if (!e.IsRest && e.ListedCount > 0 && e.Ratio > b) b = e.Ratio; return b; } }
        /// <summary>The window's Market Ratio, want units for one have unit; 0 = not shown.</summary>
        public double Market { get; }
        /// <summary>The orders the user can take, best first: Get want units for Give have units.</summary>
        public IReadOnlyList<StockEntry> Offered { get; }
        /// <summary>The orders in the user's own direction, competing with theirs: Get have units for Give want units.</summary>
        public IReadOnlyList<StockEntry> Wanted { get; }
        public bool Open { get; }
        public int HaveQty { get; }
        public nint PanelAddr { get; }   // the panel UI element (for pinning the overlay to its screen rect)
    }

    /// <summary>Read the live book (both sides + the "I Have" quantity) for the currently-open exchange pair.
    /// <see cref="Book.Closed"/> when the panel isn't open. Cheap: resolve the panel (cached) then two small
    /// vector reads + decode + one child-text read.</summary>
    public Book Read(nint inGameState)
    {
        var panel = ResolvePanel(inGameState);
        if (panel == 0) return Book.Closed;
        var offered = ReadStock(panel + Poe2.CurrencyExchange.OfferedStockVec);
        var wanted = ReadStock(panel + Poe2.CurrencyExchange.WantedStockVec);
        int wantQty = Number(panel + Poe2.CurrencyExchange.WantQty), haveQty = Number(panel + Poe2.CurrencyExchange.HaveQty);
        var market = Ptr(panel + Poe2.CurrencyExchange.MarketText) is var m && m != 0 ? Ratio(ReadStdWString(m + Poe2.UiElement.Text)) : 0;
        (offered, wanted) = Sides(offered, wanted, market > 0 ? market : haveQty > 0 ? wantQty / (double)haveQty : 0);
        return new Book(offered, wanted, true, haveQty, panel, PickName(panel + Poe2.CurrencyExchange.WantPick),
            PickName(panel + Poe2.CurrencyExchange.HavePick), wantQty, Number(panel + Poe2.CurrencyExchange.GoldText), market);
    }

    /// <summary>Which list is which. The game keeps the two sides in an order of its own that depends on the items (✓ live 2026-12-26: Omen of Whittling one
    /// way, Omen of Dextral Erasure the other), so they are told apart by their prices: an order that can be taken reads like the market ratio (108:1), a
    /// competing one upside down (1:110). With no ratio to compare, both come back empty: better no price than the wrong one.</summary>
    public static (List<StockEntry> Take, List<StockEntry> Compete) Sides(List<StockEntry> a, List<StockEntry> b, double market)
    {
        if (a.Count + b.Count == 0) return (a, b);
        if (!(market > 0)) return ([], []);
        static double First(List<StockEntry> l) { foreach (var e in l) if (!e.IsRest && e.Ratio > 0) return Math.Log(e.Ratio); return double.NaN; }
        double m = Math.Log(market), x = First(a), y = First(b);
        double Off(double take, double compete) => (double.IsNaN(take) ? 0 : Math.Abs(take - m)) + (double.IsNaN(compete) ? 0 : Math.Abs(compete + m));
        return Off(x, y) <= Off(y, x) ? (a, b) : (b, a);
    }

    /// <summary>"…{3.78} : …{1}" → 3.78. A separator before exactly three digits marks thousands ("1.131"), as the game writes them.</summary>
    public static double Ratio(string text)
    {
        var n = new List<double>();
        for (int i = text.IndexOf('{'); i >= 0; i = text.IndexOf('{', i + 1))
        {
            var end = text.IndexOf('}', i); if (end < 0) break;
            var s = text[(i + 1)..end].Trim(); var cut = s.LastIndexOfAny(['.', ',']);
            var digits = string.Concat(s.Where(char.IsAsciiDigit)); if (digits.Length is 0 or > 12) return 0;
            var decimals = cut >= 0 && s.Length - cut - 1 != 3 ? s.Length - cut - 1 : 0;
            n.Add(long.Parse(digits) / Math.Pow(10, decimals));
        }
        return n.Count >= 2 && n[^1] > 0 ? n[^2] / n[^1] : 0;
    }

    /// <summary>The digits in the text of the element this field points to ("3.200" → 3200, whatever separates the thousands); 0 when there are none.</summary>
    private int Number(nint field)
    {
        var el = Ptr(field); if (el == 0) return 0;
        long v = 0;
        foreach (var c in ReadStdWString(el + Poe2.UiElement.Text)) if (char.IsAsciiDigit(c)) { v = v * 10 + (c - '0'); if (v > int.MaxValue) return 0; }
        return (int)v;
    }

    /// <summary>The item name on a pick button.</summary>
    private string PickName(nint field)
        => Ptr(field) is var el && el != 0 && Children(el, out var first, out _) && Ptr(first) is var label && label != 0 ? ReadStdWString(label + Poe2.UiElement.Text).Trim() : "";

    /// <summary>Both pick buttons are this element's own children: no other window has that at these offsets.</summary>
    private bool IsExchange(nint el)
    {
        if (!Children(el, out var first, out var n) || n > 64) return false;
        nint want = Ptr(el + Poe2.CurrencyExchange.WantPick), have = Ptr(el + Poe2.CurrencyExchange.HavePick); var found = 0;
        if (want == 0 || have == 0 || want == have) return false;
        for (long i = 0; i < n; i++) if (Ptr(first + (nint)(i * 8)) is var c && (c == want || c == have)) found++;
        return found == 2;
    }

    private string ReadStdWString(nint addr)
    {
        if (!_reader.TryReadStruct<int>(addr + 0x10, out var len) || len <= 0 || len > 256) return "";
        if (len < 8) return _reader.ReadStringUtf16(addr, len);
        var ptr = Ptr(addr);
        return ptr == 0 ? "" : _reader.ReadStringUtf16(ptr, len);
    }

    // ── panel resolution (structural; self-healing) ────────────────────────────────────────────────

    private nint ResolvePanel(nint inGameState)
    {
        // Fast path: revalidate the cached panel (still visible + still is the exchange).
        if (_panel != 0 && Visible(_panel) && IsExchange(_panel))
            return _panel;
        _panel = 0;
        var gameUi = Ptr(inGameState + Poe2.InGameState.UiRoot);
        if (gameUi == 0 || !Children(gameUi, out var first, out var n)) return 0;
        for (long i = 0; i < n; i++)
        {
            var child = Ptr(first + (nint)(i * 8));
            if (child == 0 || !Visible(child)) continue;          // panel-open gate (hidden children skipped)
            if (IsExchange(child)) return _panel = child;
        }
        return 0;
    }

    private List<StockEntry> ReadStock(nint vecAddr)
    {
        var result = new List<StockEntry>();
        if (!_reader.TryReadStruct<StdVector>(vecAddr, out var v) || v.First == 0) return result;
        var bytes = (long)v.Last - (long)v.First;
        if (bytes <= 0 || bytes > 0x80000 || bytes % Poe2.CurrencyExchange.EntryStride != 0) return result;
        var count = (int)(bytes / Poe2.CurrencyExchange.EntryStride);
        if (count is < 1 or > 5000) return result;
        for (var k = 0; k < count; k++)
            result.Add(ReadEntry(v.First + (nint)(k * Poe2.CurrencyExchange.EntryStride)));
        return result;
    }

    private StockEntry ReadEntry(nint addr)
    {
        _reader.TryReadStruct<ushort>(addr + Poe2.CurrencyExchange.EntryGet, out var get);
        _reader.TryReadStruct<ushort>(addr + Poe2.CurrencyExchange.EntryGive, out var give);
        _reader.TryReadStruct<int>(addr + Poe2.CurrencyExchange.EntryListedCount, out var listed);
        return new StockEntry(get, give, listed);
    }

    private bool Visible(nint el)
        => _reader.TryReadStruct<uint>(el + Poe2.UiElement.Flags, out var f) && (f & (1u << Poe2.UiElement.FlagVisibleBit)) != 0;

    private bool Children(nint el, out nint first, out long n)
    {
        first = Ptr(el + Poe2.UiElement.Children); n = 0;
        if (first == 0 || !_reader.TryReadStruct<nint>(el + Poe2.UiElement.ChildrenEnd, out var last)) return false;
        n = ((long)last - (long)first) / 8;
        return n is > 0 and <= 4000;
    }

    private nint Ptr(nint addr)
    {
        if (!_reader.TryReadStruct<nint>(addr, out var p)) return 0;
        var u = (ulong)p;
        return (u < 0x10000 || u > 0x7FFFFFFFFFFF) ? 0 : p;
    }
}
