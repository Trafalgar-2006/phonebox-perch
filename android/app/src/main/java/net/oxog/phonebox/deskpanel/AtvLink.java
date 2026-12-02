package net.oxog.phonebox.deskpanel;

import java.io.*;
import java.math.BigInteger;
import java.net.InetSocketAddress;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.security.cert.X509Certificate;
import java.security.interfaces.RSAPublicKey;
import java.util.Arrays;
import java.util.HashMap;
import java.util.Map;
import javax.net.ssl.*;

// Copied from the owner's Flywell Remote (Clean_repair_tv/remote); keep the two in step.
/**
 * Android TV Remote protocol v2: the protocol Google's own TV remote apps use, served on the TV by
 * "Android TV Remote Service" (ports 6467 pairing, 6466 control). Message layouts follow polo.proto
 * and remotemessage.proto from the open-source androidtvremote2 project. Plain Java, no Android
 * classes, so the protocol can be unit-tested on a PC.
 */
public final class AtvLink {
    public static final int PAIR_PORT = 6467, REMOTE_PORT = 6466;
    static final int SHORT = 3;                         // RemoteDirection.SHORT: a single press
    static final int FEATURES = 1 | 2 | 32 | 64 | 512;  // ping, key, power, volume, app link
    static final int HEX = 3, INPUT_ROLE = 1, OK = 200;

    public interface Listener { void onReady(); void onClosed(Exception why); }

    final String host; final KeyManager[] keys; final RSAPublicKey clientKey;
    SSLSocket pairSock, sock; OutputStream out; volatile boolean ready;

    public AtvLink(String host, KeyManager[] keys, RSAPublicKey clientKey) { this.host = host; this.keys = keys; this.clientKey = clientKey; }

    // ---------- pairing (port 6467) ----------
    /** Asks the TV to pair. When this returns, the TV is showing a 6-character code. */
    public void startPairing(String clientName) throws Exception {
        pairSock = open(PAIR_PORT, 60000);
        send(pairSock, outer(field(10, cat(str(1, "atvremote"), str(2, clientName)))));
        expect(pairSock, 11);
        byte[] enc = cat(num(1, HEX), num(2, 6));
        send(pairSock, outer(field(20, cat(field(1, enc), num(3, INPUT_ROLE)))));
        expect(pairSock, 20);
        send(pairSock, outer(field(30, cat(field(1, enc), num(2, INPUT_ROLE)))));
        expect(pairSock, 31);
    }

    /** Sends the code shown on the TV. Returns the TV certificate's SHA-256, to pin on later connections. */
    public byte[] finishPairing(String code) throws Exception {
        code = code.trim().toUpperCase();
        if (!code.matches("[0-9A-F]{6}")) throw new IOException("The code is 6 characters: 0-9 and A-F");
        X509Certificate tv = (X509Certificate) pairSock.getSession().getPeerCertificates()[0];
        RSAPublicKey tk = (RSAPublicKey) tv.getPublicKey();
        MessageDigest d = MessageDigest.getInstance("SHA-256");
        d.update(mag(clientKey.getModulus())); d.update(mag(clientKey.getPublicExponent()));
        d.update(mag(tk.getModulus())); d.update(mag(tk.getPublicExponent()));
        d.update(unhex(code.substring(2)));
        byte[] secret = d.digest();
        if ((secret[0] & 0xFF) != Integer.parseInt(code.substring(0, 2), 16)) throw new IOException("That code doesn't match. Check it and try again.");
        send(pairSock, outer(field(40, bytes(1, secret))));
        expect(pairSock, 41);
        close(pairSock); pairSock = null;
        return sha256(tv.getEncoded());
    }

    public void cancelPairing() { close(pairSock); pairSock = null; }

    // ---------- remote control (port 6466) ----------
    /** Connects and answers the TV's setup messages on a background thread. pin = TV cert hash from pairing. */
    public void connect(final byte[] pin, final Listener l) throws Exception {
        sock = open(REMOTE_PORT, 0);
        X509Certificate tv = (X509Certificate) sock.getSession().getPeerCertificates()[0];
        if (pin != null && !Arrays.equals(pin, sha256(tv.getEncoded()))) { close(sock); throw new IOException("This TV's identity changed. Pair again."); }
        out = sock.getOutputStream();
        final InputStream in = sock.getInputStream();
        Thread t = new Thread(() -> {
            try {
                while (true) {
                    Map<Integer, Object> m = parse(read(in));
                    if (m.containsKey(1)) {        // remote_configure: tell the TV what we support
                        byte[] info = cat(num(3, 1), str(4, "1"), str(5, "atvremote"), str(6, "1.0.0"));
                        sendMsg(field(1, cat(num(1, FEATURES), field(2, info))));
                    } else if (m.containsKey(2)) { // remote_set_active
                        sendMsg(field(2, num(1, FEATURES)));
                    } else if (m.containsKey(8)) { // ping: echo val1 back
                        Object v = parse((byte[]) m.get(8)).get(1);
                        sendMsg(field(9, num(1, v == null ? 0 : ((Long) v).intValue())));
                    } else if (m.containsKey(40)) {// remote_start: ready for keys
                        if (!ready) { ready = true; l.onReady(); }
                    }
                }
            } catch (Exception e) { ready = false; l.onClosed(e); }
        }, "atv-link");
        t.setDaemon(true); t.start();
    }

    /** Sends one key press. Key numbers are Android KeyEvent codes (this protocol uses the same numbers). */
    public void key(int keyCode) throws IOException { sendMsg(field(10, cat(num(1, keyCode), num(2, SHORT)))); }
    /** Launches an app on the TV by its deep-link, e.g. market or an app's own scheme. */
    public void launch(String appLink) throws IOException { sendMsg(field(90, str(1, appLink))); }
    public boolean isReady() { return ready; }
    public void close() { ready = false; close(sock); sock = null; cancelPairing(); }

    // ---------- TLS ----------
    SSLSocket open(int port, int readTimeout) throws Exception {
        // The TV uses a self-signed certificate. We verify it through the pairing code (the secret hash
        // includes the TV's key) and pin it afterwards, rather than trusting a certificate authority.
        TrustManager[] any = {new X509TrustManager() {
            public void checkClientTrusted(X509Certificate[] c, String a) { }
            public void checkServerTrusted(X509Certificate[] c, String a) { }
            public X509Certificate[] getAcceptedIssuers() { return new X509Certificate[0]; }
        }};
        SSLContext ctx = SSLContext.getInstance("TLS"); ctx.init(keys, any, new SecureRandom());
        SSLSocket s = (SSLSocket) ctx.getSocketFactory().createSocket();
        s.connect(new InetSocketAddress(host, port), 5000); s.setSoTimeout(readTimeout); s.startHandshake();
        return s;
    }
    static void close(SSLSocket s) { try { if (s != null) s.close(); } catch (IOException ignored) { } }

    // ---------- framing: varint length + protobuf message ----------
    synchronized void sendMsg(byte[] m) throws IOException { if (out == null) throw new IOException("Not connected"); writeFrame(out, m); }
    static void send(SSLSocket s, byte[] m) throws IOException { writeFrame(s.getOutputStream(), m); }
    static void writeFrame(OutputStream o, byte[] m) throws IOException { o.write(varint(m.length)); o.write(m); o.flush(); }

    static byte[] read(InputStream in) throws IOException {
        int len = 0, shift = 0, b;
        do { b = in.read(); if (b < 0) throw new EOFException("TV closed the connection"); len |= (b & 0x7F) << shift; shift += 7; } while ((b & 0x80) != 0);
        if (len < 0 || len > 1 << 20) throw new IOException("Bad message length " + len);
        byte[] m = new byte[len]; int got = 0;
        while (got < len) { int n = in.read(m, got, len - got); if (n < 0) throw new EOFException("TV closed the connection"); got += n; }
        return m;
    }

    void expect(SSLSocket s, int wantField) throws IOException {
        Map<Integer, Object> m = parse(read(s.getInputStream()));
        Object st = m.get(2);
        if (st != null && ((Long) st).intValue() != OK) throw new IOException(((Long) st) == 402 ? "That code doesn't match. Try again." : "TV answered with status " + st);
        if (!m.containsKey(wantField)) throw new IOException("Unexpected reply from TV (wanted field " + wantField + ", got " + m.keySet() + ")");
    }

    static byte[] outer(byte[] body) { return cat(num(1, 2), num(2, OK), body); }

    // ---------- minimal protobuf writer / reader (only what this protocol uses) ----------
    static byte[] varint(long v) { ByteArrayOutputStream o = new ByteArrayOutputStream(); while ((v & ~0x7FL) != 0) { o.write((int) ((v & 0x7F) | 0x80)); v >>>= 7; } o.write((int) v); return o.toByteArray(); }
    static byte[] num(int f, long v) { return cat(varint(f << 3), varint(v)); }
    static byte[] bytes(int f, byte[] b) { return cat(varint((f << 3) | 2), varint(b.length), b); }
    static byte[] field(int f, byte[] msg) { return bytes(f, msg); }
    static byte[] str(int f, String s) { return bytes(f, s.getBytes(StandardCharsets.UTF_8)); }
    static byte[] cat(byte[]... parts) { ByteArrayOutputStream o = new ByteArrayOutputStream(); for (byte[] p : parts) o.write(p, 0, p.length); return o.toByteArray(); }

    /** Top-level fields of one message: varints become Long, length-delimited become byte[]. */
    static Map<Integer, Object> parse(byte[] b) throws IOException {
        Map<Integer, Object> m = new HashMap<>(); int[] p = {0};
        while (p[0] < b.length) {
            long key = readVar(b, p); int f = (int) (key >>> 3), wt = (int) (key & 7);
            if (wt == 0) m.put(f, readVar(b, p));
            else if (wt == 2) { int n = (int) readVar(b, p); if (n < 0 || p[0] + n > b.length) throw new IOException("Bad field"); m.put(f, Arrays.copyOfRange(b, p[0], p[0] + n)); p[0] += n; }
            else if (wt == 5) p[0] += 4; else if (wt == 1) p[0] += 8; else throw new IOException("Unknown wire type " + wt);
        }
        return m;
    }
    static long readVar(byte[] b, int[] p) throws IOException {
        long v = 0; int shift = 0;
        while (true) { if (p[0] >= b.length || shift > 63) throw new IOException("Bad varint"); int x = b[p[0]++] & 0xFF; v |= (long) (x & 0x7F) << shift; if ((x & 0x80) == 0) return v; shift += 7; }
    }

    // ---------- helpers ----------
    /** Big-endian bytes without the sign byte Java prepends (matches Python int.to_bytes in the reference). */
    static byte[] mag(BigInteger v) { byte[] b = v.toByteArray(); return b.length > 1 && b[0] == 0 ? Arrays.copyOfRange(b, 1, b.length) : b; }
    static byte[] unhex(String s) { byte[] b = new byte[s.length() / 2]; for (int i = 0; i < b.length; i++) b[i] = (byte) Integer.parseInt(s.substring(2 * i, 2 * i + 2), 16); return b; }
    static byte[] sha256(byte[] b) throws Exception { return MessageDigest.getInstance("SHA-256").digest(b); }

    // ---------- self-test (run on a PC: java net.oxog.phonebox.deskpanel.AtvLink) ----------
    public static void main(String[] a) throws Exception {
        // protobuf round-trips
        byte[] enc = cat(num(1, HEX), num(2, 6));
        Map<Integer, Object> m = parse(enc);
        if (((Long) m.get(1)) != HEX || ((Long) m.get(2)) != 6) throw new AssertionError("num");
        Map<Integer, Object> o = parse(outer(field(10, str(2, "Pixel"))));
        if (((Long) o.get(1)) != 2 || ((Long) o.get(2)) != OK || !(o.get(10) instanceof byte[])) throw new AssertionError("outer");
        // varint boundary
        for (long v : new long[]{0, 1, 127, 128, 300, 16384, 1L << 35}) {
            int[] p = {0}; if (readVar(varint(v), p) != v) throw new AssertionError("varint " + v);
        }
        // mag strips the sign byte
        if (mag(new BigInteger("255")).length != 1 || (mag(new BigInteger("255"))[0] & 0xFF) != 255) throw new AssertionError("mag");
        // key message shape: field 10 = { 1: keyCode, 2: SHORT }
        Map<Integer, Object> k = parse(field(10, cat(num(1, 19), num(2, SHORT))));
        Map<Integer, Object> inner = parse((byte[]) k.get(10));
        if (((Long) inner.get(1)) != 19 || ((Long) inner.get(2)) != SHORT) throw new AssertionError("key");
        System.out.println("AtvLink self-test OK");
    }
}
