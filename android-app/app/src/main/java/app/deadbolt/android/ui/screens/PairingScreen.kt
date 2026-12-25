package app.deadbolt.android.ui.screens

import android.Manifest
import android.content.pm.PackageManager
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.camera.core.CameraSelector
import androidx.camera.core.ImageAnalysis
import androidx.camera.core.Preview
import androidx.camera.lifecycle.ProcessCameraProvider
import androidx.camera.view.PreviewView
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Bluetooth
import androidx.compose.material.icons.rounded.CloudDone
import androidx.compose.material.icons.rounded.CloudQueue
import androidx.compose.material.icons.rounded.Key
import androidx.compose.material.icons.rounded.QrCodeScanner
import androidx.compose.material.icons.rounded.SystemUpdate
import androidx.compose.material.icons.rounded.VerifiedUser
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.LocalLifecycleOwner
import app.deadbolt.android.BuildConfig
import app.deadbolt.android.data.PairedPcInfo
import app.deadbolt.android.data.SupabaseSessionInfo
import app.deadbolt.android.ota.OtaCheckOutcome
import app.deadbolt.android.ui.theme.DeadBoltColors
import com.google.zxing.BinaryBitmap
import com.google.zxing.MultiFormatReader
import com.google.zxing.PlanarYUVLuminanceSource
import com.google.zxing.common.HybridBinarizer
import java.util.concurrent.Executors

/**
 * QR Pairing + Supabase Cloud Relay Sign-In + Signed OTA Updates screen.
 */
@Composable
fun PairingScreen(
    pairedPc: PairedPcInfo?,
    statusMessage: String?,
    sessionInfo: SupabaseSessionInfo,
    cloudMessage: String?,
    otaOutcome: OtaCheckOutcome?,
    otaMessage: String?,
    localServerUrl: String,
    onQrDecoded: (String) -> Unit,
    onDemoPair: () -> Unit,
    onUnpair: () -> Unit,
    onSupabaseSignIn: (url: String, email: String, password: String, isSignUp: Boolean) -> Unit,
    onSupabaseSignOut: () -> Unit,
    onSaveServerUrl: (String) -> Unit,
    onCheckOta: (String) -> Unit,
    onInstallOta: () -> Unit,
    onChangeGuardPin: (currentPin: String, newPin: String) -> Boolean,
) {
    val context = LocalContext.current
    var cameraGranted by remember {
        mutableStateOf(
            ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) ==
                PackageManager.PERMISSION_GRANTED,
        )
    }
    var scanning by remember { mutableStateOf(false) }

    var emailInput by remember { mutableStateOf(sessionInfo.email ?: "") }
    var passwordInput by remember { mutableStateOf("") }
    var urlInput by remember {
        mutableStateOf(
            sessionInfo.url.ifBlank { "https://ozzxbjpfjyukuxjmevsl.supabase.co" },
        )
    }
    var isSignUpMode by remember { mutableStateOf(false) }

    val permissionLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestPermission(),
    ) { granted ->
        cameraGranted = granted
        if (granted) scanning = true
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        Text("Cloud, QR & Updates", style = MaterialTheme.typography.headlineSmall, color = DeadBoltColors.Foreground)
        Text(
            "Connect your Supabase account, scan the Windows pairing QR code, and check signed OTA releases.",
            style = MaterialTheme.typography.bodySmall,
            color = DeadBoltColors.Muted,
        )

        // Supabase Cloud Relay Card
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(18.dp))
                .background(DeadBoltColors.Surface)
                .border(
                    1.dp,
                    (if (sessionInfo.signedIn) DeadBoltColors.Ok else DeadBoltColors.Primary).copy(alpha = 0.45f),
                    RoundedCornerShape(18.dp),
                )
                .padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Icon(
                    if (sessionInfo.signedIn) Icons.Rounded.CloudDone else Icons.Rounded.CloudQueue,
                    contentDescription = null,
                    tint = if (sessionInfo.signedIn) DeadBoltColors.Ok else DeadBoltColors.Primary,
                )
                Text(
                    if (sessionInfo.signedIn) "Supabase Connected" else "Supabase Cloud Sign-In",
                    style = MaterialTheme.typography.titleMedium,
                    color = DeadBoltColors.Foreground,
                )
            }

            if (sessionInfo.signedIn) {
                Text("Account: ${sessionInfo.email ?: sessionInfo.userId}", style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Foreground)
                Text("Android ID: ${sessionInfo.deviceId ?: "Registering…"}", style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Muted)
                OutlinedButton(onClick = onSupabaseSignOut, modifier = Modifier.fillMaxWidth()) {
                    Text("Sign Out", color = DeadBoltColors.Warn)
                }
            } else {
                OutlinedTextField(
                    value = urlInput,
                    onValueChange = { urlInput = it },
                    label = { Text("Supabase URL") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedTextField(
                    value = emailInput,
                    onValueChange = { emailInput = it },
                    label = { Text("Email") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                OutlinedTextField(
                    value = passwordInput,
                    onValueChange = { passwordInput = it },
                    label = { Text("Password") },
                    singleLine = true,
                    visualTransformation = PasswordVisualTransformation(),
                    modifier = Modifier.fillMaxWidth(),
                )
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Button(
                        onClick = {
                            onSupabaseSignIn(urlInput.trim(), emailInput.trim(), passwordInput, isSignUpMode)
                            passwordInput = ""
                        },
                        enabled = emailInput.isNotBlank() && passwordInput.length >= 6,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = DeadBoltColors.Primary,
                            contentColor = DeadBoltColors.OnPrimary,
                        ),
                        modifier = Modifier.weight(1f),
                    ) {
                        Text(if (isSignUpMode) "Sign Up" else "Sign In")
                    }
                    OutlinedButton(onClick = { isSignUpMode = !isSignUpMode }) {
                        Text(if (isSignUpMode) "Existing" else "New")
                    }
                }
            }

            if (cloudMessage != null) {
                Text(cloudMessage, style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Primary)
            }
        }

        if (pairedPc != null) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(18.dp))
                    .background(DeadBoltColors.Surface)
                    .border(1.dp, DeadBoltColors.Ok.copy(alpha = 0.45f), RoundedCornerShape(18.dp))
                    .padding(16.dp),
                verticalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                Icon(Icons.Rounded.VerifiedUser, contentDescription = null, tint = DeadBoltColors.Ok, modifier = Modifier.size(28.dp))
                Text("Primary Trusted PC Paired", style = MaterialTheme.typography.titleMedium, color = DeadBoltColors.Ok)
                Text("Device: ${pairedPc.displayName}", style = MaterialTheme.typography.bodyMedium, color = DeadBoltColors.Foreground)
                Text("ID: ${pairedPc.deviceId}", style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Muted)
                Text("BLE Service UUID: ${pairedPc.bleServiceUuid}", style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Muted)
                Text("BLE MAC: ${pairedPc.bleMac ?: "Advertised"}", style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Muted)
                Spacer(modifier = Modifier.height(4.dp))
                OutlinedButton(onClick = onUnpair, modifier = Modifier.fillMaxWidth()) {
                    Text("Unpair Device", color = DeadBoltColors.Warn)
                }
            }
        }

        // CameraX + ZXing QR preview
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(240.dp)
                .clip(RoundedCornerShape(18.dp))
                .background(DeadBoltColors.Surface)
                .border(1.dp, DeadBoltColors.Primary.copy(alpha = 0.45f), RoundedCornerShape(18.dp)),
            contentAlignment = Alignment.Center,
        ) {
            if (scanning && cameraGranted) {
                QrCameraPreview(
                    onDecoded = { raw ->
                        scanning = false
                        onQrDecoded(raw)
                    },
                )
            } else {
                Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Icon(Icons.Rounded.QrCodeScanner, contentDescription = null, tint = DeadBoltColors.Primary, modifier = Modifier.size(52.dp))
                    Text("Camera QR Scanner Ready", style = MaterialTheme.typography.titleSmall, color = DeadBoltColors.Foreground)
                    Text("Supports DeadBolt QR payload v1", style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Muted)
                }
            }
        }

        if (statusMessage != null) {
            Text(statusMessage, style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Primary)
        }

        Button(
            onClick = {
                if (cameraGranted) {
                    scanning = !scanning
                } else {
                    permissionLauncher.launch(Manifest.permission.CAMERA)
                }
            },
            colors = ButtonDefaults.buttonColors(
                containerColor = DeadBoltColors.Primary,
                contentColor = DeadBoltColors.OnPrimary,
            ),
            shape = RoundedCornerShape(12.dp),
            modifier = Modifier.fillMaxWidth(),
        ) {
            Text(if (scanning) "Stop Camera Scanner" else "Scan Windows Pairing QR")
        }

        OutlinedButton(onClick = onDemoPair, modifier = Modifier.fillMaxWidth()) {
            Icon(Icons.Rounded.Bluetooth, contentDescription = null, tint = DeadBoltColors.Primary, modifier = Modifier.size(16.dp))
            Spacer(modifier = Modifier.size(6.dp))
            Text("Simulate QR + BLE Pairing (Review Demo)", color = DeadBoltColors.Foreground)
        }

        // Local Server OTA Updates Card (No GitHub)
        var serverUrlInput by remember(localServerUrl) { mutableStateOf(localServerUrl) }
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(18.dp))
                .background(DeadBoltColors.Surface)
                .border(1.dp, DeadBoltColors.Primary.copy(alpha = 0.35f), RoundedCornerShape(18.dp))
                .padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Icon(Icons.Rounded.SystemUpdate, contentDescription = null, tint = DeadBoltColors.Primary)
                Text("Local Server Updates", style = MaterialTheme.typography.titleMedium, color = DeadBoltColors.Foreground)
            }
            Text("Installed APK: v${BuildConfig.VERSION_NAME} (Ed25519 + SHA-256 verified)", style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Muted)
            OutlinedTextField(
                value = serverUrlInput,
                onValueChange = { serverUrlInput = it },
                label = { Text("PC Local Server URL (e.g. http://192.168.1.5:8787)") },
                singleLine = true,
                modifier = Modifier.fillMaxWidth(),
            )
            if (otaMessage != null) {
                Text(otaMessage, style = MaterialTheme.typography.bodySmall, color = if (otaOutcome?.updateAvailable == true) DeadBoltColors.Ok else DeadBoltColors.Primary)
            }
            if (otaOutcome != null && otaOutcome.allArtifacts.isNotEmpty()) {
                otaOutcome.allArtifacts.forEach { art ->
                    Text(
                        "• ${art.kind}: v${art.version} (${art.sizeBytes / 1024} KB)",
                        style = MaterialTheme.typography.labelSmall,
                        color = DeadBoltColors.Muted,
                    )
                }
            }
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                OutlinedButton(
                    onClick = { onSaveServerUrl(serverUrlInput) },
                    modifier = Modifier.weight(0.8f),
                ) {
                    Text("Save", color = DeadBoltColors.Foreground)
                }
                OutlinedButton(
                    onClick = { onCheckOta(serverUrlInput) },
                    modifier = Modifier.weight(1.2f),
                ) {
                    Text("Check Local", color = DeadBoltColors.Foreground)
                }
            }
            if (otaOutcome?.apkArtifact != null) {
                Button(
                    onClick = onInstallOta,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = DeadBoltColors.Primary,
                        contentColor = DeadBoltColors.OnPrimary,
                    ),
                    modifier = Modifier.fillMaxWidth(),
                ) {
                    Text(
                        if (otaOutcome.updateAvailable) "Download & Install v${otaOutcome.latestVersion}"
                        else "Reinstall APK v${otaOutcome.latestVersion}",
                    )
                }
            }
        }

        // Guard PIN Change Card
        var currentPinInput by remember { mutableStateOf("") }
        var newPinInput by remember { mutableStateOf("") }
        var pinFeedback by remember { mutableStateOf<String?>(null) }
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(18.dp))
                .background(DeadBoltColors.Surface)
                .border(1.dp, DeadBoltColors.Border, RoundedCornerShape(18.dp))
                .padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Icon(Icons.Rounded.Key, contentDescription = null, tint = DeadBoltColors.Primary)
                Text("Change 4-Digit Guard PIN", style = MaterialTheme.typography.titleMedium, color = DeadBoltColors.Foreground)
            }
            OutlinedTextField(
                value = currentPinInput,
                onValueChange = { currentPinInput = it.filter(Char::isDigit).take(4) },
                label = { Text("Current PIN") },
                singleLine = true,
                visualTransformation = PasswordVisualTransformation(),
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword),
                modifier = Modifier.fillMaxWidth(),
            )
            OutlinedTextField(
                value = newPinInput,
                onValueChange = { newPinInput = it.filter(Char::isDigit).take(4) },
                label = { Text("New 4-Digit PIN") },
                singleLine = true,
                visualTransformation = PasswordVisualTransformation(),
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.NumberPassword),
                modifier = Modifier.fillMaxWidth(),
            )
            if (pinFeedback != null) {
                Text(pinFeedback!!, style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Primary)
            }
            OutlinedButton(
                onClick = {
                    val ok = onChangeGuardPin(currentPinInput, newPinInput)
                    pinFeedback = if (ok) {
                        currentPinInput = ""
                        newPinInput = ""
                        "Guard PIN updated (PBKDF2-SHA256)."
                    } else {
                        "Invalid current PIN or new PIN format."
                    }
                },
                enabled = currentPinInput.length == 4 && newPinInput.length == 4,
                modifier = Modifier.fillMaxWidth(),
            ) {
                Text("Update Guard PIN", color = DeadBoltColors.Foreground)
            }
        }
    }
}

@Composable
private fun QrCameraPreview(onDecoded: (String) -> Unit) {
    val lifecycleOwner = LocalLifecycleOwner.current
    val executor = remember { Executors.newSingleThreadExecutor() }
    val reader = remember { MultiFormatReader() }
    var handled by remember { mutableStateOf(false) }

    AndroidView(
        factory = { ctx ->
            val previewView = PreviewView(ctx)
            val future = ProcessCameraProvider.getInstance(ctx)
            future.addListener(
                {
                    val provider = future.get()
                    val preview = Preview.Builder().build().also {
                        it.surfaceProvider = previewView.surfaceProvider
                    }
                    val analysis = ImageAnalysis.Builder()
                        .setBackpressureStrategy(ImageAnalysis.STRATEGY_KEEP_ONLY_LATEST)
                        .build()
                    analysis.setAnalyzer(executor) { proxy ->
                        if (!handled) {
                            try {
                                val buffer = proxy.planes[0].buffer
                                val bytes = ByteArray(buffer.remaining())
                                buffer.get(bytes)
                                val source = PlanarYUVLuminanceSource(
                                    bytes, proxy.width, proxy.height,
                                    0, 0, proxy.width, proxy.height, false,
                                )
                                val bitmap = BinaryBitmap(HybridBinarizer(source))
                                val text = reader.decodeWithState(bitmap).text
                                if (!text.isNullOrBlank()) {
                                    handled = true
                                    onDecoded(text)
                                }
                            } catch (_: Exception) {
                                // Frame contained no QR code
                            } finally {
                                reader.reset()
                            }
                        }
                        proxy.close()
                    }
                    provider.unbindAll()
                    provider.bindToLifecycle(lifecycleOwner, CameraSelector.DEFAULT_BACK_CAMERA, preview, analysis)
                },
                ContextCompat.getMainExecutor(ctx),
            )
            previewView
        },
        modifier = Modifier.fillMaxSize(),
    )
}
