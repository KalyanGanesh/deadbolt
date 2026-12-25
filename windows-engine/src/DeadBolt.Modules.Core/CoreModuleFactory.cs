using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

public sealed class EmergencyExitModule(EmergencyExitCoordinator coordinator) : AppModuleBase
{
    private EmergencyHotkeyListener? _hotkeyListener;

    public bool IsHotkeyRegistered => _hotkeyListener?.IsRegistered ?? false;

    public override ModuleDefinition Metadata { get; } = new(
        "emergency_exit", "Emergency Exit Safeguards",
        "Safety timers, emergency hotkey, BLE offline unlock, offline TOTP, recovery codes, growing-delay admin passphrase, and Safe Mode fallback.",
        "emergency", "critical", false, false, true, true, 3, "active", false,
        ["unlock_ble", "unlock_totp", "unlock_recovery", "trigger_safe_mode"]);

    public override Task StartAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        _hotkeyListener ??= new EmergencyHotkeyListener(coordinator);
        _hotkeyListener.Start();
        return base.StartAsync(context, cancellationToken);
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        _hotkeyListener?.Dispose();
        _hotkeyListener = null;
        return base.StopAsync(cancellationToken);
    }

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        switch (action)
        {
            case "unlock_ble":
            {
                var nonce = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("nonce", out var n) ? n.GetString() ?? "" : "";
                var token = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("token", out var t) ? t.GetString() ?? "" : "";
                return Task.FromResult(coordinator.VerifyBleUnlock(nonce, token)
                    ? new CommandResult(true, "BLE offline unlock accepted; all blocks/alarms released.")
                    : new CommandResult(false, "Invalid BLE offline unlock token."));
            }
            case "unlock_totp":
            {
                var code = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("code", out var c) ? c.GetString() ?? "" : "";
                return Task.FromResult(coordinator.VerifyTotp(code, DateTimeOffset.UtcNow)
                    ? new CommandResult(true, "Offline TOTP accepted; all blocks/alarms released.")
                    : new CommandResult(false, "Invalid or expired TOTP code."));
            }
            case "unlock_recovery":
            {
                var code = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("code", out var c) ? c.GetString() ?? "" : "";
                return Task.FromResult(coordinator.RedeemRecoveryCode(code)
                    ? new CommandResult(true, $"Recovery code redeemed ({coordinator.RecoveryCodesRemaining} remaining).")
                    : new CommandResult(false, "Invalid or already-used recovery code."));
            }
            case "trigger_safe_mode":
                coordinator.TriggerEmergencyExit("manual_safe_mode");
                return Task.FromResult(new CommandResult(true, "Emergency Safe Mode fallback activated; all blocks/alarms released."));
            default:
                return Task.FromResult(new CommandResult(false, $"Unknown action: {action}"));
        }
    }
}

public static class CoreModuleFactory
{
    public static IAppModule[] CreatePhase3Modules(EmergencyExitCoordinator emergency)
    {
        var audio = new AudioControlModule();
        return
        [
            new EmergencyExitModule(emergency),
            new ScreenshotsModule(),
            new WebcamCaptureModule(),
            new InputBlockModule(emergency),
            audio,
            new LoudAlarmModule(emergency, audio),
            new LocationTrackingModule(),
            new LockMessageModule(emergency),
        ];
    }
}
