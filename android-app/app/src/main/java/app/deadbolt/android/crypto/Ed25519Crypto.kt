package app.deadbolt.android.crypto

import android.content.Context
import android.util.Base64
import net.i2p.crypto.eddsa.EdDSAEngine
import net.i2p.crypto.eddsa.EdDSAPrivateKey
import net.i2p.crypto.eddsa.EdDSAPublicKey
import net.i2p.crypto.eddsa.spec.EdDSANamedCurveTable
import net.i2p.crypto.eddsa.spec.EdDSAPrivateKeySpec
import net.i2p.crypto.eddsa.spec.EdDSAPublicKeySpec
import java.security.MessageDigest
import java.security.SecureRandom

/**
 * Cross-API (Android 8.0 / API 26+) pure Ed25519 signing and verification using net.i2p.crypto:eddsa.
 * Exports 32-byte raw public keys matching Windows engine NSec KeyBlobFormat.RawPublicKey.
 */
object Ed25519Crypto {
    private val spec = EdDSANamedCurveTable.getByName(EdDSANamedCurveTable.ED_25519)
    private val spkiPrefix = byteArrayOf(
        0x30, 0x2a, 0x30, 0x05, 0x06, 0x03, 0x2b, 0x65, 0x70, 0x03, 0x21, 0x00,
    )

    private fun prefs(context: Context) =
        context.getSharedPreferences("deadbolt_ed25519", Context.MODE_PRIVATE)

    private fun getOrCreateSeed(context: Context): ByteArray {
        val p = prefs(context)
        val enc = p.getString("seed_enc_b64", null)
        if (!enc.isNullOrBlank()) {
            val dec = KeystoreCrypto.decryptFromBase64(enc)
            if (dec != null && dec.size == 32) return dec
        }
        // Migrate legacy unencrypted seed if present
        val legacy = p.getString("seed_b64", null)
        if (!legacy.isNullOrBlank()) {
            val bytes = Base64.decode(legacy, Base64.NO_WRAP)
            if (bytes.size == 32) {
                p.edit()
                    .putString("seed_enc_b64", KeystoreCrypto.encryptToBase64(bytes))
                    .remove("seed_b64")
                    .apply()
                return bytes
            }
        }
        val seed = ByteArray(32).also { SecureRandom().nextBytes(it) }
        p.edit().putString("seed_enc_b64", KeystoreCrypto.encryptToBase64(seed)).apply()
        return seed
    }

    /** Returns the device's raw 32-byte Ed25519 public key encoded as Base64 (matches CommandVerifier.cs). */
    fun getDevicePublicKeyBase64(context: Context): String {
        val privSpec = EdDSAPrivateKeySpec(getOrCreateSeed(context), spec)
        val pubSpec = EdDSAPublicKeySpec(privSpec.a, spec)
        val raw = pubSpec.a.toByteArray() // exactly 32 bytes
        return Base64.encodeToString(raw, Base64.NO_WRAP)
    }

    /** Signs UTF-8 message bytes with the device's persistent Ed25519 private key and returns Base64 signature. */
    fun signBase64(context: Context, messageUtf8: ByteArray): String {
        val privSpec = EdDSAPrivateKeySpec(getOrCreateSeed(context), spec)
        val privKey = EdDSAPrivateKey(privSpec)
        val engine = EdDSAEngine(MessageDigest.getInstance(spec.hashAlgorithm))
        engine.initSign(privKey)
        engine.update(messageUtf8)
        return Base64.encodeToString(engine.sign(), Base64.NO_WRAP)
    }

    /** Verifies an Ed25519 signature against either a raw 32-byte or 44-byte SPKI Base64 public key. */
    fun verifyBase64(spkiOrRawPublicKeyB64: String, messageUtf8: ByteArray, signatureB64: String): Boolean =
        runCatching {
            val rawKey = extractRaw32Bytes(Base64.decode(spkiOrRawPublicKeyB64.trim(), Base64.DEFAULT))
            val pubKey = EdDSAPublicKey(EdDSAPublicKeySpec(rawKey, spec))
            val sigBytes = Base64.decode(signatureB64.trim(), Base64.DEFAULT)
            val engine = EdDSAEngine(MessageDigest.getInstance(spec.hashAlgorithm))
            engine.initVerify(pubKey)
            engine.update(messageUtf8)
            engine.verify(sigBytes)
        }.getOrDefault(false)

    private fun extractRaw32Bytes(bytes: ByteArray): ByteArray = when {
        bytes.size == 32 -> bytes
        bytes.size == 44 && bytes.copyOfRange(0, 12).contentEquals(spkiPrefix) -> bytes.copyOfRange(12, 44)
        else -> error("Unsupported Ed25519 public key length: ${bytes.size}")
    }
}
