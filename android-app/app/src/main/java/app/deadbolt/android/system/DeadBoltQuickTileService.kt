package app.deadbolt.android.system

import android.service.quicksettings.Tile
import android.service.quicksettings.TileService
import app.deadbolt.android.data.DeadBoltRepository
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch

/**
 * Android Quick Settings Tile for one-tap DeadBolt PC lock over Supabase Ed25519 relay.
 */
class DeadBoltQuickTileService : TileService() {
    override fun onStartListening() {
        super.onStartListening()
        val repo = DeadBoltRepository(applicationContext)
        val paired = repo.getPairedPc()
        qsTile?.apply {
            state = if (paired != null) Tile.STATE_ACTIVE else Tile.STATE_INACTIVE
            label = "DeadBolt"
            subtitle = if (paired != null) paired.displayName else "Unpaired"
            updateTile()
        }
    }

    override fun onClick() {
        super.onClick()
        val repo = DeadBoltRepository(applicationContext)
        val pc = repo.getPairedPc()
        if (pc == null || !repo.supabase.getSessionInfo().signedIn) {
            qsTile?.apply {
                subtitle = "Pair & Sign In"
                state = Tile.STATE_INACTIVE
                updateTile()
            }
            return
        }

        qsTile?.apply {
            subtitle = "Locking…"
            updateTile()
        }

        CoroutineScope(Dispatchers.IO).launch {
            val res = repo.supabase.enqueueSignedCommand(
                targetPcDeviceId = pc.deviceId,
                moduleId = "lock_message",
                action = "show_message",
            )
            qsTile?.apply {
                subtitle = if (res.isSuccess) "Lock Sent" else "Relay Offline"
                state = Tile.STATE_ACTIVE
                updateTile()
            }
        }
    }
}
