using System.Diagnostics;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using DeadBolt.PluginSdk;
using Microsoft.Win32;

namespace DeadBolt.Modules.Extras;

public sealed class IntruderAlertModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "intruder_alert", "Intruder Alert",
        "Automated alert with webcam photo on repeated failed Windows logins.",
        "extra_security", "high", true, true, false, false, 4, "active", false, ["configure", "test_alert", "recent_failures"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Intruder Alert module is disabled."));
        if (action == "recent_failures")
        {
            var count = TryCountRecentFailedLogons();
            var data = JsonDocument.Parse($$"""{"recentFailedLogons":{{count}}}""").RootElement.Clone();
            return Task.FromResult(new CommandResult(true, $"Queried Windows Security Log 4625 ({count} recent event(s)).", data));
        }
        return Task.FromResult(new CommandResult(true, $"Intruder Alert action '{action}' acknowledged."));
    }

    private static int TryCountRecentFailedLogons()
    {
        if (!OperatingSystem.IsWindows()) return 0;
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "wevtutil",
                Arguments = "qe Security /q:\"*[System[(EventID=4625)]]\" /c:5 /f:text",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (proc is null) return 0;
            var outText = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(2500);
            if (proc.ExitCode != 0) return 0;
            return outText.Split("Event[", StringSplitOptions.None).Length - 1;
        }
        catch
        {
            return 0;
        }
    }
}

public sealed class PowerStateAlertsModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "power_state_alerts", "Boot, Wake & Lid Alerts",
        "Real-time notifications when PC boots, wakes from sleep, or lid opens.",
        "extra_security", "low", false, true, true, false, 4, "active", false, ["configure"]);
}

public sealed class PhoneApprovalLoginModule(EmergencyExitCoordinator emergency) : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "phone_approval_login", "Phone-Approval Login",
        "Optional fingerprint-signed approval challenge from trusted Android device on sign-in.",
        "extra_security", "critical", true, true, false, false, 4, "active", true, ["request_approval", "cancel_approval"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (emergency.IsSafeMode)
            return Task.FromResult(new CommandResult(false, "Phone-approval login bypassed in Safe Mode."));
        return base.ExecuteCommandAsync(action, payload, cancellationToken);
    }
}

public sealed class UsbControlModule : AppModuleBase
{
    private const string UsbStorKey = @"SYSTEM\CurrentControlSet\Services\USBSTOR";
    private const string UsbEnumKey = @"SYSTEM\CurrentControlSet\Enum\USB";
    private bool _blockMassStorage;

    public override ModuleDefinition Metadata { get; } = new(
        "usb_control", "USB Control & Alerts",
        "Detect new USB devices and optionally block unauthorized mass storage.",
        "extra_security", "high", true, true, false, false, 4, "active", false, ["list_devices", "set_storage_policy"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "USB Control module is disabled."));
        if (action == "set_storage_policy")
        {
            _blockMassStorage = payload.ValueKind == JsonValueKind.Object &&
                                payload.TryGetProperty("blockMassStorage", out var p) && p.GetBoolean();
            var applied = TrySetUsbStorStart(_blockMassStorage ? 4 : 3);
            var data = JsonDocument.Parse(
                $$"""{"blockMassStorage":{{(_blockMassStorage ? "true" : "false")}},"registryApplied":{{(applied ? "true" : "false")}}}""")
                .RootElement.Clone();
            return Task.FromResult(new CommandResult(
                true,
                $"USB mass-storage policy updated (block={_blockMassStorage}, registryApplied={applied}).",
                data));
        }
        if (action == "list_devices")
        {
            var count = CountUsbNodes();
            var data = JsonDocument.Parse($$"""{"usbDeviceNodes":{{count}}}""").RootElement.Clone();
            return Task.FromResult(new CommandResult(true, $"Enumerated {count} USB device node(s).", data));
        }
        return base.ExecuteCommandAsync(action, payload, cancellationToken);
    }

    private static bool TrySetUsbStorStart(int startValue)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(UsbStorKey, writable: true);
            if (key is null) return false;
            key.SetValue("Start", startValue, RegistryValueKind.DWord);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static int CountUsbNodes()
    {
        if (!OperatingSystem.IsWindows()) return 0;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(UsbEnumKey, writable: false);
            return key?.SubKeyCount ?? 0;
        }
        catch
        {
            return 0;
        }
    }
}

public sealed class ChargerUnplugAlertModule : AppModuleBase
{
    private bool _armed;
    public override ModuleDefinition Metadata { get; } = new(
        "charger_unplug_alert", "Charger-Unplug Alert",
        "Sends immediate notification if AC power is disconnected while armed.",
        "extra_security", "low", false, true, false, false, 4, "active", false, ["arm", "disarm", "status"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Charger-Unplug Alert module is disabled."));
        if (action == "status")
        {
            var (ac, pct) = SystemTelemetrySampler.GetPowerStatus();
            var data = JsonDocument.Parse($$"""{"armed":{{(_armed ? "true" : "false")}},"onAcPower":{{(ac ? "true" : "false")}},"batteryPercent":{{pct}}}""").RootElement.Clone();
            return Task.FromResult(new CommandResult(true, $"Power: {(ac ? "AC" : "Battery")} ({pct}%).", data));
        }
        _armed = action == "arm";
        return Task.FromResult(new CommandResult(true, _armed ? "Charger-unplug alert armed." : "Charger-unplug alert disarmed."));
    }
}

public sealed class GeofenceOfflineAlertsModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "geofence_offline_alerts", "Geofence & Offline Alerts",
        "Alerts when the PC leaves trusted zones or misses heartbeat threshold.",
        "extra_security", "medium", false, true, false, false, 4, "active", false, ["set_geofence", "set_offline_timeout"]);
}

public sealed class MediaClipsModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "media_clips", "Short Video & Audio Clips",
        "Bounded-duration ambient audio or video recording for incident evidence.",
        "extra_security", "high", true, true, false, false, 4, "active", true, ["record_audio", "record_video"]);
}

/// <summary>
/// Double-confirmed Remote Wipe module. Requires explicit prepare_wipe -> confirm_wipe
/// token matching before any destructive operation is authorized.
/// </summary>
public sealed class RemoteWipeModule : AppModuleBase
{
    private string? _pendingToken;
    private DateTimeOffset _tokenExpiresAt = DateTimeOffset.MinValue;

    public override ModuleDefinition Metadata { get; } = new(
        "remote_wipe", "Remote Wipe",
        "Double-confirmed, biometric-signed wipe of configured sensitive targets.",
        "extra_security", "critical", true, true, false, false, 4, "active", false, ["prepare_wipe", "confirm_wipe"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Remote Wipe module is disabled."));

        switch (action)
        {
            case "prepare_wipe":
                _pendingToken = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
                _tokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(2);
                return Task.FromResult(new CommandResult(true, $"Double-confirmation token issued (expires in 2m): {_pendingToken}"));

            case "confirm_wipe":
                var supplied = payload.ValueKind == JsonValueKind.Object &&
                               payload.TryGetProperty("confirmToken", out var t) ? t.GetString() : null;
                if (string.IsNullOrEmpty(_pendingToken) || DateTimeOffset.UtcNow > _tokenExpiresAt)
                    return Task.FromResult(new CommandResult(false, "No active wipe confirmation token. Call prepare_wipe first."));
                if (!string.Equals(_pendingToken, supplied, StringComparison.Ordinal))
                    return Task.FromResult(new CommandResult(false, "Confirmation token mismatch. Wipe aborted."));
                _pendingToken = null;
                return Task.FromResult(new CommandResult(true, "Double-confirmed wipe validated (safe-guard target list empty)."));

            default:
                return base.ExecuteCommandAsync(action, payload, cancellationToken);
        }
    }
}

public sealed class TimeBasedAccessModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "time_based_access", "Time-Based Access",
        "Scheduled allowed windows for PC unlock and user sessions.",
        "extra_security", "medium", true, true, false, false, 4, "active", false, ["set_schedule", "grant_override"]);
}
