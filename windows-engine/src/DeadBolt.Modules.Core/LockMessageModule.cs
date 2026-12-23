using System.Runtime.InteropServices;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;
using Microsoft.Win32;

namespace DeadBolt.Modules.Core;

/// <summary>
/// Displays a custom recovery/warning banner on the Windows logon/lock screen via
/// HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System (legalnoticecaption /
/// legalnoticetext) and optionally locks the workstation immediately.
/// </summary>
public sealed partial class LockMessageModule : AppModuleBase
{
    private const string PolicyKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
    private const string CaptionValueName = "legalnoticecaption";
    private const string TextValueName = "legalnoticetext";

    private string? _activeMessage;
    public string? ActiveMessage => _activeMessage;

    public override ModuleDefinition Metadata { get; } = new(
        "lock_message", "Lock-Screen Message",
        "Display a custom recovery or warning banner on the Windows lock screen.",
        "core", "medium", false, true, true, false, 3, "active", false,
        ["show_message", "clear_message"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Lock-Screen Message module is disabled."));

        switch (action)
        {
            case "show_message":
            {
                var text = "This PC is locked via DeadBolt. Please contact the owner.";
                var lockNow = true;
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
                }

                _activeMessage = text;
                var regApplied = TrySetLegalNotice("DeadBolt Security Lock", text);
                if (lockNow) TryLockWorkstation();

                var suffix = regApplied ? "registry banner updated" : "in-memory only (elevation required for HKLM banner)";
                return Task.FromResult(new CommandResult(true, $"Lock-screen banner armed ({suffix}): \"{text}\""));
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
