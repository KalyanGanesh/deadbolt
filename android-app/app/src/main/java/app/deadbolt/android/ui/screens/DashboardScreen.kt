package app.deadbolt.android.ui.screens

import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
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
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.VolumeOff
import androidx.compose.material.icons.rounded.Bluetooth
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Computer
import androidx.compose.material.icons.rounded.Lock
import androidx.compose.material.icons.rounded.NotificationsActive
import androidx.compose.material.icons.rounded.Radar
import androidx.compose.material.icons.rounded.ScreenshotMonitor
import androidx.compose.material.icons.rounded.Shield
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.unit.dp
import app.deadbolt.android.data.PairedPcInfo
import app.deadbolt.android.data.PingResult
import app.deadbolt.android.ui.theme.DeadBoltColors

@Composable
fun DashboardScreen(
    pairedPc: PairedPcInfo?,
    activeModules: Int,
    lastPing: PingResult?,
    bleMessage: String?,
    lastActionMessage: String?,
    latestScreenshot: ImageBitmap?,
    onDismissScreenshot: () -> Unit,
    onPingPc: () -> Unit,
    onBleScan: () -> Unit,
    onQuickAction: (String) -> Unit,
    onLockPc: (withBanner: Boolean, message: String) -> Unit,
    onClearBanner: () -> Unit,
    onGoPair: () -> Unit,
    onLockApp: () -> Unit,
) {
    var showLockDialog by remember { mutableStateOf(false) }
    var bannerMessage by remember { mutableStateOf("This PC is locked via DeadBolt. Please contact the owner.") }

    if (showLockDialog) {
        AlertDialog(
            onDismissRequest = { showLockDialog = false },
            containerColor = DeadBoltColors.Surface,
            title = { Text("Lock Windows PC", color = DeadBoltColors.Foreground) },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    Text(
                        "Choose whether to lock immediately without a legal-notice banner or display a banner on the Windows lock screen.",
                        style = MaterialTheme.typography.bodySmall,
                        color = DeadBoltColors.Muted,
                    )
                    OutlinedTextField(
                        value = bannerMessage,
                        onValueChange = { bannerMessage = it },
                        label = { Text("Banner message (optional)") },
                        singleLine = false,
                        maxLines = 3,
                        modifier = Modifier.fillMaxWidth(),
                    )
                    Button(
                        onClick = {
                            showLockDialog = false
                            onLockPc(false, bannerMessage)
                        },
                        colors = ButtonDefaults.buttonColors(
                            containerColor = DeadBoltColors.Primary,
                            contentColor = DeadBoltColors.OnPrimary,
                        ),
                        modifier = Modifier.fillMaxWidth(),
                    ) {
                        Text("Lock Without Banner")
                    }
                    OutlinedButton(
                        onClick = {
                            showLockDialog = false
                            onLockPc(true, bannerMessage)
                        },
                        modifier = Modifier.fillMaxWidth(),
                    ) {
                        Text("Lock With Banner", color = DeadBoltColors.Foreground)
                    }
                }
            },
            confirmButton = {},
            dismissButton = {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    TextButton(onClick = {
                        showLockDialog = false
                        onClearBanner()
                    }) {
                        Text("Clear Banner", color = DeadBoltColors.Warn)
                    }
                    TextButton(onClick = { showLockDialog = false }) {
                        Text("Cancel", color = DeadBoltColors.Muted)
                    }
                }
            },
        )
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Column {
                Text("DeadBolt Control", style = MaterialTheme.typography.headlineSmall, color = DeadBoltColors.Foreground)
                Text(
                    text = pairedPc?.displayName ?: "No PC paired yet",
                    style = MaterialTheme.typography.bodySmall,
                    color = DeadBoltColors.Muted,
                )
            }
            Row(
                modifier = Modifier
                    .clip(RoundedCornerShape(12.dp))
                    .background(DeadBoltColors.Surface)
                    .border(1.dp, DeadBoltColors.Border, RoundedCornerShape(12.dp))
                    .clickable { onLockApp() }
                    .padding(horizontal = 12.dp, vertical = 8.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                Icon(Icons.Rounded.Lock, contentDescription = "Lock", tint = DeadBoltColors.Primary, modifier = Modifier.size(16.dp))
                Text("Lock", style = MaterialTheme.typography.labelSmall, color = DeadBoltColors.Foreground)
            }
        }

        // Primary PC Status Card
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(18.dp))
                .background(DeadBoltColors.Surface)
                .border(1.dp, DeadBoltColors.Primary.copy(alpha = 0.4f), RoundedCornerShape(18.dp))
                .padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(10.dp),
                ) {
                    Icon(
                        imageVector = if (pairedPc != null) Icons.Rounded.Computer else Icons.Rounded.Shield,
                        contentDescription = null,
                        tint = if (pairedPc != null) DeadBoltColors.Ok else DeadBoltColors.Warn,
                        modifier = Modifier.size(28.dp),
                    )
                    Column {
                        Text(
                            text = if (pairedPc != null) "PC Connected (Ready)" else "Pair Your PC",
                            style = MaterialTheme.typography.titleMedium,
                            color = DeadBoltColors.Foreground,
                        )
                        Text(
                            text = if (lastPing != null) {
                                "Ping ${lastPing.latencyMs}ms · Watchdog ${lastPing.watchdogState} · ${lastPing.timestampLabel}"
                            } else {
                                "$activeModules modules active · Tap Ping PC"
                            },
                            style = MaterialTheme.typography.bodySmall,
                            color = DeadBoltColors.Muted,
                        )
                    }
                }
            }

            Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
                Button(
                    onClick = if (pairedPc != null) onPingPc else onGoPair,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = DeadBoltColors.Primary,
                        contentColor = DeadBoltColors.OnPrimary,
                    ),
                    shape = RoundedCornerShape(12.dp),
                    modifier = Modifier.weight(1f),
                ) {
                    Icon(Icons.Rounded.Radar, contentDescription = null, modifier = Modifier.size(16.dp))
                    Spacer(modifier = Modifier.size(6.dp))
                    Text(if (pairedPc != null) "Ping PC" else "Scan QR")
                }
                Button(
                    onClick = onBleScan,
                    colors = ButtonDefaults.buttonColors(
                        containerColor = DeadBoltColors.SurfaceMuted,
                        contentColor = DeadBoltColors.Foreground,
                    ),
                    shape = RoundedCornerShape(12.dp),
                    modifier = Modifier.weight(1f),
                ) {
                    Icon(Icons.Rounded.Bluetooth, contentDescription = null, modifier = Modifier.size(16.dp))
                    Spacer(modifier = Modifier.size(6.dp))
                    Text("BLE Unlock")
                }
            }

            if (bleMessage != null) {
                Text(bleMessage, style = MaterialTheme.typography.labelSmall, color = DeadBoltColors.Primary)
            }
        }

        if (lastActionMessage != null) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(DeadBoltColors.Ok.copy(alpha = 0.12f))
                    .border(1.dp, DeadBoltColors.Ok.copy(alpha = 0.35f), RoundedCornerShape(12.dp))
                    .padding(horizontal = 12.dp, vertical = 8.dp),
            ) {
                Text(lastActionMessage, style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Ok)
            }
        }

        if (latestScreenshot != null) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(16.dp))
                    .background(DeadBoltColors.Surface)
                    .border(1.dp, DeadBoltColors.Primary.copy(alpha = 0.45f), RoundedCornerShape(16.dp))
                    .padding(10.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Text("Captured Desktop Screenshot", style = MaterialTheme.typography.labelLarge, color = DeadBoltColors.Foreground)
                    IconButton(onClick = onDismissScreenshot, modifier = Modifier.size(28.dp)) {
                        Icon(Icons.Rounded.Close, contentDescription = "Close", tint = DeadBoltColors.Muted, modifier = Modifier.size(18.dp))
                    }
                }
                Image(
                    bitmap = latestScreenshot,
                    contentDescription = "PC Screenshot",
                    contentScale = ContentScale.FillWidth,
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp)),
                )
            }
        }

        Text("Quick Actions", style = MaterialTheme.typography.titleMedium, color = DeadBoltColors.Foreground)

        Row(horizontalArrangement = Arrangement.spacedBy(12.dp), modifier = Modifier.fillMaxWidth()) {
            QuickActionTile("Lock Screen", Icons.Rounded.Lock, Modifier.weight(1f)) {
                showLockDialog = true
            }
            QuickActionTile("Screenshot", Icons.Rounded.ScreenshotMonitor, Modifier.weight(1f)) {
                onQuickAction("screenshots:capture_screen")
            }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(12.dp), modifier = Modifier.fillMaxWidth()) {
            QuickActionTile("Loud Alarm", Icons.Rounded.NotificationsActive, Modifier.weight(1f)) {
                onQuickAction("loud_alarm:start_alarm")
            }
            QuickActionTile("Mute Audio", Icons.AutoMirrored.Rounded.VolumeOff, Modifier.weight(1f)) {
                onQuickAction("audio_control:mute")
            }
        }

        Spacer(modifier = Modifier.height(6.dp))
        Text(
            "Emergency Exit always active: Ctrl+Alt+Shift+U hotkey, safety timers (5m block / 10m alarm), BLE offline unlock, offline TOTP & recovery codes.",
            style = MaterialTheme.typography.bodySmall,
            color = DeadBoltColors.Ok,
        )
        Text(
            "Deferred hooks reserved (not active): Panic Mode, App Control, Folder Vault, Auto-Lock Rules.",
            style = MaterialTheme.typography.bodySmall,
            color = DeadBoltColors.Muted,
        )
    }
}

@Composable
private fun QuickActionTile(
    title: String,
    icon: ImageVector,
    modifier: Modifier = Modifier,
    onClick: () -> Unit,
) {
    Column(
        modifier = modifier
            .clip(RoundedCornerShape(16.dp))
            .background(DeadBoltColors.Surface)
            .border(1.dp, DeadBoltColors.Border, RoundedCornerShape(16.dp))
            .clickable { onClick() }
            .padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Icon(icon, contentDescription = title, tint = DeadBoltColors.Primary, modifier = Modifier.size(22.dp))
        Text(title, style = MaterialTheme.typography.titleSmall, color = DeadBoltColors.Foreground)
    }
}
