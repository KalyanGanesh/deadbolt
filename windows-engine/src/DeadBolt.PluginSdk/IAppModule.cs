using System.Text.Json;
using DeadBolt.Contracts;

namespace DeadBolt.PluginSdk;

public sealed record CommandResult(
    bool Ok,
    string Message,
    JsonElement? Data = null);

public interface IModuleContext
{
    void LogAudit(string actor, string source, string moduleId, string action, string result, JsonElement? details = null);
    bool IsEmergencyExitRequested { get; }
}

/// <summary>
/// Self-contained DeadBolt PC feature contract.
/// Modules are registered statically in an AOT-safe ModuleRegistry so any feature
/// can be toggled ON/OFF from Android or cleanly removed without breaking the core.
/// </summary>
public interface IAppModule
{
    ModuleDefinition Metadata { get; }
    bool IsEnabled { get; }
    string Health { get; }

    Task StartAsync(IModuleContext context, CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);
    Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken);
}

public abstract class AppModuleBase : IAppModule
{
    public abstract ModuleDefinition Metadata { get; }
    public bool IsEnabled { get; protected set; }
    public string Health { get; protected set; } = "stopped";

    public virtual Task StartAsync(IModuleContext context, CancellationToken cancellationToken)
    {
        IsEnabled = true;
        Health = "healthy";
        return Task.CompletedTask;
    }

    public virtual Task StopAsync(CancellationToken cancellationToken)
    {
        IsEnabled = false;
        Health = "stopped";
        return Task.CompletedTask;
    }

    public virtual Task<CommandResult> ExecuteCommandAsync(string action, JsonElement payload, CancellationToken cancellationToken) =>
        Task.FromResult(new CommandResult(false, $"Action '{action}' is not implemented for module '{Metadata.Id}' in this phase."));
}
