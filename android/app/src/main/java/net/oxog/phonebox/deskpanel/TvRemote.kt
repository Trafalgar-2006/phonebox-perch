package net.oxog.phonebox.deskpanel

import android.content.Context
import android.os.Build
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import org.json.JSONObject
import java.io.IOException
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.cert.X509Certificate
import java.security.interfaces.RSAPublicKey
import java.util.Calendar
import java.util.concurrent.CountDownLatch
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit
import javax.net.ssl.KeyManager
import javax.net.ssl.KeyManagerFactory
import javax.security.auth.x500.X500Principal

/**
 * The Flywell TV remote inside Perch: the tablet talks to the TV itself over Wi-Fi with the Android TV Remote protocol
 * ([AtvLink], the same code as the owner's Flywell Remote app). Pair once with the code the TV shows; after that every
 * key reconnects on its own. Results go to the page as small JSON events through [tell].
 */
class TvRemote(ctx: Context, private val tell: (String) -> Unit) {
    private val prefs = ctx.getSharedPreferences("tv", Context.MODE_PRIVATE)
    private val worker = Executors.newSingleThreadExecutor() // one TV conversation at a time, in order
    @Volatile private var link: AtvLink? = null
    private var pairing: AtvLink? = null

    private var host: String
        get() = prefs.getString("host", "192.168.1.4") ?: "192.168.1.4"
        set(v) { prefs.edit().putString("host", v).apply() }

    private fun pin(): ByteArray? = prefs.getString("pin_$host", null)
        ?.let { s -> ByteArray(s.length / 2) { s.substring(2 * it, 2 * it + 2).toInt(16).toByte() } }

    fun status(): String = state().toString()
    private fun state() = JSONObject().put("host", host).put("paired", pin() != null).put("ready", link?.isReady == true)
    private fun event(type: String, message: String? = null) = tell(state().put("type", type).put("message", message ?: "").toString())

    /** The tablet's own key for the TV, kept in the Android keystore (made once). */
    private fun keys(): Pair<Array<KeyManager>, RSAPublicKey> {
        if (Build.VERSION.SDK_INT < 23) throw IOException("The TV remote needs Android 6 or newer")
        val ks = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        if (!ks.containsAlias(KEY_ALIAS)) {
            val now = Calendar.getInstance(); val end = Calendar.getInstance().apply { add(Calendar.YEAR, 30) }
            KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_RSA, "AndroidKeyStore").apply {
                initialize(KeyGenParameterSpec.Builder(KEY_ALIAS, KeyProperties.PURPOSE_SIGN or KeyProperties.PURPOSE_VERIFY)
                    // TLS 1.3 signs with RSA-PSS: a key without it fails the handshake (keystore INCOMPATIBLE_PADDING_MODE)
                    .setDigests(KeyProperties.DIGEST_NONE, KeyProperties.DIGEST_SHA1, KeyProperties.DIGEST_SHA256,
                        KeyProperties.DIGEST_SHA384, KeyProperties.DIGEST_SHA512)
                    .setSignaturePaddings(KeyProperties.SIGNATURE_PADDING_RSA_PSS, KeyProperties.SIGNATURE_PADDING_RSA_PKCS1)
                    .setKeySize(2048)
                    .setCertificateSubject(X500Principal("CN=atvremote/Perch"))
                    .setCertificateNotBefore(now.time).setCertificateNotAfter(end.time)
                    .build())
                generateKeyPair()
            }
        }
        val kmf = KeyManagerFactory.getInstance("X509").apply { init(ks, null) }
        return kmf.keyManagers to ((ks.getCertificate(KEY_ALIAS) as X509Certificate).publicKey as RSAPublicKey)
    }

    /** Asks the TV at [newHost] to show a pairing code; the page then gets a "code" event (or "error"). */
    fun startPairing(newHost: String) = worker.execute {
        try {
            host = newHost
            link?.close(); link = null
            pairing?.cancelPairing()
            val (k, p) = keys()
            pairing = AtvLink(host, k, p).also { it.startPairing("Perch (${Build.MODEL})") }
            event("code")
        } catch (e: Exception) { event("error", "Couldn't reach the TV at $newHost: ${e.message}") }
    }

    /** Sends the code the TV shows; on success the TV is remembered and the remote connects. */
    fun finishPairing(code: String) = worker.execute {
        try {
            val p = pairing ?: throw IOException("Tap Pair first")
            val certHash = p.finishPairing(code)
            pairing = null
            prefs.edit().putString("pin_$host", certHash.joinToString("") { "%02x".format(it) }).apply()
            ensureReady()
        } catch (e: Exception) { event("error", e.message) }
    }

    fun forget() = worker.execute { link?.close(); link = null; prefs.edit().remove("pin_$host").apply(); event("forgot") }

    /** One key press (Android KeyEvent codes); connects first when needed. */
    fun key(code: Int) = worker.execute {
        try { ensureReady(); link?.key(code) }
        catch (e: Exception) { link?.close(); link = null; event("error", e.message) }
    }

    private fun ensureReady() {
        if (link?.isReady == true) return
        val pin = pin() ?: throw IOException("Pair with the TV first")
        link?.close()
        val (k, p) = keys()
        val l = AtvLink(host, k, p)
        val started = CountDownLatch(1)
        l.connect(pin, object : AtvLink.Listener {
            override fun onReady() { started.countDown(); event("ready") }
            override fun onClosed(why: Exception?) { if (link === l) { link = null; event("closed") } }
        })
        if (!started.await(6, TimeUnit.SECONDS)) { l.close(); throw IOException("The TV did not answer (is it on, and on this Wi-Fi?)") }
        link = l
    }

    companion object { private const val KEY_ALIAS = "perch_tv_key_v2" }
}
