package app.deadbolt.android.auth

import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.Base64
import androidx.biometric.BiometricManager
import androidx.biometric.BiometricManager.Authenticators.BIOMETRIC_STRONG
import androidx.biometric.BiometricPrompt
import androidx.core.content.ContextCompat
import androidx.fragment.app.FragmentActivity
import java.nio.charset.StandardCharsets
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.PrivateKey
import java.security.Signature
import java.security.spec.ECGenParameterSpec

/**
 * Android Keystore fingerprint-signed challenge manager for high-risk actions.
 * Strictly enforces BIOMETRIC_STRONG (Class 3 fingerprint hardware) — NO face recognition fallback.
 */
object BiometricAuthManager {
    private const val KEY_ALIAS = "deadbolt_fingerprint_signing_key"
    private const val ANDROID_KEYSTORE = "AndroidKeyStore"

    fun canUseStrongFingerprint(activity: FragmentActivity): Boolean {
        val manager = BiometricManager.from(activity)
        return manager.canAuthenticate(BIOMETRIC_STRONG) == BiometricManager.BIOMETRIC_SUCCESS
    }

    fun signChallenge(
        activity: FragmentActivity,
        title: String,
        subtitle: String,
        challenge: String,
        onSuccess: (signatureBase64: String) -> Unit,
        onFallbackOrError: (message: String) -> Unit,
    ) {
        if (!canUseStrongFingerprint(activity)) {
            onFallbackOrError("Strong fingerprint hardware not enrolled on this device.")
            return
        }

        val signature = try {
            val privateKey = ensureKeyPairAndGetPrivateKey()
            Signature.getInstance("SHA256withECDSA").apply { initSign(privateKey) }
        } catch (ex: Exception) {
            onFallbackOrError("Keystore key unavailable: ${ex.message}")
            return
        }

        val executor = ContextCompat.getMainExecutor(activity)
        val prompt = BiometricPrompt(
            activity,
            executor,
            object : BiometricPrompt.AuthenticationCallback() {
                override fun onAuthenticationSucceeded(result: BiometricPrompt.AuthenticationResult) {
                    val unlockedSig = result.cryptoObject?.signature
                    if (unlockedSig == null) {
                        onFallbackOrError("Missing Keystore signature object.")
                        return
                    }
                    try {
                        unlockedSig.update(challenge.toByteArray(StandardCharsets.UTF_8))
                        val bytes = unlockedSig.sign()
                        onSuccess(Base64.encodeToString(bytes, Base64.NO_WRAP))
                    } catch (ex: Exception) {
                        onFallbackOrError("Challenge signing failed: ${ex.message}")
                    }
                }

                override fun onAuthenticationError(errorCode: Int, errString: CharSequence) {
                    onFallbackOrError(errString.toString())
                }

                override fun onAuthenticationFailed() {
                    // Prompt stays visible for retry
                }
            },
        )

        val info = BiometricPrompt.PromptInfo.Builder()
            .setTitle(title)
            .setSubtitle(subtitle)
            .setAllowedAuthenticators(BIOMETRIC_STRONG)
            .setNegativeButtonText("Cancel")
            .build()

        prompt.authenticate(info, BiometricPrompt.CryptoObject(signature))
    }

    private fun ensureKeyPairAndGetPrivateKey(): PrivateKey {
        val ks = KeyStore.getInstance(ANDROID_KEYSTORE).apply { load(null) }
        if (!ks.containsAlias(KEY_ALIAS)) {
            val spec = KeyGenParameterSpec.Builder(
                KEY_ALIAS,
                KeyProperties.PURPOSE_SIGN or KeyProperties.PURPOSE_VERIFY,
            )
                .setAlgorithmParameterSpec(ECGenParameterSpec("secp256r1"))
                .setDigests(KeyProperties.DIGEST_SHA256)
                .setUserAuthenticationRequired(true)
                .setInvalidatedByBiometricEnrollment(true)
                .build()

            val kpg = KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_EC, ANDROID_KEYSTORE)
            kpg.initialize(spec)
            kpg.generateKeyPair()
        }
        return ks.getKey(KEY_ALIAS, null) as PrivateKey
    }
}
