using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DeadBolt.Contracts;
using NSec.Cryptography;

namespace DeadBolt.Core;

/// <summary>
/// AOT-safe Supabase Auth + PostgREST + Realtime WebSocket command relay client.
/// Uses zero reflection and persists secrets (refresh token, Ed25519 private key) via Windows DPAPI.
/// </summary>
public sealed class SupabaseRelayClient : IDisposable
{
    private readonly string? _statePath;
    private readonly HttpClient _http;
    private readonly CommandVerifier _verifier;
    private readonly SignatureAlgorithm _ed25519 = SignatureAlgorithm.Ed25519;
    private readonly ConcurrentDictionary<string, byte[]> _signerKeyCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _stateLock = new();

    private string? _url;
    private string? _publishableKey;
    private string? _accessToken;
    private string? _refreshToken;
    private DateTimeOffset _accessTokenExpiresAt = DateTimeOffset.MinValue;
    private string? _userId;
    private string? _email;
    private string? _deviceId;
    private byte[] _ed25519PrivateKey = [];
    private string _ed25519PublicKeyB64 = string.Empty;
    private string _ecdhPublicKeyB64 = string.Empty;
    private volatile bool _realtimeConnected;
    private DateTimeOffset? _lastSyncAtUtc;
    private string? _lastError;
    private int _phxRef;

    public event Func<SupabaseCommandRow, Task<SupabaseCommandResultPayload>>? CommandReceived;
    public event Func<string, bool, Task>? ModuleToggleReceived;
    public event Action<SupabaseStatusDto>? StatusChanged;

    public SupabaseRelayClient(string? statePath = null, HttpClient? httpClient = null, CommandVerifier? verifier = null)
    {
        _statePath = statePath;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _verifier = verifier ?? new CommandVerifier();

        LoadOrInitializeState();
        ApplyEnvironmentDefaultsIfUnset();
    }

    public string Ed25519PublicKeyBase64 => _ed25519PublicKeyB64;
    public string? DeviceId => _deviceId;
    public bool IsSignedIn => !string.IsNullOrEmpty(_accessToken) || !string.IsNullOrEmpty(_refreshToken);
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_url) && !string.IsNullOrWhiteSpace(_publishableKey);

    public SupabaseStatusDto GetStatus()
    {
        lock (_stateLock)
        {
            return new SupabaseStatusDto(
                Configured: IsConfigured,
                SignedIn: IsSignedIn,
                RealtimeConnected: _realtimeConnected,
                Url: _url,
                UserId: _userId,
                Email: _email,
                DeviceId: _deviceId,
                Ed25519PublicKey: _ed25519PublicKeyB64,
                LastSyncAtUtc: _lastSyncAtUtc?.ToString("O"),
                LastError: _lastError);
        }
    }

    public static Uri BuildRealtimeWebSocketUri(string supabaseUrl, string publishableKey)
    {
        var baseUri = new Uri(supabaseUrl.Trim().TrimEnd('/'));
        var wsScheme = baseUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ? "wss" : "ws";
        var builder = new UriBuilder(baseUri)
        {
            Scheme = wsScheme,
            Port = baseUri.IsDefaultPort ? -1 : baseUri.Port,
            Path = "/realtime/v1/websocket",
            Query = $"apikey={Uri.EscapeDataString(publishableKey)}&vsn=1.0.0",
        };
        return builder.Uri;
    }

    public async Task<(bool Ok, string Message, SupabaseStatusDto Status)> SignInAsync(
        SupabaseSignInParams p, CancellationToken ct)
    {
        var cleanUrl = p.Url.Trim().TrimEnd('/');
        if (!Uri.TryCreate(cleanUrl, UriKind.Absolute, out var uri) ||
            !(uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            return (false, "Invalid Supabase URL.", GetStatus());
        }
        if (string.IsNullOrWhiteSpace(p.PublishableKey))
            return (false, "Missing Supabase publishable key.", GetStatus());
        if (string.IsNullOrWhiteSpace(p.Email) || string.IsNullOrWhiteSpace(p.Password))
            return (false, "Email and password are required.", GetStatus());

        lock (_stateLock)
        {
            _url = cleanUrl;
            _publishableKey = p.PublishableKey.Trim();
            _lastError = null;
        }

        var endpoint = p.IsSignUp
            ? $"{cleanUrl}/auth/v1/signup"
            : $"{cleanUrl}/auth/v1/token?grant_type=password";

        var body = JsonSerializer.Serialize(
            new SupabasePasswordGrantRequest(p.Email.Trim(), p.Password),
            DeadBoltJsonContext.Default.SupabasePasswordGrantRequest);

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        req.Headers.Add("apikey", _publishableKey);

        try
        {
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var errMsg = $"Auth failed ({(int)resp.StatusCode}): {Truncate(json, 180)}";
                SetError(errMsg);
                return (false, errMsg, GetStatus());
            }

            var session = JsonSerializer.Deserialize(json, DeadBoltJsonContext.Default.SupabaseAuthSession);
            if (session is null || string.IsNullOrEmpty(session.AccessToken))
            {
                var msg = p.IsSignUp
                    ? "Sign-up succeeded; confirm your email before signing in."
                    : "Auth response did not include an access token.";
                SetError(p.IsSignUp ? null : msg);
                return (p.IsSignUp, msg, GetStatus());
            }

            ApplySession(session, p.Email.Trim());
            await EnsureDeviceRegisteredAsync(ct).ConfigureAwait(false);
            PersistState();
            NotifyStatusChanged();
            return (true, "Signed in and device registered.", GetStatus());
        }
        catch (Exception ex)
        {
            SetError(ex.Message);
            return (false, ex.Message, GetStatus());
        }
    }

    public async Task<bool> RefreshSessionIfNeededAsync(CancellationToken ct)
    {
        if (!IsConfigured) return false;
        if (!string.IsNullOrEmpty(_accessToken) && DateTimeOffset.UtcNow < _accessTokenExpiresAt.AddMinutes(-2))
            return true;
        if (string.IsNullOrEmpty(_refreshToken)) return false;

        var body = JsonSerializer.Serialize(
            new SupabaseRefreshGrantRequest(_refreshToken),
            DeadBoltJsonContext.Default.SupabaseRefreshGrantRequest);

        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_url}/auth/v1/token?grant_type=refresh_token")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        req.Headers.Add("apikey", _publishableKey!);

        try
        {
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                SetError($"Token refresh failed ({(int)resp.StatusCode}).");
                return false;
            }
            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var session = JsonSerializer.Deserialize(json, DeadBoltJsonContext.Default.SupabaseAuthSession);
            if (session is null || string.IsNullOrEmpty(session.AccessToken)) return false;

            ApplySession(session, _email);
            PersistState();
            NotifyStatusChanged();
            return true;
        }
        catch (Exception ex)
        {
            SetError(ex.Message);
            return false;
        }
    }

    public void SignOut()
    {
        lock (_stateLock)
        {
            _accessToken = null;
            _refreshToken = null;
            _accessTokenExpiresAt = DateTimeOffset.MinValue;
            _realtimeConnected = false;
            _lastError = null;
        }
        PersistState();
        NotifyStatusChanged();
    }

    public async Task<(bool Ok, string Message, PairingQrPayloadDto? Qr)> CreatePairingQrAsync(
        string fallbackDeviceId, CancellationToken ct)
    {
        var sessionId = Guid.NewGuid().ToString("D");
        var nonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(18));
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(3);
        const string bleUuid = "0000db01-0000-1000-8000-00805f9b34fb";
        var effectiveDeviceId = _deviceId ?? fallbackDeviceId;

        if (IsSignedIn && await RefreshSessionIfNeededAsync(ct).ConfigureAwait(false) &&
            await EnsureDeviceRegisteredAsync(ct).ConfigureAwait(false) &&
            !string.IsNullOrEmpty(_userId) && !string.IsNullOrEmpty(_deviceId))
        {
            effectiveDeviceId = _deviceId;
            var insert = new SupabasePairingSessionInsert(
                Id: sessionId,
                UserId: _userId,
                PcDeviceId: _deviceId,
                Nonce: nonce,
                BleServiceUuid: bleUuid,
                Status: "pending",
                ExpiresAt: expires.ToString("O"));
            var body = JsonSerializer.Serialize(insert, DeadBoltJsonContext.Default.SupabasePairingSessionInsert);
            using var req = CreateAuthedRequest(HttpMethod.Post, $"{_url}/rest/v1/pairing_sessions", body);
            req.Headers.Add("Prefer", "return=minimal");
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return (false, $"Could not register pairing session ({(int)resp.StatusCode}): {Truncate(err, 120)}", null);
            }
        }

        var qr = new PairingQrPayloadDto(
            Version: 1,
            SessionId: sessionId,
            PcDeviceId: effectiveDeviceId,
            PcDisplayName: Environment.MachineName,
            PcEd25519PublicKey: _ed25519PublicKeyB64,
            PcEcdhPublicKey: _ecdhPublicKeyB64,
            BleMac: null,
            BleServiceUuid: bleUuid,
            Nonce: nonce,
            IssuedAt: now.ToString("O"),
            ExpiresAt: expires.ToString("O"));
        return (true, IsSignedIn ? "Live Supabase pairing QR generated (3m TTL)." : "Offline pairing QR generated (3m TTL).", qr);
    }

    public async Task<bool> EnsureDeviceRegisteredAsync(CancellationToken ct)
    {
        if (!await RefreshSessionIfNeededAsync(ct).ConfigureAwait(false) || string.IsNullOrEmpty(_userId))
            return false;

        var row = new SupabaseDeviceRow(
            Id: _deviceId,
            UserId: _userId,
            Platform: "windows",
            DisplayName: Environment.MachineName,
            Ed25519PublicKey: _ed25519PublicKeyB64,
            EcdhPublicKey: _ecdhPublicKeyB64,
            AppVersion: "0.1.0",
            UiVersion: "0.1.0",
            OsVersion: Truncate(Environment.OSVersion.VersionString, 80),
            LastSeenAt: DateTimeOffset.UtcNow.ToString("O"));

        var body = JsonSerializer.Serialize(row, DeadBoltJsonContext.Default.SupabaseDeviceRow);
        var url = string.IsNullOrEmpty(_deviceId)
            ? $"{_url}/rest/v1/devices"
            : $"{_url}/rest/v1/devices?id=eq.{Uri.EscapeDataString(_deviceId)}";
        var method = string.IsNullOrEmpty(_deviceId) ? HttpMethod.Post : HttpMethod.Patch;

        using var req = CreateAuthedRequest(method, url, body);
        req.Headers.Add("Prefer", "return=representation");

        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            // If existing device_id vanished server-side, retry as insert once.
            if (method == HttpMethod.Patch && (int)resp.StatusCode == 404)
            {
                _deviceId = null;
                return await EnsureDeviceRegisteredAsync(ct).ConfigureAwait(false);
            }
            SetError($"Device registration failed ({(int)resp.StatusCode}): {Truncate(json, 160)}");
            return false;
        }

        var rows = JsonSerializer.Deserialize(json, DeadBoltJsonContext.Default.SupabaseDeviceRowArray);
        if (rows is { Length: > 0 } && !string.IsNullOrEmpty(rows[0].Id))
        {
            lock (_stateLock)
            {
                _deviceId = rows[0].Id;
                _lastSyncAtUtc = DateTimeOffset.UtcNow;
                _lastError = null;
            }
            PersistState();
            NotifyStatusChanged();
            return true;
        }
        return !string.IsNullOrEmpty(_deviceId);
    }

    public async Task PushModuleStateAsync(string moduleId, bool enabled, CancellationToken ct)
    {
        if (!await RefreshSessionIfNeededAsync(ct).ConfigureAwait(false)) return;
        if (string.IsNullOrEmpty(_userId) || string.IsNullOrEmpty(_deviceId)) return;

        var row = new SupabaseDeviceModuleRow(_userId, _deviceId, moduleId, enabled, null);
        var body = JsonSerializer.Serialize(row, DeadBoltJsonContext.Default.SupabaseDeviceModuleRow);
        using var req = CreateAuthedRequest(
            HttpMethod.Post,
            $"{_url}/rest/v1/device_modules?on_conflict=device_id,module_id",
            body);
        req.Headers.Add("Prefer", "resolution=merge-duplicates,return=minimal");

        try
        {
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                lock (_stateLock) { _lastSyncAtUtc = DateTimeOffset.UtcNow; }
            }
        }
        catch (Exception ex)
        {
            SetError(ex.Message);
        }
    }

    public async Task PushAuditLogAsync(AuditEventDto evt, CancellationToken ct)
    {
        if (!await RefreshSessionIfNeededAsync(ct).ConfigureAwait(false)) return;
        if (string.IsNullOrEmpty(_userId) || string.IsNullOrEmpty(_deviceId)) return;

        using var emptyObj = JsonDocument.Parse("{}");
        var details = evt.Details is { ValueKind: JsonValueKind.Object } d ? d : emptyObj.RootElement.Clone();
        var row = new SupabaseAuditLogRow(
            UserId: _userId,
            DeviceId: _deviceId,
            Seq: evt.Seq,
            Actor: evt.Actor,
            Source: evt.Source,
            ModuleId: evt.ModuleId,
            Action: evt.Action,
            Result: evt.Result,
            Details: details,
            PrevHash: evt.PrevHash,
            EventHash: evt.EventHash,
            OccurredAt: evt.Timestamp);

        var body = JsonSerializer.Serialize(row, DeadBoltJsonContext.Default.SupabaseAuditLogRow);
        using var req = CreateAuthedRequest(HttpMethod.Post, $"{_url}/rest/v1/audit_logs", body);
        req.Headers.Add("Prefer", "resolution=ignore-duplicates,return=minimal");

        try
        {
            await _http.SendAsync(req, ct).ConfigureAwait(false);
        }
        catch
        {
            // Local hash-chained audit log remains source of truth if offline.
        }
    }

    /// <summary>
    /// Long-running Realtime WebSocket loop (Phoenix channel protocol v1.0.0) with heartbeat & backoff.
    /// Subscribes to public.commands (INSERT) and public.device_modules (UPDATE/INSERT) for this device.
    /// </summary>
    public async Task RunRealtimeLoopAsync(CancellationToken ct)
    {
        var backoff = TimeSpan.FromSeconds(2);
        while (!ct.IsCancellationRequested)
        {
            if (!IsConfigured || !IsSignedIn)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
                continue;
            }

            try
            {
                if (!await RefreshSessionIfNeededAsync(ct).ConfigureAwait(false) ||
                    !await EnsureDeviceRegisteredAsync(ct).ConfigureAwait(false))
                {
                    await Task.Delay(backoff, ct).ConfigureAwait(false);
                    backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, 60));
                    continue;
                }

                // Catch up on any pending commands issued while offline before streaming live.
                await PollPendingCommandsAsync(ct).ConfigureAwait(false);

                using var ws = new ClientWebSocket();
                var wsUri = BuildRealtimeWebSocketUri(_url!, _publishableKey!);
                await ws.ConnectAsync(wsUri, ct).ConfigureAwait(false);

                _realtimeConnected = true;
                SetError(null);
                backoff = TimeSpan.FromSeconds(2);
                NotifyStatusChanged();

                await SendPhoenixJoinAsync(ws, "realtime:public:commands", "commands", "INSERT", $"target_device_id=eq.{_deviceId}", ct).ConfigureAwait(false);
                await SendPhoenixJoinAsync(ws, "realtime:public:device_modules", "device_modules", "*", $"device_id=eq.{_deviceId}", ct).ConfigureAwait(false);

                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var hbTask = RunHeartbeatAsync(ws, linked.Token);
                try
                {
                    await ReceiveLoopAsync(ws, linked.Token).ConfigureAwait(false);
                }
                finally
                {
                    await linked.CancelAsync().ConfigureAwait(false);
                    try { await hbTask.ConfigureAwait(false); } catch { }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                SetError(ex.Message);
            }
            finally
            {
                if (_realtimeConnected)
                {
                    _realtimeConnected = false;
                    NotifyStatusChanged();
                }
            }

            await Task.Delay(backoff, ct).ConfigureAwait(false);
            backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, 60));
        }
    }

    public async Task PollPendingCommandsAsync(CancellationToken ct)
    {
        if (!await RefreshSessionIfNeededAsync(ct).ConfigureAwait(false) || string.IsNullOrEmpty(_deviceId))
            return;

        var url = $"{_url}/rest/v1/commands?target_device_id=eq.{Uri.EscapeDataString(_deviceId)}&status=eq.pending&order=created_at.asc&limit=25";
        using var req = CreateAuthedRequest(HttpMethod.Get, url, body: null);
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return;

        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var cmds = JsonSerializer.Deserialize(json, DeadBoltJsonContext.Default.SupabaseCommandRowArray);
        if (cmds is null) return;

        foreach (var cmd in cmds)
        {
            await ProcessCommandAsync(cmd, ct).ConfigureAwait(false);
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        using var ms = new MemoryStream();

        while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
        {
            ms.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, ct).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close) return;
                ms.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            var raw = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            await HandleRealtimeMessageAsync(raw, ct).ConfigureAwait(false);
        }
    }

    private async Task HandleRealtimeMessageAsync(string rawJson, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            if (!root.TryGetProperty("event", out var evtProp)) return;
            var evtName = evtProp.GetString();
            if (!string.Equals(evtName, "postgres_changes", StringComparison.Ordinal)) return;

            if (!root.TryGetProperty("payload", out var payload) ||
                !payload.TryGetProperty("data", out var data) ||
                !data.TryGetProperty("table", out var tableProp) ||
                !data.TryGetProperty("record", out var record))
            {
                return;
            }

            var table = tableProp.GetString();
            if (string.Equals(table, "commands", StringComparison.Ordinal))
            {
                var cmd = JsonSerializer.Deserialize(record.GetRawText(), DeadBoltJsonContext.Default.SupabaseCommandRow);
                if (cmd is not null && string.Equals(cmd.Status, "pending", StringComparison.OrdinalIgnoreCase))
                {
                    await ProcessCommandAsync(cmd, ct).ConfigureAwait(false);
                }
            }
            else if (string.Equals(table, "device_modules", StringComparison.Ordinal))
            {
                var mod = JsonSerializer.Deserialize(record.GetRawText(), DeadBoltJsonContext.Default.SupabaseDeviceModuleRow);
                if (mod is not null && ModuleToggleReceived is not null)
                {
                    await ModuleToggleReceived.Invoke(mod.ModuleId, mod.Enabled).ConfigureAwait(false);
                }
            }
        }
        catch
        {
            // Ignore malformed Realtime frames without dropping the socket.
        }
    }

    private async Task ProcessCommandAsync(SupabaseCommandRow cmd, CancellationToken ct)
    {
        var signerKey = await GetSignerPublicKeyAsync(cmd.SignerDeviceId, ct).ConfigureAwait(false);
        SupabaseCommandResultPayload outcome;
        string finalStatus;

        if (signerKey is null || signerKey.Length != 32)
        {
            outcome = new SupabaseCommandResultPayload(false, "Unknown or invalid signer device Ed25519 key.");
            finalStatus = "rejected";
        }
        else
        {
            var envelope = new SignedCommandEnvelope(
                Version: 1,
                CommandId: cmd.Id,
                TargetDeviceId: cmd.TargetDeviceId,
                SignerDeviceId: cmd.SignerDeviceId,
                ModuleId: cmd.ModuleId,
                Action: cmd.Action,
                Payload: cmd.Payload,
                Nonce: cmd.Nonce,
                IssuedAt: cmd.IssuedAt,
                ExpiresAt: cmd.ExpiresAt,
                BiometricChallengeId: cmd.BiometricChallengeId,
                Ed25519Signature: cmd.Ed25519Signature);

            var (valid, reason) = _verifier.Verify(envelope, _deviceId ?? string.Empty, signerKey, DateTimeOffset.UtcNow);
            if (!valid)
            {
                outcome = new SupabaseCommandResultPayload(false, reason);
                finalStatus = "rejected";
            }
            else if (CommandReceived is null)
            {
                outcome = new SupabaseCommandResultPayload(false, "No command handler attached.");
                finalStatus = "rejected";
            }
            else
            {
                outcome = await CommandReceived.Invoke(cmd).ConfigureAwait(false);
                finalStatus = outcome.Ok ? "executed" : "rejected";
            }
        }

        await ReportCommandResultAsync(cmd.Id, finalStatus, outcome, ct).ConfigureAwait(false);
    }

    private async Task<byte[]?> GetSignerPublicKeyAsync(string signerDeviceId, CancellationToken ct)
    {
        if (_signerKeyCache.TryGetValue(signerDeviceId, out var cached)) return cached;
        if (!await RefreshSessionIfNeededAsync(ct).ConfigureAwait(false)) return null;

        var url = $"{_url}/rest/v1/devices?id=eq.{Uri.EscapeDataString(signerDeviceId)}&select=id,user_id,platform,display_name,ed25519_public_key,ecdh_public_key,app_version";
        using var req = CreateAuthedRequest(HttpMethod.Get, url, body: null);
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;

        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var rows = JsonSerializer.Deserialize(json, DeadBoltJsonContext.Default.SupabaseDeviceRowArray);
        if (rows is not { Length: > 0 }) return null;

        try
        {
            var raw = Convert.FromBase64String(rows[0].Ed25519PublicKey);
            if (raw.Length == 32)
            {
                _signerKeyCache[signerDeviceId] = raw;
                return raw;
            }
        }
        catch (FormatException) { }
        return null;
    }

    private async Task ReportCommandResultAsync(string commandId, string status, SupabaseCommandResultPayload outcome, CancellationToken ct)
    {
        if (!await RefreshSessionIfNeededAsync(ct).ConfigureAwait(false)) return;

        var resultEl = JsonSerializer.SerializeToElement(outcome, DeadBoltJsonContext.Default.SupabaseCommandResultPayload);
        var update = new SupabaseCommandUpdate(status, resultEl, DateTimeOffset.UtcNow.ToString("O"));
        var body = JsonSerializer.Serialize(update, DeadBoltJsonContext.Default.SupabaseCommandUpdate);
        using var req = CreateAuthedRequest(HttpMethod.Patch, $"{_url}/rest/v1/commands?id=eq.{Uri.EscapeDataString(commandId)}", body);
        req.Headers.Add("Prefer", "return=minimal");

        try
        {
            await _http.SendAsync(req, ct).ConfigureAwait(false);
            lock (_stateLock) { _lastSyncAtUtc = DateTimeOffset.UtcNow; }
        }
        catch { }
    }

    private async Task SendPhoenixJoinAsync(
        ClientWebSocket ws, string topic, string table, string eventType, string filter, CancellationToken ct)
    {
        var refId = Interlocked.Increment(ref _phxRef);
        var accessToken = _accessToken ?? string.Empty;
        var payload = $$"""
        {"topic":"{{topic}}","event":"phx_join","payload":{"config":{"broadcast":{"self":false},"presence":{"key":""},"postgres_changes":[{"event":"{{eventType}}","schema":"public","table":"{{table}}","filter":"{{filter}}"}]},"access_token":"{{accessToken}}"},"ref":"{{refId}}"}
        """;
        await SendTextAsync(ws, payload, ct).ConfigureAwait(false);
    }

    private async Task RunHeartbeatAsync(ClientWebSocket ws, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(25));
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            if (ws.State != WebSocketState.Open) break;
            var refId = Interlocked.Increment(ref _phxRef);
            var hb = $$"""{"topic":"phoenix","event":"heartbeat","payload":{},"ref":"{{refId}}"}""";
            await SendTextAsync(ws, hb, ct).ConfigureAwait(false);
        }
    }

    private static async Task SendTextAsync(ClientWebSocket ws, string text, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        await ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct).ConfigureAwait(false);
    }

    private HttpRequestMessage CreateAuthedRequest(HttpMethod method, string url, string? body)
    {
        var req = new HttpRequestMessage(method, url);
        req.Headers.Add("apikey", _publishableKey!);
        if (!string.IsNullOrEmpty(_accessToken))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        }
        if (body is not null)
        {
            req.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }
        return req;
    }

    private void ApplySession(SupabaseAuthSession session, string? fallbackEmail)
    {
        lock (_stateLock)
        {
            _accessToken = session.AccessToken;
            _refreshToken = session.RefreshToken;
            _accessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(session.ExpiresIn, 60));
            _userId = session.User?.Id ?? _userId;
            _email = session.User?.Email ?? fallbackEmail ?? _email;
            _lastError = null;
        }
    }

    private void SetError(string? message)
    {
        lock (_stateLock) { _lastError = message; }
        NotifyStatusChanged();
    }

    private void NotifyStatusChanged() => StatusChanged?.Invoke(GetStatus());

    private void LoadOrInitializeState()
    {
        if (_statePath is not null && File.Exists(_statePath))
        {
            try
            {
                var raw = File.ReadAllText(_statePath);
                var saved = JsonSerializer.Deserialize(raw, DeadBoltJsonContext.Default.SupabasePersistedState);
                if (saved is not null)
                {
                    _url = saved.Url;
                    _publishableKey = saved.PublishableKey;
                    _userId = saved.UserId;
                    _email = saved.Email;
                    _deviceId = saved.DeviceId;
                    _ed25519PublicKeyB64 = saved.Ed25519PublicKeyB64 ?? string.Empty;
                    _ecdhPublicKeyB64 = saved.EcdhPublicKeyB64 ?? string.Empty;
                    if (!string.IsNullOrEmpty(saved.Ed25519PrivateKeyProtectedB64))
                        _ed25519PrivateKey = Unprotect(Convert.FromBase64String(saved.Ed25519PrivateKeyProtectedB64));
                    if (!string.IsNullOrEmpty(saved.RefreshTokenProtectedB64))
                        _refreshToken = Encoding.UTF8.GetString(Unprotect(Convert.FromBase64String(saved.RefreshTokenProtectedB64)));
                }
            }
            catch
            {
                // Corrupt state file; reinitialize keypair cleanly below.
            }
        }

        if (_ed25519PrivateKey.Length == 0 || string.IsNullOrEmpty(_ed25519PublicKeyB64))
        {
            using var edKey = Key.Create(_ed25519, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport });
            _ed25519PrivateKey = edKey.Export(KeyBlobFormat.RawPrivateKey);
            _ed25519PublicKeyB64 = Convert.ToBase64String(edKey.PublicKey.Export(KeyBlobFormat.RawPublicKey));

            using var dhKey = Key.Create(KeyAgreementAlgorithm.X25519, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.None });
            _ecdhPublicKeyB64 = Convert.ToBase64String(dhKey.PublicKey.Export(KeyBlobFormat.RawPublicKey));
            PersistState();
        }
    }

    private void ApplyEnvironmentDefaultsIfUnset()
    {
        if (string.IsNullOrWhiteSpace(_url))
            _url = Environment.GetEnvironmentVariable("SUPABASE_URL")?.Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(_publishableKey))
            _publishableKey = Environment.GetEnvironmentVariable("SUPABASE_PUBLISHABLE_KEY")?.Trim();
    }

    private void PersistState()
    {
        if (_statePath is null) return;
        try
        {
            var dir = Path.GetDirectoryName(_statePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var state = new SupabasePersistedState(
                Url: _url,
                PublishableKey: _publishableKey,
                UserId: _userId,
                Email: _email,
                DeviceId: _deviceId,
                Ed25519PrivateKeyProtectedB64: _ed25519PrivateKey.Length > 0 ? Convert.ToBase64String(Protect(_ed25519PrivateKey)) : null,
                Ed25519PublicKeyB64: _ed25519PublicKeyB64,
                EcdhPublicKeyB64: _ecdhPublicKeyB64,
                RefreshTokenProtectedB64: !string.IsNullOrEmpty(_refreshToken) ? Convert.ToBase64String(Protect(Encoding.UTF8.GetBytes(_refreshToken))) : null);

            var json = JsonSerializer.Serialize(state, DeadBoltJsonContext.Default.SupabasePersistedState);
            File.WriteAllText(_statePath, json);
        }
        catch { }
    }

    private static byte[] Protect(byte[] data) =>
        OperatingSystem.IsWindows()
            ? ProtectedData.Protect(data, optionalEntropy: null, DataProtectionScope.LocalMachine)
            : data;

    private static byte[] Unprotect(byte[] data) =>
        OperatingSystem.IsWindows()
            ? ProtectedData.Unprotect(data, optionalEntropy: null, DataProtectionScope.LocalMachine)
            : data;

    private static string Truncate(string value, int maxLen) =>
        value.Length <= maxLen ? value : value[..maxLen];

    public void Dispose()
    {
        _http.Dispose();
    }
}
