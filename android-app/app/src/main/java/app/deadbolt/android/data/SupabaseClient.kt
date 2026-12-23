package app.deadbolt.android.data

import android.content.Context
import android.os.Build
import app.deadbolt.android.BuildConfig
import app.deadbolt.android.crypto.Ed25519Crypto
import app.deadbolt.android.crypto.KeystoreCrypto
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import java.io.BufferedReader
import java.io.InputStreamReader
import java.net.HttpURLConnection
import java.net.URL
import java.security.SecureRandom
import java.time.Instant
import java.time.temporal.ChronoUnit
import java.util.UUID

@Serializable
data class SupabaseAuthUserDto(
    val id: String,
    val email: String? = null,
)

@Serializable
data class SupabaseAuthSessionDto(
    @SerialName("access_token") val accessToken: String,
    @SerialName("refresh_token") val refreshToken: String,
    @SerialName("expires_in") val expiresIn: Int = 3600,
    val user: SupabaseAuthUserDto? = null,
)

@Serializable
data class SupabaseDeviceDto(
    val id: String? = null,
    @SerialName("user_id") val userId: String,
    val platform: String,
    @SerialName("display_name") val displayName: String,
    @SerialName("ed25519_public_key") val ed25519PublicKey: String,
    @SerialName("ecdh_public_key") val ecdhPublicKey: String,
    @SerialName("app_version") val appVersion: String,
    @SerialName("os_version") val osVersion: String? = null,
    @SerialName("last_seen_at") val lastSeenAt: String? = null,
)

@Serializable
data class SupabaseCommandInsertDto(
    val id: String,
    @SerialName("user_id") val userId: String,
    @SerialName("target_device_id") val targetDeviceId: String,
    @SerialName("signer_device_id") val signerDeviceId: String,
    @SerialName("module_id") val moduleId: String,
    val action: String,
    val payload: JsonObject = buildJsonObject {},
    val nonce: String,
    @SerialName("biometric_challenge_id") val biometricChallengeId: String? = null,
    @SerialName("ed25519_signature") val ed25519Signature: String,
    @SerialName("issued_at") val issuedAt: String,
    @SerialName("expires_at") val expiresAt: String,
)

@Serializable
data class SupabaseDeviceModuleUpsertDto(
    @SerialName("user_id") val userId: String,
    @SerialName("device_id") val deviceId: String,
    @SerialName("module_id") val moduleId: String,
    val enabled: Boolean,
    @SerialName("updated_by_device_id") val updatedByDeviceId: String? = null,
)

data class CommandStatusResult(
    val status: String,
    val message: String?,
    val imageBase64: String? = null,
)

data class SupabaseSessionInfo(
    val configured: Boolean,
    val signedIn: Boolean,
    val url: String,
    val email: String?,
    val userId: String?,
    val deviceId: String?,
)

/**
 * Lightweight, zero-dependency Supabase Auth + PostgREST client for DeadBolt Android.
 * Uses pure HttpURLConnection + kotlinx.serialization to keep the release APK lean (~2.1 MB).
 */
class SupabaseClient(private val context: Context) {
    private val prefs = context.getSharedPreferences("deadbolt_supabase", Context.MODE_PRIVATE)
    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
        explicitNulls = false
    }

    private var url: String
        get() = (prefs.getString("url", null) ?: BuildConfig.SUPABASE_URL).trim().trimEnd('/')
        set(value) = prefs.edit().putString("url", value.trim().trimEnd('/')).apply()

    private var publishableKey: String
        get() = (prefs.getString("publishable_key", null) ?: BuildConfig.SUPABASE_PUBLISHABLE_KEY).trim()
        set(value) = prefs.edit().putString("publishable_key", value.trim()).apply()

    private var accessToken: String?
        get() = prefs.getString("access_token", null)
        set(value) = prefs.edit().putString("access_token", value).apply()

    private var refreshToken: String?
        get() {
            val enc = prefs.getString("refresh_token_enc", null)
            if (!enc.isNullOrBlank()) {
                return KeystoreCrypto.decryptFromBase64(enc)?.toString(Charsets.UTF_8)
            }
            return prefs.getString("refresh_token", null)
        }
        set(value) {
            if (value == null) {
                prefs.edit().remove("refresh_token_enc").remove("refresh_token").apply()
            } else {
                prefs.edit()
                    .putString("refresh_token_enc", KeystoreCrypto.encryptToBase64(value.toByteArray(Charsets.UTF_8)))
                    .remove("refresh_token")
                    .apply()
            }
        }

    private var expiresAtEpochSec: Long
        get() = prefs.getLong("expires_at_epoch", 0L)
        set(value) = prefs.edit().putLong("expires_at_epoch", value).apply()

    private var userId: String?
        get() = prefs.getString("user_id", null)
        set(value) = prefs.edit().putString("user_id", value).apply()

    private var email: String?
        get() = prefs.getString("email", null)
        set(value) = prefs.edit().putString("email", value).apply()

    private var deviceId: String?
        get() = prefs.getString("android_device_id", null)
        set(value) = prefs.edit().putString("android_device_id", value).apply()

    fun getSessionInfo(): SupabaseSessionInfo = SupabaseSessionInfo(
        configured = url.isNotBlank() && publishableKey.isNotBlank(),
        signedIn = !accessToken.isNullOrBlank() || !refreshToken.isNullOrBlank(),
        url = url,
        email = email,
        userId = userId,
        deviceId = deviceId,
    )

    fun configure(supabaseUrl: String, anonOrPublishableKey: String) {
        url = supabaseUrl
        publishableKey = anonOrPublishableKey
    }

    suspend fun signIn(
        emailInput: String,
        password: String,
        isSignUp: Boolean = false,
    ): Result<SupabaseSessionInfo> = withContext(Dispatchers.IO) {
        runCatching {
            require(url.isNotBlank() && publishableKey.isNotBlank()) {
                "Configure Supabase URL and publishable key first."
            }
            val endpoint = if (isSignUp) {
                "$url/auth/v1/signup"
            } else {
                "$url/auth/v1/token?grant_type=password"
            }
            val payload = buildJsonObject {
                put("email", emailInput.trim())
                put("password", password)
            }.toString()

            val (code, body) = executeHttp("POST", endpoint, payload, bearer = null)
            if (code !in 200..299) {
                error("Supabase auth failed ($code): ${body.take(180)}")
            }
            val session = json.decodeFromString<SupabaseAuthSessionDto>(body)
            saveSession(session, emailInput.trim())
            ensureDeviceRegistered().getOrNull()
            getSessionInfo()
        }
    }

    suspend fun refreshSessionIfNeeded(): Boolean = withContext(Dispatchers.IO) {
        val now = Instant.now().epochSecond
        if (!accessToken.isNullOrBlank() && now < expiresAtEpochSec - 120) return@withContext true
        val rt = refreshToken ?: return@withContext false
        if (url.isBlank() || publishableKey.isBlank()) return@withContext false

        val payload = buildJsonObject { put("refresh_token", rt) }.toString()
        val res = runCatching {
            val (code, body) = executeHttp("POST", "$url/auth/v1/token?grant_type=refresh_token", payload, bearer = null)
            if (code !in 200..299) return@runCatching false
            val session = json.decodeFromString<SupabaseAuthSessionDto>(body)
            saveSession(session, email)
            true
        }
        res.getOrDefault(false)
    }

    fun signOut() {
        prefs.edit()
            .remove("access_token")
            .remove("refresh_token")
            .remove("refresh_token_enc")
            .remove("expires_at_epoch")
            .apply()
    }

    suspend fun ensureDeviceRegistered(): Result<String> = withContext(Dispatchers.IO) {
        runCatching {
            check(refreshSessionIfNeeded()) { "Not signed in to Supabase." }
            val uid = userId ?: error("Missing user ID.")
            val pubKeyB64 = getOrCreateDevicePublicKeyB64()

            val dto = SupabaseDeviceDto(
                id = deviceId,
                userId = uid,
                platform = "android",
                displayName = "${Build.MANUFACTURER} ${Build.MODEL}".take(80),
                ed25519PublicKey = pubKeyB64,
                ecdhPublicKey = pubKeyB64,
                appVersion = BuildConfig.VERSION_NAME,
                osVersion = "Android ${Build.VERSION.RELEASE}".take(80),
                lastSeenAt = Instant.now().toString(),
            )
            val bodyJson = json.encodeToString(dto)
            val existingId = deviceId
            val endpoint = if (existingId.isNullOrBlank()) {
                "$url/rest/v1/devices"
            } else {
                "$url/rest/v1/devices?id=eq.$existingId"
            }
            val method = if (existingId.isNullOrBlank()) "POST" else "PATCH"
            val (code, respBody) = executeHttp(
                method,
                endpoint,
                bodyJson,
                bearer = accessToken,
                prefer = "return=representation",
            )
            if (code !in 200..299) error("Device registration failed ($code): ${respBody.take(160)}")
            val rows = json.decodeFromString<List<SupabaseDeviceDto>>(respBody)
            val assigned = rows.firstOrNull()?.id ?: existingId ?: error("No device ID returned.")
            deviceId = assigned
            assigned
        }
    }

    suspend fun pushModuleToggle(
        targetPcDeviceId: String,
        moduleId: String,
        enabled: Boolean,
    ): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            check(refreshSessionIfNeeded()) { "Not signed in to Supabase." }
            val uid = userId ?: error("Missing user ID.")
            val dto = SupabaseDeviceModuleUpsertDto(
                userId = uid,
                deviceId = targetPcDeviceId,
                moduleId = moduleId,
                enabled = enabled,
                updatedByDeviceId = deviceId,
            )
            val endpoint = "$url/rest/v1/device_modules?on_conflict=device_id,module_id"
            val (code, respBody) = executeHttp(
                "POST",
                endpoint,
                json.encodeToString(dto),
                bearer = accessToken,
                prefer = "resolution=merge-duplicates,return=minimal",
            )
            if (code !in 200..299) error("Module sync failed ($code): ${respBody.take(160)}")
        }
    }

    /** Signs and dispatches a canonical v1 Ed25519 command matching Windows CommandVerifier.cs. */
    suspend fun enqueueSignedCommand(
        targetPcDeviceId: String,
        moduleId: String,
        action: String,
        payload: JsonObject = buildJsonObject {},
        biometricChallengeId: String? = null,
    ): Result<String> = withContext(Dispatchers.IO) {
        runCatching {
            check(refreshSessionIfNeeded()) { "Sign in to Supabase first." }
            val uid = userId ?: error("Missing user ID.")
            val signerId = deviceId ?: ensureDeviceRegistered().getOrThrow()
            val commandId = UUID.randomUUID().toString()
            val nonceBytes = ByteArray(18).also { SecureRandom().nextBytes(it) }
            val nonceHex = nonceBytes.joinToString("") { "%02x".format(it) }
            val now = Instant.now().truncatedTo(ChronoUnit.SECONDS)
            val issuedAt = now.toString()
            val expiresAt = now.plusSeconds(120).toString()

            val canonical = listOf(
                "1",
                commandId,
                targetPcDeviceId,
                signerId,
                moduleId,
                action,
                payload.toString(),
                nonceHex,
                issuedAt,
                expiresAt,
                biometricChallengeId.orEmpty(),
            ).joinToString("|")

            val signatureBase64 = Ed25519Crypto.signBase64(context, canonical.toByteArray(Charsets.UTF_8))

            val cmd = SupabaseCommandInsertDto(
                id = commandId,
                userId = uid,
                targetDeviceId = targetPcDeviceId,
                signerDeviceId = signerId,
                moduleId = moduleId,
                action = action,
                payload = payload,
                nonce = nonceHex,
                biometricChallengeId = biometricChallengeId,
                ed25519Signature = signatureBase64,
                issuedAt = issuedAt,
                expiresAt = expiresAt,
            )
            val (code, respBody) = executeHttp(
                "POST",
                "$url/rest/v1/commands",
                json.encodeToString(cmd),
                bearer = accessToken,
                prefer = "return=minimal",
            )
            if (code !in 200..299) error("Command relay failed ($code): ${respBody.take(160)}")
            commandId
        }
    }

    suspend fun fetchCommandStatus(commandId: String): Result<CommandStatusResult> = withContext(Dispatchers.IO) {
        runCatching {
            check(refreshSessionIfNeeded()) { "Not signed in." }
            val endpoint = "$url/rest/v1/commands?id=eq.$commandId&select=status,result_payload"
            val (code, body) = executeHttp("GET", endpoint, body = null, bearer = accessToken)
            if (code !in 200..299) error("Query failed ($code)")
            val arr = json.parseToJsonElement(body) as? kotlinx.serialization.json.JsonArray
            val obj = arr?.firstOrNull() as? JsonObject ?: return@runCatching CommandStatusResult("pending", null, null)
            val status = (obj["status"] as? kotlinx.serialization.json.JsonPrimitive)?.content ?: "pending"
            val resObj = obj["result_payload"] as? JsonObject
            val msg = (resObj?.get("message") as? kotlinx.serialization.json.JsonPrimitive)?.content
            val dataObj = resObj?.get("data") as? JsonObject
            val b64 = (dataObj?.get("dataBase64") as? kotlinx.serialization.json.JsonPrimitive)?.content
            CommandStatusResult(status, msg, b64)
        }
    }

    suspend fun claimPairingSession(sessionId: String): Result<Unit> = withContext(Dispatchers.IO) {
        runCatching {
            check(refreshSessionIfNeeded()) { "Not signed in to Supabase." }
            val androidId = deviceId ?: ensureDeviceRegistered().getOrThrow()
            val body = buildJsonObject {
                put("claimed_by_android_id", androidId)
                put("status", "claimed")
                put("claimed_at", Instant.now().toString())
            }.toString()
            val (code, respBody) = executeHttp(
                "PATCH",
                "$url/rest/v1/pairing_sessions?id=eq.$sessionId&status=eq.pending",
                body,
                bearer = accessToken,
                prefer = "return=minimal",
            )
            if (code !in 200..299) error("Could not claim pairing session ($code): ${respBody.take(140)}")
        }
    }

    suspend fun checkDeviceOnline(targetPcDeviceId: String): Result<Pair<Boolean, Long>> = withContext(Dispatchers.IO) {
        runCatching {
            check(refreshSessionIfNeeded()) { "Not signed in to Supabase." }
            val startMs = System.currentTimeMillis()
            val endpoint = "$url/rest/v1/devices?id=eq.$targetPcDeviceId&select=id,last_seen_at"
            val (code, respBody) = executeHttp("GET", endpoint, body = null, bearer = accessToken)
            val latency = (System.currentTimeMillis() - startMs).coerceAtLeast(1L)
            if (code !in 200..299) error("Ping query failed ($code)")
            val online = respBody.contains(targetPcDeviceId)
            online to latency
        }
    }

    private fun saveSession(session: SupabaseAuthSessionDto, fallbackEmail: String?) {
        accessToken = session.accessToken
        refreshToken = session.refreshToken
        expiresAtEpochSec = Instant.now().epochSecond + session.expiresIn.coerceAtLeast(60)
        session.user?.id?.let { userId = it }
        (session.user?.email ?: fallbackEmail)?.let { email = it }
    }

    private fun getOrCreateDevicePublicKeyB64(): String =
        Ed25519Crypto.getDevicePublicKeyBase64(context)

    private fun executeHttp(
        method: String,
        endpoint: String,
        body: String?,
        bearer: String?,
        prefer: String? = null,
    ): Pair<Int, String> {
        val conn = (URL(endpoint).openConnection() as HttpURLConnection).apply {
            requestMethod = method
            connectTimeout = 12_000
            readTimeout = 12_000
            setRequestProperty("apikey", publishableKey)
            setRequestProperty("Content-Type", "application/json")
            if (!bearer.isNullOrBlank()) setRequestProperty("Authorization", "Bearer $bearer")
            if (!prefer.isNullOrBlank()) setRequestProperty("Prefer", prefer)
            doInput = true
        }
        if (body != null) {
            conn.doOutput = true
            conn.outputStream.use { it.write(body.toByteArray(Charsets.UTF_8)) }
        }
        val code = conn.responseCode
        val stream = if (code in 200..299) conn.inputStream else conn.errorStream
        val text = stream?.let { s ->
            BufferedReader(InputStreamReader(s, Charsets.UTF_8)).use { it.readText() }
        }.orEmpty()
        conn.disconnect()
        return code to text
    }
}
