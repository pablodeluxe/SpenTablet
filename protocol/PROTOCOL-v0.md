# Protocolo SpenTablet v0 (MVP, USB/TCP)

Protocolo binario simple para baja latencia. Transporte: **TCP** sobre túnel USB vía ADB **reverse**.

- El server Windows escucha en `127.0.0.1:PORT` (PC).
- La app Android conecta a `127.0.0.1:PORT` (teléfono).
- `adb reverse tcp:PORT tcp:PORT` reenvía el puerto del teléfono al puerto del PC.

## Convenciones
- Endianness: **little-endian**.
- Coordenadas: normalizadas `0..1` (float32) relativas al área activa del teléfono.
- Presión: `0..1` (float32).
- Tilt: grados (float32), rango esperado `-90..90`.
- Versión de hello: `1` (`uint16`).

## 1. Handshake (Cliente -> Servidor)

Se envía una vez al conectar (16 bytes).

| Offset | Tamaño | Tipo | Nombre | Descripción |
|---:|---:|---|---|---|
| 0 | 4 | bytes | magic | Ver nota de compatibilidad |
| 4 | 2 | uint16 | version | `1` |
| 6 | 2 | uint16 | deviceMaxX | ancho máximo reportado (opcional, informativo; Android envía `0`) |
| 8 | 2 | uint16 | deviceMaxY | alto máximo reportado (opcional, informativo; Android envía `0`) |
| 10 | 2 | uint16 | capabilities | bitmask (ver abajo) |
| 12 | 4 | uint32 | reserved | `0` |

**Magic (estado real del código, validado 2026-12-10):**
- Android (`android-app/app/src/main/java/com/spentablet/app/Protocol.kt`) envía: `VTP0` (bytes `'V','T','P','0'`).
- Windows (`windows-server/src/SpenTablet.Server/Protocol/PacketParser.cs`) valida: `SPT0`.
- El servidor actual **tolera** hello inválido/ausente: registra estado "no/invalid hello, continuing" y continúa leyendo eventos de 28 bytes.
- **Acción pendiente:** unificar el magic en ambos lados (y actualizar este documento cuando se haga).

**Capabilities (bitmask)**
- bit 0: pressure (`1`)
- bit 1: hover (`2`)
- bit 2: tilt (`4`)
- bit 3: barrel button (`8`)
- bit 4: eraser (`16`)
- bit 5: twist/rotation (`32`, reservado; no usado en MVP)

Valor actual enviado por Android: `0x1F` (pressure|hover|tilt|barrel|eraser).

## 2. Paquete de evento (Cliente -> Servidor)

Paquete fijo para cada evento de stylus (28 bytes).

| Offset | Tamaño | Tipo | Nombre | Descripción |
|---:|---:|---|---|---|
| 0 | 1 | uint8 | type | `1=HOVER`, `2=DOWN`, `3=MOVE`, `4=UP`, `5=BUTTON`, `6=OUT_OF_RANGE` |
| 1 | 1 | uint8 | flags | bitmask (ver abajo) |
| 2 | 2 | uint16 | seq | contador incremental (wraparound `0..65535`) |
| 4 | 4 | uint32 | timestampMs | timestamp del evento (`MotionEvent.eventTime`, truncado a uint32) |
| 8 | 4 | float32 | x | X normalizada `0..1` |
| 12 | 4 | float32 | y | Y normalizada `0..1` |
| 16 | 4 | float32 | pressure | `0..1` (Android envía `0` cuando no hay contacto) |
| 20 | 4 | float32 | tiltX | grados (clamp `-90..90`) |
| 24 | 4 | float32 | tiltY | grados (clamp `-90..90`) |

**Tamaño total:** 28 bytes.

**Flags (bitmask)**
- bit 0: `inContact` (`1`)
- bit 1: `inRange` (`2`)
- bit 2: `barrelButton` (`4`)
- bit 3: `eraser` (`8`)
- bit 4: `primary` (`16`, reservado)

## 3. Reglas (implementación actual)
- **Hello:** el server intenta leer 16 bytes al conectar. Si `magic/version` no son válidos (`SPT0` + version), **no corta la conexión**: continúa y procesa eventos (tolerancia implementada en `MainForm.cs`).
- **Eventos:** tamaño fijo 28 bytes; se descartan buffers con tamaño inválido o parseo inválido.
- **Secuencia (`seq`, uint16):** se descarta si es duplicado (`delta == 0`) o muy viejo (`delta > 60000`) con aritmética wraparound.
- **Clamping (server):** `x/y` a `[0,1]`, `pressure` a `[0,1]`, `tiltX/tiltY` a `[-90,90]`.
- **Latencia:** el cliente Android usa cola acotada (si se llena, descarta el paquete más viejo) y batching de flush; el server aplica el último evento recibido.
- **Desconexión:** al terminar la conexión/error, el server llama `ReleaseAll()` para inyectar `UP`/salida de rango y evitar trazo pegado.
- **Mapeo a pantalla:** el server convierte `x/y` normalizados al monitor seleccionado (píxeles) y usa Windows Pointer Injection API (`PT_PEN`).

## 4. Ejemplo de mapeo
- DOWN: `type=2, inContact=1, inRange=1, pressure>0`
- MOVE (dibujando): `type=3, inContact=1, inRange=1`
- HOVER: `type=1, inContact=0, inRange=1, pressure=0`
- UP: `type=4, inContact=0, inRange=1, pressure=0`
- OUT_OF_RANGE: `type=6, inContact=0, inRange=0`
- BUTTON: `type=5` (Android también lo usa para cambios de botón; flags reflejan barrel/eraser/contacto)

## 5. Notas de compatibilidad conocidas
- **Discrepancia actual de magic:** Android envía `VTP0`, server espera `SPT0`. No bloquea el MVP por la tolerancia del server, pero debe unificarse.
- La app Android ignora input de dedo/palma y solo procesa stylus/eraser.
- El server prioriza `adb reverse` (no `adb forward`) para evitar conflicto con el puerto local en escucha.
- **Compatibilidad de dispositivo:** el protocolo es agnóstico al fabricante. El cliente puede ser cualquier Android con un **lápiz activo** que se reporte como `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER` (referencia: Samsung S23 Ultra / S Pen; también esperado en lápices USI, MPP o Wacom AES). No es exclusivo de Samsung.
  - Los stylus capacitivos/pasivos se reportan como `TOOL_TYPE_FINGER` y la app los descarta; no generan eventos en este protocolo.
  - Presión, hover, tilt, botón y eraser quedan sujetos a lo que el hardware reporte; los campos del protocolo pueden llegar en `0` si el dispositivo no los soporta.

## 6. Futuro (no MVP)
- ACK/heartbeat.
- Canal de control separado.
- Rotación/twist.
- Compresión/agrupado de eventos.
- Descubrimiento WiFi.