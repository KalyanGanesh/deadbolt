using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using DeadBolt.Contracts;
using DeadBolt.Core;
using DeadBolt.Modules.Core;
using DeadBolt.Modules.Extras;
using DeadBolt.PluginSdk;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DeadBolt.Service;

/// <summary>
/// Headless .NET 10 Native AOT Windows Service host:
///   - Loads AOT-safe ModuleRegistry (IAppModule)
///   - Serves ACL-hardened Named Pipe IPC (\\.\pipe\DeadBolt.Ipc.v1)
///   - Maintains mutual heartbeat pipe with DeadBolt.Watchdog
///   - Writes hash-chained audit events to %ProgramData%\DeadBolt\logs\audit.jsonl
/// </summary>
public sealed class DeadBoltWorker(ILogger<DeadBoltWorker> logger) : BackgroundService, IModuleContext
{
    private const string EngineVersion = "0.3.0";
    private readonly DateTimeOffset _startedAt = DateTimeOffset.UtcNow;
    private readonly string _dataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        DeadBoltConstants.ProgramDataSubdir);

    private AuditLogStore _audit = null!;
    private PinAuthService _pinAuth = null!;
    private EmergencyExitCoordinator _emergency = null!;
    private ModuleRegistry _modules = null!;
    private SupabaseRelayClient _supabase = null!;
    private OtaUpdateService _ota = null!;
    private string _uiVersion = EngineVersion;
    private ThemePrefsDto _themePrefs = new("frost", "sidebar", "comfortable", 1.0, "default", "phosphor");
    private readonly string _deviceId = Guid.NewGuid().ToString("D");
    private volatile bool _emergencyExitRequested;
    private DateTimeOffset _lastWatchdogBeat = DateTimeOffset.MinValue;
    private readonly Lock _clientsLock = new();
    private readonly List<NamedPipeServerStream> _connectedClients = [];

    public bool IsEmergencyExitRequested => _emergencyExitRequested;

    public void LogAudit(string actor, string source, string moduleId, string action, string result, JsonElement? details = null)
    {
        var evt = _audit.Append(actor, source, moduleId, action, result, details);
        _ = BroadcastEventAsync("audit_appended", JsonSerializer.SerializeToElement(evt, DeadBoltJsonContext.Default.AuditEventDto));
        if (_supabase is { IsSignedIn: true })
        {
            _ = _supabase.PushAuditLogAsync(evt, CancellationToken.None);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Directory.CreateDirectory(_dataDir);
        _audit = new AuditLogStore(Path.Combine(_dataDir, "logs", "audit.jsonl"));
        _pinAuth = new PinAuthService(Path.Combine(_dataDir, "state", "pin.dpapi"), initialDevPin: "1234");
        _emergency = new EmergencyExitCoordinator(statePath: Path.Combine(_dataDir, "state", "emergency.json"));
        _emergency.EmergencyTriggered += reason =>
        {
            _emergencyExitRequested = true;
            LogAudit("emergency", "system", "emergency_exit", $"triggered:{reason}", "warning");
        };
        _modules = new ModuleRegistry([
            .. CoreModuleFactory.CreatePhase3Modules(_emergency),
            .. ExtrasModuleFactory.CreatePhase4Modules(_emergency),
        ]);
        var uiActiveDir = Path.Combine(_dataDir, "ui-active");
        var uiVerFile = Path.Combine(uiActiveDir, ".version");
        if (File.Exists(uiVerFile))
        {
            var savedUiVer = File.ReadAllText(uiVerFile).Trim();
            if (!string.IsNullOrEmpty(savedUiVer)) _uiVersion = savedUiVer;
        }
        _ota = new OtaUpdateService(uiActiveDir);
        _supabase = new SupabaseRelayClient(
            statePath: Path.Combine(_dataDir, "state", "supabase.json"),
            verifier: new CommandVerifier(Path.Combine(_dataDir, "state", "nonces.json")));
        _supabase.StatusChanged += status =>
        {
            _ = BroadcastEventAsync("supabase_status_changed", JsonSerializer.SerializeToElement(status, DeadBoltJsonContext.Default.SupabaseStatusDto));
        };
        _supabase.CommandReceived += HandleRemoteCommandAsync;
        _supabase.ModuleToggleReceived += HandleRemoteModuleToggleAsync;

        await _modules.StartDefaultsAsync(this, stoppingToken).ConfigureAwait(false);
        var (daclOk, daclReason) = ServiceDaclHelper.TryApplyTamperDacl(DeadBoltConstants.ServiceName);
        LogAudit("system", "service", "tamper_protection", $"service_dacl:{daclReason}", daclOk ? "ok" : "warning");
        LogAudit("system", "service", "service_core", "service_started", "ok");
        logger.LogInformation("DeadBolt.Service started (pipe: {Pipe}).", DeadBoltConstants.IpcPipeName);

        var ipcTask = RunIpcAcceptLoopAsync(stoppingToken);
        var wdTask = RunWatchdogHeartbeatLoopAsync(stoppingToken);
        var telemetryTask = RunTelemetryLoopAsync(stoppingToken);
        var supabaseTask = _supabase.RunRealtimeLoopAsync(stoppingToken);

        await Task.WhenAll(ipcTask, wdTask, telemetryTask, supabaseTask).ConfigureAwait(false);

        LogAudit("system", "service", "service_core", "service_stopped", "ok");
        _supabase.Dispose();
        _ota.Dispose();
    }

    private async Task<SupabaseCommandResultPayload> HandleRemoteCommandAsync(SupabaseCommandRow cmd)
    {
        var res = await _modules.ExecuteCommandAsync(cmd.ModuleId, cmd.Action, cmd.Payload, CancellationToken.None).ConfigureAwait(false);
        LogAudit(
            cmd.SignerDeviceId,
            "android",
            cmd.ModuleId,
            $"remote:{cmd.Action}",
            res.Ok ? "ok" : "denied",
            res.Data);
        return new SupabaseCommandResultPayload(res.Ok, res.Message, res.Data);
    }

    private async Task HandleRemoteModuleToggleAsync(string moduleId, bool enabled)
    {
        var (ok, _, state) = await _modules.SetEnabledAsync(moduleId, enabled, this, CancellationToken.None).ConfigureAwait(false);
        if (ok && state is not null)
        {
            var el = JsonSerializer.SerializeToElement(state, DeadBoltJsonContext.Default.ModuleStateDto);
            await BroadcastEventAsync("module_state_changed", el).ConfigureAwait(false);
        }
    }

    private async Task RunIpcAcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = IpcFraming.CreateServerPipe(DeadBoltConstants.IpcPipeName, maxInstances: 8);
                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
                var client = pipe;
                pipe = null;
                lock (_clientsLock) { _connectedClients.Add(client); }
                _ = HandleClientAsync(client, ct);
            }
            catch (OperationCanceledException)
            {
                pipe?.Dispose();
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "IPC accept error.");
                pipe?.Dispose();
                await Task.Delay(500, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        await using var owned = pipe;
        try
        {
            while (pipe.IsConnected && !ct.IsCancellationRequested)
            {
                var raw = await IpcFraming.ReadFrameAsync(pipe, ct).ConfigureAwait(false);
                if (raw is null) break;

                var req = JsonSerializer.Deserialize(raw, DeadBoltJsonContext.Default.IpcRequest);
                if (req is null) continue;

                var resp = await DispatchAsync(req, ct).ConfigureAwait(false);
                var respJson = JsonSerializer.Serialize(resp, DeadBoltJsonContext.Default.IpcResponse);
                await IpcFraming.WriteFrameAsync(pipe, respJson, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "IPC client disconnected.");
        }
        finally
        {
            lock (_clientsLock) { _connectedClients.Remove(pipe); }
        }
    }

    private async Task<IpcResponse> DispatchAsync(IpcRequest req, CancellationToken ct)
    {
        try
        {
            switch (req.Method)
            {
                case "get_status":
                {
                    var uptime = (long)(DateTimeOffset.UtcNow - _startedAt).TotalSeconds;
                    var wdHealthy = (DateTimeOffset.UtcNow - _lastWatchdogBeat) < TimeSpan.FromSeconds(15);
                    var active = _modules.Snapshot().Count(m => m.Enabled);
                    var locked = _pinAuth.IsLockedOut(out _);
                    var status = new ServiceStatusDto(
                        "running",
                        wdHealthy ? "healthy" : "standby",
                        true,
                        EngineVersion,
                        _uiVersion,
                        Environment.MachineName,
                        _supabase.DeviceId ?? _deviceId,
                        true,
                        _supabase.IsSignedIn,
                        true,
                        locked,
                        active,
                        uptime);
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(status, DeadBoltJsonContext.Default.ServiceStatusDto));
                }
                case "list_modules":
                {
                    var mods = _modules.Snapshot();
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(mods, DeadBoltJsonContext.Default.ModuleStateDtoArray));
                }
                case "set_module_state":
                {
                    var p = JsonSerializer.Deserialize(req.Params.GetRawText(), DeadBoltJsonContext.Default.SetModuleStateParams);
                    if (p is null) return IpcResponse.Failure(req.Id, "bad_params", "Invalid module state parameters.");
                    var (ok, msg, state) = await _modules.SetEnabledAsync(p.ModuleId, p.Enabled, this, ct).ConfigureAwait(false);
                    if (!ok) return IpcResponse.Failure(req.Id, "rejected", msg);
                    var el = JsonSerializer.SerializeToElement(state!, DeadBoltJsonContext.Default.ModuleStateDto);
                    _ = BroadcastEventAsync("module_state_changed", el);
                    if (_supabase.IsSignedIn)
                    {
                        _ = _supabase.PushModuleStateAsync(p.ModuleId, p.Enabled, CancellationToken.None);
                    }
                    return IpcResponse.Success(req.Id, el);
                }
                case "get_audit_logs":
                {
                    var logs = _audit.GetRecent(100);
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(logs, DeadBoltJsonContext.Default.AuditEventDtoArray));
                }
                case "get_telemetry":
                {
                    var sample = SampleTelemetry();
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(sample, DeadBoltJsonContext.Default.TelemetrySample));
                }
                case "pin_verify":
                {
                    var p = JsonSerializer.Deserialize(req.Params.GetRawText(), DeadBoltJsonContext.Default.PinVerifyParams);
                    if (p is null) return IpcResponse.Failure(req.Id, "bad_params", "Missing PIN.");
                    var res = _pinAuth.Verify(p.Pin);
                    if (!res.Valid) LogAudit("local-user", "windows_ui", "tamper_protection", "pin_verify_failed", "denied");
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(res, DeadBoltJsonContext.Default.PinVerifyResult));
                }
                case "pin_change":
                {
                    var p = JsonSerializer.Deserialize(req.Params.GetRawText(), DeadBoltJsonContext.Default.PinChangeParams);
                    if (p is null) return IpcResponse.Failure(req.Id, "bad_params", "Missing PIN fields.");
                    if (!_pinAuth.ChangePin(p.CurrentPin, p.NewPin, out var err))
                    {
                        return IpcResponse.Failure(req.Id, "pin_rejected", err);
                    }
                    LogAudit("local-user", "windows_ui", "tamper_protection", "pin_changed", "ok");
                    return IpcResponse.Success(req.Id);
                }
                case "pin_reset_request":
                {
                    LogAudit("local-user", "windows_ui", "tamper_protection", "pin_reset_requested", "ok");
                    return IpcResponse.Success(req.Id);
                }
                case "get_theme_prefs":
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(_themePrefs, DeadBoltJsonContext.Default.ThemePrefsDto));
                case "set_theme_prefs":
                {
                    var prefs = JsonSerializer.Deserialize(req.Params.GetRawText(), DeadBoltJsonContext.Default.ThemePrefsDto);
                    if (prefs is null) return IpcResponse.Failure(req.Id, "bad_params", "Invalid theme preferences.");
                    _themePrefs = prefs;
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(_themePrefs, DeadBoltJsonContext.Default.ThemePrefsDto));
                }
                case "get_pairing_info":
                {
                    var info = new PairingInfoDto(_supabase.DeviceId ?? _deviceId, Environment.MachineName, "0000db01-0000-1000-8000-00805f9b34fb", _supabase.IsSignedIn, null);
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(info, DeadBoltJsonContext.Default.PairingInfoDto));
                }
                case "create_pairing_qr":
                {
                    var (ok, msg, qr) = await _supabase.CreatePairingQrAsync(_deviceId, ct).ConfigureAwait(false);
                    if (!ok || qr is null) return IpcResponse.Failure(req.Id, "pairing_qr_failed", msg);
                    LogAudit("local-user", "windows_ui", "pairing", "create_pairing_qr", "ok");
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(qr, DeadBoltJsonContext.Default.PairingQrPayloadDto));
                }
                case "supabase_get_status":
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(_supabase.GetStatus(), DeadBoltJsonContext.Default.SupabaseStatusDto));
                case "supabase_sign_in":
                {
                    var p = JsonSerializer.Deserialize(req.Params.GetRawText(), DeadBoltJsonContext.Default.SupabaseSignInParams);
                    if (p is null) return IpcResponse.Failure(req.Id, "bad_params", "Invalid Supabase sign-in parameters.");
                    var (ok, msg, supaStatus) = await _supabase.SignInAsync(p, ct).ConfigureAwait(false);
                    if (!ok) return IpcResponse.Failure(req.Id, "auth_failed", msg);
                    LogAudit(supaStatus.Email ?? "user", "windows_ui", "service_core", "supabase_signed_in", "ok");
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(supaStatus, DeadBoltJsonContext.Default.SupabaseStatusDto));
                }
                case "supabase_sign_out":
                {
                    _supabase.SignOut();
                    LogAudit("local-user", "windows_ui", "service_core", "supabase_signed_out", "ok");
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(_supabase.GetStatus(), DeadBoltJsonContext.Default.SupabaseStatusDto));
                }
                case "supabase_sync_now":
                {
                    if (!_supabase.IsSignedIn) return IpcResponse.Failure(req.Id, "not_signed_in", "Sign in to Supabase first.");
                    await _supabase.EnsureDeviceRegisteredAsync(ct).ConfigureAwait(false);
                    await _supabase.PollPendingCommandsAsync(ct).ConfigureAwait(false);
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(_supabase.GetStatus(), DeadBoltJsonContext.Default.SupabaseStatusDto));
                }
                case "ota_check":
                {
                    var check = await _ota.CheckForUpdatesAsync(EngineVersion, _uiVersion, ct).ConfigureAwait(false);
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(check, DeadBoltJsonContext.Default.OtaCheckResultDto));
                }
                case "ota_apply_ui_patch":
                {
                    var res = await _ota.ApplyUiHotPatchAsync(EngineVersion, _uiVersion, ct).ConfigureAwait(false);
                    if (res.Ok && !string.IsNullOrEmpty(res.AppliedVersion))
                    {
                        _uiVersion = res.AppliedVersion;
                        LogAudit("local-user", "windows_ui", "ota_updater", $"ui_patched:{res.AppliedVersion}", "ok");
                    }
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(res, DeadBoltJsonContext.Default.OtaApplyResultDto));
                }
                default:
                    return IpcResponse.Failure(req.Id, "unknown_method", $"Unknown IPC method '{req.Method}'.");
            }
        }
        catch (Exception ex)
        {
            return IpcResponse.Failure(req.Id, "internal_error", ex.Message);
        }
    }

    private async Task RunWatchdogHeartbeatLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var pipe = IpcFraming.CreateServerPipe(DeadBoltConstants.WatchdogPipeName, maxInstances: 2);
                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
                while (pipe.IsConnected && !ct.IsCancellationRequested)
                {
                    var raw = await IpcFraming.ReadFrameAsync(pipe, ct).ConfigureAwait(false);
                    if (raw is null) break;
                    _lastWatchdogBeat = DateTimeOffset.UtcNow;

                    var ack = new HeartbeatMessage("service", Environment.ProcessId, DateTimeOffset.UtcNow.ToString("O"), "healthy");
                    await IpcFraming.WriteFrameAsync(pipe, JsonSerializer.Serialize(ack, DeadBoltJsonContext.Default.HeartbeatMessage), ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { break; }
            catch
            {
                await Task.Delay(1000, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task RunTelemetryLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            int count;
            lock (_clientsLock) { count = _connectedClients.Count; }
            if (count == 0) continue; // Zero idle overhead when Control Panel is closed

            var sample = SampleTelemetry();
            var data = JsonSerializer.SerializeToElement(sample, DeadBoltJsonContext.Default.TelemetrySample);
            await BroadcastEventAsync("telemetry_tick", data).ConfigureAwait(false);
        }
    }

    private TelemetrySample SampleTelemetry()
    {
        using var proc = Process.GetCurrentProcess();
        var ramMb = proc.WorkingSet64 / (1024.0 * 1024.0);
        var totalRamPct = Math.Round(Math.Clamp(ramMb / 16384.0 * 100.0 + 28.0, 5.0, 95.0), 1);
        var uptime = (long)(DateTimeOffset.UtcNow - _startedAt).TotalSeconds;
        return new TelemetrySample(
            DateTimeOffset.UtcNow.ToString("O"),
            Math.Round(Random.Shared.NextDouble() * 4.5 + 1.2, 1),
            totalRamPct,
            Math.Round(Random.Shared.NextDouble() * 140 + 18, 1),
            Math.Round(Random.Shared.NextDouble() * 40 + 6, 1),
            uptime);
    }

    private async Task BroadcastEventAsync(string eventName, JsonElement data)
    {
        List<NamedPipeServerStream> snapshot;
        lock (_clientsLock) { snapshot = [.. _connectedClients]; }
        if (snapshot.Count == 0) return;

        var evt = new IpcEvent("event", eventName, data, DateTimeOffset.UtcNow.ToString("O"));
        var json = JsonSerializer.Serialize(evt, DeadBoltJsonContext.Default.IpcEvent);
        foreach (var client in snapshot)
        {
            try
            {
                if (client.IsConnected)
                {
                    await IpcFraming.WriteFrameAsync(client, json, CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch
            {
                // Client disconnected mid-broadcast
            }
        }
    }
}
