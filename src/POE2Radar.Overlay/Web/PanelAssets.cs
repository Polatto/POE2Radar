using System.Net;

namespace POE2Radar.Overlay.Web;

/// <summary>
/// Serves the control panel's files (Web/Panel/**), embedded in the exe. Set <c>POE2RADAR_PANEL_DIR</c> to that
/// source folder to serve them from disk instead: edit, press Ctrl+R in the panel, no rebuild.
/// </summary>
internal static class PanelAssets
{
    public const string Prefix = "/panel/";
    private const string ResourceRoot = "panel/";

    private static readonly string? DevDir =
        Environment.GetEnvironmentVariable("POE2RADAR_PANEL_DIR") is { Length: > 0 } d && Directory.Exists(d) ? Path.GetFullPath(d) : null;

    // MSBuild writes the sub-folder with a backslash, so index the real names by their URL form.
    private static readonly Dictionary<string, string> Resources = typeof(PanelAssets).Assembly.GetManifestResourceNames()
        .Where(n => n.StartsWith(ResourceRoot, StringComparison.Ordinal))
        .ToDictionary(n => n[ResourceRoot.Length..].Replace('\\', '/'), StringComparer.Ordinal);

    /// <summary>Write the file to the response; false when there is no such file (caller sends the 404).</summary>
    public static bool Serve(HttpListenerContext ctx, string name)
    {
        if (Read(name) is not { } bytes) return false;
        var type = Path.GetExtension(name) switch
        {
            ".html" => "text/html; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".js" => "text/javascript; charset=utf-8",
            ".svg" => "image/svg+xml",
            ".woff2" => "font/woff2",
            _ => "application/octet-stream",
        };
        ctx.Response.StatusCode = 200;
        ctx.Response.ContentType = type;
        ctx.Response.Headers["Cache-Control"] = "no-store";   // an updated exe must never mix with old files
        ctx.Response.Headers["Content-Security-Policy"] =
            "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'";
        ctx.Response.ContentLength64 = bytes.Length;
        ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
        ctx.Response.OutputStream.Close();
        return true;
    }

    private static byte[]? Read(string name)
    {
        if (DevDir != null)
        {
            var full = Path.GetFullPath(Path.Combine(DevDir, name));
            return full.StartsWith(DevDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(full)
                ? File.ReadAllBytes(full) : null;
        }
        if (!Resources.TryGetValue(name, out var res)) return null;
        using var s = typeof(PanelAssets).Assembly.GetManifestResourceStream(res)!;
        var buf = new byte[s.Length];
        s.ReadExactly(buf);
        return buf;
    }
}
