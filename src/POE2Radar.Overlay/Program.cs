using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using POE2Radar.Core;
using POE2Radar.Overlay;
using POE2Radar.Overlay.Diagnostics;

// The whole interface is in English, so numbers are too (0.39, 1,000), whatever the Windows region.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (Thread.CurrentThread.Name == null) Thread.CurrentThread.Name = "Main";
// The exe is a windowed app (no console). --console brings the live output back for debugging; the session log
// (logs\radar-*.log) gets everything either way.
if (args.Contains("--console")) AllocConsole();
// Tee console output into logs\radar-<session>.log (+ crash hooks) for bug reports — see README "Diagnostics".
RadarLog.Init();

Console.WriteLine("PoE2 Round Radar Plus: map and radar overlay");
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
            panel?.ShowWaiting("Open Path of Exile 2", "The radar starts on its own as soon as the game opens. You can leave this window here.");
        }
        else
        {
            Console.WriteLine($"Attached to {process.ProcessName} (PID {process.ProcessId})");
            RadarLog.NoteAttach(process.ProcessName, process.ProcessId, process.MainModuleBase, process.MainModuleSize);
            reader = new MemoryReader(process);
            slot = Bootstrap.ResolveGameStateSlot(process, reader);
            if (slot != 0) break;
            exitCode = 2;
            panel?.ShowWaiting("Enter the game with your character",
                "The game is open, but still at the login or character screen. If you are already in an area and this message stays, the game was updated and the radar needs a new version.");
        }
    }
    catch (Win32Exception ex) when (panel != null)
    {
        Console.Error.WriteLine($"Attach failed: {ex.Message}");
        if (Environment.IsPrivilegedProcess)
            panel.ShowWaiting("Could not read the game", $"Windows denied access ({ex.Message}). Trying again.");
        else
            panel.ShowWaiting("Administrator permission needed", "Windows only lets the radar read the game when it runs as administrator.", offerElevate: true);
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
