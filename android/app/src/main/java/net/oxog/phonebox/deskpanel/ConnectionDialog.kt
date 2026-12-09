package net.oxog.phonebox.deskpanel

import android.app.Activity
import android.app.AlertDialog
import android.view.View
import android.widget.Button
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.RadioButton
import android.widget.RadioGroup
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast

/**
 * ORVEX connection settings (Phase 11): the state of the link and which transport it uses, the transport preference, the
 * trusted computers (use / forget), pairing a new computer from a pasted link (no camera permission needed: the QR code can
 * be read with the stock camera app, which opens the same link), a bounded DNS-SD search, typed addresses and "reconnect".
 * Plain views built in code; no new permission.
 */
class ConnectionDialog(
    private val activity: Activity,
    private val link: AgentLink,
    /** Restarts the panel's stream after anything that changes where it connects. */
    private val reconnect: () -> Unit,
    /** Shows the pairing confirmation for a parsed link (the same flow as opening the link from the camera). */
    private val askToPair: (AgentLink.PairLink) -> Unit,
) {
    private lateinit var dialog: AlertDialog
    private lateinit var body: LinearLayout
    private var discovered: String? = null

    fun show() {
        if (activity.isFinishing || activity.isDestroyed) return
        val pad = (20 * activity.resources.displayMetrics.density).toInt()
        body = LinearLayout(activity).apply { orientation = LinearLayout.VERTICAL; setPadding(pad, pad / 2, pad, 0) }
        dialog = AlertDialog.Builder(activity)
            .setTitle(activity.getString(R.string.wl_title))
            .setView(ScrollView(activity).apply { addView(body) })
            .setPositiveButton(activity.getString(R.string.conn_save), null)
            .setNeutralButton(activity.getString(R.string.wl_reconnect), null)
            .setNegativeButton(activity.getString(R.string.wl_close), null)
            .show()
        dialog.window?.decorView?.layoutDirection = activity.resources.configuration.layoutDirection
        listOf(AlertDialog.BUTTON_POSITIVE, AlertDialog.BUTTON_NEUTRAL, AlertDialog.BUTTON_NEGATIVE).forEach { dialog.getButton(it)?.isAllCaps = false }
        // the buttons must not close the dialog before their work is done
        dialog.getButton(AlertDialog.BUTTON_NEUTRAL).setOnClickListener { link.reconnectNow(); reconnect(); render() }
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener { saveManual() }
        render()
    }

    private var manualInput: EditText? = null

    private fun text(s: CharSequence, bold: Boolean = false, alpha: Float = 1f) = TextView(activity).apply {
        text = s; this.alpha = alpha
        if (bold) setTypeface(typeface, android.graphics.Typeface.BOLD)
        setPadding(0, 8, 0, 4)
    }

    private fun button(label: String, onClick: () -> Unit) = Button(activity).apply { text = label; isAllCaps = false; setOnClickListener { onClick() } }

    private fun stateText(): String = activity.getString(when (link.connectionState()) {
        ConnectionState.WIFI -> R.string.wl_status_wifi
        ConnectionState.USB -> R.string.wl_status_usb
        ConnectionState.CONNECTING -> R.string.wl_status_connecting
        ConnectionState.RECONNECTING -> R.string.wl_status_reconnecting
        ConnectionState.DISCONNECTED -> R.string.wl_status_disconnected
        ConnectionState.AUTH_REQUIRED -> R.string.wl_status_auth
        ConnectionState.PAIRING_REQUIRED -> R.string.wl_status_pairing
    })

    private fun render() {
        body.removeAllViews()
        body.addView(text(activity.getString(R.string.wl_status, stateText()), bold = true))

        // transport preference
        body.addView(text(activity.getString(R.string.wl_pref_title), bold = true))
        val group = RadioGroup(activity)
        listOf(TransportPref.AUTO to R.string.wl_pref_auto, TransportPref.WIFI to R.string.wl_pref_wifi, TransportPref.USB to R.string.wl_pref_usb).forEach { (pref, label) ->
            group.addView(RadioButton(activity).apply {
                id = View.generateViewId(); text = activity.getString(label); isChecked = link.preference == pref
                setOnClickListener { link.preference = pref; reconnect(); render() }
            })
        }
        body.addView(group)

        // trusted computers
        body.addView(text(activity.getString(R.string.wl_computers_title), bold = true))
        val pcs = link.pcsSnapshot()
        val active = link.activePcId()
        if (pcs.isEmpty()) body.addView(text(activity.getString(R.string.wl_none_paired), alpha = 0.7f))
        pcs.forEach { pc ->
            val name = pc.name.ifBlank { "PC" }
            body.addView(LinearLayout(activity).apply {
                orientation = LinearLayout.HORIZONTAL
                addView(text(if (pc.id == active) activity.getString(R.string.wl_active, name) else name).apply {
                    layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                })
                if (pc.id != active) addView(button(activity.getString(R.string.wl_use)) { if (link.select(pc.id)) { reconnect(); render() } })
                addView(button(activity.getString(R.string.wl_forget)) {
                    AlertDialog.Builder(activity).setMessage(activity.getString(R.string.wl_forget_confirm, name))
                        .setPositiveButton(activity.getString(R.string.wl_forget)) { _, _ -> link.forget(pc.id); reconnect(); render() }
                        .setNegativeButton(activity.getString(R.string.wl_close), null).show()
                })
            })
        }

        // pairing: a pasted link (no camera permission)
        body.addView(text(activity.getString(R.string.wl_pair_title), bold = true))
        body.addView(text(activity.getString(R.string.wl_pair_hint), alpha = 0.7f))
        val paste = EditText(activity).apply {
            hint = activity.getString(R.string.wl_pair_paste_hint); isSingleLine = true
            inputType = android.text.InputType.TYPE_CLASS_TEXT or android.text.InputType.TYPE_TEXT_VARIATION_URI
        }
        body.addView(paste)
        body.addView(button(activity.getString(R.string.wl_pair_button)) {
            val parsed = AgentLink.PairLink.parseText(paste.text.toString())
            if (parsed == null) Toast.makeText(activity, activity.getString(R.string.wl_pair_invalid), Toast.LENGTH_LONG).show()
            else { dialog.dismiss(); askToPair(parsed) }
        })

        // discovery (one bounded DNS-SD lookup, on demand)
        body.addView(button(activity.getString(R.string.wl_discover_button)) { discover() })
        discovered?.let { body.addView(text(it, alpha = 0.85f)) }

        // typed addresses for the computer in use
        link.connectionInfo()?.let { info ->
            body.addView(text(activity.getString(R.string.wl_manual_title), bold = true))
            manualInput = EditText(activity).apply {
                setText(info.manual.joinToString(", ")); hint = activity.getString(R.string.conn_hint); isSingleLine = true
                inputType = android.text.InputType.TYPE_CLASS_TEXT or android.text.InputType.TYPE_TEXT_VARIATION_URI
            }
            body.addView(manualInput)
        } ?: run { manualInput = null }
    }

    private fun saveManual() {
        val info = link.connectionInfo()
        val input = manualInput
        if (info == null || input == null) { dialog.dismiss(); return }
        val saved = link.setManualHosts(info.id, input.text.toString())
        Toast.makeText(activity, activity.getString(if (saved == null) R.string.conn_invalid else R.string.conn_saved), Toast.LENGTH_LONG).show()
        if (saved != null) { reconnect(); dialog.dismiss() }
    }

    private fun discover() {
        discovered = activity.getString(R.string.wl_discovering)
        render()
        Thread {
            val agents = try { link.discoverAgents() } catch (_: Exception) { emptyList() }
            activity.runOnUiThread {
                if (activity.isFinishing || activity.isDestroyed || !dialog.isShowing) return@runOnUiThread
                discovered = if (agents.isEmpty()) activity.getString(R.string.wl_discover_none)
                else agents.joinToString("\n") {
                    activity.getString(R.string.wl_discover_item, it.name, it.host,
                        it.pairedAs?.let { n -> activity.getString(R.string.wl_discover_paired, n) } ?: activity.getString(R.string.wl_discover_new))
                }
                render()
            }
        }.start()
    }
}
