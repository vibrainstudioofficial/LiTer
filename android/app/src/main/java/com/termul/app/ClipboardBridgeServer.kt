package com.termul.app

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.os.Handler
import android.os.Looper
import java.io.BufferedReader
import java.io.InputStreamReader
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.nio.charset.StandardCharsets
import java.security.SecureRandom
import java.util.concurrent.CountDownLatch
import java.util.concurrent.ExecutorService
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicReference

/**
 * Local loopback bridge (127.0.0.1) allowing Debian CLI utilities (`clip-get` and `clip-set`)
 * to read and write the Android system clipboard safely using a per-session secret token.
 */
class ClipboardBridgeServer(private val context: Context) {

    private val mainHandler = Handler(Looper.getMainLooper())
    private val executor: ExecutorService = Executors.newCachedThreadPool()
    private var serverSocket: ServerSocket? = null

    val token: String = generateToken()
    @Volatile
    var port: Int = -1
        private set

    private val startedLatch = CountDownLatch(1)

    @Volatile
    private var running = false

    fun awaitPort(timeoutMs: Long = 500): Int {
        if (port > 0) return port
        try {
            startedLatch.await(timeoutMs, TimeUnit.MILLISECONDS)
        } catch (_: Exception) {
        }
        return port
    }

    fun start() {
        if (running) return
        running = true

        executor.execute {
            try {
                val socket = ServerSocket(0, 16, InetAddress.getByName("127.0.0.1"))
                serverSocket = socket
                port = socket.localPort
                startedLatch.countDown()

                while (running) {
                    try {
                        val client = socket.accept()
                        executor.execute { handleClient(client) }
                    } catch (_: Exception) {
                        if (!running) break
                    }
                }
            } catch (_: Exception) {
                running = false
                startedLatch.countDown()
            }
        }
    }

    fun stop() {
        running = false
        try {
            serverSocket?.close()
        } catch (_: Exception) {
        }
        serverSocket = null
        executor.shutdownNow()
    }

    private fun handleClient(socket: Socket) {
        socket.use { s ->
            s.soTimeout = 5000
            val reader = BufferedReader(InputStreamReader(s.getInputStream(), StandardCharsets.UTF_8))
            val header = reader.readLine() ?: return
            val parts = header.trim().split(" ", limit = 2)
            if (parts.size != 2 || parts[1] != token) return

            when (parts[0]) {
                "GET" -> {
                    val text = readClipboardBlocking() ?: ""
                    val out = s.getOutputStream()
                    out.write(text.toByteArray(StandardCharsets.UTF_8))
                    out.flush()
                }
                "SET" -> {
                    val sb = StringBuilder()
                    val buf = CharArray(4096)
                    var n: Int
                    while (reader.read(buf).also { n = it } != -1) {
                        sb.append(buf, 0, n)
                    }
                    writeClipboardBlocking(sb.toString())
                }
            }
        }
    }

    fun readClipboardBlocking(): String? {
        if (Looper.myLooper() == Looper.getMainLooper()) {
            return readClipboardOnMain()
        }
        val ref = AtomicReference<String?>(null)
        val latch = CountDownLatch(1)
        mainHandler.post {
            ref.set(readClipboardOnMain())
            latch.countDown()
        }
        latch.await(2, TimeUnit.SECONDS)
        return ref.get()
    }

    fun writeClipboardBlocking(text: String) {
        if (Looper.myLooper() == Looper.getMainLooper()) {
            writeClipboardOnMain(text)
            return
        }
        val latch = CountDownLatch(1)
        mainHandler.post {
            writeClipboardOnMain(text)
            latch.countDown()
        }
        latch.await(2, TimeUnit.SECONDS)
    }

    private fun readClipboardOnMain(): String? {
        val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager ?: return null
        val clip = cm.primaryClip ?: return null
        if (clip.itemCount == 0) return null
        return clip.getItemAt(0).coerceToText(context)?.toString()
    }

    private fun writeClipboardOnMain(text: String) {
        val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager ?: return
        cm.setPrimaryClip(ClipData.newPlainText("LiTer", text))
    }

    companion object {
        private fun generateToken(): String {
            val bytes = ByteArray(16)
            SecureRandom().nextBytes(bytes)
            return bytes.joinToString("") { "%02x".format(it) }
        }
    }
}
