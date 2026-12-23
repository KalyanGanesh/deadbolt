using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.PluginSdk;

namespace DeadBolt.Core;

public sealed class FoundationModule(ModuleDefinition metadata) : AppModuleBase
{
    public override ModuleDefinition Metadata { get; } = metadata;
}

/// <summary>
/// AOT-safe static module registry (zero assembly scanning, zero reflection).
/// Core/Extra/Rich plugins plug in during Phases 3-4; deferred hooks stay inert.
/// </summary>
public sealed class ModuleRegistry
{
    private readonly Dictionary<string, IAppModule> _modules = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public ModuleRegistry(IEnumerable<IAppModule>? customModules = null)
    {
        foreach (var def in DefaultFoundationDefinitions())
        {
            var mod = new FoundationModule(def);
            _modules[def.Id] = mod;
        }

        if (customModules is not null)
        {
            foreach (var mod in customModules)
            {
                _modules[mod.Metadata.Id] = mod;
            }
        }
    }

    public async Task StartDefaultsAsync(IModuleContext context, CancellationToken ct)
    {
        List<IAppModule> toStart;
        lock (_gate)
        {
            toStart = _modules.Values.Where(m => m.Metadata.DefaultEnabled || m.Metadata.AlwaysActive).ToList();
        }
        foreach (var mod in toStart)
        {
            await mod.StartAsync(context, ct).ConfigureAwait(false);
        }
    }

    public ModuleStateDto[] Snapshot()
    {
        lock (_gate)
        {
            var list = new List<ModuleStateDto>(_modules.Count + ReservedDeferredHooks.Definitions.Count);
            foreach (var mod in _modules.Values)
            {
                var d = mod.Metadata;
                list.Add(new ModuleStateDto(
                    d.Id, d.Name, d.Description, d.Category, d.RiskLevel,
                    d.RequiresBiometric, d.UserToggleable, mod.IsEnabled,
                    d.AlwaysActive, d.HasSafetyTimer, d.Phase, d.Status,
                    mod.Health, d.Actions));
            }
            foreach (var d in ReservedDeferredHooks.Definitions)
            {
                list.Add(new ModuleStateDto(
                    d.Id, d.Name, d.Description, d.Category, d.RiskLevel,
                    d.RequiresBiometric, false, false, false, false, null,
                    "deferred", "deferred", d.Actions));
            }
            return list.ToArray();
        }
    }

    public async Task<(bool Ok, string Message, ModuleStateDto? State)> SetEnabledAsync(
        string moduleId, bool enabled, IModuleContext context, CancellationToken ct)
    {
        IAppModule? module;
        lock (_gate)
        {
            if (!_modules.TryGetValue(moduleId, out module))
            {
                var isDeferred = ReservedDeferredHooks.Definitions.Any(d => d.Id == moduleId);
                return isDeferred
                    ? (false, $"Module '{moduleId}' is deferred (reserved hook only).", null)
                    : (false, $"Module '{moduleId}' not found.", null);
            }
        }

        if (!module.Metadata.UserToggleable || module.Metadata.AlwaysActive)
        {
            return (false, $"Module '{moduleId}' is protected and always active.", ToDto(module));
        }

        if (enabled && !module.IsEnabled)
        {
            await module.StartAsync(context, ct).ConfigureAwait(false);
        }
        else if (!enabled && module.IsEnabled)
        {
            await module.StopAsync(ct).ConfigureAwait(false);
        }

        context.LogAudit("local-user", "windows_ui", moduleId, enabled ? "enable_module" : "disable_module", "ok");
        return (true, "ok", ToDto(module));
    }

    public async Task<ModuleCommandResult> ExecuteCommandAsync(
        string moduleId, string action, JsonElement payload, CancellationToken ct)
    {
        IAppModule? module;
        lock (_gate)
        {
            if (!_modules.TryGetValue(moduleId, out module))
            {
                var isDeferred = ReservedDeferredHooks.Definitions.Any(d => d.Id == moduleId);
                return isDeferred
                    ? new ModuleCommandResult(false, $"Module '{moduleId}' is deferred (reserved hook only).")
                    : new ModuleCommandResult(false, $"Module '{moduleId}' not found.");
            }
        }

        if (!module.IsEnabled && !module.Metadata.AlwaysActive)
        {
            return new ModuleCommandResult(false, $"Module '{moduleId}' is disabled.");
        }

        return await module.ExecuteCommandAsync(action, payload, ct).ConfigureAwait(false);
    }

    private static ModuleStateDto ToDto(IAppModule m)
    {
        var d = m.Metadata;
        return new ModuleStateDto(
            d.Id, d.Name, d.Description, d.Category, d.RiskLevel,
            d.RequiresBiometric, d.UserToggleable, m.IsEnabled,
            d.AlwaysActive, d.HasSafetyTimer, d.Phase, d.Status,
            m.Health, d.Actions);
    }

    public static ModuleDefinition[] DefaultFoundationDefinitions() =>
    [
        new("service_core", "Service & Watchdog", "Headless Windows Service with boot auto-start and mutual-heartbeat Watchdog process.", "foundation", "high", true, false, true, true, 1, "active", false, ["status", "heartbeat"]),
        new("tamper_protection", "Tamper Protection", "ACL-hardened service DACL requiring admin CLI + passphrase or recovery code to stop/uninstall.", "foundation", "critical", true, false, true, true, 1, "active", false, ["verify_dacl", "request_maintenance_window"]),
        new("command_crypto", "Signed Command Bus", "Ed25519 signature verification, nonce replay cache, and TTL enforcement for remote commands.", "foundation", "critical", false, false, true, true, 1, "active", false, ["verify_envelope"]),
        new("audit_log", "Hash-Chained Audit Log", "Append-only SHA-256 hash-chained local and synced security event ledger.", "foundation", "medium", false, false, true, true, 1, "active", false, ["query", "verify_chain", "export"]),
        new("emergency_exit", "Emergency Exit Safeguards", "Safety timers, emergency hotkey, BLE offline unlock, offline TOTP, recovery codes, growing-delay admin passphrase, and Safe Mode fallback.", "emergency", "critical", false, false, true, true, 3, "planned", false, ["unlock_ble", "unlock_totp", "unlock_recovery", "trigger_safe_mode"]),
        new("screenshots", "Screenshots", "On-demand desktop screenshot capture returned over encrypted channel.", "core", "medium", false, true, true, false, 3, "planned", false, ["capture_screen"]),
        new("input_block", "Keyboard & Mouse Block", "Temporarily lock local input devices with mandatory safety timer and emergency hotkey.", "core", "high", true, true, false, false, 3, "planned", true, ["block_input", "unblock_input"]),
        new("loud_alarm", "Loud Alarm", "Forces system volume up and plays a high-decibel locator siren.", "core", "medium", false, true, true, false, 3, "planned", true, ["start_alarm", "stop_alarm"]),
        new("audio_control", "Mute & Volume Control", "Remote system mute/unmute and master volume level control.", "core", "low", false, true, true, false, 3, "planned", false, ["set_volume", "mute", "unmute"]),
        new("webcam_capture", "Webcam Capture", "Remote photo, burst, short clip, and wrong-password attempt capture.", "core", "high", true, true, false, false, 3, "planned", false, ["capture_photo", "capture_burst", "capture_clip"]),
        new("location_tracking", "Location Tracking", "Ongoing device location via Wi-Fi triangulation with IP geolocation fallback.", "core", "medium", false, true, false, false, 3, "planned", false, ["get_location", "start_tracking", "stop_tracking"]),
        new("lock_message", "Lock-Screen Message", "Display a custom recovery or warning banner on the Windows lock screen.", "core", "medium", false, true, true, false, 3, "planned", false, ["show_message", "clear_message"]),
    ];
}
