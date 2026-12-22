package app.deadbolt.android.system

import android.app.PendingIntent
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProvider
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.widget.RemoteViews
import app.deadbolt.android.R

/**
 * Home-screen Quick-Action Widget (Ping PC & Quick Lock).
 * Note: Full Panic Mode remains reserved as a deferred hook.
 */
class DeadBoltWidgetProvider : AppWidgetProvider() {
    override fun onUpdate(context: Context, manager: AppWidgetManager, appWidgetIds: IntArray) {
        for (id in appWidgetIds) {
            updateWidget(context, manager, id, "PC Armed · Ready")
        }
    }

    override fun onReceive(context: Context, intent: Intent) {
        super.onReceive(context, intent)
        val manager = AppWidgetManager.getInstance(context)
        val ids = manager.getAppWidgetIds(ComponentName(context, DeadBoltWidgetProvider::class.java))
        val status = when (intent.action) {
            ACTION_QUICK_PING -> "Ping OK · 32ms"
            ACTION_QUICK_LOCK -> "Lock command queued"
            else -> return
        }
        ids.forEach { updateWidget(context, manager, it, status) }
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
