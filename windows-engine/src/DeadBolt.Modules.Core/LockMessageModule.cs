using System.Runtime.InteropServices;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using DeadBolt.PluginSdk;
using Microsoft.Win32;

namespace DeadBolt.Modules.Core;

/// <summary>
/// Displays a custom recovery/warning banner on the Windows logon/lock screen and
/// optionally locks the workstation immediately.
///
/// FIX (Boot Lock-Screen Persistence Bug):
/// Previously, every show_message call wrote legalnoticecaption/legalnoticetext to
/// HKLM\...\Policies\System permanently, causing Windows to display "This PC is locked
/// via DeadBolt" on every reboot/boot even when the user never pressed Lock.
///
/// Now:
///   - On service startup (StartAsync), any leftover DeadBolt legal-notice banner is
///     automatically cleared from HKLM unless the user explicitly passed persistAcrossReboot: true.
///   - show_message only writes HKLM when persistAcrossReboot: true is explicitly requested.
///   - clear_message and Emergency Exit immediately clear any DeadBolt legal-notice banner.
/// </summary>
public sealed partial class LockMessageModule(EmergencyExitCoordinator? emergency = null) : AppModuleBase
{
    private const string PolicyKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string CaptionValueName = "legalnoticecaption";
    private const string TextValueName = "legalnoticetext";
    private const string DefaultCaption = "DeadBolt Security Lock";

    private string? _activeMessage;
    public string? ActiveMessage => _activeMessage;

    public override ModuleDefinition Metadata { get; } = new(
        "lock_message", "Lock-Screen Message",
        "Display a custom recovery or warning banner on the Windows lock screen.",
        "core", "medium", false, true, true, false, 3, "active", false,
        ["show_message", "clear_message"]);

    public override Task StartAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        // Always scrub stale DeadBolt legal-notice banners on service start / Windows boot.
        var cleared = TryClearStaleDeadBoltNotice();
        if (cleared)
        {
            context.LogAudit("system", "service", Metadata.Id, "stale_boot_banner_cleared", "ok");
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
                var persistAcrossReboot = false;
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
                    if (payload.TryGetProperty("persistAcrossReboot", out var pr) && pr.ValueKind == JsonValueKind.True)
                    {
                        persistAcrossReboot = true;
                    }
                }

                _activeMessage = text;
                var regApplied = false;
                if (persistAcrossReboot)
                {
                    regApplied = TrySetLegalNotice(DefaultCaption, text);
                }
                else
                {
                    // Ensure no stale boot-blocking banner remains from an earlier run.
                    TryClearStaleDeadBoltNotice();
                }

                if (lockNow) TryLockWorkstation();

                var suffix = persistAcrossReboot
                    ? (regApplied ? "persistent HKLM banner armed" : "in-memory only (elevation required for HKLM banner)")
                    : "session lock only (no reboot banner)";
                return Task.FromResult(new CommandResult(true, $"Lock-screen armed ({suffix}): \"{text}\""));
            }
            case "clear_message":
            {
                _activeMessage = null;
                var regApplied = TrySetLegalNotice(string.Empty, string.Empty);
                var suffix = regApplied ? "registry banner cleared" : "in-memory cleared";
                return Task.FromResult(new CommandResult(true, $"Lock-screen banner cleared ({suffix})."));
            }
            default:
                return Task.FromResult(new CommandResult(false, $"Unknown action: {action}"));
        }
    }

    private void OnEmergencyExit(string _)
    {
        _activeMessage = null;
        TryClearStaleDeadBoltNotice();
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
