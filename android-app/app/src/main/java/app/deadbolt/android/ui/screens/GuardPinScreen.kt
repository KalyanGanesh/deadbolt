package app.deadbolt.android.ui.screens

import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.spring
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.Backspace
import androidx.compose.material.icons.rounded.Fingerprint
import androidx.compose.material.icons.rounded.Lock
import androidx.compose.material.icons.rounded.Shield
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import app.deadbolt.android.auth.GuardPinManager
import app.deadbolt.android.ui.theme.DeadBoltColors
import kotlinx.coroutines.delay

/**
 * Android-only 4-digit Guard PIN Lock Screen with touch numeric keypad.
 * (Windows Control Panel uses keyboard-only entry per Review Gate 1.)
 * Supports optional BIOMETRIC_STRONG fingerprint unlock — NO face recognition.
 */
@Composable
fun GuardPinScreen(
    pinManager: GuardPinManager,
    fingerprintAvailable: Boolean,
    onFingerprintRequest: () -> Unit,
    onUnlocked: () -> Unit,
) {
    var digits by remember { mutableStateOf("") }
    var error by remember { mutableStateOf<String?>(null) }
    var cooldown by remember { mutableIntStateOf(0) }

    LaunchedEffect(cooldown) {
        if (cooldown > 0) {
            delay(1000)
            cooldown -= 1
        }
    }

    fun pushDigit(d: String) {
        if (cooldown > 0 || digits.length >= 4) return
        val next = digits + d
        digits = next
        error = null
        if (next.length == 4) {
            val res = pinManager.verify(next)
            if (res.valid) {
                digits = ""
                onUnlocked()
            } else {
                digits = ""
                if (res.retryAfterSeconds > 0) {
                    cooldown = res.retryAfterSeconds
                    error = "Locked. Retry in ${res.retryAfterSeconds}s"
                } else {
                    error = "Incorrect PIN (${res.failedAttempts}/3 before cooldown)"
                }
            }
        }
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(DeadBoltColors.Background)
            .padding(horizontal = 28.dp, vertical = 40.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.SpaceBetween,
    ) {
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Spacer(modifier = Modifier.height(24.dp))
            Box(
                modifier = Modifier
                    .size(64.dp)
                    .clip(RoundedCornerShape(18.dp))
                    .background(DeadBoltColors.SurfaceElevated)
                    .border(1.dp, DeadBoltColors.Primary.copy(alpha = 0.45f), RoundedCornerShape(18.dp)),
                contentAlignment = Alignment.Center,
            ) {
                Icon(
                    imageVector = Icons.Rounded.Shield,
                    contentDescription = "DeadBolt",
                    tint = DeadBoltColors.Primary,
                    modifier = Modifier.size(34.dp),
                )
            }
            Spacer(modifier = Modifier.height(16.dp))
            Text("DeadBolt Guard", style = MaterialTheme.typography.headlineSmall, color = DeadBoltColors.Foreground)
            Spacer(modifier = Modifier.height(4.dp))
            Text(
                "Enter 4-digit Guard PIN (default: 1234)",
                style = MaterialTheme.typography.bodySmall,
                color = DeadBoltColors.Muted,
            )
            Spacer(modifier = Modifier.height(28.dp))

            // 4-dot PIN indicator
            Row(horizontalArrangement = Arrangement.spacedBy(16.dp)) {
                repeat(4) { idx ->
                    val filled = idx < digits.length
                    val scale by animateFloatAsState(
                        targetValue = if (filled) 1.15f else 1f,
                        animationSpec = spring(dampingRatio = Spring.DampingRatioMediumBouncy),
                        label = "dotScale",
                    )
                    Box(
                        modifier = Modifier
                            .size(16.dp)
                            .scale(scale)
                            .clip(CircleShape)
                            .background(if (filled) DeadBoltColors.Primary else DeadBoltColors.SurfaceMuted)
                            .border(
                                1.5.dp,
                                if (filled) DeadBoltColors.Primary else DeadBoltColors.Border,
                                CircleShape,
                            ),
                    )
                }
            }

            Spacer(modifier = Modifier.height(16.dp))
            if (error != null) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    modifier = Modifier
                        .clip(RoundedCornerShape(10.dp))
                        .background(DeadBoltColors.Warn.copy(alpha = 0.12f))
                        .border(1.dp, DeadBoltColors.Warn.copy(alpha = 0.4f), RoundedCornerShape(10.dp))
                        .padding(horizontal = 12.dp, vertical = 6.dp),
                ) {
                    Icon(Icons.Rounded.Lock, contentDescription = null, tint = DeadBoltColors.Warn, modifier = Modifier.size(14.dp))
                    Text(
                        text = if (cooldown > 0) "Retry in ${cooldown}s" else error.orEmpty(),
                        color = DeadBoltColors.Warn,
                        style = MaterialTheme.typography.labelSmall,
                    )
                }
            }
        }

        // Touch numeric keypad (APK only!)
        val rows = listOf(
            listOf("1", "2", "3"),
            listOf("4", "5", "6"),
            listOf("7", "8", "9"),
        )
        Column(
            verticalArrangement = Arrangement.spacedBy(14.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            modifier = Modifier.fillMaxWidth(),
        ) {
            rows.forEach { row ->
                Row(
                    horizontalArrangement = Arrangement.spacedBy(20.dp),
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    row.forEach { key ->
                        KeypadCircle(label = key, enabled = cooldown == 0) { pushDigit(key) }
                    }
                }
            }
            Row(
                horizontalArrangement = Arrangement.spacedBy(20.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                Box(
                    modifier = Modifier
                        .size(72.dp)
                        .clip(CircleShape)
                        .background(if (fingerprintAvailable) DeadBoltColors.SurfaceMuted else DeadBoltColors.Background)
                        .clickable(enabled = fingerprintAvailable) { onFingerprintRequest() },
                    contentAlignment = Alignment.Center,
                ) {
                    if (fingerprintAvailable) {
                        Icon(
                            imageVector = Icons.Rounded.Fingerprint,
                            contentDescription = "Fingerprint Unlock",
                            tint = DeadBoltColors.Primary,
                            modifier = Modifier.size(30.dp),
                        )
                    }
                }
                KeypadCircle(label = "0", enabled = cooldown == 0) { pushDigit("0") }
                Box(
                    modifier = Modifier
                        .size(72.dp)
                        .clip(CircleShape)
                        .background(DeadBoltColors.SurfaceMuted)
                        .clickable { if (digits.isNotEmpty()) digits = digits.dropLast(1) },
                    contentAlignment = Alignment.Center,
                ) {
                    Icon(
                        imageVector = Icons.AutoMirrored.Rounded.Backspace,
                        contentDescription = "Backspace",
                        tint = DeadBoltColors.Foreground,
                        modifier = Modifier.size(22.dp),
                    )
                }
            }
        }
    }
}

@Composable
private fun KeypadCircle(label: String, enabled: Boolean, onClick: () -> Unit) {
    Box(
        modifier = Modifier
            .size(72.dp)
            .clip(CircleShape)
            .background(DeadBoltColors.Surface)
            .border(1.dp, DeadBoltColors.Border, CircleShape)
            .clickable(enabled = enabled, onClick = onClick),
        contentAlignment = Alignment.Center,
    ) {
        Text(
            text = label,
            fontSize = 24.sp,
            fontWeight = FontWeight.SemiBold,
            color = if (enabled) DeadBoltColors.Foreground else DeadBoltColors.Muted,
        )
    }
}
