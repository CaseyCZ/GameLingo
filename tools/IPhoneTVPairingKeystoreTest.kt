package cz.caseycz.gamelingo

import android.content.Context
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec
import org.junit.After
import org.junit.Assert.*
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith

/** Destructive fixture: run only on a dedicated test installation. */
@RunWith(AndroidJUnit4::class)
class IPhoneTVPairingKeystoreTest {
    private val ctx: Context
        get() = InstrumentationRegistry.getInstrumentation().targetContext
    private val prefs get() = ctx.getSharedPreferences("gamelingo_tv_pairing_v2", Context.MODE_PRIVATE)
    private val oldPrefs get() = ctx.getSharedPreferences("playcaption_iphone_receiver", Context.MODE_PRIVATE)
    private val id = "audit-test-phone"
    private val legacy = "ab".repeat(32)
    private fun tokenSlot(id: String) = "token_v2_" + IPhoneTVPairing.phoneSlot(id)
    private fun sequenceSlot(id: String, lane: String) = "wire_sequence_v2_" + IPhoneTVPairing.phoneSlot(id) + "_" + lane

    @Before fun reset() { IPhoneTVPairing.clear(ctx); oldPrefs.edit().clear().commit() }
    @After fun cleanup() { IPhoneTVPairing.clear(ctx); oldPrefs.edit().clear().commit() }

    private fun mac(token: String, body: String): String {
        val key = ByteArray(token.length / 2) { token.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
        return Mac.getInstance("HmacSHA256").run {
            init(SecretKeySpec(key, "HmacSHA256"))
            doFinal(body.toByteArray(Charsets.UTF_8)).joinToString("") { "%02x".format(it) }
        }
    }

    private fun pair(pin: String, phone: String, label: String = "iPhone"): String? {
        val nonce = java.util.UUID.randomUUID().toString()
        val context = "$phone\t$label\t$nonce"
        val key = mac(pin, "KEY2\t$context")
        val proof = mac(pin, "PAIR2\t$context")
        val reply = IPhoneTVPairing.confirmProof(ctx, phone, label, nonce, proof, "192.168.1.2")
        if (reply != mac(key, "OK2\t$context")) return null
        return key
    }

    @Test fun legacyRecordsNeverAuthorizeNewReceiver() {
        assertTrue(oldPrefs.edit().putString("phone_id", id).putString("token", legacy)
            .putStringSet("phone_ids_v2", setOf(id)).putString(tokenSlot(id), "old-ciphertext")
            .putLong(sequenceSlot(id, "PING"), 100L).commit())
        IPhoneTVPairing.initialize(ctx)
        assertFalse(IPhoneTVPairing.paired(ctx))
        assertTrue(IPhoneTVPairing.phones(ctx).isEmpty())
        assertNull(IPhoneTVPairing.pongSignature(ctx, id, "test-nonce"))
        val key = requireNotNull(pair(IPhoneTVPairing.startCode(), id))
        assertTrue(IPhoneTVPairing.paired(ctx))
        assertNotEquals(legacy, key)
        assertEquals(mac(key, "PONG\t$id\ttest-nonce"),
            IPhoneTVPairing.pongSignature(ctx, id, "test-nonce"))
        assertTrue(IPhoneTVPairing.unpair(ctx, id))
        IPhoneTVPairing.initialize(ctx)
        assertFalse(IPhoneTVPairing.paired(ctx))
        assertNull(IPhoneTVPairing.pongSignature(ctx, id, "test-nonce"))
    }

    @Test fun tamperedCiphertextCannotFallBack() {
        val key = requireNotNull(pair(IPhoneTVPairing.startCode(), id))
        assertTrue(oldPrefs.edit().putString("phone_id", id).putString("token", key).commit())
        assertTrue(prefs.edit().putString(tokenSlot(id), "corrupted").commit())
        assertFalse(IPhoneTVPairing.paired(ctx))
        assertNull(IPhoneTVPairing.pongSignature(ctx, id, "test-nonce"))
    }

    @Test fun twoPhonesKeepIndependentKeysReplayAndRevocation() {
        val second = "audit-test-android"
        val firstPin = IPhoneTVPairing.startCode()
        val firstKey = requireNotNull(pair(firstPin, id, "iPhone"))
        val secondPin = IPhoneTVPairing.startCode()
        val secondKey = requireNotNull(pair(secondPin, second, "Android"))
        assertNotEquals(firstKey, secondKey)
        assertEquals(setOf(id, second), IPhoneTVPairing.phones(ctx).map { it.id }.toSet())
        val now = System.currentTimeMillis().toString()
        fun verify(phone: String, key: String, n: String): Boolean {
            val body = "TEXT\t$phone\tpayload"
            return IPhoneTVPairing.verifyFresh(ctx, phone, body, now, n,
                mac(key, "$body\t$now\t$n"), "PCT1")
        }
        assertTrue(verify(id, firstKey, "100"))
        assertTrue(verify(second, secondKey, "100"))
        assertFalse(verify(id, firstKey, "100"))
        assertTrue(IPhoneTVPairing.claimGameData(id))
        assertFalse(IPhoneTVPairing.claimGameData(second))
        assertFalse(IPhoneTVPairing.permitsStyle(second))
        assertTrue(IPhoneTVPairing.unpair(ctx, id))
        assertFalse(verify(id, firstKey, "101"))
        assertTrue(verify(second, secondKey, "101"))
        assertTrue(IPhoneTVPairing.claimGameData(second))
        assertEquals(listOf(second), IPhoneTVPairing.phones(ctx).map { it.id })
        assertFalse(prefs.contains(tokenSlot(id)))
        assertTrue(prefs.contains(tokenSlot(second)))
        // Rotating just this phone must not invalidate any other record.
        val replacement = requireNotNull(pair(
            IPhoneTVPairing.startCode(), second, "Android"))
        assertNotEquals(secondKey, replacement)
        assertFalse(verify(second, secondKey, "102"))
        assertTrue(verify(second, replacement, "1"))
    }

    @Test fun emptyPacketsAndReadinessDoNotClaimSource() {
        val second = "audit-test-android"
        val firstKey = requireNotNull(pair(IPhoneTVPairing.startCode(), id))
        val secondKey = requireNotNull(pair(IPhoneTVPairing.startCode(), second))
        val now = System.currentTimeMillis().toString()
        fun authenticate(phone: String, key: String) {
            val body = "TEXT\t$phone\tpayload"
            assertTrue(IPhoneTVPairing.verifyFresh(ctx, phone, body, now, "1",
                mac(key, "$body\t$now\t1"), "PCT1"))
        }
        authenticate(id, firstKey)
        authenticate(second, secondKey)
        fun extends(packet: String) = IPhoneTVPairing.extendsSourceLease(packet.split('\t'))
        assertFalse(extends("PCT1\t1\t0\t\t"))
        assertFalse(extends("PCV1\t1\t0\t0\t0\t1\t1\t-1\t"))
        assertFalse(extends("PCO1\t0\t0\t0\t1\t1"))
        assertFalse(extends("PCQ1\tquery"))
        assertTrue(extends("PCT1\t2\t6000\tHello\t"))
        assertTrue(extends("PCV1\t2\t1\t0\t0\t1\t1\t-1\t"))
        assertTrue(extends("PCO1\t1\t0\t0\t1\t1"))
        assertTrue(IPhoneTVPairing.claimGameData(id, false))
        assertFalse(IPhoneTVPairing.hasActiveSource())
        assertTrue(IPhoneTVPairing.claimGameData(second))
        assertFalse(IPhoneTVPairing.claimGameData(id, false))
        assertTrue(IPhoneTVPairing.claimGameData(second, false))
        assertFalse(IPhoneTVPairing.permitsStoryReadiness(id))
        assertTrue(IPhoneTVPairing.permitsStoryReadiness(second))
        android.os.SystemClock.sleep(5100)
        val revision = IPhoneTVPairing.overlayRevision()
        assertTrue(IPhoneTVPairing.permitsStoryReadiness(id))
        assertFalse(IPhoneTVPairing.hasActiveSource())
        assertEquals(revision, IPhoneTVPairing.overlayRevision())
        assertFalse(IPhoneTVPairing.claimGameData(id, false))
        assertTrue(IPhoneTVPairing.claimGameData(id, true))
        assertFalse(IPhoneTVPairing.permitsStoryReadiness(second))
    }

    @Test fun encryptedPayloadRejectsReplayTamperAndRevocation() {
        val key = requireNotNull(pair(IPhoneTVPairing.startCode(), id))
        val now = System.currentTimeMillis().toString()
        val original = "PCT1\t1\t1800\tHello"
        val encoded = GameLingoWireCrypto.seal(key, id, original.toByteArray(Charsets.UTF_8))
        fun signature(payload: String, sequence: String) = mac(key, "TEXT2\t$id\t$payload\t$now\t$sequence")
        fun open(payload: String, sequence: String, sig: String = signature(payload, sequence)) =
            IPhoneTVPairing.openFreshText(ctx, id, payload, now, sequence, sig)
        assertNull(open(encoded, "1", "00".repeat(32)))
        assertEquals(original, open(encoded, "1"))
        assertNull(open(encoded, "1"))
        val tampered = java.util.Base64.getDecoder().decode(encoded)
        tampered[tampered.lastIndex] = (tampered.last().toInt() xor 1).toByte()
        assertNull(open(java.util.Base64.getEncoder().encodeToString(tampered), "2"))
        val next = GameLingoWireCrypto.seal(key, id, original.toByteArray(Charsets.UTF_8))
        assertEquals(original, open(next, "2"))
        assertTrue(IPhoneTVPairing.unpair(ctx, id))
        assertNull(open(next, "3"))
    }

    @Test fun pairRetryAndClearUseEncryptedStorage() {
        val pin = IPhoneTVPairing.startCode()
        assertEquals(32, pin.length)
        val nonce = java.util.UUID.randomUUID().toString()
        val context = "$id\tiPhone\t$nonce"
        val token = mac(pin, "KEY2\t$context")
        val proof = mac(pin, "PAIR2\t$context")
        val expected = mac(token, "OK2\t$context")
        assertNull(IPhoneTVPairing.confirmProof(ctx, id, "iPhone", nonce, "00".repeat(32), "192.168.1.2"))
        assertEquals(expected, IPhoneTVPairing.confirmProof(ctx, id, "iPhone", nonce, proof, "192.168.1.2"))
        assertFalse(prefs.contains("token"))
        assertNotEquals(token, prefs.getString(tokenSlot(id), null))
        assertEquals(expected, IPhoneTVPairing.confirmProof(ctx, id, "iPhone", nonce, proof, "192.168.1.2"))
        assertNull(IPhoneTVPairing.confirmProof(ctx, id, "Android", nonce, proof, "192.168.1.2"))
        assertNull(IPhoneTVPairing.confirmProof(ctx, id, "iPhone", nonce, proof, "192.168.1.3"))
        assertNull(IPhoneTVPairing.activeCode())
        IPhoneTVPairing.clear(ctx)
        assertFalse(IPhoneTVPairing.paired(ctx))
        assertFalse(prefs.contains(tokenSlot(id)))
        assertNull(IPhoneTVPairing.pongSignature(ctx, id, "test-nonce"))
        assertNull(IPhoneTVPairing.confirmProof(ctx, id, "iPhone", nonce, proof, "192.168.1.2"))
    }

}
