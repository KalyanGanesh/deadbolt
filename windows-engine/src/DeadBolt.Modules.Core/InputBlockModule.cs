using System.Runtime.InteropServices;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

/// <summary>
/// Keyboard &amp; Mouse Block with mandatory safety timer, Safe Mode bypass,
/// and instant release on Emergency Hotkey (Ctrl+Alt+Shift+U).
/// </summary>
public sealed partial class InputBlockModule(EmergencyExitCoordinator emergency) : AppModuleBase
{
    private volatile bool _isBlocking;
    private IModuleContext? _context;

    public bool IsBlocking => _isBlocking;

    public override ModuleDefinition Metadata { get; } = new(
        "input_block", "Keyboard & Mouse Block",
        "Temporarily lock local input devices with mandatory safety timer and emergency hotkey.",
        "core", "high", true, true, false, false, 3, "active", true,
        ["block_input", "unblock_input"]);

    public override Task StartAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        _context = context;
        emergency.EmergencyTriggered += OnEmergencyExit;
        return base.StartAsync(context, cancellationToken);
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        Unblock("module_stopped");
        emergency.EmergencyTriggered -= OnEmergencyExit;
        return base.StopAsync(cancellationToken);
    }

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Input Block module is disabled."));

        return action switch
        {
            "block_input" => Task.FromResult(Block(payload)),
            "unblock_input" => Task.FromResult(Unblock("remote_command")),
            _ => Task.FromResult(new CommandResult(false, $"Unknown action: {action}")),
        };
    }

    private CommandResult Block(JsonElement payload)
    {
        if (emergency.IsSafeMode)
        {
            return new CommandResult(false, "Input blocking is permanently bypassed in Windows Safe Mode.");
        }

        var seconds = 60;
        if (payload.ValueKind == JsonValueKind.Object &&
            payload.TryGetProperty("durationSeconds", out var durProp) &&
            durProp.TryGetInt32(out var requested))
        {
            seconds = Math.Clamp(requested, 5, (int)EmergencyExitCoordinator.MaxInputBlockDuration.TotalSeconds);
        }

        TrySetNativeBlock(true);
        _isBlocking = true;
        emergency.RegisterSafetyTimer(
            Metadata.Id,
            TimeSpan.FromSeconds(seconds),
            EmergencyExitCoordinator.MaxInputBlockDuration,
            () => Unblock("safety_timer_expired"));

        _context?.LogAudit("system", "service", Metadata.Id, "block_input", "ok");
        return new CommandResult(true, $"Input blocked for {seconds}s (auto-unlock timer armed; hotkey {EmergencyExitCoordinator.EmergencyHotkeyLabel}).");
    }

    public CommandResult Unblock(string reason)
    {
        emergency.CancelSafetyTimer(Metadata.Id);
        TrySetNativeBlock(false);
        _isBlocking = false;
        _context?.LogAudit("system", "service", Metadata.Id, $"unblock_input:{reason}", "ok");
        return new CommandResult(true, $"Input unblocked ({reason}).");
    }

    private void OnEmergencyExit(string reason) => Unblock($"emergency:{reason}");

    private static void TrySetNativeBlock(bool block)
    {
        try
        {
            NativeMethods.BlockInput(block);
        }
        catch
        {
            // Non-elevated dev sessions ignore BlockInput safely
        }
    }

    private static partial class NativeMethods
    {
        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool BlockInput([MarshalAs(UnmanagedType.Bool)] bool fBlockIt);
    }
}
