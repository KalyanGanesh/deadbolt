using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeadBolt.Contracts;

public static class DeadBoltConstants
{
    public const string ContractVersion = "1.0.0";
    public const string ServiceName = "DeadBoltService";
    public const string IpcPipeName = "DeadBolt.Ipc.v1";
    public const string WatchdogPipeName = "DeadBolt.Watchdog.v1";
    public const int MaxIpcFrameBytes = 1024 * 1024; // 1 MiB
    public const string ProgramDataSubdir = "DeadBolt";
}

public sealed record ModuleDefinition(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("riskLevel")] string RiskLevel,
    [property: JsonPropertyName("requiresBiometric")] bool RequiresBiometric,
    [property: JsonPropertyName("userToggleable")] bool UserToggleable,
    [property: JsonPropertyName("defaultEnabled")] bool DefaultEnabled,
    [property: JsonPropertyName("alwaysActive")] bool AlwaysActive,
    [property: JsonPropertyName("phase")] int? Phase,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("hasSafetyTimer")] bool HasSafetyTimer,
    [property: JsonPropertyName("actions")] string[] Actions);

public sealed record ModuleStateDto(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("riskLevel")] string RiskLevel,
    [property: JsonPropertyName("requiresBiometric")] bool RequiresBiometric,
    [property: JsonPropertyName("userToggleable")] bool UserToggleable,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("alwaysActive")] bool AlwaysActive,
    [property: JsonPropertyName("hasSafetyTimer")] bool HasSafetyTimer,
    [property: JsonPropertyName("phase")] int? Phase,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("health")] string Health,
    [property: JsonPropertyName("actions")] string[] Actions);

public sealed record AuditEventDto(
    [property: JsonPropertyName("eventId")] string EventId,
    [property: JsonPropertyName("seq")] long Seq,
    [property: JsonPropertyName("timestamp")] string Timestamp,
    [property: JsonPropertyName("actor")] string Actor,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("moduleId")] string ModuleId,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("result")] string Result,
    [property: JsonPropertyName("details")] JsonElement? Details,
    [property: JsonPropertyName("prevHash")] string PrevHash,
    [property: JsonPropertyName("eventHash")] string EventHash);

public sealed record TelemetrySample(
    [property: JsonPropertyName("timestamp")] string Timestamp,
    [property: JsonPropertyName("cpuPercent")] double CpuPercent,
    [property: JsonPropertyName("ramPercent")] double RamPercent,
    [property: JsonPropertyName("netRxKbps")] double NetRxKbps,
    [property: JsonPropertyName("netTxKbps")] double NetTxKbps,
    [property: JsonPropertyName("uptimeSeconds")] long UptimeSeconds);

public sealed record ServiceStatusDto(
    [property: JsonPropertyName("serviceState")] string ServiceState,
    [property: JsonPropertyName("watchdogState")] string WatchdogState,
    [property: JsonPropertyName("tamperProtection")] bool TamperProtection,
    [property: JsonPropertyName("engineVersion")] string EngineVersion,
    [property: JsonPropertyName("uiVersion")] string UiVersion,
    [property: JsonPropertyName("deviceName")] string DeviceName,
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("ipcConnected")] bool IpcConnected,
    [property: JsonPropertyName("supabasePaired")] bool SupabasePaired,
    [property: JsonPropertyName("pinConfigured")] bool PinConfigured,
    [property: JsonPropertyName("pinLocked")] bool PinLocked,
    [property: JsonPropertyName("activeModules")] int ActiveModules,
    [property: JsonPropertyName("uptimeSeconds")] long UptimeSeconds);

public sealed record SignedCommandEnvelope(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("commandId")] string CommandId,
    [property: JsonPropertyName("targetDeviceId")] string TargetDeviceId,
    [property: JsonPropertyName("signerDeviceId")] string SignerDeviceId,
    [property: JsonPropertyName("moduleId")] string ModuleId,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("payload")] JsonElement Payload,
    [property: JsonPropertyName("nonce")] string Nonce,
    [property: JsonPropertyName("issuedAt")] string IssuedAt,
    [property: JsonPropertyName("expiresAt")] string ExpiresAt,
    [property: JsonPropertyName("biometricChallengeId")] string? BiometricChallengeId,
    [property: JsonPropertyName("ed25519Signature")] string Ed25519Signature);

public sealed record IpcError(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message);

public sealed record IpcRequest(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("params")] JsonElement Params);

public sealed record IpcResponse(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("result")] JsonElement? Result,
    [property: JsonPropertyName("error")] IpcError? Error)
{
    public static IpcResponse Success(string id, JsonElement? result = null) =>
        new("response", id, true, result, null);

    public static IpcResponse Failure(string id, string code, string message) =>
        new("response", id, false, null, new IpcError(code, message));
}

public sealed record IpcEvent(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("event")] string Event,
    [property: JsonPropertyName("data")] JsonElement Data,
    [property: JsonPropertyName("timestamp")] string Timestamp);

public sealed record SetModuleStateParams(
    [property: JsonPropertyName("moduleId")] string ModuleId,
    [property: JsonPropertyName("enabled")] bool Enabled);

public sealed record PinVerifyParams(
    [property: JsonPropertyName("pin")] string Pin);

public sealed record PinVerifyResult(
    [property: JsonPropertyName("valid")] bool Valid,
    [property: JsonPropertyName("failedAttempts")] int FailedAttempts,
    [property: JsonPropertyName("retryAfterSeconds")] int RetryAfterSeconds);

public sealed record PinChangeParams(
    [property: JsonPropertyName("currentPin")] string CurrentPin,
    [property: JsonPropertyName("newPin")] string NewPin);

public sealed record ThemePrefsDto(
    [property: JsonPropertyName("preset")] string Preset,
    [property: JsonPropertyName("navLayout")] string NavLayout,
    [property: JsonPropertyName("density")] string Density,
    [property: JsonPropertyName("animationSpeed")] double AnimationSpeed,
    [property: JsonPropertyName("fontPairing")] string FontPairing,
    [property: JsonPropertyName("asciiPalette")] string AsciiPalette);

public sealed record HeartbeatMessage(
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("pid")] int Pid,
    [property: JsonPropertyName("timestampUtc")] string TimestampUtc,
    [property: JsonPropertyName("state")] string State);

public sealed record PairingInfoDto(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("displayName")] string DisplayName,
    [property: JsonPropertyName("bleServiceUuid")] string BleServiceUuid,
    [property: JsonPropertyName("supabasePaired")] bool SupabasePaired,
    [property: JsonPropertyName("primaryAndroidDevice")] string? PrimaryAndroidDevice);

// ── Supabase Auth & Realtime Relay DTOs (100% source-generated, AOT-safe) ──

public sealed record SupabaseStatusDto(
    [property: JsonPropertyName("configured")] bool Configured,
    [property: JsonPropertyName("signedIn")] bool SignedIn,
    [property: JsonPropertyName("realtimeConnected")] bool RealtimeConnected,
    [property: JsonPropertyName("url")] string? Url,
    [property: JsonPropertyName("userId")] string? UserId,
    [property: JsonPropertyName("email")] string? Email,
    [property: JsonPropertyName("deviceId")] string? DeviceId,
    [property: JsonPropertyName("ed25519PublicKey")] string Ed25519PublicKey,
    [property: JsonPropertyName("lastSyncAtUtc")] string? LastSyncAtUtc,
    [property: JsonPropertyName("lastError")] string? LastError);

public sealed record SupabaseSignInParams(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("publishableKey")] string PublishableKey,
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("password")] string Password,
    [property: JsonPropertyName("isSignUp")] bool IsSignUp = false);

public sealed record SupabasePasswordGrantRequest(
    [property: JsonPropertyName("email")] string Email,
    [property: JsonPropertyName("password")] string Password);

public sealed record SupabaseRefreshGrantRequest(
    [property: JsonPropertyName("refresh_token")] string RefreshToken);

public sealed record SupabaseAuthUser(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("email")] string? Email);

public sealed record SupabaseAuthSession(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("token_type")] string? TokenType,
    [property: JsonPropertyName("user")] SupabaseAuthUser? User);

public sealed record SupabaseDeviceRow(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("user_id")] string UserId,
    [property: JsonPropertyName("platform")] string Platform,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("ed25519_public_key")] string Ed25519PublicKey,
    [property: JsonPropertyName("ecdh_public_key")] string EcdhPublicKey,
    [property: JsonPropertyName("app_version")] string AppVersion,
    [property: JsonPropertyName("ui_version")] string? UiVersion,
    [property: JsonPropertyName("os_version")] string? OsVersion,
    [property: JsonPropertyName("last_seen_at")] string? LastSeenAt);

public sealed record SupabaseDeviceModuleRow(
    [property: JsonPropertyName("user_id")] string UserId,
    [property: JsonPropertyName("device_id")] string DeviceId,
    [property: JsonPropertyName("module_id")] string ModuleId,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("config")] JsonElement? Config);

public sealed record SupabaseCommandRow(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("user_id")] string UserId,
    [property: JsonPropertyName("target_device_id")] string TargetDeviceId,
    [property: JsonPropertyName("signer_device_id")] string SignerDeviceId,
    [property: JsonPropertyName("module_id")] string ModuleId,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("payload")] JsonElement Payload,
    [property: JsonPropertyName("nonce")] string Nonce,
    [property: JsonPropertyName("biometric_challenge_id")] string? BiometricChallengeId,
    [property: JsonPropertyName("ed25519_signature")] string Ed25519Signature,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("issued_at")] string IssuedAt,
    [property: JsonPropertyName("expires_at")] string ExpiresAt);

public sealed record SupabaseCommandUpdate(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("result_payload")] JsonElement ResultPayload,
    [property: JsonPropertyName("executed_at")] string ExecutedAt);

public sealed record SupabaseAuditLogRow(
    [property: JsonPropertyName("user_id")] string UserId,
    [property: JsonPropertyName("device_id")] string DeviceId,
    [property: JsonPropertyName("seq")] long Seq,
    [property: JsonPropertyName("actor")] string Actor,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("module_id")] string ModuleId,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("result")] string Result,
    [property: JsonPropertyName("details")] JsonElement Details,
    [property: JsonPropertyName("prev_hash")] string PrevHash,
    [property: JsonPropertyName("event_hash")] string EventHash,
    [property: JsonPropertyName("occurred_at")] string OccurredAt);

public sealed record SupabaseCommandResultPayload(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("data")] JsonElement? Data = null);

public sealed record SupabasePersistedState(
    [property: JsonPropertyName("url")] string? Url,
    [property: JsonPropertyName("publishableKey")] string? PublishableKey,
    [property: JsonPropertyName("userId")] string? UserId,
    [property: JsonPropertyName("email")] string? Email,
    [property: JsonPropertyName("deviceId")] string? DeviceId,
    [property: JsonPropertyName("ed25519PrivateKeyProtectedB64")] string? Ed25519PrivateKeyProtectedB64,
    [property: JsonPropertyName("ed25519PublicKeyB64")] string? Ed25519PublicKeyB64,
    [property: JsonPropertyName("ecdhPublicKeyB64")] string? EcdhPublicKeyB64,
    [property: JsonPropertyName("refreshTokenProtectedB64")] string? RefreshTokenProtectedB64);

// ── OTA Manifest & Hot-Patch DTOs ──

public sealed record OtaArtifactDto(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("sha256")] string Sha256,
    [property: JsonPropertyName("sizeBytes")] long SizeBytes,
    [property: JsonPropertyName("minCoreVersion")] string? MinCoreVersion,
    [property: JsonPropertyName("mandatory")] bool Mandatory);

public sealed record OtaManifestDto(
    [property: JsonPropertyName("manifestVersion")] int ManifestVersion,
    [property: JsonPropertyName("channel")] string Channel,
    [property: JsonPropertyName("publishedAt")] string PublishedAt,
    [property: JsonPropertyName("releaseNotesUrl")] string ReleaseNotesUrl,
    [property: JsonPropertyName("artifacts")] OtaArtifactDto[] Artifacts,
    [property: JsonPropertyName("ed25519Signature")] string? Ed25519Signature);

public sealed record OtaCheckResultDto(
    [property: JsonPropertyName("checked")] bool Checked,
    [property: JsonPropertyName("signatureValid")] bool SignatureValid,
    [property: JsonPropertyName("currentCoreVersion")] string CurrentCoreVersion,
    [property: JsonPropertyName("currentUiVersion")] string CurrentUiVersion,
    [property: JsonPropertyName("latestUiVersion")] string? LatestUiVersion,
    [property: JsonPropertyName("latestMsiVersion")] string? LatestMsiVersion,
    [property: JsonPropertyName("uiUpdateAvailable")] bool UiUpdateAvailable,
    [property: JsonPropertyName("msiUpdateAvailable")] bool MsiUpdateAvailable,
    [property: JsonPropertyName("releaseNotesUrl")] string? ReleaseNotesUrl,
    [property: JsonPropertyName("uiArtifact")] OtaArtifactDto? UiArtifact,
    [property: JsonPropertyName("msiArtifact")] OtaArtifactDto? MsiArtifact,
    [property: JsonPropertyName("message")] string Message);

public sealed record OtaApplyResultDto(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("appliedVersion")] string? AppliedVersion,
    [property: JsonPropertyName("activeDir")] string? ActiveDir,
    [property: JsonPropertyName("message")] string Message);

public sealed record OtaConfigDto(
    [property: JsonPropertyName("serverUrl")] string ServerUrl,
    [property: JsonPropertyName("manifestUrl")] string ManifestUrl);

public sealed record OtaSetServerParams(
    [property: JsonPropertyName("serverUrl")] string ServerUrl);

// ── Pairing QR & Persistence DTOs ──

public sealed record PairingQrPayloadDto(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("sessionId")] string SessionId,
    [property: JsonPropertyName("pcDeviceId")] string PcDeviceId,
    [property: JsonPropertyName("pcDisplayName")] string PcDisplayName,
    [property: JsonPropertyName("pcEd25519PublicKey")] string PcEd25519PublicKey,
    [property: JsonPropertyName("pcEcdhPublicKey")] string PcEcdhPublicKey,
    [property: JsonPropertyName("bleMac")] string? BleMac,
    [property: JsonPropertyName("bleServiceUuid")] string BleServiceUuid,
    [property: JsonPropertyName("nonce")] string Nonce,
    [property: JsonPropertyName("issuedAt")] string IssuedAt,
    [property: JsonPropertyName("expiresAt")] string ExpiresAt);

public sealed record SupabasePairingSessionInsert(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("user_id")] string UserId,
    [property: JsonPropertyName("pc_device_id")] string PcDeviceId,
    [property: JsonPropertyName("nonce")] string Nonce,
    [property: JsonPropertyName("ble_service_uuid")] string BleServiceUuid,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("expires_at")] string ExpiresAt);

public sealed record PersistedEmergencyState(
    [property: JsonPropertyName("totpSecretProtectedB64")] string TotpSecretProtectedB64,
    [property: JsonPropertyName("bleSecretProtectedB64")] string BleSecretProtectedB64,
    [property: JsonPropertyName("passphraseSaltB64")] string PassphraseSaltB64,
    [property: JsonPropertyName("passphraseHashB64")] string PassphraseHashB64,
    [property: JsonPropertyName("recoveryCodeHashes")] string[] RecoveryCodeHashes);

public sealed record DesktopActionResultParams(
    [property: JsonPropertyName("requestId")] string RequestId,
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("data")] JsonElement? Data = null);
