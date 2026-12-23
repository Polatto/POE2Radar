using System.Net;

namespace POE2Radar.Overlay;

/// <summary>The panel's page before the game is attached (no API server yet, so it is fully inline).</summary>
internal static class WaitingPage
{
    public static string Html(string title, string help, bool offerElevate) => Page
        .Replace("%title%", WebUtility.HtmlEncode(title))
        .Replace("%help%", WebUtility.HtmlEncode(help))
        .Replace("%elevate%", offerElevate ? "<button class=\"main\" onclick=\"chrome.webview.postMessage('elevate')\">Reabrir como administrador</button>" : "");

    private const string Page = """
<!DOCTYPE html>
<html lang="pt-BR"><head><meta charset="utf-8"><title>POE2Radar</title>
<style>
  :root{color-scheme:dark}
  body{margin:0;height:100vh;display:grid;place-content:center;justify-items:start;gap:12px;padding:0 48px;
    background:#15181c;color:#ede8dc;font:16px/1.5 "Segoe UI",system-ui,sans-serif;user-select:none}
  svg{width:72px;height:72px;margin-bottom:8px}
  .sweep{transform-origin:32px 32px;animation:spin 4s linear infinite}
  @keyframes spin{to{transform:rotate(360deg)}}
  @media (prefers-reduced-motion:reduce){.sweep{animation:none}}
  h1{margin:0;font-size:26px;font-weight:600;line-height:1.2}
  p{margin:0;max-width:52ch;color:#a7abb0}
  div{display:flex;gap:8px;margin-top:12px}
  button{font:inherit;min-height:40px;padding:8px 16px;border-radius:4px;border:1px solid #39414b;background:none;color:#ede8dc;cursor:pointer}
  button:hover{background:#272c33} button.main{background:#86bed8;border-color:#86bed8;color:#0d1a21;font-weight:600}
  button.main:hover{background:#a9d4e8} :focus-visible{outline:2px solid #86bed8;outline-offset:2px}
</style></head><body>
<svg viewBox="0 0 64 64" fill="none" aria-hidden="true">
  <path d="M32 14 60 32 32 50 4 32Z" stroke="#39414b" stroke-width="2"/>
  <g class="sweep"><path d="M32 32V8" stroke="#86bed8" stroke-width="3" stroke-linecap="round"/></g>
  <circle cx="32" cy="32" r="4" fill="#ede8dc"/>
</svg>
<h1>%title%</h1>
<p>%help%</p>
<div>%elevate%<button onclick="chrome.webview.postMessage('quit')">Fechar</button></div>
</body></html>
""";
}
