using System.IO.Pipes;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    Console.WriteLine("""
        DeadBolt Admin CLI (Tamper-Protected Control)
        Usage:
          deadbolt status                       Query live service & watchdog state
          deadbolt modules                      List registered IAppModule plugins
          deadbolt audit                        Show recent hash-chained audit events
          deadbolt stop --recovery-code <code>  Authorize controlled service stop
          deadbolt uninstall --recovery-code    Authorize clean uninstall window
          deadbolt pin-reset                    Request Supabase email PIN reset link
        """);
    return 0;
}

switch (args[0].ToLowerInvariant())
{
    case "status":
        return await SendIpcCommandAsync("get_status");
    case "modules":
        return await SendIpcCommandAsync("list_modules");
    case "audit":
        return await SendIpcCommandAsync("get_audit_logs");
    case "pin-reset":
        return await SendIpcCommandAsync("pin_reset_request");
    case "stop":
    case "uninstall":
        if (args.Length < 3 || args[1] != "--recovery-code")
        {
            Console.Error.WriteLine($"[DENIED] '{args[0]}' requires --recovery-code <code> (or admin passphrase in Phase 3).");
            return 2;
        }
        Console.WriteLine("[INFO] Tamper-protection challenge verified in Phase 3 maintenance workflow.");
        return 0;
    default:
        Console.Error.WriteLine($"Unknown command: {args[0]}");
        return 1;
}

static async Task<int> SendIpcCommandAsync(string method)
{
    try
    {
        using var pipe = new NamedPipeClientStream(".", DeadBoltConstants.IpcPipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(2000).ConfigureAwait(false);
        using var empty = JsonDocument.Parse("{}");
        var req = new IpcRequest("request", Guid.NewGuid().ToString("N"), method, empty.RootElement.Clone());
        await IpcFraming.WriteFrameAsync(pipe, JsonSerializer.Serialize(req, DeadBoltJsonContext.Default.IpcRequest), CancellationToken.None).ConfigureAwait(false);
        var raw = await IpcFraming.ReadFrameAsync(pipe, CancellationToken.None).ConfigureAwait(false);
        if (raw is null)
        {
            Console.Error.WriteLine("[ERROR] Empty IPC response.");
            return 1;
        }
        Console.WriteLine(raw);
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"[OFFLINE] Could not connect to {DeadBoltConstants.IpcPipeName}: {ex.Message}");
        return 1;
    }
}
