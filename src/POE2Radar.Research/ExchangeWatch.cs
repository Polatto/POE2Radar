using POE2Radar.Core;
using POE2Radar.Core.Game;

namespace POE2Radar.Research;

/// <summary><c>--exchange-watch [--minutes 20] --out file</c> — READ-ONLY. Writes what the radar reads of the Currency Exchange every time it changes
/// (pair, quantities, gold, orders), and when the window opens and closes.</summary>
internal static class ExchangeWatch
{
    public static int Run(ProcessHandle process, MemoryReader r, string file, int minutes)
    {
        nint slot = 0;
        foreach (var pat in AobPatterns.GameStateRefs)
        {
            foreach (var s in AobScanner.ScanForResolvedAddresses(process, r, pat).Distinct())
                if (new Poe2Live(r, s).TryResolve(out _, out _, out _)) { slot = s; break; }
            if (slot != 0) break;
        }
        if (slot == 0) { Console.WriteLine("Chain not resolved."); return 1; }
        var live = new Poe2Live(r, slot); var ex = new Poe2CurrencyExchange(r); var last = ""; var end = DateTime.UtcNow.AddMinutes(minutes);
        while (DateTime.UtcNow < end)
        {
            if (live.TryResolve(out var igs, out _, out _))
            {
                var b = ex.Read(igs);
                string Side(IReadOnlyList<Poe2CurrencyExchange.StockEntry> l) => string.Join("  ", l.Select(e => $"{e.Get}:{e.Give} x{e.ListedCount}"));
                var now = b.Open ? $"want {b.WantQty} \"{b.Want}\" | have {b.HaveQty} \"{b.Have}\" | gold {b.Gold} | market {b.Market:0.####} | best {b.Best:0.####}\n    take: {Side(b.Offered)}\n    compete: {Side(b.Wanted)}" : "closed";
                if (now != last) { last = now; File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss} {now}\n"); }
            }
            Thread.Sleep(300);
        }
        return 0;
    }
}
