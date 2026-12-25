using System.Collections.Concurrent;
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
    private const string EngineVersion = "0.5.0";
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
    private readonly SystemTelemetrySampler _telemetrySampler = new();
    private string _uiVersion = EngineVersion;
    private ThemePrefsDto _themePrefs = new("frost", "sidebar", "comfortable", 1.0, "default", "phosphor");
    private readonly string _deviceId = Guid.NewGuid().ToString("D");
    private volatile bool _emergencyExitRequested;
    private DateTimeOffset _lastWatchdogBeat = DateTimeOffset.MinValue;
    private readonly Lock _clientsLock = new();
    private readonly List<NamedPipeServerStream> _connectedClients = [];
    private readonly ConcurrentDictionary<string, TaskCompletionSource<DesktopActionResultParams>> _pendingDesktopActions = new(StringComparer.Ordinal);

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
        // Yield immediately so Windows SCM receives SERVICE_RUNNING without blocking MSI StartServices.
        await Task.Yield();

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
        _ota = new OtaUpdateService(
            uiActiveDir,
            configPath: Path.Combine(_dataDir, "state", "updater.json"));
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
        // Route interactive desktop actions (LockWorkStation, GDI screenshot) through Session-1 DeadBolt.Panel when connected.
        if (cmd.ModuleId == "screenshots" && cmd.Action == "capture_screen")
        {
            var deskRes = await TryInvokeDesktopActionAsync("desktop_capture_screen", TimeSpan.FromSeconds(7)).ConfigureAwait(false);
            if (deskRes is { Ok: true })
            {
                LogAudit(cmd.SignerDeviceId, "android", cmd.ModuleId, $"remote:{cmd.Action}", "ok", deskRes.Data);
                return new SupabaseCommandResultPayload(true, deskRes.Message, deskRes.Data);
            }
        }

        var res = await _modules.ExecuteCommandAsync(cmd.ModuleId, cmd.Action, cmd.Payload, CancellationToken.None).ConfigureAwait(false);

        if (res.Ok && cmd.ModuleId == "lock_message" && cmd.Action == "show_message")
        {
            var lockNow = !(cmd.Payload.ValueKind == JsonValueKind.Object &&
                            cmd.Payload.TryGetProperty("lockNow", out var ln) &&
                            ln.ValueKind == JsonValueKind.False);
            if (lockNow)
            {
                _ = BroadcastEventAsync("desktop_lock_now", JsonDocument.Parse("{}").RootElement.Clone());
            }
        }

        LogAudit(
            cmd.SignerDeviceId,
            "android",
            cmd.ModuleId,
            $"remote:{cmd.Action}",
            res.Ok ? "ok" : "denied",
            res.Data);
        return new SupabaseCommandResultPayload(res.Ok, res.Message, res.Data);
    }

    private async Task<DesktopActionResultParams?> TryInvokeDesktopActionAsync(string eventName, TimeSpan timeout)
    {
        int count;
        lock (_clientsLock) { count = _connectedClients.Count; }
        if (count == 0) return null;

        var requestId = Guid.NewGuid().ToString("D");
        var tcs = new TaskCompletionSource<DesktopActionResultParams>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingDesktopActions[requestId] = tcs;
        try
        {
            var payload = JsonDocument.Parse($$"""{"requestId":"{{requestId}}"}""").RootElement.Clone();
            await BroadcastEventAsync(eventName, payload).ConfigureAwait(false);
            return await tcs.Task.WaitAsync(timeout).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
        finally
        {
            _pendingDesktopActions.TryRemove(requestId, out _);
        }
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
                case "ota_get_config":
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(_ota.GetConfig(), DeadBoltJsonContext.Default.OtaConfigDto));
                case "ota_set_server_url":
                {
                    var p = JsonSerializer.Deserialize(req.Params.GetRawText(), DeadBoltJsonContext.Default.OtaSetServerParams);
                    if (p is null) return IpcResponse.Failure(req.Id, "bad_params", "Missing serverUrl.");
                    var (ok, msg, cfg) = _ota.SetServerUrl(p.ServerUrl);
                    if (!ok) return IpcResponse.Failure(req.Id, "bad_url", msg);
                    LogAudit("local-user", "windows_ui", "ota_updater", $"server_url_set:{cfg.ServerUrl}", "ok");
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(cfg, DeadBoltJsonContext.Default.OtaConfigDto));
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
                case "ota_apply_msi_update":
                {
                    var res = await _ota.ApplyMsiUpdateAsync(EngineVersion, _uiVersion, ct).ConfigureAwait(false);
                    if (res.Ok && !string.IsNullOrEmpty(res.AppliedVersion))
                    {
                        LogAudit("local-user", "windows_ui", "ota_updater", $"msi_install_started:{res.AppliedVersion}", "ok");
                    }
                    return IpcResponse.Success(req.Id, JsonSerializer.SerializeToElement(res, DeadBoltJsonContext.Default.OtaApplyResultDto));
                }
                case "subscribe_desktop_actions":
                    return IpcResponse.Success(req.Id);
                case "desktop_action_result":
                {
                    var p = JsonSerializer.Deserialize(req.Params.GetRawText(), DeadBoltJsonContext.Default.DesktopActionResultParams);
                    if (p is not null && _pendingDesktopActions.TryRemove(p.RequestId, out var tcs))
                    {
                        tcs.TrySetResult(p);
                    }
                    return IpcResponse.Success(req.Id);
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
        var uptime = (long)(DateTimeOffset.UtcNow - _startedAt).TotalSeconds;
        return _telemetrySampler.Sample(uptime);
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
