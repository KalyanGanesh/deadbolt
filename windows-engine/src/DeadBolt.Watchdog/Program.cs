using System.IO.Pipes;
using System.ServiceProcess;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;

// Dual-process Watchdog for DeadBolt.Service:
// Connects to \\.\pipe\DeadBolt.Watchdog.v1, exchanges heartbeats, and restarts
// the Windows Service if heartbeats stop unexpectedly (unless a maintenance flag exists).
using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

var maintenanceFlag = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
    DeadBoltConstants.ProgramDataSubdir,
    "state",
    "maintenance.flag");

var missedBeats = 0;
Console.WriteLine($"[Watchdog] Monitoring {DeadBoltConstants.ServiceName}...");

while (!cts.IsCancellationRequested)
{
    try
    {
        using var client = new NamedPipeClientStream(".", DeadBoltConstants.WatchdogPipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(3000, cts.Token).ConfigureAwait(false);
        missedBeats = 0;

        while (client.IsConnected && !cts.IsCancellationRequested)
        {
            var beat = new HeartbeatMessage("watchdog", Environment.ProcessId, DateTimeOffset.UtcNow.ToString("O"), "healthy");
            await IpcFraming.WriteFrameAsync(client, JsonSerializer.Serialize(beat, DeadBoltJsonContext.Default.HeartbeatMessage), cts.Token).ConfigureAwait(false);
            _ = await IpcFraming.ReadFrameAsync(client, cts.Token).ConfigureAwait(false);
            await Task.Delay(3000, cts.Token).ConfigureAwait(false);
        }
    }
    catch (OperationCanceledException)
    {
        break;
    }
    catch
    {
        missedBeats++;
        if (missedBeats >= 3 && !File.Exists(maintenanceFlag))
        {
            TryRestartService();
            missedBeats = 0;
        }
        await Task.Delay(2000, cts.Token).ConfigureAwait(false);
    }
}

static void TryRestartService()
{
    try
    {
        using var sc = new ServiceController(DeadBoltConstants.ServiceName);
        if (sc.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending)
        {
            sc.Start();
            Console.WriteLine("[Watchdog] Restarted DeadBoltService.");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[Watchdog] Unable to restart service (expected in dev non-service mode): {ex.Message}");
    }
}
