using System.Net.Http;
using POE2Radar.Core.Game;

namespace POE2Radar.Overlay;

/// <summary>
/// GGG's public list of the faction-war castles, one file per league. Asked for only while the Atlas is open, at most every
/// <see cref="Every"/>; a failure keeps the last list and waits. Sends the league name and nothing else.
/// </summary>
public sealed class CastleFeed
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(5);
    private const string Url = "https://web.poecdn.com/api/endgame-castles/";
    private const int MaxBytes = 2 << 20;

    private readonly HttpClient _http;
    private readonly object _gate = new();
    private string _league = "";
    private DateTime _next = DateTime.MinValue;
    private bool _busy;
    private volatile IReadOnlyList<AtlasCastle> _castles = Array.Empty<AtlasCastle>();
    private int _version;

    public CastleFeed(HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All })
            { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = MaxBytes };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("POE2Radar");
    }

    public IReadOnlyList<AtlasCastle> Castles => _castles;
    /// <summary>Goes up when the list changes, so the marks are rebuilt.</summary>
    public int Version => Volatile.Read(ref _version);
    public string Status { get; private set; } = "not asked yet";

    /// <summary>Call while the Atlas is open; returns at once and refreshes in the background when due.</summary>
    public void Poll(string league)
    {
        if (string.IsNullOrWhiteSpace(league)) return;
        lock (_gate)
        {
            if (league != _league) { _league = league; _next = DateTime.MinValue; _castles = Array.Empty<AtlasCastle>(); Interlocked.Increment(ref _version); }
            if (_busy || DateTime.UtcNow < _next) return;
            _busy = true; _next = DateTime.UtcNow + Every;
        }
        _ = Task.Run(() => Refresh(league));
    }

    public async Task Refresh(string league)
    {
        try
        {
            using var reply = await _http.GetAsync(Url + Uri.EscapeDataString(league)).ConfigureAwait(false);
            var list = reply.IsSuccessStatusCode ? AtlasCastles.Parse(await reply.Content.ReadAsStringAsync().ConfigureAwait(false)) : [];
            lock (_gate)
            {
                if (_league.Length > 0 && league != _league) return;       // the league changed meanwhile
                if (list.Count > 0) { _castles = list; Interlocked.Increment(ref _version); }
            }
            Say(list.Count > 0 ? $"{list.Count} castles" : reply.IsSuccessStatusCode ? "no castles in the answer" : $"the site answered {(int)reply.StatusCode}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { Say("could not reach the site: " + ex.GetType().Name); }
        finally { lock (_gate) _busy = false; }
    }

    private void Say(string status)
    {
        if (status != Status) Console.WriteLine($"[castles] {status}");
        Status = status;
    }
}
