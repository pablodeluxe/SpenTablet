package com.spentablet.app

import android.util.Log
import java.io.BufferedOutputStream
import java.io.OutputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicBoolean

class PenClient(
    private val host: String = "127.0.0.1",
    private val port: Int = Protocol.DEFAULT_PORT,
    private val onState: (String) -> Unit
) {
    private val queue = LinkedBlockingQueue<ByteArray>(2048)
    private val running = AtomicBoolean(false)
    private var thread: Thread? = null
    @Volatile private var socket: Socket? = null

    fun start() {
        if (running.get()) return
        running.set(true)
        thread = Thread({ runLoop() }, "PenClient").also { it.start() }
    }

    fun stop() {
        running.set(false)
        try { socket?.close() } catch (_: Throwable) {}
        thread?.interrupt()
        thread = null
        queue.clear()
        onState("Disconnected")
    }

    fun isRunning(): Boolean = running.get()

    fun send(bytes: ByteArray) {
        if (!running.get()) return
        if (!queue.offer(bytes)) {
            // Drop oldest to keep latency low.
            queue.poll()
            queue.offer(bytes)
        }
    }

    private fun runLoop() {
        try {
            onState("Connecting to $host:$port ...")
            val s = Socket()
            s.tcpNoDelay = true
            s.keepAlive = true
            s.connect(InetSocketAddress(host, port), 3000)
            socket = s
            s.getOutputStream().use { raw ->
                val out = BufferedOutputStream(raw, 8192)
                out.write(Protocol.buildHello(0, 0))
                out.flush()
                onState("Connected to $host:$port")
                while (running.get() && !Thread.currentThread().isInterrupted) {
                    val packet = queue.poll(200, TimeUnit.MILLISECONDS) ?: continue
                    out.write(packet)
                    // Drain a few more packets to batch writes.
                    var drained = 0
                    while (drained < 64) {
                        val next = queue.poll() ?: break
                        out.write(next)
                        drained++
                    }
                    out.flush()
                }
            }
        } catch (e: Exception) {
            Log.w("PenClient", "connection ended", e)
            onState("Disconnected: ${e.message ?: e.javaClass.simpleName}")
        } finally {
            try { socket?.close() } catch (_: Throwable) {}
            socket = null
            running.set(false)
        }
    }
}
