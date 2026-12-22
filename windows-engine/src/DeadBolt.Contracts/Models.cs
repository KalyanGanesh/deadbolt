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
