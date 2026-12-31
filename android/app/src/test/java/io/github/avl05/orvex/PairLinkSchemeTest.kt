package io.github.avl05.orvex

import android.net.Uri
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner

/** The pairing link carries a one-time code: only ORVEX's own scheme is read, never the short name the previous app registers. */
@RunWith(RobolectricTestRunner::class)
class PairLinkSchemeTest {
    private val query = "pair?v=1&pc=PC&fp=${"ab".repeat(32)}&port=8766&h=192.168.1.10&c=CODE_x-1234567890"

    @Test fun onlyThePackageSchemeIsRead() {
        assertNotNull(AgentLink.PairLink.parse(Uri.parse("io.github.avl05.orvex://$query")))
        assertNull(AgentLink.PairLink.parse(Uri.parse("orvex://$query")))
        assertNull(AgentLink.PairLink.parse(Uri.parse("https://example.test/$query")))
    }
}
