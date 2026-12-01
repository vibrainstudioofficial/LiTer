package com.termul.app

import android.content.Context
import android.graphics.Typeface
import android.util.TypedValue
import android.view.Gravity
import android.view.HapticFeedbackConstants
import android.widget.LinearLayout
import android.widget.TextView
import androidx.core.content.ContextCompat

/**
 * Compact 2-row Linux terminal extra keys bar.
 * Provides ESC, TAB, CTRL, ALT, arrows, common shell symbols, and quick COPY / PASTE.
 */
class ExtraKeysBar(
    private val context: Context,
    private val container: LinearLayout,
    private val onSendSequence: (String) -> Unit,
    private val onCopyAction: () -> Unit,
    private val onPasteAction: () -> Unit
) {
    var ctrlActive: Boolean = false
        private set
    var altActive: Boolean = false
        private set

    private var ctrlButton: TextView? = null
    private var altButton: TextView? = null

    private data class KeySpec(
        val label: String,
        val sequence: String? = null,
        val action: String? = null
    )

    private val rows = listOf(
        listOf(
            KeySpec("ESC", "\u001b"),
            KeySpec("TAB", "\t"),
            KeySpec("CTRL", action = "CTRL"),
            KeySpec("ALT", action = "ALT"),
            KeySpec("/", "/"),
            KeySpec("-", "-"),
            KeySpec("|", "|"),
            KeySpec("COPY", action = "COPY")
        ),
        listOf(
            KeySpec("HOME", "\u001b[H"),
            KeySpec("END", "\u001b[F"),
            KeySpec("←", "\u001b[D"),
            KeySpec("↓", "\u001b[B"),
            KeySpec("↑", "\u001b[A"),
            KeySpec("→", "\u001b[C"),
            KeySpec("~", "~"),
            KeySpec("PASTE", action = "PASTE")
        )
    )

    init {
        build()
    }

    private fun build() {
        container.removeAllViews()
        val keyHeightPx = dp(32)
        val marginPx = dp(2)

        for (row in rows) {
            val rowLayout = LinearLayout(context).apply {
                orientation = LinearLayout.HORIZONTAL
                layoutParams = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                )
            }

            for (spec in row) {
                val tv = TextView(context).apply {
                    text = spec.label
                    typeface = Typeface.MONOSPACE
                    setTextSize(TypedValue.COMPLEX_UNIT_SP, 11f)
                    gravity = Gravity.CENTER
                    setTextColor(
                        when (spec.action) {
                            "PASTE" -> ContextCompat.getColor(context, R.color.accent_green)
                            "COPY" -> ContextCompat.getColor(context, R.color.accent_blue)
                            else -> ContextCompat.getColor(context, R.color.key_text)
                        }
                    )
                    setBackgroundColor(ContextCompat.getColor(context, R.color.key_bg))
                    layoutParams = LinearLayout.LayoutParams(0, keyHeightPx, 1f).apply {
                        setMargins(marginPx, marginPx, marginPx, marginPx)
                    }
                    setOnClickListener {
                        performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP)
                        handleKeyPress(spec)
                    }
                }

                if (spec.action == "CTRL") ctrlButton = tv
                if (spec.action == "ALT") altButton = tv
                rowLayout.addView(tv)
            }

            container.addView(rowLayout)
        }
    }

    private fun handleKeyPress(spec: KeySpec) {
        when (spec.action) {
            "CTRL" -> {
                ctrlActive = !ctrlActive
                updateModifierVisuals()
            }
            "ALT" -> {
                altActive = !altActive
                updateModifierVisuals()
            }
            "COPY" -> onCopyAction()
            "PASTE" -> onPasteAction()
            else -> {
                val seq = spec.sequence ?: return
                onSendSequence(seq)
            }
        }
    }

    fun consumeCtrl(): Boolean {
        val was = ctrlActive
        if (was) {
            ctrlActive = false
            updateModifierVisuals()
        }
        return was
    }

    fun consumeAlt(): Boolean {
        val was = altActive
        if (was) {
            altActive = false
            updateModifierVisuals()
        }
        return was
    }

    private fun updateModifierVisuals() {
        val activeBg = ContextCompat.getColor(context, R.color.key_bg_active)
        val idleBg = ContextCompat.getColor(context, R.color.key_bg)
        val activeText = ContextCompat.getColor(context, R.color.accent_blue)
        val idleText = ContextCompat.getColor(context, R.color.key_text)

        ctrlButton?.apply {
            setBackgroundColor(if (ctrlActive) activeBg else idleBg)
            setTextColor(if (ctrlActive) activeText else idleText)
        }
        altButton?.apply {
            setBackgroundColor(if (altActive) activeBg else idleBg)
            setTextColor(if (altActive) activeText else idleText)
        }
    }

    private fun dp(value: Int): Int {
        return TypedValue.applyDimension(
            TypedValue.COMPLEX_UNIT_DIP,
            value.toFloat(),
            context.resources.displayMetrics
        ).toInt()
    }
}
