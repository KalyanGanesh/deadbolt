package app.deadbolt.android.ble

import android.annotation.SuppressLint
import android.bluetooth.BluetoothManager
import android.bluetooth.le.ScanCallback
import android.bluetooth.le.ScanFilter
import android.bluetooth.le.ScanResult
import android.bluetooth.le.ScanSettings
import android.content.Context
import android.os.ParcelUuid
import java.util.UUID

/**
 * BLE Offline Unlock helper.
 * Scans for the paired Windows PC's advertised DeadBolt BLE service UUID to initiate
 * an offline encrypted unlock handoff when Wi-Fi/Supabase is unreachable.
 */
class BleUnlockManager(private val context: Context) {
    private var activeCallback: ScanCallback? = null

    fun isBluetoothReady(): Boolean {
        val manager = context.getSystemService(Context.BLUETOOTH_SERVICE) as? BluetoothManager
        return manager?.adapter?.isEnabled == true
    }

    @SuppressLint("MissingPermission")
    fun scanForPairedPc(
        serviceUuidString: String,
        onFound: (deviceAddress: String, rssi: Int) -> Unit,
        onError: (String) -> Unit,
    ) {
        val manager = context.getSystemService(Context.BLUETOOTH_SERVICE) as? BluetoothManager
        val scanner = manager?.adapter?.bluetoothLeScanner
        if (scanner == null) {
            onError("Bluetooth LE scanner unavailable on this device.")
            return
        }

        stopScan()
        val filter = try {
            ScanFilter.Builder()
                .setServiceUuid(ParcelUuid(UUID.fromString(serviceUuidString)))
                .build()
        } catch (ex: IllegalArgumentException) {
            onError("Invalid BLE service UUID: $serviceUuidString")
            return
        }

        val settings = ScanSettings.Builder()
            .setScanMode(ScanSettings.SCAN_MODE_LOW_LATENCY)
            .build()

        val callback = object : ScanCallback() {
            override fun onScanResult(callbackType: Int, result: ScanResult) {
                onFound(result.device.address, result.rssi)
                stopScan()
            }

            override fun onScanFailed(errorCode: Int) {
                onError("BLE scan failed (code $errorCode).")
            }
        }
        activeCallback = callback
        scanner.startScan(listOf(filter), settings, callback)
    }

    @SuppressLint("MissingPermission")
    fun stopScan() {
        val cb = activeCallback ?: return
        val manager = context.getSystemService(Context.BLUETOOTH_SERVICE) as? BluetoothManager
        manager?.adapter?.bluetoothLeScanner?.stopScan(cb)
        activeCallback = null
    }
}
