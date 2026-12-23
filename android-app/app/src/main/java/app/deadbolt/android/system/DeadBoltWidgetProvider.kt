package app.deadbolt.android.system

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.widget.RemoteViews
import app.deadbolt.android.R
import app.deadbolt.android.data.DeadBoltRepository
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch

/**
 * Home-screen Quick-Action Widget (live Ping PC & signed Lock PC over Supabase).
 * Note: Full Panic Mode remains reserved as a deferred hook.
 */
class DeadBoltWidgetProvider : AppWidgetProvider() {
    override fun onUpdate(context: Context, manager: AppWidgetManager, appWidgetIds: IntArray) {
        val paired = DeadBoltRepository(context).getPairedPc()
        val label = if (paired != null) "${paired.displayName} · Ready" else "Unpaired"
        for (id in appWidgetIds) {
            updateWidget(context, manager, id, label)
        }
    }

    override fun onReceive(context: Context, intent: Intent) {
        super.onReceive(context, intent)
        val action = intent.action
        if (action != ACTION_QUICK_PING && action != ACTION_QUICK_LOCK) return

        val pendingResult = goAsync()
        val manager = AppWidgetManager.getInstance(context)
        val ids = manager.getAppWidgetIds(ComponentName(context, DeadBoltWidgetProvider::class.java))
        ids.forEach { updateWidget(context, manager, it, if (action == ACTION_QUICK_PING) "Pinging…" else "Locking…") }

        CoroutineScope(Dispatchers.IO).launch {
            try {
                val repo = DeadBoltRepository(context)
                val pc = repo.getPairedPc()
                val statusText = when {
                    pc == null -> "Pair PC in app"
                    action == ACTION_QUICK_PING -> {
                        val ping = repo.pingPc()
                        if (ping.online) "Online · ${ping.latencyMs}ms" else "PC Offline"
                    }
                    !repo.supabase.getSessionInfo().signedIn -> "Sign in to lock"
                    else -> {
                        val res = repo.supabase.enqueueSignedCommand(pc.deviceId, "lock_message", "show_message")
                        if (res.isSuccess) "Lock sent" else "Relay error"
                    }
                }
                ids.forEach { updateWidget(context, manager, it, statusText) }
            } finally {
                pendingResult.finish()
            }
        }
    }

    private fun updateWidget(context: Context, manager: AppWidgetManager, id: Int, statusText: String) {
        val views = RemoteViews(context.packageName, R.layout.widget_deadbolt).apply {
            setTextViewText(R.id.widget_status, statusText)
            setOnClickPendingIntent(R.id.widget_btn_ping, pendingBroadcast(context, ACTION_QUICK_PING, 1))
            setOnClickPendingIntent(R.id.widget_btn_lock, pendingBroadcast(context, ACTION_QUICK_LOCK, 2))
        }
        manager.updateAppWidget(id, views)
    }

    private fun pendingBroadcast(context: Context, action: String, reqCode: Int): PendingIntent {
        val intent = Intent(context, DeadBoltWidgetProvider::class.java).apply { this.action = action }
        return PendingIntent.getBroadcast(
            context,
            reqCode,
            intent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE,
        )
    }

    companion object {
        const val ACTION_QUICK_PING = "app.deadbolt.android.ACTION_QUICK_PING"
        const val ACTION_QUICK_LOCK = "app.deadbolt.android.ACTION_QUICK_LOCK"
    }
}
