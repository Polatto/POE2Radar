using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using POE2Radar.Core;
using POE2Radar.Overlay;
using POE2Radar.Overlay.Diagnostics;

if (Thread.CurrentThread.Name == null) Thread.CurrentThread.Name = "Main";
// The exe is a windowed app (no console). --console brings the live output back for debugging; the session log
// (logs\radar-*.log) gets everything either way.
if (args.Contains("--console")) AllocConsole();
// Tee console output into logs\radar-<session>.log (+ crash hooks) for bug reports — see README "Diagnostics".
RadarLog.Init();

Console.WriteLine("POE2Radar — map/radar overlay");
Console.WriteLine("=============================");

var pidIndex = Array.IndexOf(args, "--pid");
var pid = 0;
if (pidIndex >= 0 && (pidIndex + 1 == args.Length || !int.TryParse(args[pidIndex + 1], out pid)))
{
    Console.Error.WriteLine("--pid requires a numeric game process ID.");
    return 1;
}

// Opening the exe twice brings the running panel to the front. (--pid = deliberate second instance.)
EventWaitHandle? showSignal = null;
Thread? showThread = null;
var stopSignal = false;
if (pidIndex < 0)
{
    try
    {
        showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\POE2Radar.ShowPanel", out var first);
        if (!first) { showSignal.Set(); return 0; }
    }
    catch (UnauthorizedAccessException) { return 0; }   // already running elevated: its window can't be signalled from here
}

using var quit = new ManualResetEventSlim();
RadarApp? app = null;
var elevate = false;

using var panel = args.Contains("--no-panel") ? null : new PanelWindow();
if (panel != null)
{
    panel.QuitRequested += () => { quit.Set(); app?.RequestShutdown(); };
    panel.ElevateRequested += () => { elevate = true; quit.Set(); };
    if (showSignal != null)
    {
        showThread = new Thread(() => { while (showSignal.WaitOne() && !Volatile.Read(ref stopSignal)) panel.Show(); }) { IsBackground = true, Name = "POE2Radar.ShowSignal" };
        showThread.Start();
    }
}
Console.CancelKeyPress += (_, e) => { e.Cancel = true; quit.Set(); app?.RequestShutdown(); };

// Attach. With the panel open we wait for the game (and for a character in a zone) instead of exiting.
ProcessHandle? process = null;
MemoryReader? reader = null;
nint slot = 0;
while (!quit.IsSet)
{
    var exitCode = 1;
    try
    {
        process = pidIndex < 0 ? ProcessHandle.AttachToPoE() : ProcessHandle.AttachToProcess(pid);
        if (process is null)
        {
            if (panel is null) Console.Error.WriteLine("PoE2 not running (no matching process found).");
            panel?.ShowWaiting("Abra o Path of Exile 2", "O radar começa sozinho assim que o jogo abrir. Pode deixar esta janela aqui.");
        }
        else
        {
            Console.WriteLine($"Attached to {process.ProcessName} (PID {process.ProcessId})");
            RadarLog.NoteAttach(process.ProcessName, process.ProcessId, process.MainModuleBase, process.MainModuleSize);
            reader = new MemoryReader(process);
            slot = Bootstrap.ResolveGameStateSlot(process, reader);
            if (slot != 0) break;
            exitCode = 2;
            panel?.ShowWaiting("Entre no jogo com o seu personagem",
                "O jogo está aberto, mas ainda na tela de login ou de personagem. Se você já está em uma área e esta mensagem não sai, o jogo atualizou e o radar precisa de uma versão nova.");
        }
    }
    catch (Win32Exception ex) when (panel != null)
    {
        Console.Error.WriteLine($"Attach failed: {ex.Message}");
        if (Environment.IsPrivilegedProcess)
            panel.ShowWaiting("Não consegui ler o jogo", $"O Windows recusou o acesso ({ex.Message}). Tentando de novo.");
        else
            panel.ShowWaiting("Falta permissão de administrador", "O Windows só deixa ler o jogo com o radar aberto como administrador.", offerElevate: true);
    }
    process?.Dispose();
    process = null;
    if (panel is null) return exitCode;
    quit.Wait(TimeSpan.FromSeconds(5));
}

if (process is null || reader is null)
{
    if (elevate)
    {
        // Let the elevated copy become the first instance. The event only goes away once nobody waits on it, so its thread ends first.
        Volatile.Write(ref stopSignal, true);
        showSignal?.Set();
        showThread?.Join(1000);
        showSignal?.Dispose();
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" })?.Dispose(); }
        catch (Win32Exception ex) { Console.Error.WriteLine($"Elevation cancelled: {ex.Message}"); }
    }
    RadarLog.Shutdown();
    return 0;
}

Console.WriteLine();
Console.WriteLine("Radar running. Open the in-game map to see terrain + entities.");
Console.WriteLine("Atlas: open it in-game; rings are auto-positioned. F10 over a tile = inspect its map/content/biome.");
Console.WriteLine("Ctrl+C to exit.");

using (process)
using (app = new RadarApp(process, reader, slot, panel: panel))
{
    if (quit.IsSet) app.RequestShutdown();
    app.Run();
}

Console.WriteLine("Done.");
RadarLog.Shutdown();
return 0;

[DllImport("kernel32.dll")] static extern bool AllocConsole();
