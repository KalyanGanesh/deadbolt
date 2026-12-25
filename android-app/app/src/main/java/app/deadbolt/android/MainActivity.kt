package app.deadbolt.android

import android.graphics.BitmapFactory
import android.os.Bundle
import android.util.Base64
import androidx.activity.compose.setContent
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.animation.Crossfade
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Dashboard
import androidx.compose.material.icons.rounded.QrCode2
import androidx.compose.material.icons.rounded.ToggleOn
import androidx.compose.material3.Icon
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.NavigationBarItemDefaults
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.fragment.app.FragmentActivity
import app.deadbolt.android.auth.BiometricAuthManager
import app.deadbolt.android.auth.GuardPinManager
import app.deadbolt.android.ble.BleUnlockManager
import app.deadbolt.android.data.DeadBoltRepository
import app.deadbolt.android.data.PingResult
import app.deadbolt.android.ota.OtaCheckOutcome
import app.deadbolt.android.ota.OtaUpdateChecker
import app.deadbolt.android.ui.screens.DashboardScreen
import app.deadbolt.android.ui.screens.GuardPinScreen
import app.deadbolt.android.ui.screens.ModulesScreen
import app.deadbolt.android.ui.screens.PairingScreen
import app.deadbolt.android.ui.theme.DeadBoltColors
import app.deadbolt.android.ui.theme.DeadBoltTheme
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import java.util.UUID

private val qrJson = kotlinx.serialization.json.Json { ignoreUnknownKeys = true }

private enum class TabRoute(val label: String) {
    Dashboard("Home"),
    Modules("Modules"),
    Pairing("Pair PC"),
}

class MainActivity : FragmentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val pinManager = GuardPinManager(this)
        val repo = DeadBoltRepository(this)
        val ble = BleUnlockManager(this)
        val fpAvailable = BiometricAuthManager.canUseStrongFingerprint(this)

        setContent {
            DeadBoltTheme {
                DeadBoltAndroidApp(
                    activity = this,
                    pinManager = pinManager,
                    repo = repo,
                    ble = ble,
                    fingerprintAvailable = fpAvailable,
                )
            }
        }
    }
}

@Composable
private fun DeadBoltAndroidApp(
    activity: FragmentActivity,
    pinManager: GuardPinManager,
    repo: DeadBoltRepository,
    ble: BleUnlockManager,
    fingerprintAvailable: Boolean,
) {
    val scope = rememberCoroutineScope()
    var unlocked by remember { mutableStateOf(false) }
    var tab by remember { mutableStateOf(TabRoute.Dashboard) }
    var modules by remember { mutableStateOf(repo.loadModules()) }
    var pairedPc by remember { mutableStateOf(repo.getPairedPc()) }
    var lastPing by remember { mutableStateOf<PingResult?>(null) }
    var bleMsg by remember { mutableStateOf<String?>(null) }
    var pairMsg by remember { mutableStateOf<String?>(null) }
    var actionMsg by remember { mutableStateOf<String?>(null) }
    var latestScreenshot by remember { mutableStateOf<ImageBitmap?>(null) }
    var sessionInfo by remember { mutableStateOf(repo.supabase.getSessionInfo()) }
    var cloudMsg by remember { mutableStateOf<String?>(null) }
    var otaOutcome by remember { mutableStateOf<OtaCheckOutcome?>(null) }
    var otaMsg by remember { mutableStateOf<String?>(null) }
    var localServerUrl by remember { mutableStateOf(OtaUpdateChecker.getSavedServerUrl(activity)) }

    Crossfade(targetState = unlocked, label = "lockCrossfade") { isUnlocked ->
        if (!isUnlocked) {
            GuardPinScreen(
                pinManager = pinManager,
                fingerprintAvailable = fingerprintAvailable,
                onFingerprintRequest = {
                    BiometricAuthManager.signChallenge(
                        activity = activity,
                        title = "Unlock DeadBolt Guard",
                        subtitle = "Fingerprint hardware challenge (no face unlock)",
                        challenge = "deadbolt-unlock-${System.currentTimeMillis()}",
                        onSuccess = { unlocked = true },
                        onFallbackOrError = { /* Stay on PIN keypad */ },
                    )
                },
                onUnlocked = { unlocked = true },
            )
        } else {
            Scaffold(
                containerColor = DeadBoltColors.Background,
                bottomBar = {
                    NavigationBar(containerColor = DeadBoltColors.Surface) {
                        TabRoute.entries.forEach { route ->
                            val icon = when (route) {
                                TabRoute.Dashboard -> Icons.Rounded.Dashboard
                                TabRoute.Modules -> Icons.Rounded.ToggleOn
                                TabRoute.Pairing -> Icons.Rounded.QrCode2
                            }
                            NavigationBarItem(
                                selected = tab == route,
                                onClick = { tab = route },
                                icon = { Icon(icon, contentDescription = route.label) },
                                label = { Text(route.label) },
                                colors = NavigationBarItemDefaults.colors(
                                    selectedIconColor = DeadBoltColors.OnPrimary,
                                    selectedTextColor = DeadBoltColors.Primary,
                                    indicatorColor = DeadBoltColors.Primary,
                                    unselectedIconColor = DeadBoltColors.Muted,
                                    unselectedTextColor = DeadBoltColors.Muted,
                                ),
                            )
                        }
                    }
                },
            ) { innerPadding ->
                Box(modifier = Modifier.padding(innerPadding)) {
                    when (tab) {
                        TabRoute.Dashboard -> DashboardScreen(
                            pairedPc = pairedPc,
                            activeModules = modules.count { it.enabled },
                            lastPing = lastPing,
                            bleMessage = bleMsg,
                            lastActionMessage = actionMsg,
                            latestScreenshot = latestScreenshot,
                            onDismissScreenshot = { latestScreenshot = null },
                            onPingPc = {
                                scope.launch { lastPing = repo.pingPc() }
                            },
                            onBleScan = {
                                val uuid = pairedPc?.bleServiceUuid
                                if (uuid.isNullOrBlank()) {
                                    bleMsg = "Pair a PC first to save BLE credentials."
                                } else if (!ble.isBluetoothReady()) {
                                    bleMsg = "Bluetooth is off. Saved UUID ready: ${uuid.take(8)}…"
                                } else {
                                    bleMsg = "Scanning for paired PC over BLE…"
                                    ble.scanForPairedPc(
                                        serviceUuidString = uuid,
                                        onFound = { addr, rssi -> bleMsg = "Found PC ($addr, RSSI $rssi dBm)" },
                                        onError = { err -> bleMsg = err },
                                    )
                                }
                            },
                            onQuickAction = { action ->
                                val pc = pairedPc
                                val parts = action.split(':', limit = 2)
                                if (pc == null || parts.size != 2 || !repo.supabase.getSessionInfo().signedIn) {
                                    actionMsg = "Queued local action: $action (sign in & pair PC for live Ed25519 relay)"
                                } else {
                                    val sendCommand: (String?, JsonObject) -> Unit = { bioId, payload ->
                                        scope.launch {
                                            actionMsg = "Signing & sending ${parts[1]}…"
                                            repo.supabase.enqueueSignedCommand(
                                                targetPcDeviceId = pc.deviceId,
                                                moduleId = parts[0],
                                                action = parts[1],
                                                payload = payload,
                                                biometricChallengeId = bioId,
                                            ).onSuccess { cmdId ->
                                                actionMsg = "Dispatched ${parts[1]} (${cmdId.take(8)}…); awaiting PC…"
                                                repeat(8) {
                                                    delay(1200)
                                                    val st = repo.supabase.fetchCommandStatus(cmdId).getOrNull()
                                                    if (st != null && st.status != "pending") {
                                                        actionMsg = "${st.status.uppercase()}: ${st.message ?: parts[1]}"
                                                        val b64 = st.imageBase64
                                                        if (!b64.isNullOrBlank()) {
                                                            runCatching {
                                                                val bytes = Base64.decode(b64, Base64.DEFAULT)
                                                                BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap()
                                                            }.getOrNull()?.let { latestScreenshot = it }
                                                        }
                                                        return@launch
                                                    }
                                                }
                                            }.onFailure { err ->
                                                actionMsg = "Relay error: ${err.message}"
                                            }
                                        }
                                    }

                                    if (parts[0] == "loud_alarm" && fingerprintAvailable) {
                                        val challengeId = UUID.randomUUID().toString()
                                        BiometricAuthManager.signChallenge(
                                            activity = activity,
                                            title = "Approve Loud Alarm",
                                            subtitle = "Fingerprint required for high-impact remote action",
                                            challenge = challengeId,
                                            onSuccess = { sendCommand(challengeId, buildJsonObject {}) },
                                            onFallbackOrError = { err -> actionMsg = "Cancelled: $err" },
                                        )
                                    } else {
                                        sendCommand(null, buildJsonObject {})
                                    }
                                }
                            },
                            onLockPc = { withBanner, message ->
                                val pc = pairedPc
                                if (pc == null || !repo.supabase.getSessionInfo().signedIn) {
                                    actionMsg = "Sign in & pair PC first to lock remotely."
                                } else {
                                    scope.launch {
                                        val payload = buildJsonObject {
                                            put("withBanner", withBanner)
                                            put("lockNow", true)
                                            if (withBanner && message.isNotBlank()) put("message", message.trim())
                                        }
                                        actionMsg = if (withBanner) "Locking PC with banner…" else "Locking PC without banner…"
                                        repo.supabase.enqueueSignedCommand(
                                            targetPcDeviceId = pc.deviceId,
                                            moduleId = "lock_message",
                                            action = "show_message",
                                            payload = payload,
                                        ).onSuccess { cmdId ->
                                            actionMsg = "Dispatched lock (${if (withBanner) "with banner" else "no banner"}, ${cmdId.take(8)}…); awaiting PC…"
                                            repeat(8) {
                                                delay(1200)
                                                val st = repo.supabase.fetchCommandStatus(cmdId).getOrNull()
                                                if (st != null && st.status != "pending") {
                                                    actionMsg = "${st.status.uppercase()}: ${st.message ?: "PC locked"}"
                                                    return@launch
                                                }
                                            }
                                        }.onFailure { err ->
                                            actionMsg = "Relay error: ${err.message}"
                                        }
                                    }
                                }
                            },
                            onClearBanner = {
                                val pc = pairedPc
                                if (pc == null || !repo.supabase.getSessionInfo().signedIn) {
                                    actionMsg = "Sign in & pair PC first to clear banner."
                                } else {
                                    scope.launch {
                                        actionMsg = "Clearing legal-notice banner…"
                                        repo.supabase.enqueueSignedCommand(
                                            targetPcDeviceId = pc.deviceId,
                                            moduleId = "lock_message",
                                            action = "clear_message",
                                        ).onSuccess { cmdId ->
                                            repeat(8) {
                                                delay(1200)
                                                val st = repo.supabase.fetchCommandStatus(cmdId).getOrNull()
                                                if (st != null && st.status != "pending") {
                                                    actionMsg = "${st.status.uppercase()}: ${st.message ?: "Banner cleared"}"
                                                    return@launch
                                                }
                                            }
                                        }.onFailure { err ->
                                            actionMsg = "Relay error: ${err.message}"
                                        }
                                    }
                                }
                            },
                            onGoPair = { tab = TabRoute.Pairing },
                            onLockApp = { unlocked = false },
                        )

                        TabRoute.Modules -> ModulesScreen(
                            modules = modules,
                            onToggleModule = { item, newEnabled ->
                                val applyToggle = {
                                    scope.launch { repo.syncModuleToggle(item.definition.id, newEnabled) }
                                    modules = modules.map {
                                        if (it.definition.id == item.definition.id) it.copy(enabled = newEnabled) else it
                                    }
                                    val suffix = if (repo.supabase.getSessionInfo().signedIn) " (synced)" else " (local)"
                                    actionMsg = "${item.definition.name}: ${if (newEnabled) "ON" else "OFF"}$suffix"
                                }

                                if (item.definition.requiresBiometric && fingerprintAvailable) {
                                    BiometricAuthManager.signChallenge(
                                        activity = activity,
                                        title = "Approve High-Risk Toggle",
                                        subtitle = "Sign ${item.definition.name} -> ${if (newEnabled) "ON" else "OFF"}",
                                        challenge = "${item.definition.id}:$newEnabled:${System.currentTimeMillis()}",
                                        onSuccess = { applyToggle() },
                                        onFallbackOrError = { err -> actionMsg = "Cancelled: $err" },
                                    )
                                } else {
                                    applyToggle()
                                }
                            },
                        )

                        TabRoute.Pairing -> PairingScreen(
                            pairedPc = pairedPc,
                            statusMessage = pairMsg,
                            sessionInfo = sessionInfo,
                            cloudMessage = cloudMsg,
                            otaOutcome = otaOutcome,
                            otaMessage = otaMsg,
                            localServerUrl = localServerUrl,
                            onQrDecoded = { raw ->
                                repo.savePairingFromQr(raw)
                                    .onSuccess { paired ->
                                        pairedPc = paired
                                        pairMsg = "Paired ${paired.displayName} + saved BLE credentials."
                                        val sessionId = runCatching {
                                            qrJson.decodeFromString<app.deadbolt.android.data.PairingQrPayload>(raw).sessionId
                                        }.getOrNull()
                                        if (sessionId != null && repo.supabase.getSessionInfo().signedIn) {
                                            scope.launch {
                                                repo.supabase.claimPairingSession(sessionId)
                                                    .onSuccess { pairMsg = "Paired ${paired.displayName} (claimed in Supabase)." }
                                            }
                                        }
                                    }
                                    .onFailure {
                                        pairMsg = "Invalid QR payload: ${it.message}"
                                    }
                            },
                            onDemoPair = {
                                pairedPc = repo.saveDemoPairing()
                                pairMsg = "Simulated QR + BLE handoff complete."
                            },
                            onUnpair = {
                                repo.clearPairing()
                                pairedPc = null
                                pairMsg = "Device unpaired."
                            },
                            onSupabaseSignIn = { url, email, password, isSignUp ->
                                scope.launch {
                                    cloudMsg = if (isSignUp) "Creating account…" else "Signing in…"
                                    if (url.isNotBlank() && sessionInfo.url != url) {
                                        repo.supabase.configure(url, app.deadbolt.android.BuildConfig.SUPABASE_PUBLISHABLE_KEY)
                                    }
                                    repo.supabase.signIn(email, password, isSignUp)
                                        .onSuccess {
                                            sessionInfo = it
                                            cloudMsg = if (isSignUp) "Account created and device registered." else "Signed in to Supabase relay."
                                        }
                                        .onFailure { err ->
                                            cloudMsg = err.message ?: "Sign-in failed."
                                        }
                                }
                            },
                            onSupabaseSignOut = {
                                repo.supabase.signOut()
                                sessionInfo = repo.supabase.getSessionInfo()
                                cloudMsg = "Signed out."
                            },
                            onSaveServerUrl = { urlInput ->
                                val saved = OtaUpdateChecker.saveServerUrl(activity, urlInput)
                                localServerUrl = saved
                                otaMsg = "Saved local update server: $saved"
                            },
                            onCheckOta = { urlInput ->
                                val saved = OtaUpdateChecker.saveServerUrl(activity, urlInput)
                                localServerUrl = saved
                                scope.launch {
                                    otaMsg = "Checking local server $saved…"
                                    val outcome = OtaUpdateChecker.checkForUpdates(saved)
                                    otaOutcome = outcome
                                    otaMsg = outcome.message
                                }
                            },
                            onInstallOta = {
                                val art = otaOutcome?.apkArtifact ?: return@PairingScreen
                                scope.launch {
                                    otaMsg = "Downloading & verifying v${art.version}…"
                                    OtaUpdateChecker.downloadAndInstallApk(activity, art)
                                        .onSuccess { otaMsg = it }
                                        .onFailure { otaMsg = it.message ?: "Update install failed." }
                                }
                            },
                            onChangeGuardPin = { currentPin, newPin ->
                                pinManager.changePin(currentPin, newPin)
                            },
                        )
                    }
                }
            }
        }
    }
}
