package com.termul.app

import android.content.ClipData
import android.content.ClipboardManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.ServiceConnection
import android.graphics.Color
import android.graphics.Typeface
import android.os.Build
import android.os.Bundle
import android.os.IBinder
import android.util.Log
import android.util.TypedValue
import android.view.Gravity
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.View
import android.view.inputmethod.InputMethodManager
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.ContextCompat
import androidx.lifecycle.lifecycleScope
import com.termux.terminal.TerminalColors
import com.termux.terminal.TerminalSession
import com.termux.terminal.TerminalSessionClient
import com.termux.terminal.TextStyle
import com.termux.view.TerminalView
import com.termux.view.TerminalViewClient
import kotlinx.coroutines.launch
import java.io.File

class MainActivity : AppCompatActivity(), TerminalViewClient, TerminalSessionClient {

    private lateinit var terminalView: TerminalView
    private lateinit var tabContainer: LinearLayout
    private lateinit var extraKeysContainer: LinearLayout
    private lateinit var extraKeysDivider: View
    private lateinit var bootstrapOverlay: View
    private lateinit var bootstrapProgress: ProgressBar
    private lateinit var bootstrapLogText: TextView
    private lateinit var bootstrapLogScroll: ScrollView
    private lateinit var btnRetryBootstrap: TextView
    private lateinit var extraKeysBar: ExtraKeysBar

    private var terminalService: TerminalService? = null
    private var serviceBound = false
    private var currentSession: TerminalSession? = null
    private var fontSizeSp = 13
    private var pendingSharedText: String? = null

    private val serviceConnection = object : ServiceConnection {
        override fun onServiceConnected(name: ComponentName?, service: IBinder?) {
            val binder = service as TerminalService.LocalBinder
            terminalService = binder.getService()
            serviceBound = true
            onServiceReady()
        }

        override fun onServiceDisconnected(name: ComponentName?) {
            serviceBound = false
            terminalService = null
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)

        terminalView = findViewById(R.id.terminalView)
        tabContainer = findViewById(R.id.tabContainer)
        extraKeysContainer = findViewById(R.id.extraKeysContainer)
        extraKeysDivider = findViewById(R.id.extraKeysDivider)
        bootstrapOverlay = findViewById(R.id.bootstrapOverlay)
        bootstrapProgress = findViewById(R.id.bootstrapProgress)
        bootstrapLogText = findViewById(R.id.bootstrapLogText)
        bootstrapLogScroll = findViewById(R.id.bootstrapLogScroll)
        btnRetryBootstrap = findViewById(R.id.btnRetryBootstrap)

        configureLinuxTerminalLook()
        setupHeaderActions()
        setupExtraKeys()
        captureSharedIntent(intent)
        showFirstRunDisclaimerIfNeeded()

        // Start and bind the service that keeps Debian sessions alive
        val svcIntent = Intent(this, TerminalService::class.java)
        try {
            startService(svcIntent)
        } catch (_: Exception) {
            // Fallback to bound-only mode if OEM restricts background/foreground service start
        }
        bindService(svcIntent, serviceConnection, Context.BIND_AUTO_CREATE)
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        captureSharedIntent(intent)
        if (currentSession != null) {
            processPendingSharedText()
        }
    }

    override fun onDestroy() {
        if (serviceBound) {
            unbindService(serviceConnection)
            serviceBound = false
        }
        super.onDestroy()
    }

    private fun configureLinuxTerminalLook() {
        terminalView.setTerminalViewClient(this)
        // setTextSize MUST be called before setTypeface so TerminalRenderer is initialized first
        terminalView.setTextSize(spToPx(fontSizeSp))
        terminalView.setTypeface(Typeface.MONOSPACE)
        terminalView.setBackgroundColor(ContextCompat.getColor(this, R.color.term_bg))

        // Apply crisp dark Linux desktop ANSI palette
        val colors = TerminalColors.COLOR_SCHEME.mDefaultColors
        colors[TextStyle.COLOR_INDEX_BACKGROUND] = Color.parseColor("#121216")
        colors[TextStyle.COLOR_INDEX_FOREGROUND] = Color.parseColor("#E4E6EB")
        colors[TextStyle.COLOR_INDEX_CURSOR] = Color.parseColor("#50FA7B")
    }

    private fun showFirstRunDisclaimerIfNeeded() {
        val prefs = getSharedPreferences("liter_prefs", Context.MODE_PRIVATE)
        if (prefs.getBoolean("disclaimer_accepted", false)) return

        val message = """
            LiTer menjalankan lingkungan Linux Debian ARM64 di user-space (PRoot) tanpa memerlukan akses root.

            Yang berjalan penuh:
            • Paket Debian via apt (ssh, git, python3, nodejs, nano, vim, gcc, tmux, dll.)
            • Server lokal port > 1024 (Python, Node, Redis, SQLite, Nginx, SSHD)
            • Remote Docker CLI via SSH (DOCKER_HOST=ssh://user@host)
            • Copy-paste Android ↔ Debian (PASTE, Share, clip-get, clip-set)

            Batasan mode non-root (PRoot):
            • Docker daemon lokal (dockerd) dan systemd/systemctl tidak didukung oleh kernel Android tanpa root.
            • Port sistem < 1024 (seperti port 80/443/22) tidak dapat di-bind langsung.

            Ketik 'liter-help' kapan saja di terminal untuk panduan lengkap.
        """.trimIndent()

        AlertDialog.Builder(this)
            .setTitle("LiTer — Linux Terminal")
            .setMessage(message)
            .setCancelable(false)
            .setPositiveButton("Mengerti") { _, _ ->
                prefs.edit().putBoolean("disclaimer_accepted", true).apply()
            }
            .show()
    }

    private fun setupHeaderActions() {
        findViewById<View>(R.id.btnNewTab).setOnClickListener {
            openNewTab()
        }

        findViewById<View>(R.id.btnQuickPaste).setOnClickListener {
            pasteFromAndroidClipboard()
        }

        findViewById<View>(R.id.btnToggleKeys).setOnClickListener {
            val show = extraKeysContainer.visibility != View.VISIBLE
            extraKeysContainer.visibility = if (show) View.VISIBLE else View.GONE
            extraKeysDivider.visibility = if (show) View.VISIBLE else View.GONE
        }

        btnRetryBootstrap.setOnClickListener {
            btnRetryBootstrap.visibility = View.GONE
            bootstrapLogText.text = ""
            startBootstrapThenShell()
        }
    }

    private fun setupExtraKeys() {
        extraKeysBar = ExtraKeysBar(
            context = this,
            container = extraKeysContainer,
            onSendSequence = { seq ->
                currentSession?.write(seq)
            },
            onCopyAction = {
                terminalView.startTextSelectionMode(null)
                Toast.makeText(this, "Drag handles to copy text", Toast.LENGTH_SHORT).show()
            },
            onPasteAction = {
                pasteFromAndroidClipboard()
            }
        )
    }

    private fun onServiceReady() {
        val svc = terminalService ?: return
        if (svc.bootstrapManager.isInstalled()) {
            svc.bootstrapManager.refreshConfig()
            attachOrCreateInitialSession()
        } else {
            startBootstrapThenShell()
        }
    }

    private fun startBootstrapThenShell() {
        val svc = terminalService ?: return
        bootstrapOverlay.visibility = View.VISIBLE
        btnRetryBootstrap.visibility = View.GONE

        lifecycleScope.launch {
            val result = svc.bootstrapManager.ensureInstalled(
                onLog = { line ->
                    runOnUiThread {
                        bootstrapLogText.append(line + "\n")
                        bootstrapLogScroll.post { bootstrapLogScroll.fullScroll(View.FOCUS_DOWN) }
                    }
                },
                onProgress = { pct ->
                    runOnUiThread {
                        bootstrapProgress.progress = pct
                    }
                }
            )

            if (result.isSuccess) {
                bootstrapOverlay.visibility = View.GONE
                attachOrCreateInitialSession()
            } else {
                btnRetryBootstrap.visibility = View.VISIBLE
            }
        }
    }

    private fun attachOrCreateInitialSession() {
        val svc = terminalService ?: return
        val session = if (svc.sessions.isNotEmpty()) {
            svc.sessions.first()
        } else {
            svc.createNewSession(this)
        }
        switchToSession(session)
        processPendingSharedText()
    }

    private fun openNewTab() {
        val svc = terminalService ?: return
        if (!svc.bootstrapManager.isInstalled()) return
        val session = svc.createNewSession(this)
        switchToSession(session)
    }

    private fun closeTab(session: TerminalSession) {
        val svc = terminalService ?: return
        svc.removeSession(session)
        if (svc.sessions.isEmpty()) {
            finish()
            return
        }
        if (currentSession == session) {
            switchToSession(svc.sessions.last())
        } else {
            renderTabs()
        }
    }

    private fun switchToSession(session: TerminalSession) {
        currentSession = session
        terminalView.attachSession(session)
        terminalView.onScreenUpdated()
        renderTabs()
    }

    private fun renderTabs() {
        val svc = terminalService ?: return
        tabContainer.removeAllViews()

        svc.sessions.forEachIndexed { idx, session ->
            val isActive = session == currentSession
            val tabView = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                setPadding(dp(10), 0, dp(6), 0)
                setBackgroundColor(
                    ContextCompat.getColor(
                        this@MainActivity,
                        if (isActive) R.color.tab_active_bg else R.color.tab_inactive_bg
                    )
                )
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.WRAP_CONTENT,
                    LinearLayout.LayoutParams.MATCH_PARENT
                )
                setOnClickListener { switchToSession(session) }
            }

            val title = session.title?.takeIf { it.isNotBlank() } ?: "root@debian:${idx + 1}"
            val label = TextView(this).apply {
                tag = "tab_label_$idx"
                text = title
                typeface = Typeface.MONOSPACE
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 11.5f)
                maxLines = 1
                setTextColor(
                    ContextCompat.getColor(
                        this@MainActivity,
                        if (isActive) R.color.tab_text_active else R.color.tab_text_inactive
                    )
                )
            }

            val closeBtn = TextView(this).apply {
                text = " ×"
                typeface = Typeface.MONOSPACE
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 13f)
                setPadding(dp(6), 0, dp(4), 0)
                setTextColor(ContextCompat.getColor(this@MainActivity, R.color.tab_text_inactive))
                setOnClickListener { closeTab(session) }
            }

            tabView.addView(label)
            tabView.addView(closeBtn)
            tabContainer.addView(tabView)
        }
    }

    // -------------------------------------------------------------------------
    // Copy-Paste & Share Intent integration (Android <-> Debian terminal)
    // -------------------------------------------------------------------------

    private fun pasteFromAndroidClipboard() {
        val cm = getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager ?: return
        val clip = cm.primaryClip
        if (clip == null || clip.itemCount == 0) {
            Toast.makeText(this, "Clipboard is empty", Toast.LENGTH_SHORT).show()
            return
        }
        val text = clip.getItemAt(0).coerceToText(this)?.toString() ?: return
        if (text.isEmpty()) return
        pasteTextToTerminal(text)
    }

    private fun pasteTextToTerminal(rawText: String) {
        val session = currentSession ?: return
        val emulator = session.emulator
        if (emulator != null) {
            // TerminalEmulator.paste() automatically handles bracketed paste mode (\e[200~...\e[201~)
            // and normalizes line endings safely for bash, vim, nano, and python!
            emulator.paste(rawText)
        } else {
            session.write(rawText.replace("\r\n", "\r").replace("\n", "\r"))
        }
    }

    private fun captureSharedIntent(intent: Intent?) {
        if (intent?.action == Intent.ACTION_SEND && intent.type?.startsWith("text/") == true) {
            val shared = intent.getStringExtra(Intent.EXTRA_TEXT)
            if (!shared.isNullOrEmpty()) {
                pendingSharedText = shared
            }
        }
    }

    private fun processPendingSharedText() {
        val shared = pendingSharedText ?: return
        pendingSharedText = null
        val svc = terminalService ?: return

        val preview = if (shared.length > 160) shared.take(160) + "…" else shared
        AlertDialog.Builder(this)
            .setTitle("Shared Text / Script")
            .setMessage(preview)
            .setPositiveButton("Paste into Terminal") { _, _ ->
                pasteTextToTerminal(shared)
            }
            .setNeutralButton("Save to ~/shared.sh") { _, _ ->
                val target = File(svc.bootstrapManager.rootfsDir, "root/shared.sh")
                try {
                    target.parentFile?.mkdirs()
                    target.writeText(shared.replace("\r\n", "\n"))
                    Toast.makeText(this, "Saved to /root/shared.sh", Toast.LENGTH_SHORT).show()
                    currentSession?.write("ls -la ~/shared.sh\r")
                } catch (e: Exception) {
                    Toast.makeText(this, "Failed to save: ${e.message}", Toast.LENGTH_SHORT).show()
                }
            }
            .setNegativeButton("Cancel", null)
            .show()
    }

    // -------------------------------------------------------------------------
    // TerminalViewClient implementation
    // -------------------------------------------------------------------------

    override fun onScale(scale: Float): Float {
        if (scale < 0.9f || scale > 1.1f) {
            val delta = if (scale > 1f) 1 else -1
            fontSizeSp = (fontSizeSp + delta).coerceIn(8, 28)
            terminalView.setTextSize(spToPx(fontSizeSp))
            return 1.0f
        }
        return scale
    }

    override fun onSingleTapUp(e: MotionEvent?) {
        terminalView.requestFocus()
        val imm = getSystemService(Context.INPUT_METHOD_SERVICE) as? InputMethodManager
        imm?.showSoftInput(terminalView, InputMethodManager.SHOW_IMPLICIT)
    }

    override fun shouldBackButtonBeMappedToEscape(): Boolean = false
    override fun shouldEnforceCharBasedInput(): Boolean = false
    override fun shouldUseCtrlSpaceWorkaround(): Boolean = false
    override fun isTerminalViewSelected(): Boolean = true
    override fun copyModeChanged(copyMode: Boolean) {}

    override fun onKeyDown(keyCode: Int, e: KeyEvent, session: TerminalSession): Boolean {
        // Support Linux desktop terminal hardware keyboard shortcuts:
        // Ctrl+Shift+V (Paste), Ctrl+Shift+C (Copy), Ctrl+Shift+T (New tab), Ctrl+Shift+W (Close tab)
        if (e.isCtrlPressed && e.isShiftPressed) {
            when (keyCode) {
                KeyEvent.KEYCODE_V -> {
                    pasteFromAndroidClipboard()
                    return true
                }
                KeyEvent.KEYCODE_C -> {
                    terminalView.startTextSelectionMode(null)
                    return true
                }
                KeyEvent.KEYCODE_T -> {
                    openNewTab()
                    return true
                }
                KeyEvent.KEYCODE_W -> {
                    closeTab(session)
                    return true
                }
            }
        }
        return false
    }

    override fun onKeyUp(keyCode: Int, e: KeyEvent): Boolean = false

    override fun onLongPress(event: MotionEvent?): Boolean = false

    override fun readControlKey(): Boolean = extraKeysBar.consumeCtrl()
    override fun readAltKey(): Boolean = extraKeysBar.consumeAlt()
    override fun readShiftKey(): Boolean = false
    override fun readFnKey(): Boolean = false

    override fun onCodePoint(codePoint: Int, ctrlDown: Boolean, session: TerminalSession): Boolean {
        return false
    }

    override fun onEmulatorSet() {
        terminalView.onScreenUpdated()
    }

    // -------------------------------------------------------------------------
    // TerminalSessionClient implementation
    // -------------------------------------------------------------------------

    override fun onTextChanged(changedSession: TerminalSession) {
        if (changedSession == currentSession) {
            terminalView.onScreenUpdated()
        }
    }

    override fun onTitleChanged(changedSession: TerminalSession) {
        val svc = terminalService ?: return
        val idx = svc.sessions.indexOf(changedSession)
        if (idx < 0) return
        val newTitle = changedSession.title?.takeIf { it.isNotBlank() } ?: "root@debian:${idx + 1}"
        val label = tabContainer.findViewWithTag<TextView>("tab_label_$idx")
        if (label != null) {
            if (label.text.toString() != newTitle) {
                label.text = newTitle
            }
        } else {
            renderTabs()
        }
    }

    override fun onSessionFinished(finishedSession: TerminalSession) {
        runOnUiThread { closeTab(finishedSession) }
    }

    override fun onCopyTextToClipboard(session: TerminalSession, text: String?) {
        if (text.isNullOrEmpty()) return
        val cm = getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager ?: return
        cm.setPrimaryClip(ClipData.newPlainText("LiTer", text))
        runOnUiThread {
            Toast.makeText(this, "Copied to clipboard", Toast.LENGTH_SHORT).show()
        }
    }

    override fun onPasteTextFromClipboard(session: TerminalSession?) {
        runOnUiThread { pasteFromAndroidClipboard() }
    }

    override fun onBell(session: TerminalSession) {}

    override fun onColorsChanged(session: TerminalSession) {
        if (session == currentSession) {
            terminalView.onScreenUpdated()
        }
    }

    override fun onTerminalCursorStateChange(state: Boolean) {
        terminalView.setTerminalCursorBlinkerState(state, true)
    }

    override fun setTerminalShellPid(session: TerminalSession, pid: Int) {}

    override fun getTerminalCursorStyle(): Int = 0 // Block cursor like Linux terminal

    // Logger callbacks required by TerminalViewClient & TerminalSessionClient
    override fun logError(tag: String?, message: String?) { Log.e(tag ?: TAG, message ?: "") }
    override fun logWarn(tag: String?, message: String?) { Log.w(tag ?: TAG, message ?: "") }
    override fun logInfo(tag: String?, message: String?) { Log.i(tag ?: TAG, message ?: "") }
    override fun logDebug(tag: String?, message: String?) { Log.d(tag ?: TAG, message ?: "") }
    override fun logVerbose(tag: String?, message: String?) { Log.v(tag ?: TAG, message ?: "") }
    override fun logStackTraceWithMessage(tag: String?, message: String?, e: Exception?) {
        Log.e(tag ?: TAG, message ?: "", e)
    }
    override fun logStackTrace(tag: String?, e: Exception?) {
        Log.e(tag ?: TAG, "", e)
    }

    private fun dp(value: Int): Int = TypedValue.applyDimension(
        TypedValue.COMPLEX_UNIT_DIP, value.toFloat(), resources.displayMetrics
    ).toInt()

    private fun spToPx(sp: Int): Int = TypedValue.applyDimension(
        TypedValue.COMPLEX_UNIT_SP, sp.toFloat(), resources.displayMetrics
    ).toInt()

    companion object {
        private const val TAG = "Termul"
    }
}
