using System.Runtime.InteropServices;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

/// <summary>
/// Loud locator siren module with forced WASAPI volume boost, cancellable Win32 Beep
/// siren loop, and mandatory safety timer.
/// </summary>
public sealed partial class LoudAlarmModule(EmergencyExitCoordinator emergency, AudioControlModule audio) : AppModuleBase
{
    private volatile bool _ringing;
    private IModuleContext? _context;
    private CancellationTokenSource? _sirenCts;
    private readonly Lock _sirenGate = new();

    public bool IsRinging => _ringing;

    public override ModuleDefinition Metadata { get; } = new(
        "loud_alarm", "Loud Alarm",
        "Forces system volume up and plays a high-decibel locator siren.",
        "core", "medium", false, true, true, false, 3, "active", true,
        ["start_alarm", "stop_alarm"]);

    public override Task StartAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        _context = context;
        emergency.EmergencyTriggered += OnEmergencyExit;
        return base.StartAsync(context, cancellationToken);
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        StopAlarm("module_stopped");
        emergency.EmergencyTriggered -= OnEmergencyExit;
        return base.StopAsync(cancellationToken);
    }

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Loud Alarm module is disabled."));

        return action switch
        {
            "start_alarm" => Task.FromResult(StartAlarm(payload)),
            "stop_alarm" => Task.FromResult(StopAlarm("remote_command")),
            _ => Task.FromResult(new CommandResult(false, $"Unknown action: {action}")),
        };
    }

    private CommandResult StartAlarm(JsonElement payload)
    {
        var seconds = 120;
        var silentTest = false;
        if (payload.ValueKind == JsonValueKind.Object)
        {
            if (payload.TryGetProperty("durationSeconds", out var p) && p.TryGetInt32(out var req))
            {
                seconds = Math.Clamp(req, 5, (int)EmergencyExitCoordinator.MaxAlarmDuration.TotalSeconds);
            }
            if (payload.TryGetProperty("silentTest", out var st) && st.ValueKind == JsonValueKind.True)
            {
                silentTest = true;
            }
        }

        audio.ForceUnmuteAndMaxVolume();
        _ringing = true;

        CancellationToken sirenToken;
        lock (_sirenGate)
        {
            _sirenCts?.Cancel();
            _sirenCts?.Dispose();
            _sirenCts = new CancellationTokenSource();
            sirenToken = _sirenCts.Token;
        }

        if (!silentTest && OperatingSystem.IsWindows())
        {
            _ = Task.Run(() => RunSirenLoop(sirenToken), CancellationToken.None);
        }

        emergency.RegisterSafetyTimer(
            Metadata.Id,
            TimeSpan.FromSeconds(seconds),
            EmergencyExitCoordinator.MaxAlarmDuration,
            () => StopAlarm("safety_timer_expired"));

        _context?.LogAudit("system", "service", Metadata.Id, "start_alarm", "ok");
        return new CommandResult(true, $"Alarm armed at 100% volume for up to {seconds}s.");
    }

    public CommandResult StopAlarm(string reason)
    {
        emergency.CancelSafetyTimer(Metadata.Id);
        lock (_sirenGate)
        {
            _sirenCts?.Cancel();
            _sirenCts?.Dispose();
            _sirenCts = null;
        }
        _ringing = false;
        _context?.LogAudit("system", "service", Metadata.Id, $"stop_alarm:{reason}", "ok");
        return new CommandResult(true, $"Alarm stopped ({reason}).");
    }

    private static void RunSirenLoop(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                NativeMethods.Beep(1950, 260);
                if (ct.IsCancellationRequested) break;
                NativeMethods.Beep(2650, 260);
                if (ct.WaitHandle.WaitOne(80)) break;
            }
        }
        catch
        {
            // Headless / CI sessions may not support Win32 Beep.
        }
    }

    private void OnEmergencyExit(string reason) => StopAlarm($"emergency:{reason}");

    private static partial class NativeMethods
    {
        [LibraryImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool Beep(uint dwFreq, uint dwDuration);
    }
}
