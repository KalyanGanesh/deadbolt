package app.deadbolt.android.ota

import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import app.deadbolt.android.BuildConfig
import app.deadbolt.android.crypto.Ed25519Crypto
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import java.io.BufferedReader
import java.io.File
import java.io.InputStreamReader
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest

@Serializable
data class OtaArtifact(
    val kind: String,
    val version: String,
    val url: String,
    val sha256: String,
    val sizeBytes: Long = 0L,
    val minCoreVersion: String? = null,
    val mandatory: Boolean = false,
)

@Serializable
data class OtaManifest(
    val manifestVersion: Int,
    val channel: String,
    val publishedAt: String,
    val releaseNotesUrl: String = "",
    val artifacts: List<OtaArtifact>,
    val ed25519Signature: String? = null,
)

data class OtaCheckOutcome(
    val ok: Boolean,
    val signatureVerified: Boolean,
    val currentVersion: String,
    val latestVersion: String?,
    val updateAvailable: Boolean,
    val apkArtifact: OtaArtifact?,
    val allArtifacts: List<OtaArtifact> = emptyList(),
    val releaseNotesUrl: String?,
    val message: String,
)

/**
 * Local Update Server OTA checker, canonical JSON Ed25519 verifier, SHA-256 checker,
 * and native Android PackageInstaller launcher.
 * Zero GitHub runtime dependency — fetches signed manifest.json, APKs, and patch bundles
 * directly from your local PC server (e.g. http://192.168.1.x:8787).
 */
object OtaUpdateChecker {
    private const val PREFS_NAME = "deadbolt_local_ota"
    private const val KEY_SERVER_URL = "local_server_url"
    const val DEFAULT_SERVER_URL = "http://192.168.1.100:8787"

    // Committed release public key from ota/public-keys/ota-release.pub.pem (SPKI DER Base64)
    private const val RELEASE_ED25519_SPKI_B64 =
        "MCowBQYDK2VwAyEAuk5VnO/ecfrC9yfOiT6yy24y1ohp3ojUQA5atyZvcVM="

    private val json = Json { ignoreUnknownKeys = true }

    fun getSavedServerUrl(context: Context): String =
        context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
            .getString(KEY_SERVER_URL, DEFAULT_SERVER_URL)
            ?.trim()
            ?.trimEnd('/')
            .orEmpty()
            .ifBlank { DEFAULT_SERVER_URL }

    fun saveServerUrl(context: Context, serverUrl: String): String {
        val clean = serverUrl.trim().trimEnd('/').removeSuffix("/manifest.json").trimEnd('/')
        context.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
            .edit()
            .putString(KEY_SERVER_URL, clean)
            .apply()
        return clean
    }

    fun buildManifestUrl(serverUrl: String): String {
        val clean = serverUrl.trim().trimEnd('/').removeSuffix("/manifest.json").trimEnd('/')
        return "$clean/manifest.json"
    }

    suspend fun checkForUpdates(serverUrl: String): OtaCheckOutcome =
        withContext(Dispatchers.IO) {
            val manifestUrl = buildManifestUrl(serverUrl)
            runCatching {
                val conn = (URL(manifestUrl).openConnection() as HttpURLConnection).apply {
                    requestMethod = "GET"
                    connectTimeout = 10_000
                    readTimeout = 10_000
                    setRequestProperty("User-Agent", "DeadBolt-Android/${BuildConfig.VERSION_NAME}")
                }
                val code = conn.responseCode
                val raw = (if (code in 200..299) conn.inputStream else conn.errorStream)
                    ?.let { BufferedReader(InputStreamReader(it, Charsets.UTF_8)).use(BufferedReader::readText) }
                    .orEmpty()
                conn.disconnect()

                if (code !in 200..299) {
                    return@runCatching OtaCheckOutcome(
                        ok = false, signatureVerified = false,
                        currentVersion = BuildConfig.VERSION_NAME,
                        latestVersion = null, updateAvailable = false,
                        apkArtifact = null, allArtifacts = emptyList(), releaseNotesUrl = null,
                        message = "Local server returned HTTP $code ($manifestUrl).",
                    )
                }

                val sigResult = verifyManifestSignature(raw)
                if (!sigResult.first) {
                    return@runCatching OtaCheckOutcome(
                        ok = true, signatureVerified = false,
                        currentVersion = BuildConfig.VERSION_NAME,
                        latestVersion = null, updateAvailable = false,
                        apkArtifact = null, allArtifacts = emptyList(), releaseNotesUrl = null,
                        message = "Local manifest rejected: invalid Ed25519 signature.",
                    )
                }

                val manifest = json.decodeFromString<OtaManifest>(raw)
                val apk = manifest.artifacts.firstOrNull { it.kind == "android_apk" }
                val newer = apk != null && isNewerVersion(apk.version, BuildConfig.VERSION_NAME)
                OtaCheckOutcome(
                    ok = true,
                    signatureVerified = sigResult.second,
                    currentVersion = BuildConfig.VERSION_NAME,
                    latestVersion = apk?.version,
                    updateAvailable = newer,
                    apkArtifact = apk,
                    allArtifacts = manifest.artifacts,
                    releaseNotesUrl = manifest.releaseNotesUrl,
                    message = if (newer) {
                        "Local update v${apk?.version} ready (Ed25519 verified, ${manifest.artifacts.size} artifact(s))."
                    } else {
                        "Up to date on v${BuildConfig.VERSION_NAME} (local Ed25519 verified, ${manifest.artifacts.size} artifact(s))."
                    },
                )
            }.getOrElse { ex ->
                OtaCheckOutcome(
                    ok = false, signatureVerified = false,
                    currentVersion = BuildConfig.VERSION_NAME,
                    latestVersion = null, updateAvailable = false,
                    apkArtifact = null, allArtifacts = emptyList(), releaseNotesUrl = null,
                    message = "Cannot reach $manifestUrl: ${ex.message ?: "offline"}",
                )
            }
        }

    suspend fun downloadAndInstallApk(context: Context, artifact: OtaArtifact): Result<String> =
        withContext(Dispatchers.IO) {
            runCatching {
                val updatesDir = File(context.cacheDir, "local-updates").apply { mkdirs() }
                val outFile = File(updatesDir, "deadbolt-${artifact.version}.apk")
                val conn = (URL(artifact.url).openConnection() as HttpURLConnection).apply {
                    connectTimeout = 15_000
                    readTimeout = 60_000
                    setRequestProperty("User-Agent", "DeadBolt-Android/${BuildConfig.VERSION_NAME}")
                }
                check(conn.responseCode in 200..299) { "APK download failed (HTTP ${conn.responseCode})." }
                conn.inputStream.use { input -> outFile.outputStream().use { input.copyTo(it) } }
                conn.disconnect()

                check(verifySha256(outFile, artifact.sha256)) {
                    outFile.delete()
                    "Downloaded APK failed SHA-256 check."
                }
                installApkViaPackageInstaller(context, outFile).getOrThrow()
                "Installer started for v${artifact.version} (saved locally)."
            }
        }

    /** Cryptographically verifies Ed25519 manifest signature across all Android API levels (26+). */
    private fun verifyManifestSignature(rawJson: String): Pair<Boolean, Boolean> {
        val root = json.parseToJsonElement(rawJson) as? JsonObject ?: return false to false
        val sigEl = root["ed25519Signature"] as? JsonPrimitive ?: return false to false
        val canonical = canonicalize(root, excludeKey = "ed25519Signature")
        val ok = Ed25519Crypto.verifyBase64(
            spkiOrRawPublicKeyB64 = RELEASE_ED25519_SPKI_B64,
            messageUtf8 = canonical.toByteArray(Charsets.UTF_8),
            signatureB64 = sigEl.content,
        )
        return ok to ok
    }

    private fun canonicalize(el: JsonElement, excludeKey: String? = null): String = when (el) {
        is JsonObject -> {
            val entries = el.entries
                .filter { excludeKey == null || it.key != excludeKey }
                .sortedBy { it.key }
            entries.joinToString(",", "{", "}") { (k, v) ->
                "\"${escapeJson(k)}\":${canonicalize(v)}"
            }
        }
        is JsonArray -> el.joinToString(",", "[", "]") { canonicalize(it) }
        is JsonPrimitive -> el.toString()
    }

    private fun escapeJson(s: String): String =
        s.replace("\\", "\\\\").replace("\"", "\\\"")

    fun isNewerVersion(candidate: String, current: String): Boolean {
        val c1 = parseSemVer(candidate)
        val c2 = parseSemVer(current)
        for (i in 0 until 3) {
            if (c1[i] != c2[i]) return c1[i] > c2[i]
        }
        return false
    }

    private fun parseSemVer(raw: String): IntArray {
        val clean = raw.trim().removePrefix("v").removePrefix("V").substringBefore('-')
        val parts = clean.split('.')
        return IntArray(3) { idx -> parts.getOrNull(idx)?.toIntOrNull() ?: 0 }
    }

    fun verifySha256(file: File, expectedHex: String): Boolean {
        val digest = MessageDigest.getInstance("SHA-256")
        file.inputStream().use { input ->
            val buf = ByteArray(8192)
            while (true) {
                val read = input.read(buf)
                if (read <= 0) break
                digest.update(buf, 0, read)
            }
        }
        val actual = digest.digest().joinToString("") { "%02x".format(it) }
        return actual.equals(expectedHex, ignoreCase = true)
    }

    fun installApkViaPackageInstaller(context: Context, apkFile: File): Result<Unit> = runCatching {
        val installer = context.packageManager.packageInstaller
        val params = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL)
        val sessionId = installer.createSession(params)
        installer.openSession(sessionId).use { session ->
            session.openWrite("deadbolt-update", 0, apkFile.length()).use { out ->
                apkFile.inputStream().use { it.copyTo(out) }
                session.fsync(out)
            }
            val intent = Intent("app.deadbolt.android.OTA_INSTALL_RESULT").apply {
                setPackage(context.packageName)
            }
            val pending = PendingIntent.getBroadcast(
                context,
                sessionId,
                intent,
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_MUTABLE,
            )
            session.commit(pending.intentSender)
        }
    }
}
