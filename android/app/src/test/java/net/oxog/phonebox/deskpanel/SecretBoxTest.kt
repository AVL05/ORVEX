package net.oxog.phonebox.deskpanel

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Test

/** Without a Keystore (this JVM, like Android 5) a token is never written in the clear. */
class SecretBoxTest {
    @Test fun aTokenThatCannotBeSealedIsNotStored() {
        assertEquals("", SecretBox.seal("abc123.very-secret"))
    }

    @Test fun anOlderClearTokenIsStillReadAndRecognisedAsUnsealed() {
        assertEquals("abc123.very-secret", SecretBox.open("abc123.very-secret"))
        assertFalse(SecretBox.isSealed("abc123.very-secret"))
    }

    @Test fun aSealedTokenThatCannotBeOpenedReadsAsNothing() {
        assertEquals("", SecretBox.open("enc1:AAAAAAAAAAAAAAAAAAAAAA=="))
    }
}
