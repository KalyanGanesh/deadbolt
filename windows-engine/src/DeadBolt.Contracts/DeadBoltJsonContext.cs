using System.Text.Json.Serialization;

namespace DeadBolt.Contracts;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(ModuleDefinition))]
[JsonSerializable(typeof(ModuleStateDto))]
[JsonSerializable(typeof(ModuleStateDto[]))]
[JsonSerializable(typeof(AuditEventDto))]
[JsonSerializable(typeof(AuditEventDto[]))]
[JsonSerializable(typeof(TelemetrySample))]
[JsonSerializable(typeof(ServiceStatusDto))]
[JsonSerializable(typeof(SignedCommandEnvelope))]
[JsonSerializable(typeof(IpcError))]
[JsonSerializable(typeof(IpcRequest))]
[JsonSerializable(typeof(IpcResponse))]
[JsonSerializable(typeof(IpcEvent))]
[JsonSerializable(typeof(SetModuleStateParams))]
[JsonSerializable(typeof(PinVerifyParams))]
[JsonSerializable(typeof(PinVerifyResult))]
[JsonSerializable(typeof(PinChangeParams))]
[JsonSerializable(typeof(ThemePrefsDto))]
[JsonSerializable(typeof(HeartbeatMessage))]
[JsonSerializable(typeof(PairingInfoDto))]
[JsonSerializable(typeof(Dictionary<string, bool>))]
public sealed partial class DeadBoltJsonContext : JsonSerializerContext;
