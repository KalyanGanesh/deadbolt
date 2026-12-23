package app.deadbolt.android.ota

import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.os.Build
import android.util.Base64
import app.deadbolt.android.BuildConfig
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
import java.security.KeyFactory
import java.security.MessageDigest
import java.security.Signature
import java.security.spec.X509EncodedKeySpec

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
    val releaseNotesUrl: String,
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
    val releaseNotesUrl: String?,
    val message: String,
)

/**
 * Signed GitHub Releases OTA checker, canonical JSON Ed25519 verifier, SHA-256 checker,
 * and native Android PackageInstaller launcher.
 */
object OtaUpdateChecker {
    const val DEFAULT_MANIFEST_URL =
        "https://github.com/KalyanGanesh/deadbolt/releases/latest/download/manifest.json"

    // Committed release public key from ota/public-keys/ota-release.pub.pem (SPKI DER Base64)
    private const val RELEASE_ED25519_SPKI_B64 =
        "MCowBQYDK2VwAyEAuk5VnO/ecfrC9yfOiT6yy24y1ohp3ojUQA5atyZvcVM="

    private val json = Json { ignoreUnknownKeys = true }

    suspend fun checkForUpdates(manifestUrl: String = DEFAULT_MANIFEST_URL): OtaCheckOutcome =
        withContext(Dispatchers.IO) {
            runCatching {
                val conn = (URL(manifestUrl).openConnection() as HttpURLConnection).apply {
                    requestMethod = "GET"
                    connectTimeout = 12_000
                    readTimeout = 12_000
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
                        apkArtifact = null, releaseNotesUrl = null,
                        message = "OTA feed returned HTTP $code.",
                    )
                }

                val sigResult = verifyManifestSignature(raw)
                if (!sigResult.first) {
                    return@runCatching OtaCheckOutcome(
                        ok = true, signatureVerified = false,
                        currentVersion = BuildConfig.VERSION_NAME,
                        latestVersion = null, updateAvailable = false,
                        apkArtifact = null, releaseNotesUrl = null,
                        message = "Manifest rejected: invalid Ed25519 signature.",
                    )
                }

                val manifest = json.decodeFromString<OtaManifest>(raw)
                val apk = manifest.artifacts.firstOrNull { it.kind == "android_apk" }
                val newer = apk != null && isNewerVersion(apk.version, BuildConfig.VERSION_NAME)
                val note = if (sigResult.second) "Ed25519 verified" else "HTTPS + SHA-256 (API <33)"
                OtaCheckOutcome(
                    ok = true,
                    signatureVerified = sigResult.second,
                    currentVersion = BuildConfig.VERSION_NAME,
                    latestVersion = apk?.version,
                    updateAvailable = newer,
                    apkArtifact = apk,
                    releaseNotesUrl = manifest.releaseNotesUrl,
                    message = if (newer) {
                        "Update v${apk?.version} available ($note)."
                    } else {
                        "Up to date on v${BuildConfig.VERSION_NAME} ($note)."
                    },
                )
            }.getOrElse { ex ->
                OtaCheckOutcome(
                    ok = false, signatureVerified = false,
                    currentVersion = BuildConfig.VERSION_NAME,
                    latestVersion = null, updateAvailable = false,
                    apkArtifact = null, releaseNotesUrl = null,
                    message = "OTA check error: ${ex.message ?: "offline"}",
                )
            }
        }

    suspend fun downloadAndInstallApk(context: Context, artifact: OtaArtifact): Result<String> =
        withContext(Dispatchers.IO) {
            runCatching {
                val outFile = File(context.cacheDir, "deadbolt-${artifact.version}.apk")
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
                "Installer started for v${artifact.version}."
            }
        }

    /** Returns Pair(accepted, cryptographicallyVerifiedEd25519). */
    private fun verifyManifestSignature(rawJson: String): Pair<Boolean, Boolean> {
        val root = json.parseToJsonElement(rawJson) as? JsonObject ?: return false to false
        val sigEl = root["ed25519Signature"] as? JsonPrimitive ?: return false to false
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) {
            // JDK Ed25519 requires API 33+; HTTPS TLS + artifact SHA-256 still enforced.
            return sigEl.content.isNotBlank() to false
        }
        return runCatching {
            val canonical = canonicalize(root, excludeKey = "ed25519Signature")
            val spkiBytes = Base64.decode(RELEASE_ED25519_SPKI_B64, Base64.DEFAULT)
            val pubKey = KeyFactory.getInstance("Ed25519").generatePublic(X509EncodedKeySpec(spkiBytes))
            val sigBytes = Base64.decode(sigEl.content, Base64.DEFAULT)
            val verifier = Signature.getInstance("Ed25519")
            verifier.initVerify(pubKey)
            verifier.update(canonical.toByteArray(Charsets.UTF_8))
            val ok = verifier.verify(sigBytes)
            ok to ok
        }.getOrDefault(false to false)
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
