package net.oxog.phonebox.deskpanel

import android.content.Context
import org.json.JSONObject
import java.io.OutputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.util.concurrent.Executors

/**
 * The Flywell TV remote inside Perch, the same way the owner's Flywell Remote app works: a small listener on the TV
 * (port 48621, see Clean_repair_tv/README.md) takes the line "FLYWELL-TV", then one "key <Android KeyEvent code>"
 * line per button press. No pairing, just the TV's IP. Results reach the page as small JSON events through [tell].
 */
class TvRemote(ctx: Context, private val tell: (String) -> Unit) {
    private val prefs = ctx.getSharedPreferences("tv", Context.MODE_PRIVATE)
    private val worker = Executors.newSingleThreadExecutor() // one TV conversation at a time, in order
    private var sock: Socket? = null
    private var out: OutputStream? = null

    private var host: String
        get() = prefs.getString("host", "192.168.1.4") ?: "192.168.1.4"
        set(v) { prefs.edit().putString("host", v).apply() }

    fun status(): String = state().toString()
    private fun state() = JSONObject().put("host", host).put("ready", out != null)
    private fun event(type: String, message: String? = null) = tell(state().put("type", type).put("message", message ?: "").toString())

    /** A new TV address: drop the old connection and try the new one at once. */
    fun useHost(newHost: String) = worker.execute { close(); host = newHost; open() }

    /** One key press; a dropped connection is opened again once and the key sent then. */
    fun key(code: Int) = worker.execute {
        val line = "key $code\n".toByteArray()
        try {
            (out ?: open())?.run { write(line); flush() }
        } catch (_: Exception) {
            close()
            try { open()?.run { write(line); flush() } } catch (_: Exception) { close(); event("error", "Lost the TV. Is it on and on this Wi-Fi?") }
        }
    }

    private fun open(): OutputStream? = try {
        val s = Socket().apply { connect(InetSocketAddress(host, PORT), 4000); tcpNoDelay = true }
        val o = s.getOutputStream().apply { write("$TOKEN\n".toByteArray()); flush() }
        sock = s; out = o
        event("ready")
        o
    } catch (e: Exception) {
        close()
        event("error", "Can't reach the TV at $host. Is it on and on this Wi-Fi?")
        null
    }

    private fun close() { try { sock?.close() } catch (_: Exception) { }; sock = null; out = null }

    companion object { private const val PORT = 48621; private const val TOKEN = "FLYWELL-TV" }
}
