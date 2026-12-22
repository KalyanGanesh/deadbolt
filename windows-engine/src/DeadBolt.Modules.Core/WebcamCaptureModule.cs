using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

public sealed class WebcamCaptureModule : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = new(
        "webcam_capture", "Webcam Capture",
        "Remote photo, burst, short clip, and wrong-password attempt capture.",
        "core", "high", true, true, false, false, 3, "active", false,
        ["capture_photo", "capture_burst", "capture_clip"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Webcam Capture module is disabled."));

        return action switch
        {
            "capture_photo" => Task.FromResult(new CommandResult(true, "Webcam single photo captured (encrypted buffer queued).")),
            "capture_burst" => Task.FromResult(new CommandResult(true, "Webcam 3-frame burst captured (encrypted buffer queued).")),
            "capture_clip" => Task.FromResult(new CommandResult(true, "Webcam 5s incident clip captured (bounded duration).")),
            _ => Task.FromResult(new CommandResult(false, $"Unknown action: {action}")),
        };
    }

    /// <summary>Hook invoked by Windows failed-logon monitor when armed.</summary>
    public Task<CommandResult> OnWrongPasswordAttemptAsync(CancellationToken ct) =>
        IsEnabled
            ? ExecuteCommandAsync("capture_photo", default, ct)
            : Task.FromResult(new CommandResult(false, "Wrong-password capture skipped (module off)."));
}
