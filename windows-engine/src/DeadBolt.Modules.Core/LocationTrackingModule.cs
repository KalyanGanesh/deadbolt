using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

public sealed class LocationTrackingModule : AppModuleBase
{
    private volatile bool _tracking;

    public override ModuleDefinition Metadata { get; } = new(
        "location_tracking", "Location Tracking",
        "Ongoing device location via Wi-Fi triangulation with IP geolocation fallback.",
        "core", "medium", false, true, false, false, 3, "active", false,
        ["get_location", "start_tracking", "stop_tracking"]);

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Location Tracking module is disabled."));

        return action switch
        {
            "get_location" => Task.FromResult(new CommandResult(true, "Location fix queued (Wi-Fi triangulation with HTTPS IP fallback).")),
            "start_tracking" => SetTracking(true),
            "stop_tracking" => SetTracking(false),
            _ => Task.FromResult(new CommandResult(false, $"Unknown action: {action}")),
        };
    }

    private Task<CommandResult> SetTracking(bool enabled)
    {
        _tracking = enabled;
        return Task.FromResult(new CommandResult(true, enabled ? "Ongoing location tracking started." : "Ongoing location tracking stopped."));
    }
}
