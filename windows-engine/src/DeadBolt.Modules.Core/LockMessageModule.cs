using System.Runtime.InteropServices;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

public sealed partial class LockMessageModule : AppModuleBase
{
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
                var text = "This PC is locked via DeadBolt. Please contact the owner.";
                if (payload.ValueKind == JsonValueKind.Object &&
                    payload.TryGetProperty("message", out var prop) &&
                    prop.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(prop.GetString()))
                {
                    text = prop.GetString()!.Trim();
                }
                _activeMessage = text;
                TryLockWorkstation();
                return Task.FromResult(new CommandResult(true, $"Lock-screen banner armed: \"{text}\""));
            case "clear_message":
                _activeMessage = null;
                return Task.FromResult(new CommandResult(true, "Lock-screen banner cleared."));
            default:
                return Task.FromResult(new CommandResult(false, $"Unknown action: {action}"));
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
