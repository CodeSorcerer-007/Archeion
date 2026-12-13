package org.archeion.companion.service

import android.app.Notification
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Binder
import android.os.Build
import android.os.IBinder
import androidx.core.app.NotificationCompat
import androidx.core.content.ContextCompat
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import org.archeion.companion.ArcheionApplication
import org.archeion.companion.MainActivity
import org.archeion.companion.protocol.SessionSummary

data class TransferState(
    val isActive: Boolean = false,
    val currentItemName: String = "",
    val currentCategory: String = "",
    val processedBytes: Long = 0,
    val totalBytes: Long = 0,
    val processedItems: Long = 0,
    val totalItems: Long = 0,
    val bytesPerSecond: Long = 0,
    val lastSession: SessionSummary? = null,
    val lastCompletedTime: Long? = null,
    val lastStatusLabel: String = "COMPLETED SUCCESSFULLY"
) {
    val progressPercent: Int
        get() = if (totalItems > 0 && totalBytes <= 0) {
            ((processedItems.toDouble() / totalItems) * 100).toInt().coerceIn(0, 100)
        } else if (totalBytes > 0) {
            ((processedBytes.toDouble() / totalBytes) * 100).toInt().coerceIn(0, 100)
        } else 0
}

class TransferForegroundService : Service() {

    private val binder = LocalBinder()

    companion object {
        const val NOTIFICATION_ID = 87421
        const val ACTION_START = "org.archeion.companion.action.START_TRANSFER"
        const val ACTION_STOP = "org.archeion.companion.action.STOP_TRANSFER"

        @Volatile
        private var cancelHandler: (() -> Unit)? = null

        private val _transferState = MutableStateFlow(TransferState())
        val transferState: StateFlow<TransferState> = _transferState.asStateFlow()

        fun startTransferService(context: Context, onCancelRequested: (() -> Unit)? = null) {
            cancelHandler = onCancelRequested
            try {
                val intent = Intent(context, TransferForegroundService::class.java).apply {
                    action = ACTION_START
                }
                ContextCompat.startForegroundService(context, intent)
            } catch (_: Exception) {
                // Background start restricted on Android 12+ if not user-initiated; state updates still proceed cleanly
            }
        }

        fun stopTransferService(context: Context) {
            try {
                val intent = Intent(context, TransferForegroundService::class.java).apply {
                    action = ACTION_STOP
                }
                context.startService(intent)
            } catch (_: Exception) {}
        }

        fun updateProgress(
            itemName: String,
            category: String,
            processedBytes: Long,
            totalBytes: Long,
            processedItems: Long,
            totalItems: Long,
            bytesPerSecond: Long = 0
        ) {
            _transferState.value = _transferState.value.copy(
                isActive = true,
                currentItemName = itemName,
                currentCategory = category,
                processedBytes = processedBytes,
                totalBytes = totalBytes,
                processedItems = processedItems,
                totalItems = totalItems,
                bytesPerSecond = bytesPerSecond
            )
        }

        fun recordCompletion(summary: SessionSummary, statusLabel: String = "COMPLETED SUCCESSFULLY") {
            cancelHandler = null
            _transferState.value = _transferState.value.copy(
                isActive = false,
                lastSession = summary,
                lastCompletedTime = System.currentTimeMillis(),
                lastStatusLabel = statusLabel
            )
        }

        fun completeTransfer() {
            cancelHandler?.invoke()
            cancelHandler = null
            _transferState.value = _transferState.value.copy(isActive = false)
        }
    }

    inner class LocalBinder : Binder() {
        fun getService(): TransferForegroundService = this@TransferForegroundService
    }

    override fun onBind(intent: Intent?): IBinder = binder

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_STOP -> {
                completeTransfer()
                stopForeground(STOP_FOREGROUND_REMOVE)
                stopSelf()
            }
            ACTION_START -> {
                val notification = buildNotification("ARCHEION Backup Transfer", "Active transfer session...", 0)
                try {
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                        startForeground(
                            NOTIFICATION_ID,
                            notification,
                            ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC
                        )
                    } else {
                        startForeground(NOTIFICATION_ID, notification)
                    }
                } catch (_: Exception) {
                    // Android 12+ ForegroundServiceStartNotAllowedException guard
                }
            }
        }
        return START_NOT_STICKY
    }

    private fun buildNotification(title: String, text: String, progress: Int): Notification {
        val pendingIntent = PendingIntent.getActivity(
            this,
            0,
            Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )

        val cancelIntent = PendingIntent.getService(
            this,
            1,
            Intent(this, TransferForegroundService::class.java).apply { action = ACTION_STOP },
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )

        return NotificationCompat.Builder(this, ArcheionApplication.CHANNEL_ID_DATA_SYNC)
            .setContentTitle(title)
            .setContentText(text)
            .setSmallIcon(android.R.drawable.stat_sys_download)
            .setProgress(100, progress, progress == 0)
            .setContentIntent(pendingIntent)
            .addAction(android.R.drawable.ic_menu_close_clear_cancel, "Cancel", cancelIntent)
            .setOngoing(true)
            .build()
    }
}
