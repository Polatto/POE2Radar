using System.Net.Http;
using System.Text.Json;
using POE2Radar.Core.Game;

namespace POE2Radar.Overlay.Pricing;

/// <summary>
/// GGG's public record of the Currency Exchange, one file per hour with every league. Asked for only while the exchange is open, once per hour; a failure
/// keeps the last prices for a while and waits. Sends nothing but the hour.
/// </summary>
public sealed class ExchangeFeed
{
    private const string Url = "https://web.poecdn.com/api/currency-exchange/poe2/";
    private const int MaxBytes = 32 << 20;      // 4 MB on 2026-12-26
    private const int Oldest = 3;               // hours back it is still worth showing

    private readonly HttpClient _http;
    private readonly object _gate = new();
    private string _league = "";
    private DateTime _next = DateTime.MinValue;
    private bool _busy;
    private volatile Loaded? _loaded;
    private sealed record Loaded(string League, long Hour, ExchangeRates Rates);

    public ExchangeFeed(HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All })
            { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = MaxBytes };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("POE2Radar");
    }

    /// <summary>The last full hour, or null when there is none recent enough.</summary>
    public ExchangeRates? Rates => _loaded is { } l && ThisHour() - l.Hour <= Oldest * 3600 ? l.Rates : null;
    /// <summary>The first answer has not come yet.</summary>
    public bool Waiting { get; private set; } = true;
    public string Status { get; private set; } = "not asked yet";

    private static long ThisHour() => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 3600 * 3600;

    /// <summary>Call while the exchange is open; returns at once and refreshes in the background when due.</summary>
    public void Poll(string league)
    {
        if (string.IsNullOrWhiteSpace(league)) return;
        lock (_gate)
        {
            if (league != _league) { _league = league; _next = DateTime.MinValue; _loaded = null; Waiting = true; }
            if (_busy || DateTime.UtcNow < _next || _loaded is { } l && l.Hour >= ThisHour() - 3600) return;
            _busy = true; _next = DateTime.UtcNow + TimeSpan.FromMinutes(3);
        }
        _ = Task.Run(() => Refresh(league));
    }

    public async Task Refresh(string league)
    {
        try
        {
            var now = ThisHour();
            for (var back = 1; back <= Oldest; back++)      // the last hour's file may not be out yet
            {
                var hour = now - back * 3600;
                if (_loaded is { } have && have.League == league && have.Hour >= hour) return;
                using var reply = await _http.GetAsync(Url + hour).ConfigureAwait(false);
                if (!reply.IsSuccessStatusCode) { Say($"the site answered {(int)reply.StatusCode}"); return; }
                using var s = await reply.Content.ReadAsStreamAsync().ConfigureAwait(false);
                using var doc = await JsonDocument.ParseAsync(s).ConfigureAwait(false);
                if (Parse(doc.RootElement, league) is not { } rates) continue;
                lock (_gate) { if (_league.Length > 0 && league != _league) return; _loaded = new Loaded(league, hour, rates); }
                Say($"{rates.Rates.Count} prices, {back} h ago");
                return;
            }
            Say("no trades in the answer");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException) { Say("could not read the site: " + ex.GetType().Name); }
        finally { lock (_gate) { _busy = false; if (league == _league) Waiting = false; } }
    }

    /// <summary>Averages by volume of one league, each item against each currency; null when the league has none.</summary>
    public static ExchangeRates? Parse(JsonElement root, string league)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("markets", out var markets) || markets.ValueKind != JsonValueKind.Array) return null;
        var bases = ItemTables.Shared.Bases; var pairs = new Dictionary<(string Item, string Currency), (double Items, double Paid)>();
        foreach (var m in markets.EnumerateArray())
        {
            if (!m.TryGetProperty("league", out var l) || l.GetString() != league || !m.TryGetProperty("market_pair", out var p) || p.GetArrayLength() != 2 || !m.TryGetProperty("volume_traded", out var v)) continue;
            string a = p[0].GetString() ?? "", b = p[1].GetString() ?? "";
            if (!bases.TryGetValue(a, out var ia) || !bases.TryGetValue(b, out var ib) || !v.TryGetProperty(a, out var na) || !v.TryGetProperty(b, out var nb)) continue;
            double va = na.GetDouble(), vb = nb.GetDouble();
            if (va <= 0 || vb <= 0) continue;
            if (Array.IndexOf(ExchangeAdvisor.Currencies, ib.Name) >= 0) pairs[(ia.Name, ib.Name)] = (va, vb);
            if (Array.IndexOf(ExchangeAdvisor.Currencies, ia.Name) >= 0) pairs[(ib.Name, ia.Name)] = (vb, va);
        }
        var divine = new Dictionary<string, double> { [ExchangeAdvisor.Divine] = 1 };
        foreach (var c in ExchangeAdvisor.Currencies) if (pairs.TryGetValue((c, ExchangeAdvisor.Divine), out var x)) divine[c] = x.Paid / x.Items;
        var rates = new Dictionary<(string, string), ExchangeRate>();
        foreach (var (k, x) in pairs) if (divine.TryGetValue(k.Currency, out var worth)) rates[k] = new ExchangeRate(x.Paid / x.Items, x.Paid * worth);
        return rates.Count > 0 ? new ExchangeRates(rates, divine) : null;
    }

    private void Say(string status)
    {
        if (status != Status) Console.WriteLine($"[exchange] {status}");
        Status = status;
    }
}
