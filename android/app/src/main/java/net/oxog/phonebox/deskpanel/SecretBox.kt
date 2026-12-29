package net.oxog.phonebox.deskpanel

import android.os.Build
import android.util.Base64
import java.security.KeyStore
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

/**
 * Seals the wireless device token with an AES-256-GCM key that lives in the Android Keystore (hardware-backed where the
 * tablet has it) and never leaves it, so a copy of the app's preferences file does not carry a usable token. A token
 * that cannot be sealed (Android 5, a broken Keystore) is not stored at all: it works until the app restarts and then
 * the tablet pairs again. A token stored in the clear by an older version is still read and is sealed on the spot.
 * A sealed value that cannot be opened (the key was lost) reads as empty, which the agent answers with 401
 * and the app shows as "authentication required": the tablet is paired again, never silently trusted.
 */
object SecretBox {
    private const val ALIAS = "orvex_wireless_token_key"
    private const val PREFIX = "enc1:"
    private const val IV_BYTES = 12

    private fun key(): SecretKey? {
        if (Build.VERSION.SDK_INT < 23) return null
        val store = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        (store.getKey(ALIAS, null) as? SecretKey)?.let { return it }
        val generator = KeyGenerator.getInstance("AES", "AndroidKeyStore")
        generator.init(
            android.security.keystore.KeyGenParameterSpec.Builder(ALIAS,
                android.security.keystore.KeyProperties.PURPOSE_ENCRYPT or android.security.keystore.KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(android.security.keystore.KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(android.security.keystore.KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256)
                .build())
        return generator.generateKey()
    }

    /** True for a stored value this box sealed. */
    fun isSealed(stored: String): Boolean = stored.startsWith(PREFIX)

    /** The value to store: sealed, or empty when it cannot be sealed. Never the plain text. */
    fun seal(plain: String): String = try {
        val k = key() ?: return ""
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, k) // the Keystore picks a fresh random IV
        val sealed = cipher.iv + cipher.doFinal(plain.toByteArray(Charsets.UTF_8))
        PREFIX + Base64.encodeToString(sealed, Base64.NO_WRAP)
    } catch (_: Throwable) { "" }

    fun open(stored: String): String {
        if (!stored.startsWith(PREFIX)) return stored // a token stored before sealing existed
        return try {
            val raw = Base64.decode(stored.substring(PREFIX.length), Base64.NO_WRAP)
            val k = key() ?: return ""
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.DECRYPT_MODE, k, GCMParameterSpec(128, raw, 0, IV_BYTES))
            String(cipher.doFinal(raw, IV_BYTES, raw.size - IV_BYTES), Charsets.UTF_8)
        } catch (_: Throwable) { "" }
    }

    internal fun random(bytes: Int): ByteArray = ByteArray(bytes).also { SecureRandom().nextBytes(it) }
}
