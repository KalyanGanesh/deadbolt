using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

public sealed class AudioControlModule : AppModuleBase
{
    private int _volumePercent = 65;
    private bool _muted;

    public int VolumePercent => _volumePercent;
    public bool IsMuted => _muted;

    public override ModuleDefinition Metadata { get; } = new(
        "audio_control", "Mute & Volume Control",
        "Remote system mute/unmute and master volume level control.",
        "core", "low", false, true, true, false, 3, "active", false,
        ["set_volume", "mute", "unmute"]);

    public void ForceUnmuteAndMaxVolume()
    {
        _muted = false;
        _volumePercent = 100;
    }

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Audio Control module is disabled."));

        switch (action)
        {
            case "mute":
                _muted = true;
                return Task.FromResult(new CommandResult(true, "System audio muted."));
            case "unmute":
                _muted = false;
                return Task.FromResult(new CommandResult(true, $"System audio unmuted ({_volumePercent}%)."));
            case "set_volume":
                if (payload.ValueKind == JsonValueKind.Object &&
                    payload.TryGetProperty("level", out var lvl) &&
                    lvl.TryGetInt32(out var val))
                {
                    _volumePercent = Math.Clamp(val, 0, 100);
                    return Task.FromResult(new CommandResult(true, $"Master volume set to {_volumePercent}%."));
                }
                return Task.FromResult(new CommandResult(false, "Missing numeric 'level' parameter (0-100)."));
            default:
                return Task.FromResult(new CommandResult(false, $"Unknown action: {action}"));
        }
    }
}
