package app.deadbolt.android.system

import android.service.quicksettings.Tile
import android.service.quicksettings.TileService

/**
 * Android Quick Settings Tile for one-tap DeadBolt PC lock/ping access.
 */
class DeadBoltQuickTileService : TileService() {
    override fun onStartListening() {
        super.onStartListening()
        qsTile?.apply {
            state = Tile.STATE_ACTIVE
            label = "DeadBolt"
            subtitle = "Armed"
            updateTile()
        }
    }

    override fun onClick() {
        super.onClick()
        qsTile?.apply {
            val locking = subtitle != "Lock Sent"
            subtitle = if (locking) "Lock Sent" else "Armed"
            state = if (locking) Tile.STATE_INACTIVE else Tile.STATE_ACTIVE
            updateTile()
        }
    }
}
