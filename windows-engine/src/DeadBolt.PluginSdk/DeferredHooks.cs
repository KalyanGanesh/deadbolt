using DeadBolt.Contracts;

namespace DeadBolt.PluginSdk;

/// <summary>
/// Reserved interfaces for Deferred features (NOT implemented yet).
/// Keeps clean extension seams without exposing active toggles or handlers.
/// </summary>
public interface IDeferredModuleHook
{
    string ModuleId { get; }
    string Reason { get; }
}

public sealed class DeferredHookStub(string moduleId, string reason = "Reserved for future phase") : IDeferredModuleHook
{
    public string ModuleId { get; } = moduleId;
    public string Reason { get; } = reason;
}

public static class ReservedDeferredHooks
{
    public static readonly IReadOnlyList<ModuleDefinition> Definitions =
    [
        new("panic_mode", "Panic Mode", "Deferred reserved hook: coordinated multi-module emergency lockdown.", "deferred", "critical", true, false, false, false, null, "deferred", false, []),
        new("app_control", "App Blocking & Visibility", "Deferred reserved hook: application execution control and visibility manager.", "deferred", "high", true, false, false, false, null, "deferred", false, []),
        new("folder_vault", "Folder Protection (Vault / Honeypot)", "Deferred reserved hook: encrypted folder vault and honeypot tripwires.", "deferred", "critical", true, false, false, false, null, "deferred", false, []),
        new("auto_lock_rules", "Auto-Lock Rules", "Deferred reserved hook: context-aware automatic lock rule engine.", "deferred", "high", true, false, false, false, null, "deferred", false, []),
    ];
}
