using System.Runtime.InteropServices;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using DeadBolt.PluginSdk;
using Microsoft.Win32;

namespace DeadBolt.Modules.Core;

/// <summary>
/// Displays an optional legal-notice banner on the Windows logon/lock screen and
/// locks the workstation immediately.
///
/// Behavior:
///   - "Lock Without Banner" (default / withBanner=false): locks Session 1 immediately,
///     writes NO HKLM legal-notice banner, and removes any stale DeadBolt banner.
///   - "Lock With Banner" (withBanner=true or persistAcrossReboot=true): writes the
///     HKLM legal-notice banner, persists state flag (%ProgramData%\DeadBolt\state\lock-banner.flag),
///     and locks Session 1 immediately.
///   - On service startup (StartAsync), any leftover DeadBolt HKLM banner WITHOUT an
///     active lock-banner.flag is automatically scrubbed so Windows never shows a surprise
///     "locked contact owner" notice after reboot.
///   - clear_message and Emergency Exit always remove the flag and clear HKLM immediately.
/// </summary>
public sealed partial class LockMessageModule(EmergencyExitCoordinator? emergency = null, string? stateDir = null) : AppModuleBase
{
    private const string PolicyKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string CaptionValueName = "legalnoticecaption";
    private const string TextValueName = "legalnoticetext";
    private const string DefaultCaption = "DeadBolt Security Lock";

    private readonly string _bannerFlagPath = Path.Combine(
        stateDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            DeadBoltConstants.ProgramDataSubdir,
            "state"),
        "lock-banner.flag");

    private string? _activeMessage;
    public string? ActiveMessage => _activeMessage;
    public bool IsBannerArmed => File.Exists(_bannerFlagPath);

    public override ModuleDefinition Metadata { get; } = new(
        "lock_message", "Lock-Screen Message",
        "Lock Windows immediately with an optional custom legal-notice banner.",
        "core", "medium", false, true, true, false, 3, "active", false,
        ["show_message", "clear_message"]);

    public override Task StartAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        // Only preserve the HKLM banner across reboot if the user explicitly armed it via With Banner.
        if (!File.Exists(_bannerFlagPath))
        {
            var cleared = TryClearStaleDeadBoltNotice();
            if (cleared)
            {
                context.LogAudit("system", "service", Metadata.Id, "stale_boot_banner_cleared", "ok");
            }
        }

        if (emergency is not null)
        {
            emergency.EmergencyTriggered += OnEmergencyExit;
        }
        return base.StartAsync(context, cancellationToken);
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        if (emergency is not null)
        {
            emergency.EmergencyTriggered -= OnEmergencyExit;
        }
        return base.StopAsync(cancellationToken);
    }

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Lock-Screen Message module is disabled."));

        switch (action)
        {
            case "show_message":
            {
                var text = "This PC is locked via DeadBolt. Please contact the owner.";
                var lockNow = true;
                var withBanner = false;

                if (payload.ValueKind == JsonValueKind.Object)
                {
                    if (payload.TryGetProperty("message", out var prop) &&
                        prop.ValueKind == JsonValueKind.String &&
                        !string.IsNullOrWhiteSpace(prop.GetString()))
                    {
                        text = prop.GetString()!.Trim();
                    }
                    if (payload.TryGetProperty("lockNow", out var ln) && ln.ValueKind == JsonValueKind.False)
                    {
                        lockNow = false;
                    }
                    if (payload.TryGetProperty("withBanner", out var wb) && wb.ValueKind == JsonValueKind.True)
                    {
                        withBanner = true;
                    }
                    else if (payload.TryGetProperty("persistAcrossReboot", out var pr) && pr.ValueKind == JsonValueKind.True)
                    {
                        withBanner = true;
                    }
                }

                if (withBanner)
                {
                    _activeMessage = text;
                    var regApplied = TrySetLegalNotice(DefaultCaption, text);
                    SetBannerFlag(text);
                    if (lockNow) TryLockWorkstation();

                    var suffix = regApplied
                        ? "with legal-notice banner"
                        : "in-memory banner only (elevation required for HKLM)";
                    return Task.FromResult(new CommandResult(true, $"PC locked ({suffix}): \"{text}\""));
                }
                else
                {
                    _activeMessage = null;
                    ClearBannerFlag();
                    TryClearStaleDeadBoltNotice();
                    if (lockNow) TryLockWorkstation();
                    return Task.FromResult(new CommandResult(true, "PC locked (without legal-notice banner)."));
                }
            }
            case "clear_message":
            {
                _activeMessage = null;
                ClearBannerFlag();
                var regApplied = TrySetLegalNotice(string.Empty, string.Empty);
                var suffix = regApplied ? "registry banner cleared" : "in-memory cleared";
                return Task.FromResult(new CommandResult(true, $"Legal-notice banner cleared ({suffix})."));
            }
            default:
                return Task.FromResult(new CommandResult(false, $"Unknown action: {action}"));
        }
    }

    private void OnEmergencyExit(string _)
    {
        _activeMessage = null;
        ClearBannerFlag();
        TryClearStaleDeadBoltNotice();
    }

    private void SetBannerFlag(string text)
    {
        try
        {
            var dir = Path.GetDirectoryName(_bannerFlagPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(_bannerFlagPath, text);
        }
        catch { }
    }

    private void ClearBannerFlag()
    {
        try
        {
            if (File.Exists(_bannerFlagPath)) File.Delete(_bannerFlagPath);
        }
        catch { }
    }

    public static bool TryClearStaleDeadBoltNotice()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(PolicyKeyPath, writable: true);
            if (key is null) return false;

            var caption = key.GetValue(CaptionValueName) as string ?? string.Empty;
            var text = key.GetValue(TextValueName) as string ?? string.Empty;
            var isDeadBoltBanner =
                caption.Contains("DeadBolt", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("DeadBolt", StringComparison.OrdinalIgnoreCase);

            if (!isDeadBoltBanner) return false;

            key.SetValue(CaptionValueName, string.Empty, RegistryValueKind.String);
            key.SetValue(TextValueName, string.Empty, RegistryValueKind.String);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TrySetLegalNotice(string caption, string text)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(PolicyKeyPath, writable: true);
            if (key is null) return false;
            key.SetValue(CaptionValueName, caption, RegistryValueKind.String);
            key.SetValue(TextValueName, text, RegistryValueKind.String);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void TryLockWorkstation()
    {
        try
        {
            NativeMethods.LockWorkStation();
        }
        catch
        {
            // Ignore in headless/non-interactive contexts
        }
    }

    private static partial class NativeMethods
    {
        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool LockWorkStation();
    }
}
