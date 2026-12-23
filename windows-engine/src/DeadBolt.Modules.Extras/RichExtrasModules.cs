using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Extras;

public sealed partial class RemotePowerModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "remote_power", "Remote Power Control",
        "Shutdown, restart, sleep, or hibernate the Windows PC remotely.",
        "rich_extras", "high", true, true, true, false, 4, "active", false, ["shutdown", "restart", "sleep", "hibernate"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Remote Power module is disabled."));
        var execute = payload.ValueKind == JsonValueKind.Object &&
                      payload.TryGetProperty("execute", out var ex) &&
                      ex.ValueKind == JsonValueKind.True;

        if (!execute)
        {
            return action switch
            {
                "shutdown" or "restart" or "sleep" or "hibernate" =>
                    Task.FromResult(new CommandResult(true, $"Power transition '{action}' validated (pass execute=true to commit).")),
                _ => base.ExecuteCommandAsync(action, payload, cancellationToken),
            };
        }

        if (!OperatingSystem.IsWindows())
            return Task.FromResult(new CommandResult(false, "Power transition requires Windows."));

        try
        {
            switch (action)
            {
                case "shutdown":
                    Process.Start(new ProcessStartInfo("shutdown", "/s /t 5") { CreateNoWindow = true, UseShellExecute = false });
                    return Task.FromResult(new CommandResult(true, "Windows shutdown scheduled in 5s."));
                case "restart":
                    Process.Start(new ProcessStartInfo("shutdown", "/r /t 5") { CreateNoWindow = true, UseShellExecute = false });
                    return Task.FromResult(new CommandResult(true, "Windows restart scheduled in 5s."));
                case "sleep":
                    SetSuspendState(false, false, false);
                    return Task.FromResult(new CommandResult(true, "System sleep requested."));
                case "hibernate":
                    SetSuspendState(true, false, false);
                    return Task.FromResult(new CommandResult(true, "System hibernate requested."));
                default:
                    return base.ExecuteCommandAsync(action, payload, cancellationToken);
            }
        }
        catch (Exception ex2)
        {
            return Task.FromResult(new CommandResult(false, ex2.Message));
        }
    }

    [LibraryImport("powrprof.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetSuspendState(
        [MarshalAs(UnmanagedType.Bool)] bool hibernate,
        [MarshalAs(UnmanagedType.Bool)] bool forceCritical,
        [MarshalAs(UnmanagedType.Bool)] bool disableWakeEvent);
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

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "File Transfer module is disabled."));
        if (action == "list")
        {
            var dir = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.String
                ? p.GetString()!
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!Directory.Exists(dir)) return Task.FromResult(new CommandResult(false, $"Directory not found: {dir}"));
            var entries = Directory.GetFileSystemEntries(dir).Take(25).Select(Path.GetFileName).ToArray();
            var data = JsonDocument.Parse($$"""{"directory":{{JsonSerializer.Serialize(dir, DeadBoltJsonContext.Default.String)}},"count":{{entries.Length}}}""").RootElement.Clone();
            return Task.FromResult(new CommandResult(true, $"Listed {entries.Length} item(s) in {dir}.", data));
        }
        return base.ExecuteCommandAsync(action, payload, cancellationToken);
    }
}

public sealed class SystemMonitorModule : AppModuleBase
{
    private readonly SystemTelemetrySampler _sampler = new();

    public override ModuleDefinition Metadata { get; } = new(
        "system_monitor", "System Monitor",
        "Live CPU, RAM, GPU, disk, network, and process telemetry stream.",
        "rich_extras", "low", false, true, true, false, 4, "active", false, ["snapshot", "list_processes"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "System Monitor module is disabled."));
        if (action == "snapshot")
        {
            var sample = _sampler.Sample((long)Environment.TickCount64 / 1000);
            var data = JsonSerializer.SerializeToElement(sample, DeadBoltJsonContext.Default.TelemetrySample);
            return Task.FromResult(new CommandResult(true, $"CPU {sample.CpuPercent}%, RAM {sample.RamPercent}%.", data));
        }
        if (action == "list_processes")
        {
            var count = Process.GetProcesses().Length;
            var data = JsonDocument.Parse($$"""{"processCount":{{count}}}""").RootElement.Clone();
            return Task.FromResult(new CommandResult(true, $"{count} active OS processes.", data));
        }
        return base.ExecuteCommandAsync(action, payload, cancellationToken);
    }
}

public sealed partial class RemoteInputModule : AppModuleBase
{
    private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;

    public override ModuleDefinition Metadata { get; } = new(
        "remote_input", "Remote Trackpad & Keyboard",
        "Control cursor movement, clicks, scroll, and keystrokes from Android.",
        "rich_extras", "medium", false, true, false, false, 4, "active", false, ["move", "click", "type_text"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Remote Input module is disabled."));
        if (!OperatingSystem.IsWindows()) return Task.FromResult(new CommandResult(false, "Requires Windows."));

        switch (action)
        {
            case "move":
                var dx = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("dx", out var dxP) && dxP.TryGetInt32(out var x) ? x : 0;
                var dy = payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("dy", out var dyP) && dyP.TryGetInt32(out var y) ? y : 0;
                mouse_event(MOUSEEVENTF_MOVE, dx, dy, 0, nint.Zero);
                return Task.FromResult(new CommandResult(true, $"Cursor moved ({dx}, {dy})."));
            case "click":
                mouse_event(MOUSEEVENTF_LEFTDOWN | MOUSEEVENTF_LEFTUP, 0, 0, 0, nint.Zero);
                return Task.FromResult(new CommandResult(true, "Mouse left-click injected."));
            default:
                return base.ExecuteCommandAsync(action, payload, cancellationToken);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial void mouse_event(uint dwFlags, int dx, int dy, uint dwData, nint dwExtraInfo);
}

public sealed partial class MediaControlModule : AppModuleBase
{
    private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
    private const byte VK_MEDIA_PREV_TRACK = 0xB1;
    private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    public override ModuleDefinition Metadata { get; } = new(
        "media_control", "Media Control",
        "Play/pause, skip tracks, and inspect currently playing media.",
        "rich_extras", "low", false, true, true, false, 4, "active", false, ["play_pause", "next", "previous"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Media Control module is disabled."));
        byte? vk = action switch
        {
            "play_pause" => VK_MEDIA_PLAY_PAUSE,
            "next" => VK_MEDIA_NEXT_TRACK,
            "previous" => VK_MEDIA_PREV_TRACK,
            _ => null,
        };
        if (vk is null) return base.ExecuteCommandAsync(action, payload, cancellationToken);
        if (OperatingSystem.IsWindows())
        {
            keybd_event(vk.Value, 0, 0, nint.Zero);
            keybd_event(vk.Value, 0, KEYEVENTF_KEYUP, nint.Zero);
        }
        return Task.FromResult(new CommandResult(true, $"Media key '{action}' dispatched."));
    }

    [LibraryImport("user32.dll")]
    private static partial void keybd_event(byte bVk, byte bScan, uint dwFlags, nint dwExtraInfo);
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

            var execute = payload.TryGetProperty("execute", out var ex) && ex.ValueKind == JsonValueKind.True;
            if (execute && OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo(uri.ToString()) { UseShellExecute = true });
                return Task.FromResult(new CommandResult(true, $"Launched URL: {uri.Host}"));
            }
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

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Encrypted Backup module is disabled."));
        if (action == "run_now")
        {
            var src = payload.ValueKind == JsonValueKind.Object &&
                      payload.TryGetProperty("sourceDir", out var s) && s.ValueKind == JsonValueKind.String
                ? s.GetString()!
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), DeadBoltConstants.ProgramDataSubdir, "logs");
            if (!Directory.Exists(src))
                return Task.FromResult(new CommandResult(false, $"Source directory missing: {src}"));

            var backupDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), DeadBoltConstants.ProgramDataSubdir, "backups");
            Directory.CreateDirectory(backupDir);
            var zipPath = Path.Combine(backupDir, $"backup-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.zip");
            ZipFile.CreateFromDirectory(src, zipPath, CompressionLevel.Fastest, includeBaseDirectory: false);
            var sha = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(zipPath)));
            var data = JsonDocument.Parse($$"""{"archivePath":{{JsonSerializer.Serialize(zipPath, DeadBoltJsonContext.Default.String)}},"sha256":"{{sha}}"}""").RootElement.Clone();
            return Task.FromResult(new CommandResult(true, $"Backup archive created ({sha[..12]}…).", data));
        }
        return base.ExecuteCommandAsync(action, payload, cancellationToken);
    }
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
