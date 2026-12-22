package app.deadbolt.android.ui.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Fingerprint
import androidx.compose.material.icons.rounded.Lock
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.unit.dp
import app.deadbolt.android.data.ModuleUiState
import app.deadbolt.android.ui.theme.DeadBoltColors

@Composable
fun ModulesScreen(
    modules: List<ModuleUiState>,
    onToggleModule: (module: ModuleUiState, newEnabled: Boolean) -> Unit,
) {
    val active = modules.filter { it.definition.status != "deferred" }
    val deferred = modules.filter { it.definition.status == "deferred" }

    LazyColumn(
        modifier = Modifier
            .fillMaxSize()
            .padding(horizontal = 16.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        item {
            Column(modifier = Modifier.padding(top = 16.dp, bottom = 4.dp)) {
                Text("PC Module Switches", style = MaterialTheme.typography.headlineSmall, color = DeadBoltColors.Foreground)
                Text(
                    "Synced from module-manifest.json (${modules.size} total · high-risk requires fingerprint)",
                    style = MaterialTheme.typography.bodySmall,
                    color = DeadBoltColors.Muted,
                )
            }
        }

        items(active, key = { it.definition.id }) { item ->
            val def = item.definition
            val canToggle = def.userToggleable && !def.alwaysActive
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(16.dp))
                    .background(DeadBoltColors.Surface)
                    .border(1.dp, DeadBoltColors.Border, RoundedCornerShape(16.dp))
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp),
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Column(modifier = Modifier.weight(1f).padding(end = 8.dp)) {
                        Text(def.name, style = MaterialTheme.typography.titleSmall, color = DeadBoltColors.Foreground)
                        Text(def.id, style = MaterialTheme.typography.labelSmall, color = DeadBoltColors.Muted)
                    }
                    Switch(
                        checked = item.enabled,
                        enabled = canToggle,
                        onCheckedChange = { onToggleModule(item, it) },
                        colors = SwitchDefaults.colors(
                            checkedThumbColor = DeadBoltColors.OnPrimary,
                            checkedTrackColor = DeadBoltColors.Primary,
                            uncheckedThumbColor = DeadBoltColors.Foreground,
                            uncheckedTrackColor = DeadBoltColors.SurfaceMuted,
                        ),
                    )
                }
                Text(def.description, style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Muted)
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    TagChip(
                        text = if (def.status == "active") "Active" else "Phase ${def.phase}",
                        color = if (def.status == "active") DeadBoltColors.Ok else DeadBoltColors.Muted,
                    )
                    TagChip(
                        text = def.riskLevel,
                        color = when (def.riskLevel) {
                            "critical" -> DeadBoltColors.AlertText
                            "high" -> DeadBoltColors.Warn
                            else -> DeadBoltColors.Muted
                        },
                    )
                    if (def.requiresBiometric) {
                        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(3.dp)) {
                            Icon(Icons.Rounded.Fingerprint, contentDescription = "Fingerprint required", tint = DeadBoltColors.Primary, modifier = Modifier.size(13.dp))
                            Text("Fingerprint", style = MaterialTheme.typography.labelSmall, color = DeadBoltColors.Primary)
                        }
                    }
                    if (def.alwaysActive) {
                        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(3.dp)) {
                            Icon(Icons.Rounded.Lock, contentDescription = "Protected", tint = DeadBoltColors.Ok, modifier = Modifier.size(13.dp))
                            Text("Always On", style = MaterialTheme.typography.labelSmall, color = DeadBoltColors.Ok)
                        }
                    }
                }
            }
        }

        item {
            Text(
                "Deferred — Reserved Hooks Only",
                style = MaterialTheme.typography.titleMedium,
                color = DeadBoltColors.Muted,
                modifier = Modifier.padding(top = 12.dp, bottom = 2.dp),
            )
        }

        items(deferred, key = { it.definition.id }) { item ->
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(14.dp))
                    .background(DeadBoltColors.Surface.copy(alpha = 0.65f))
                    .border(1.dp, DeadBoltColors.Border, RoundedCornerShape(14.dp))
                    .padding(14.dp),
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically,
                ) {
                    Text(item.definition.name, style = MaterialTheme.typography.titleSmall, color = DeadBoltColors.Muted)
                    TagChip("Reserved", DeadBoltColors.Muted)
                }
                Text(item.definition.description, style = MaterialTheme.typography.bodySmall, color = DeadBoltColors.Muted)
            }
        }

        item { androidx.compose.foundation.layout.Spacer(modifier = Modifier.padding(bottom = 16.dp)) }
    }
}

@Composable
private fun TagChip(text: String, color: androidx.compose.ui.graphics.Color) {
    Text(
        text = text,
        style = MaterialTheme.typography.labelSmall,
        color = color,
        modifier = Modifier
            .clip(RoundedCornerShape(8.dp))
            .background(color.copy(alpha = 0.12f))
            .border(1.dp, color.copy(alpha = 0.35f), RoundedCornerShape(8.dp))
            .padding(horizontal = 8.dp, vertical = 2.dp),
    )
}
