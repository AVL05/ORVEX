package net.oxog.phonebox.deskpanel

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import java.net.Inet4Address
import java.util.concurrent.CopyOnWriteArrayList

/**
 * One bounded look for ORVEX agents with DNS-SD (`_orvex._tcp`), run only when the user asks or when the paired computer
 * stopped answering (never in the background on a timer). It uses Android's own NsdManager, so it needs no permission
 * beyond INTERNET. What it finds is a hint, never trust: [fp16] (the first 16 hex digits of the certificate fingerprint,
 * advertised by the agent) only picks which paired computer an address might belong to; the caller still completes a TLS
 * handshake against the pinned certificate before using the address.
 */
class NsdFinder(context: Context) {
    class Found(val name: String, val host: String, val port: Int, val fp16: String?)

    private val manager = context.applicationContext.getSystemService(Context.NSD_SERVICE) as? NsdManager

    /** Blocks for at most [timeoutMs]; call off the main thread. IPv4 answers only (the pairing data is IPv4 as well). */
    @Suppress("DEPRECATION")
    fun find(timeoutMs: Long): List<Found> {
        val nsd = manager ?: return emptyList()
        val found = CopyOnWriteArrayList<Found>()
        val pending = java.util.ArrayDeque<NsdServiceInfo>()
        val resolving = java.util.concurrent.atomic.AtomicBoolean(false)
        fun next() {
            val info = synchronized(pending) { pending.poll() }
            if (info == null) { resolving.set(false); return }
            try {
                nsd.resolveService(info, object : NsdManager.ResolveListener {
                    override fun onResolveFailed(serviceInfo: NsdServiceInfo, errorCode: Int) = next()
                    override fun onServiceResolved(serviceInfo: NsdServiceInfo) {
                        val host = (serviceInfo.host as? Inet4Address)?.hostAddress
                        if (host != null && serviceInfo.port in 1..65535 && found.none { it.host == host }) {
                            val fp = serviceInfo.attributes["fp"]?.toString(Charsets.US_ASCII)?.takeIf { Regex("^[0-9a-f]{16}$").matches(it) }
                            found.add(Found(serviceInfo.serviceName.take(40), host, serviceInfo.port, fp))
                        }
                        next()
                    }
                })
            } catch (_: Exception) { next() }
        }
        val listener = object : NsdManager.DiscoveryListener {
            override fun onStartDiscoveryFailed(serviceType: String, errorCode: Int) {}
            override fun onStopDiscoveryFailed(serviceType: String, errorCode: Int) {}
            override fun onDiscoveryStarted(serviceType: String) {}
            override fun onDiscoveryStopped(serviceType: String) {}
            override fun onServiceLost(serviceInfo: NsdServiceInfo) {}
            override fun onServiceFound(serviceInfo: NsdServiceInfo) {
                synchronized(pending) { if (pending.size < 8) pending.add(serviceInfo) }
                if (resolving.compareAndSet(false, true)) next()
            }
        }
        try {
            nsd.discoverServices("_orvex._tcp", NsdManager.PROTOCOL_DNS_SD, listener)
        } catch (_: Exception) { return emptyList() }
        val deadline = System.currentTimeMillis() + timeoutMs
        try { while (System.currentTimeMillis() < deadline) Thread.sleep(100) } catch (_: InterruptedException) {}
        try { nsd.stopServiceDiscovery(listener) } catch (_: Exception) {}
        return found.toList()
    }
}
