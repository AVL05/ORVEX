package net.oxog.phonebox.deskpanel

/** What the connection dialog and the panel show about the link to the computer. */
enum class ConnectionState { WIFI, USB, CONNECTING, RECONNECTING, DISCONNECTED, AUTH_REQUIRED, PAIRING_REQUIRED }

/** The user's choice (Connection settings): which transport to try first. */
enum class TransportPref { AUTO, WIFI, USB }

/**
 * Which transport each request tries, and when. Pure logic (time and randomness are passed in) so the rules are tested
 * without a phone:
 * - AUTO prefers a healthy Wi-Fi link and falls back to USB when Wi-Fi fails; WIFI is Wi-Fi first, USB only as the fallback;
 *   USB is USB first, Wi-Fi only as the fallback.
 * - A failed Wi-Fi attempt blocks Wi-Fi for a growing time (4 s doubling to 2 minutes, 15 s when USB is not there to
 *   fall back on), with ±20 % jitter, so a dead network is probed rarely instead of on every request.
 * - After a switch the new route is kept for [MIN_DWELL_MS] (no oscillation), and Wi-Fi's failure count only clears
 *   after it has worked for [STABLE_MS] in a row (a flapping Wi-Fi keeps its long back-off).
 * One instance for the whole app: the panel, the clipboard service and the notification listener share the same view of the network.
 */
class TransportPolicy(private val random: () -> Double = { Math.random() }) {
    private var wifiFailures = 0
    private var wifiBlockedUntil = 0L
    private var wifiOkSince = 0L
    private var lastSwitchAt = Long.MIN_VALUE / 2
    private var current = AgentLink.Route.NONE

    @Synchronized
    fun order(pref: TransportPref, wifiPossible: Boolean, usbPossible: Boolean, now: Long): List<AgentLink.Route> {
        val wifiReady = wifiPossible && now >= wifiBlockedUntil
        if (!wifiPossible && !usbPossible) return emptyList()
        if (!wifiPossible) return listOf(AgentLink.Route.USB)
        if (!usbPossible) return if (wifiReady) listOf(AgentLink.Route.WIFI) else emptyList()
        val usb = AgentLink.Route.USB
        val wifi = AgentLink.Route.WIFI
        return when (pref) {
            TransportPref.USB -> if (wifiReady) listOf(usb, wifi) else listOf(usb)
            TransportPref.WIFI -> if (wifiReady) listOf(wifi, usb) else listOf(usb)
            TransportPref.AUTO -> when {
                !wifiReady -> listOf(usb)
                current == usb && now - lastSwitchAt < MIN_DWELL_MS -> listOf(usb, wifi) // just switched to USB: stay a moment
                else -> listOf(wifi, usb)
            }
        }
    }

    @Synchronized
    fun onResult(route: AgentLink.Route, ok: Boolean, now: Long, usbAvailable: Boolean = true) {
        if (ok) {
            if (route != current) { current = route; lastSwitchAt = now }
            if (route == AgentLink.Route.WIFI && wifiFailures > 0) {
                if (wifiOkSince == 0L) wifiOkSince = now
                else if (now - wifiOkSince >= STABLE_MS) { wifiFailures = 0; wifiOkSince = 0; wifiBlockedUntil = 0 }
            }
        } else {
            if (current == route) current = AgentLink.Route.NONE
            if (route == AgentLink.Route.WIFI) {
                wifiFailures++
                wifiOkSince = 0
                wifiBlockedUntil = now + backoff(wifiFailures, usbAvailable)
            }
        }
    }

    /** The user asked to reconnect now: forget the back-off. */
    @Synchronized
    fun reset() { wifiFailures = 0; wifiBlockedUntil = 0; wifiOkSince = 0 }

    @Synchronized
    fun wifiFailures() = wifiFailures

    private fun backoff(failures: Int, usbAvailable: Boolean): Long {
        val cap = if (usbAvailable) MAX_BACKOFF_MS else MAX_BACKOFF_NO_USB_MS
        val base = minOf(cap, BASE_BACKOFF_MS shl (failures - 1).coerceIn(0, 10))
        return (base * (0.8 + 0.4 * random())).toLong()
    }

    companion object {
        const val BASE_BACKOFF_MS = 4_000L
        const val MAX_BACKOFF_MS = 120_000L
        const val MAX_BACKOFF_NO_USB_MS = 15_000L
        const val MIN_DWELL_MS = 10_000L
        const val STABLE_MS = 20_000L

        /** The state shown to the user, from what the link knows. */
        fun state(hasPc: Boolean, usbPossible: Boolean, route: AgentLink.Route, authFailed: Boolean, everConnected: Boolean, attempts: Int): ConnectionState = when {
            authFailed && route != AgentLink.Route.USB -> ConnectionState.AUTH_REQUIRED
            route == AgentLink.Route.WIFI -> ConnectionState.WIFI
            route == AgentLink.Route.USB -> ConnectionState.USB
            !hasPc && !usbPossible -> ConnectionState.PAIRING_REQUIRED
            attempts == 0 -> ConnectionState.CONNECTING
            everConnected -> ConnectionState.RECONNECTING
            else -> ConnectionState.DISCONNECTED
        }
    }
}
