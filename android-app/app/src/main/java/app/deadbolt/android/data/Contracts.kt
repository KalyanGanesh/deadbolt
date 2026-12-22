package app.deadbolt.android.data

import kotlinx.serialization.Serializable

@Serializable
data class ModuleManifest(
    val manifestVersion: String,
    val contractVersion: String,
    val modules: List<ModuleDefinition>,
)

@Serializable
data class ModuleDefinition(
    val id: String,
    val name: String,
    val description: String,
    val category: String,
    val riskLevel: String,
    val requiresBiometric: Boolean,
    val userToggleable: Boolean,
    val defaultEnabled: Boolean,
    val alwaysActive: Boolean = false,
    val hasSafetyTimer: Boolean = false,
    val phase: Int? = null,
    val status: String,
    val actions: List<String> = emptyList(),
)

/**
 * Mirrors contracts/pairing-qr.schema.json (v1).
 */
@Serializable
data class PairingQrPayload(
    val version: Int,
    val sessionId: String,
    val pcDeviceId: String,
    val pcDisplayName: String,
    val pcEd25519PublicKey: String,
    val pcEcdhPublicKey: String,
    val bleMac: String? = null,
    val bleServiceUuid: String,
    val nonce: String,
    val issuedAt: String,
    val expiresAt: String,
)

data class PairedPcInfo(
    val deviceId: String,
    val displayName: String,
    val ed25519PublicKey: String,
    val ecdhPublicKey: String,
    val bleMac: String?,
    val bleServiceUuid: String,
    val pairedAtIso: String,
)

data class ModuleUiState(
    val definition: ModuleDefinition,
    val enabled: Boolean,
)

data class PingResult(
    val online: Boolean,
    val latencyMs: Int,
    val watchdogState: String,
    val timestampLabel: String,
)
