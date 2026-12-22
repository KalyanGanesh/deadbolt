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
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Bluetooth
import androidx.compose.material.icons.rounded.QrCodeScanner
import androidx.compose.material.icons.rounded.VerifiedUser
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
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
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.LocalLifecycleOwner
import app.deadbolt.android.data.PairedPcInfo
import app.deadbolt.android.ui.theme.DeadBoltColors
import com.google.zxing.BinaryBitmap
import com.google.zxing.MultiFormatReader
import com.google.zxing.PlanarYUVLuminanceSource
import com.google.zxing.common.HybridBinarizer
import java.util.concurrent.Executors

/**
 * QR Pairing screen powered by CameraX + pure ZXing decoder (zero Play Services dependency).
 * Parses contracts/pairing-qr.schema.json and stores BLE offline unlock credentials.
 */
@Composable
fun PairingScreen(
    pairedPc: PairedPcInfo?,
    statusMessage: String?,
    onQrDecoded: (String) -> Unit,
    onDemoPair: () -> Unit,
    onUnpair: () -> Unit,
) {
    val context = LocalContext.current
    var cameraGranted by remember {
        mutableStateOf(
            ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) ==
                PackageManager.PERMISSION_GRANTED,
        )
    }
    var scanning by remember { mutableStateOf(false) }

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
        Text("QR & BLE Pairing", style = MaterialTheme.typography.headlineSmall, color = DeadBoltColors.Foreground)
        Text(
            "Scan the short-lived QR code shown on Windows to complete encrypted key exchange and save BLE offline unlock credentials.",
            style = MaterialTheme.typography.bodySmall,
            color = DeadBoltColors.Muted,
        )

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
                .height(260.dp)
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
                    Icon(Icons.Rounded.QrCodeScanner, contentDescription = null, tint = DeadBoltColors.Primary, modifier = Modifier.size(56.dp))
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
