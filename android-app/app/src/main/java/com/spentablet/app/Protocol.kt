package com.spentablet.app

import java.nio.ByteBuffer
import java.nio.ByteOrder

object Protocol {
    const val DEFAULT_PORT = 17777
    const val HELLO_SIZE = 16
    const val EVENT_SIZE = 28

    const val TYPE_HOVER: Byte = 1
    const val TYPE_DOWN: Byte = 2
    const val TYPE_MOVE: Byte = 3
    const val TYPE_UP: Byte = 4
    const val TYPE_BUTTON: Byte = 5
    const val TYPE_OUT_OF_RANGE: Byte = 6

    const val FLAG_IN_CONTACT: Int = 1 shl 0
    const val FLAG_IN_RANGE: Int = 1 shl 1
    const val FLAG_BARREL: Int = 1 shl 2
    const val FLAG_ERASER: Int = 1 shl 3

    // caps
    const val CAP_PRESSURE = 1
    const val CAP_HOVER = 2
    const val CAP_TILT = 4
    const val CAP_BARREL = 8
    const val CAP_ERASER = 16

    fun buildHello(maxX: Int, maxY: Int): ByteArray {
        val buf = ByteBuffer.allocate(HELLO_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        buf.put(byteArrayOf('V'.code.toByte(), 'T'.code.toByte(), 'P'.code.toByte(), '0'.code.toByte()))
        buf.putShort(1) // version
        buf.putShort(maxX.coerceIn(0, Short.MAX_VALUE.toInt()).toShort())
        buf.putShort(maxY.coerceIn(0, Short.MAX_VALUE.toInt()).toShort())
        buf.putShort((CAP_PRESSURE or CAP_HOVER or CAP_TILT or CAP_BARREL or CAP_ERASER).toShort())
        buf.putInt(0) // reserved
        return buf.array()
    }

    fun buildEvent(
        type: Byte,
        flags: Int,
        seq: Int,
        timestampMs: Long,
        xNorm: Float,
        yNorm: Float,
        pressure: Float,
        tiltX: Float,
        tiltY: Float
    ): ByteArray {
        val buf = ByteBuffer.allocate(EVENT_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        buf.put(type)
        buf.put((flags and 0xFF).toByte())
        buf.putShort((seq and 0xFFFF).toShort())
        buf.putInt((timestampMs and 0xFFFFFFFFL).toInt())
        buf.putFloat(xNorm.coerceIn(0f, 1f))
        buf.putFloat(yNorm.coerceIn(0f, 1f))
        buf.putFloat(pressure.coerceIn(0f, 1f))
        buf.putFloat(tiltX.coerceIn(-90f, 90f))
        buf.putFloat(tiltY.coerceIn(-90f, 90f))
        return buf.array()
    }
}
