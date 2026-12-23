using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;

namespace DeadBolt.Modules.Core;

/// <summary>
/// Master audio mute/unmute &amp; volume control backed by WASAPI IAudioEndpointVolume
/// with clean fallback to in-memory state on headless hosts with no audio endpoint.
/// </summary>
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
        ["set_volume", "mute", "unmute", "get_audio"]);

    public void ForceUnmuteAndMaxVolume()
    {
        _muted = false;
        _volumePercent = 100;
        WindowsAudioEndpoint.TrySetMute(false);
        WindowsAudioEndpoint.TrySetMasterVolumeScalar(1.0f);
    }

    public override Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return Task.FromResult(new CommandResult(false, "Audio Control module is disabled."));

        switch (action)
        {
            case "mute":
            {
                _muted = true;
                var hw = WindowsAudioEndpoint.TrySetMute(true);
                return Task.FromResult(new CommandResult(
                    true,
                    hw ? "System audio muted (WASAPI)." : "System audio muted (no hardware endpoint).",
                    BuildStateJson(hw)));
            }
            case "unmute":
            {
                _muted = false;
                var hw = WindowsAudioEndpoint.TrySetMute(false);
                return Task.FromResult(new CommandResult(
                    true,
                    hw ? $"System audio unmuted ({_volumePercent}%, WASAPI)." : $"System audio unmuted ({_volumePercent}%, no hardware endpoint).",
                    BuildStateJson(hw)));
            }
            case "set_volume":
            {
                if (payload.ValueKind == JsonValueKind.Object &&
                    payload.TryGetProperty("level", out var lvl) &&
                    lvl.TryGetInt32(out var val))
                {
                    _volumePercent = Math.Clamp(val, 0, 100);
                    var hw = WindowsAudioEndpoint.TrySetMasterVolumeScalar(_volumePercent / 100f);
                    return Task.FromResult(new CommandResult(
                        true,
                        hw ? $"Master volume set to {_volumePercent}% (WASAPI)." : $"Master volume set to {_volumePercent}% (no hardware endpoint).",
                        BuildStateJson(hw)));
                }
                return Task.FromResult(new CommandResult(false, "Missing numeric 'level' parameter (0-100)."));
            }
            case "get_audio":
            {
                var hwVol = WindowsAudioEndpoint.TryGetMasterVolumeScalar(out var scalar);
                var hwMute = WindowsAudioEndpoint.TryGetMute(out var muted);
                if (hwVol) _volumePercent = (int)Math.Round(scalar * 100f);
                if (hwMute) _muted = muted;
                return Task.FromResult(new CommandResult(
                    true,
                    $"Volume {_volumePercent}%, muted={_muted}.",
                    BuildStateJson(hwVol || hwMute)));
            }
            default:
                return Task.FromResult(new CommandResult(false, $"Unknown action: {action}"));
        }
    }

    private JsonElement BuildStateJson(bool hardwareApplied) =>
        JsonDocument.Parse(
            $$"""{"volumePercent":{{_volumePercent}},"muted":{{(_muted ? "true" : "false")}},"hardwareApplied":{{(hardwareApplied ? "true" : "false")}}}""")
            .RootElement.Clone();
}
