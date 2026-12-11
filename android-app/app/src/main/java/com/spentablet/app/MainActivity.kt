package com.spentablet.app

import android.annotation.SuppressLint
import android.os.Bundle
import android.view.MotionEvent
import android.view.View
import android.widget.Button
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import kotlin.math.max

class MainActivity : AppCompatActivity() {

    private lateinit var statusText: TextView
    private lateinit var infoText: TextView
    private lateinit var connectButton: Button
    private lateinit var portInput: EditText
    private lateinit var inputArea: FrameLayout
    private lateinit var topPanel: LinearLayout
    private lateinit var panelToggle: TextView
    private lateinit var inputHint: TextView

    @Volatile private var client: PenClient? = null
    @Volatile private var seq: Int = 0
    @Volatile private var panelCollapsed: Boolean = false
    private val prefs by lazy { getSharedPreferences("spentablet", MODE_PRIVATE) }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)

        statusText = findViewById(R.id.statusText)
        infoText = findViewById(R.id.infoText)
        connectButton = findViewById(R.id.connectButton)
        portInput = findViewById(R.id.portInput)
        inputArea = findViewById(R.id.inputArea)
        topPanel = findViewById(R.id.topPanel)
        panelToggle = findViewById(R.id.panelToggle)
        inputHint = findViewById(R.id.inputHint)

        val savedPort = prefs.getInt("port", Protocol.DEFAULT_PORT)
        portInput.setText(savedPort.toString())

        panelToggle.setOnClickListener {
            panelCollapsed = !panelCollapsed
            applyPanelState(isConnected())
        }

        connectButton.setOnClickListener {
            val c = client
            if (c == null || !c.isRunning()) {
                startClient()
            } else {
                stopClient()
            }
        }

        applyPanelState(false)
        setupInput()
    }

    private fun startClient() {
        stopClient()
        val port = resolvePort()
        prefs.edit().putInt("port", port).apply()
        val c = PenClient(
            host = "127.0.0.1",
            port = port
        ) { state -> runOnUiThread { onStateChanged(state) } }
        client = c
        c.start()
        connectButton.text = "Disconnect"
        statusText.text = "Connecting to 127.0.0.1:$port ..."
        infoText.text = "Conectando..."
        applyPanelState(false)
    }

    private fun resolvePort(): Int {
        val raw = portInput.text?.toString()?.trim().orEmpty()
        val parsed = raw.toIntOrNull()
        val port = when {
            parsed == null -> Protocol.DEFAULT_PORT
            parsed < 1024 -> 1024
            parsed > 65535 -> 65535
            else -> parsed
        }
        if (raw != port.toString()) portInput.setText(port.toString())
        return port
    }

    private fun stopClient() {
        client?.stop()
        client = null
        connectButton.text = "Connect"
        statusText.text = "Disconnected"
        infoText.text = "USB mode: run 'adb reverse tcp:PORT tcp:PORT' on PC, set same port, then tap Connect."
        panelCollapsed = false
        applyPanelState(false)
    }

    private fun onStateChanged(state: String) {
        statusText.text = state
        val running = client?.isRunning() == true
        connectButton.text = if (running) "Disconnect" else "Connect"
        val connected = state.startsWith("Connected")
        if (connected) {
            panelCollapsed = true
            infoText.text = "Conectado. Usá el S Pen en toda el área."
        } else if (!running && !state.startsWith("Connecting")) {
            panelCollapsed = false
        }
        applyPanelState(connected)
    }

    private fun isConnected(): Boolean = (statusText.text?.toString() ?: "").startsWith("Connected")

    private fun applyPanelState(connected: Boolean) {
        topPanel.visibility = if (panelCollapsed) View.GONE else View.VISIBLE
        panelToggle.text = if (panelCollapsed) "Mostrar panel" else "Ocultar panel"
        panelToggle.alpha = if (panelCollapsed) 0.65f else 0.9f
        inputHint.visibility = if (connected || panelCollapsed) View.GONE else View.VISIBLE
    }

    @SuppressLint("ClickableViewAccessibility")
    private fun setupInput() {
        inputArea.setOnTouchListener { v, event ->
            handleMotionEvent(v, event)
            true
        }
        inputArea.setOnHoverListener { v, event ->
            handleMotionEvent(v, event)
            true
        }
    }

    private fun handleMotionEvent(v: View, event: MotionEvent): Boolean {
        val tool = event.getToolType(0)
        val isStylus = tool == MotionEvent.TOOL_TYPE_STYLUS || tool == MotionEvent.TOOL_TYPE_ERASER
        if (!isStylus) {
            // Ignore finger touches/palm for MVP.
            return false
        }

        val action = event.actionMasked
        val type = when (action) {
            MotionEvent.ACTION_DOWN -> Protocol.TYPE_DOWN
            MotionEvent.ACTION_MOVE -> Protocol.TYPE_MOVE
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> Protocol.TYPE_UP
            MotionEvent.ACTION_HOVER_ENTER, MotionEvent.ACTION_HOVER_MOVE -> Protocol.TYPE_HOVER
            MotionEvent.ACTION_HOVER_EXIT -> Protocol.TYPE_OUT_OF_RANGE
            MotionEvent.ACTION_BUTTON_PRESS, MotionEvent.ACTION_BUTTON_RELEASE -> Protocol.TYPE_BUTTON
            else -> when (action) {
                7 -> Protocol.TYPE_HOVER_MOVE_FALLBACK() // ACTION_HOVER_MOVE on some APIs
                9 -> Protocol.TYPE_HOVER
                10 -> Protocol.TYPE_OUT_OF_RANGE
                else -> Protocol.TYPE_MOVE
            }
        }

        val w = max(1, v.width)
        val h = max(1, v.height)
        val x = (event.x / w.toFloat()).coerceIn(0f, 1f)
        val y = (event.y / h.toFloat()).coerceIn(0f, 1f)
        val pressure = event.getPressure(0).coerceIn(0f, 1f)

        // Tilt: derive from AXIS_TILT + AXIS_ORIENTATION when available.
        val tiltRad = runCatching { event.getAxisValue(MotionEvent.AXIS_TILT) }.getOrDefault(0f)
        val orientRad = runCatching { event.getAxisValue(MotionEvent.AXIS_ORIENTATION) }.getOrDefault(0f)
        val tiltDeg = tiltRad * (180f / Math.PI.toFloat())
        val tiltX = tiltDeg * kotlin.math.sin(orientRad)
        val tiltY = -tiltDeg * kotlin.math.cos(orientRad)

        var flags = 0
        val inContact = action == MotionEvent.ACTION_DOWN || action == MotionEvent.ACTION_MOVE || (action == MotionEvent.ACTION_BUTTON_PRESS && event.buttonState != 0)
        val inRange = action != MotionEvent.ACTION_HOVER_EXIT && action != MotionEvent.ACTION_CANCEL
        if (inContact) flags = flags or Protocol.FLAG_IN_CONTACT
        if (inRange) flags = flags or Protocol.FLAG_IN_RANGE
        if ((event.buttonState and MotionEvent.BUTTON_STYLUS_PRIMARY) != 0) flags = flags or Protocol.FLAG_BARREL
        if (tool == MotionEvent.TOOL_TYPE_ERASER || (event.buttonState and MotionEvent.BUTTON_STYLUS_SECONDARY) != 0) flags = flags or Protocol.FLAG_ERASER

        val packetType = when (action) {
            MotionEvent.ACTION_DOWN -> Protocol.TYPE_DOWN
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> Protocol.TYPE_UP
            MotionEvent.ACTION_HOVER_ENTER, MotionEvent.ACTION_HOVER_MOVE -> Protocol.TYPE_HOVER
            MotionEvent.ACTION_HOVER_EXIT -> Protocol.TYPE_OUT_OF_RANGE
            MotionEvent.ACTION_MOVE -> if (inContact) Protocol.TYPE_MOVE else Protocol.TYPE_HOVER
            MotionEvent.ACTION_BUTTON_PRESS, MotionEvent.ACTION_BUTTON_RELEASE -> Protocol.TYPE_BUTTON
            else -> if (inContact) Protocol.TYPE_MOVE else Protocol.TYPE_HOVER
        }

        val s = seq and 0xFFFF
        seq = (seq + 1) and 0xFFFF
        val pkt = Protocol.buildEvent(
            type = packetType,
            flags = flags,
            seq = s,
            timestampMs = event.eventTime,
            xNorm = x,
            yNorm = y,
            pressure = if (inContact) pressure else 0f,
            tiltX = tiltX,
            tiltY = tiltY
        )

        client?.send(pkt)
        infoText.text = "type=$packetType x=${"%.3f".format(x)} y=${"%.3f".format(y)} p=${"%.2f".format(pressure)} contact=$inContact hover=${!inContact && inRange} btn=${(flags and Protocol.FLAG_BARREL)!=0} eraser=${(flags and Protocol.FLAG_ERASER)!=0}"
        return true
    }

    override fun onDestroy() {
        stopClient()
        super.onDestroy()
    }
}

// Small helper to keep code readable for hover constants on older compile setups.
private fun Protocol.TYPE_HOVER_MOVE_FALLBACK(): Byte = Protocol.TYPE_HOVER
