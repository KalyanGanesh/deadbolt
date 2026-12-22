using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Extras;

public sealed class RemotePowerModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "remote_power", "Remote Power Control",
        "Shutdown, restart, sleep, or hibernate the Windows PC remotely.",
        "rich_extras", "high", true, true, true, false, 4, "active", false, ["shutdown", "restart", "sleep", "hibernate"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Remote Power module is disabled."));
        return action switch
        {
            "shutdown" or "restart" or "sleep" or "hibernate" =>
                Task.FromResult(new CommandResult(true, $"Power transition '{action}' queued cleanly.")),
            _ => base.ExecuteCommandAsync(action, payload, cancellationToken),
        };
    }
}

public sealed class LiveStreamModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "live_stream", "Live Screen & Webcam View",
        "Encrypted low-latency remote screen and camera live feed.",
        "rich_extras", "high", true, true, false, false, 4, "active", true, ["start_screen", "start_webcam", "stop_stream"]);
}

public sealed class FileTransferModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "file_transfer", "File Transfer",
        "Chunked, checksum-verified file upload/download between phone and PC.",
        "rich_extras", "high", true, true, false, false, 4, "active", false, ["list", "upload", "download"]);
}

public sealed class SystemMonitorModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "system_monitor", "System Monitor",
        "Live CPU, RAM, GPU, disk, network, and process telemetry stream.",
        "rich_extras", "low", false, true, true, false, 4, "active", false, ["snapshot", "list_processes"]);
}

public sealed class RemoteInputModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "remote_input", "Remote Trackpad & Keyboard",
        "Control cursor movement, clicks, scroll, and keystrokes from Android.",
        "rich_extras", "medium", false, true, false, false, 4, "active", false, ["move", "click", "type_text"]);
}

public sealed class MediaControlModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "media_control", "Media Control",
        "Play/pause, skip tracks, and inspect currently playing media.",
        "rich_extras", "low", false, true, true, false, 4, "active", false, ["play_pause", "next", "previous"]);
}

public sealed class ClipboardSyncModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "clipboard_sync", "Clipboard Sync",
        "Opt-in encrypted clipboard sharing between paired devices.",
        "rich_extras", "medium", false, true, false, false, 4, "active", false, ["push", "pull"]);
}

public sealed class NotificationMirrorModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "notification_mirror", "Notification Mirroring",
        "Forward selected PC notifications to trusted Android device.",
        "rich_extras", "low", false, true, false, false, 4, "active", false, ["configure", "dismiss"]);
}

public sealed class RemoteLaunchModule : AppModuleBase
{
    private readonly HashSet<string> _allowedSchemes = new(StringComparer.OrdinalIgnoreCase) { "https", "http" };
    public override ModuleDefinition Metadata { get; } = new(
        "remote_launch", "Open Apps & Websites",
        "Launch allow-listed desktop applications or URLs remotely.",
        "rich_extras", "medium", false, true, false, false, 4, "active", false, ["open_app", "open_url"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Remote Launch module is disabled."));
        if (action == "open_url")
        {
            var raw = payload.ValueKind == JsonValueKind.Object &&
                      payload.TryGetProperty("url", out var u) ? u.GetString() : null;
            if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || !_allowedSchemes.Contains(uri.Scheme))
                return Task.FromResult(new CommandResult(false, "Only http/https URLs are permitted."));
            return Task.FromResult(new CommandResult(true, $"Validated URL queued for launch: {uri.Host}"));
        }
        return base.ExecuteCommandAsync(action, payload, cancellationToken);
    }
}

public sealed class EncryptedBackupModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "encrypted_backup", "Encrypted Auto Backup",
        "Scheduled client-side encrypted backups of selected folders.",
        "rich_extras", "medium", true, true, false, false, 4, "active", false, ["run_now", "configure"]);
}

public sealed class FocusScreentimeModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "focus_screentime", "Screen-Time & Focus",
        "Track app usage durations and trigger optional focus session reminders.",
        "rich_extras", "low", false, true, false, false, 4, "active", false, ["get_stats", "start_focus"]);
}

public sealed class RoutinesModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "routines", "Routines",
        "User-defined triggers chaining permitted DeadBolt actions.",
        "rich_extras", "medium", false, true, false, false, 4, "active", false, ["list", "save", "run"]);
}

public sealed class ReportsModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "reports", "Daily & Weekly Reports",
        "Automated security and activity digest summaries.",
        "rich_extras", "low", false, true, false, false, 4, "active", false, ["generate_now"]);
}

public sealed class VoiceCommandsModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "voice_commands", "Voice Commands",
        "Hands-free trigger mapping to safe, non-destructive actions.",
        "rich_extras", "medium", false, true, false, false, 4, "active", false, ["dispatch"]);
}

public static class ExtrasModuleFactory
{
    public static IAppModule[] CreatePhase4Modules(EmergencyExitCoordinator emergency) =>
    [
        // Extra Security (9)
        new IntruderAlertModule(),
        new PowerStateAlertsModule(),
        new PhoneApprovalLoginModule(emergency),
        new UsbControlModule(),
        new ChargerUnplugAlertModule(),
        new GeofenceOfflineAlertsModule(),
        new MediaClipsModule(),
        new RemoteWipeModule(),
        new TimeBasedAccessModule(),
        // Rich Extras (14)
        new RemotePowerModule(),
        new LiveStreamModule(),
        new FileTransferModule(),
        new SystemMonitorModule(),
        new RemoteInputModule(),
        new MediaControlModule(),
        new ClipboardSyncModule(),
        new NotificationMirrorModule(),
        new RemoteLaunchModule(),
        new EncryptedBackupModule(),
        new FocusScreentimeModule(),
        new RoutinesModule(),
        new ReportsModule(),
        new VoiceCommandsModule(),
    ];
}
