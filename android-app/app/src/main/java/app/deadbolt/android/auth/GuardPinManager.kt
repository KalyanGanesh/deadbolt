package app.deadbolt.android.auth

import android.content.Context
import android.util.Base64
import java.security.MessageDigest
import java.security.SecureRandom
import javax.crypto.SecretKeyFactory
import javax.crypto.spec.PBEKeySpec

data class PinCheckResult(
    val valid: Boolean,
    val failedAttempts: Int,
    val retryAfterSeconds: Int,
)

/**
 * 4-digit Guard PIN verifier for everyday Android access.
 * Uses PBKDF2-HMAC-SHA256 with per-install salt and exponential lockout backoff.
 * Default dev PIN: 1234 (never stored in plaintext).
 */
class GuardPinManager(context: Context) {
    private val prefs = context.getSharedPreferences("deadbolt_guard_pin", Context.MODE_PRIVATE)
    private var failedAttempts = 0
    private var lockedUntilMs = 0L

    init {
        if (!prefs.contains(KEY_HASH)) {
            savePin("1234")
        }
    }

    fun verify(pin: String): PinCheckResult {
        val now = System.currentTimeMillis()
        if (lockedUntilMs > now) {
            val wait = ((lockedUntilMs - now + 999) / 1000).toInt()
            return PinCheckResult(false, failedAttempts, wait)
        }
        if (pin.length != 4 || !pin.all { it.isDigit() }) {
            return recordFailure(now)
        }

        val salt = Base64.decode(prefs.getString(KEY_SALT, ""), Base64.NO_WRAP)
        val expected = Base64.decode(prefs.getString(KEY_HASH, ""), Base64.NO_WRAP)
        val candidate = derive(pin, salt)

        return if (MessageDigest.isEqual(candidate, expected)) {
            failedAttempts = 0
            lockedUntilMs = 0L
            PinCheckResult(true, 0, 0)
        } else {
            recordFailure(now)
        }
    }

    fun changePin(currentPin: String, newPin: String): Boolean {
        if (newPin.length != 4 || !newPin.all { it.isDigit() }) return false
        if (!verify(currentPin).valid) return false
        savePin(newPin)
        return true
    }

    private fun recordFailure(now: Long): PinCheckResult {
        failedAttempts++
        val delaySeconds = if (failedAttempts < 3) 0 else minOf(300, (1 shl (failedAttempts - 2)) * 5)
        if (delaySeconds > 0) {
            lockedUntilMs = now + delaySeconds * 1000L
        }
        return PinCheckResult(false, failedAttempts, delaySeconds)
    }

    private fun savePin(pin: String) {
        val salt = ByteArray(16).also { SecureRandom().nextBytes(it) }
        val hash = derive(pin, salt)
        prefs.edit()
            .putString(KEY_SALT, Base64.encodeToString(salt, Base64.NO_WRAP))
            .putString(KEY_HASH, Base64.encodeToString(hash, Base64.NO_WRAP))
            .apply()
    }

    private fun derive(pin: String, salt: ByteArray): ByteArray {
        val spec = PBEKeySpec(pin.toCharArray(), salt, 120_000, 256)
        return SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256").generateSecret(spec).encoded
    }

    private companion object {
        const val KEY_SALT = "pin_salt"
        const val KEY_HASH = "pin_hash"
    }
}
