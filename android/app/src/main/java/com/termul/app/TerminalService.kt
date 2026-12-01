package com.termul.app

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Binder
import android.os.Build
import android.os.IBinder
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import com.termux.terminal.TerminalSession
import com.termux.terminal.TerminalSessionClient

/**
 * Keeps Debian ARM64 terminal sessions and the local Android clipboard bridge alive
 * while the user switches to other apps (e.g. to copy scripts or commands).
 */
class TerminalService : Service() {

    inner class LocalBinder : Binder() {
        fun getService(): TerminalService = this@TerminalService
    }

    private val binder = LocalBinder()
    val sessions = mutableListOf<TerminalSession>()

    lateinit var bootstrapManager: DebianBootstrapManager
        private set
    lateinit var clipboardBridge: ClipboardBridgeServer
        private set
    lateinit var sessionFactory: ProotSessionFactory
        private set

    override fun onCreate() {
        super.onCreate()
        bootstrapManager = DebianBootstrapManager(this)
        clipboardBridge = ClipboardBridgeServer(this).apply { start() }
        sessionFactory = ProotSessionFactory(this, bootstrapManager, clipboardBridge)

        createNotificationChannel()
        try {
            val fgsType = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
                ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE
            } else {
                0
            }
            ServiceCompat.startForeground(this, NOTIFICATION_ID, buildNotification(), fgsType)
        } catch (_: Exception) {
            // Do not crash if OEM restricts foreground service startup without notification permission
        }
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        return START_STICKY
    }

    override fun onBind(intent: Intent?): IBinder = binder

    override fun onDestroy() {
        sessions.forEach { session ->
            try {
                session.finishIfRunning()
            } catch (_: Exception) {
            }
        }
        sessions.clear()
        clipboardBridge.stop()
        super.onDestroy()
    }

    fun createNewSession(client: TerminalSessionClient): TerminalSession {
        val session = sessionFactory.createSession(client)
        sessions.add(session)
        updateNotification()
        return session
    }

    fun removeSession(session: TerminalSession) {
        session.finishIfRunning()
        sessions.remove(session)
        updateNotification()
    }

    private fun createNotificationChannel() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val channel = NotificationChannel(
                CHANNEL_ID,
                getString(R.string.notification_channel_name),
                NotificationManager.IMPORTANCE_LOW
            ).apply {
                setShowBadge(false)
            }
            val nm = getSystemService(NotificationManager::class.java)
            nm.createNotificationChannel(channel)
        }
    }

    private fun buildNotification(): Notification {
        val openIntent = Intent(this, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        val pi = PendingIntent.getActivity(
            this,
            0,
            openIntent,
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )

        val count = sessions.size
        val content = if (count <= 1) {
            getString(R.string.notification_running)
        } else {
            "$count Debian ARM64 sessions active"
        }

        return NotificationCompat.Builder(this, CHANNEL_ID)
            .setSmallIcon(R.drawable.ic_launcher_termul)
            .setContentTitle(getString(R.string.notification_title))
            .setContentText(content)
            .setOngoing(true)
            .setPriority(NotificationCompat.PRIORITY_LOW)
            .setContentIntent(pi)
            .build()
    }

    private fun updateNotification() {
        try {
            val nm = getSystemService(NotificationManager::class.java)
            nm?.notify(NOTIFICATION_ID, buildNotification())
        } catch (_: Exception) {
        }
    }

    companion object {
        private const val CHANNEL_ID = "termul_sessions"
        private const val NOTIFICATION_ID = 1001
    }
}
