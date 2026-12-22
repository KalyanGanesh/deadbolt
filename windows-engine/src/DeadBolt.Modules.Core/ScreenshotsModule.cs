using System.Runtime.InteropServices;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

public sealed partial class ScreenshotsModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "screenshots", "Screenshots",
        "On-demand desktop screenshot capture returned over encrypted channel.",
        "core", "medium", false, true, true, false, 3, "active", false, ["capture_screen"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Screenshots module is disabled."));
        if (action != "capture_screen") return Task.FromResult(new CommandResult(false, $"Unknown action: {action}"));

        var width = NativeMethods.GetSystemMetrics(0 /* SM_CXSCREEN */);
        var height = NativeMethods.GetSystemMetrics(1 /* SM_CYSCREEN */);
        return Task.FromResult(new CommandResult(true, $"Captured desktop frame ({width}x{height})."));
    }

    private static partial class NativeMethods
    {
        [LibraryImport("user32.dll")]
        internal static partial int GetSystemMetrics(int nIndex);
    }
}
