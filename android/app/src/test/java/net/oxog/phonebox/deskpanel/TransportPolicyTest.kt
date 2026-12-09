package net.oxog.phonebox.deskpanel

import net.oxog.phonebox.deskpanel.AgentLink.Route.NONE
import net.oxog.phonebox.deskpanel.AgentLink.Route.USB
import net.oxog.phonebox.deskpanel.AgentLink.Route.WIFI
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** Phase 11: which transport is tried, back-off, hysteresis and the connection state shown to the user. */
class TransportPolicyTest {
    // no jitter: random() = 0.5 gives exactly the base delay
    private fun policy() = TransportPolicy { 0.5 }

    @Test fun automaticPrefersWifiWhenBothExist() =
        assertEquals(listOf(WIFI, USB), policy().order(TransportPref.AUTO, true, true, 0))

    @Test fun preferencesChangeTheOrder() {
        assertEquals(listOf(USB, WIFI), policy().order(TransportPref.USB, true, true, 0))
        assertEquals(listOf(WIFI, USB), policy().order(TransportPref.WIFI, true, true, 0))
    }

    @Test fun onlyTheRoutesThatExistAreTried() {
        assertEquals(listOf(USB), policy().order(TransportPref.AUTO, false, true, 0))
        assertEquals(listOf(WIFI), policy().order(TransportPref.AUTO, true, false, 0))
        assertEquals(emptyList<AgentLink.Route>(), policy().order(TransportPref.AUTO, false, false, 0))
    }

    @Test fun aFailedWifiFallsBackToUsbAndIsNotRetriedUntilTheBackoffEnds() {
        val p = policy()
        p.onResult(WIFI, false, 1_000)
        assertEquals(listOf(USB), p.order(TransportPref.AUTO, true, true, 1_001))
        assertEquals(listOf(USB), p.order(TransportPref.WIFI, true, true, 4_999)) // even "Wi-Fi preferred" does not hammer a dead network
        assertEquals(listOf(WIFI, USB), p.order(TransportPref.AUTO, true, true, 5_001))
    }

    @Test fun theBackoffDoublesAndIsCapped() {
        val p = policy()
        var now = 0L
        val waits = (1..10).map { p.onResult(WIFI, false, now); val w = (0..200_000L step 100).first { t -> p.order(TransportPref.AUTO, true, true, now + t).first() == WIFI }; now += w; w }
        assertEquals(4_000L, waits[0]); assertEquals(8_000L, waits[1]); assertEquals(16_000L, waits[2])
        assertTrue(waits.all { it <= TransportPolicy.MAX_BACKOFF_MS })
        assertEquals(TransportPolicy.MAX_BACKOFF_MS, waits.last())
    }

    @Test fun withoutUsbTheRetryStaysShort() {
        val p = policy()
        repeat(10) { p.onResult(WIFI, false, 0, usbAvailable = false) }
        assertEquals(emptyList<AgentLink.Route>(), p.order(TransportPref.AUTO, true, false, 1_000))
        assertEquals(listOf(WIFI), p.order(TransportPref.AUTO, true, false, TransportPolicy.MAX_BACKOFF_NO_USB_MS + 1))
    }

    @Test fun jitterStaysWithinTwentyPercent() {
        for (r in listOf(0.0, 1.0)) {
            val p = TransportPolicy { r }
            p.onResult(WIFI, false, 0)
            val wait = (0..10_000L step 10).first { p.order(TransportPref.AUTO, true, true, it).first() == WIFI }
            assertTrue(wait in 3_200..4_800)
        }
    }

    @Test fun aFlappingWifiKeepsItsLongBackoff() {
        val p = policy()
        p.onResult(WIFI, false, 0); p.onResult(WIFI, false, 5_000) // two failures: 8 s next
        p.onResult(WIFI, true, 20_000)       // one success is not enough
        p.onResult(WIFI, false, 21_000)      // and it fails again: three failures, 16 s
        assertEquals(listOf(USB), p.order(TransportPref.AUTO, true, true, 21_000 + 15_999))
        assertEquals(3, p.wifiFailures())
    }

    @Test fun aStableWifiClearsTheFailureCount() {
        val p = policy()
        p.onResult(WIFI, false, 0)
        p.onResult(WIFI, true, 10_000)
        p.onResult(WIFI, true, 10_000 + TransportPolicy.STABLE_MS)
        assertEquals(0, p.wifiFailures())
    }

    @Test fun afterSwitchingToUsbItStaysForTheMinimumDwell() {
        val p = policy()
        p.onResult(WIFI, false, 0)
        p.onResult(USB, true, 100)
        // the back-off is over at 4 s, but the switch to USB was only moments ago: USB stays first
        assertEquals(listOf(USB, WIFI), p.order(TransportPref.AUTO, true, true, 5_000))
        assertEquals(listOf(WIFI, USB), p.order(TransportPref.AUTO, true, true, 100 + TransportPolicy.MIN_DWELL_MS + 1))
    }

    @Test fun reconnectNowForgetsTheBackoff() {
        val p = policy()
        repeat(5) { p.onResult(WIFI, false, 0) }
        p.reset()
        assertEquals(listOf(WIFI, USB), p.order(TransportPref.AUTO, true, true, 1))
    }

    @Test fun theConnectionStateModel() {
        fun s(hasPc: Boolean, usb: Boolean, route: AgentLink.Route, auth: Boolean = false, ever: Boolean = false, attempts: Int = 1) =
            TransportPolicy.state(hasPc, usb, route, auth, ever, attempts)
        assertEquals(ConnectionState.WIFI, s(true, true, WIFI))
        assertEquals(ConnectionState.USB, s(true, true, USB))
        assertEquals(ConnectionState.PAIRING_REQUIRED, s(false, false, NONE))
        assertEquals(ConnectionState.CONNECTING, s(true, false, NONE, attempts = 0))
        assertEquals(ConnectionState.RECONNECTING, s(true, false, NONE, ever = true))
        assertEquals(ConnectionState.DISCONNECTED, s(true, false, NONE))
        assertEquals(ConnectionState.AUTH_REQUIRED, s(true, true, NONE, auth = true))
        assertEquals(ConnectionState.USB, s(true, true, USB, auth = true)) // USB works: the wireless credential is a separate problem
    }
}
