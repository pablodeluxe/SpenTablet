# Protocolo SpenTablet v0 (MVP, USB/TCP)

Protocolo binario simple para baja latencia. Transporte: **TCP** sobre túnel ADB (`adb forward`).

## Convenciones
- Endianness: **little-endian**.
- Coordenadas: normalizadas `0..1` (float32) relativas al área activa del teléfono.
- Presión: `0..1` (float32).
- Tilt: grados (float32), rango esperado `-90..90`.
- Versión: `v0`.

## 1. Handshake (Cliente -> Servidor)

Se envía una vez al conectar.

| Offset | Tamaño | Tipo | Nombre | Descripción |
|---:|---:|---|---|---|
| 0 | 4 | bytes | magic | `SPT0` |
| 4 | 2 | uint16 | version | `1` |
| 6 | 2 | uint16 | deviceMaxX | ancho máximo reportado (opcional, informativo) |
| 8 | 2 | uint16 | deviceMaxY | alto máximo reportado (opcional, informativo) |
| 10 | 2 | uint16 | capabilities | bitmask (ver abajo) |
| 12 | 4 | uint32 | reserved | 0 |

**Capabilities (bitmask)**
- bit 0: pressure
- bit 1: hover
- bit 2: tilt
- bit 3: barrel button
- bit 4: eraser
- bit 5: twist/rotation (no usado en MVP)

## 2. Paquete de evento (Cliente -> Servidor)

Paquete fijo para cada evento de stylus.

| Offset | Tamaño | Tipo | Nombre | Descripción |
|---:|---:|---|---|---|
| 0 | 1 | uint8 | type | `1=HOVER`, `2=DOWN`, `3=MOVE`, `4=UP`, `5=BUTTON`, `6=OUT_OF_RANGE` |
| 1 | 1 | uint8 | flags | bitmask (ver abajo) |
| 2 | 2 | uint16 | seq | contador incremental (wraparound) |
| 4 | 4 | uint32 | timestampMs | `eventTime`/timestamp del evento |
| 8 | 4 | float32 | x | X normalizada 0..1 |
| 12 | 4 | float32 | y | Y normalizada 0..1 |
| 16 | 4 | float32 | pressure | 0..1 |
| 20 | 4 | float32 | tiltX | grados |
| 24 | 4 | float32 | tiltY | grados |

**Tamaño total:** 28 bytes.

**Flags (bitmask)**
- bit 0: `inContact`
- bit 1: `inRange` (hover)
- bit 2: `barrelButton`
- bit 3: `eraser`
- bit 4: `primary` (reservado)

## 3. Reglas
- El server ignora paquetes con `magic/version` inválidos.
- Si `seq` es muy viejo (fuera de ventana), se descarta (protección ante retrasos).
- Para `MOVE`, el server puede quedarse con el último paquete recibido para reducir lag.
- `x/y` se clampean a `[0,1]`.
- Al desconectar TCP, el server debe inyectar un estado “pen up/out of range” para evitar cursor/trazo pegado.

## 4. Ejemplo de mapeo
- DOWN: `type=2, inContact=1, inRange=1, pressure>0`
- MOVE (dibujando): `type=3, inContact=1, inRange=1`
- HOVER: `type=1, inContact=0, inRange=1`
- UP: `type=4, inContact=0, inRange=1`
- OUT_OF_RANGE: `type=6, inContact=0, inRange=0`

## 5. Futuro (no MVP)
- ACK/heartbeat.
- Canal de control separado.
- Rotación/twist.
- Compresión/agrupado de eventos.
- Descubrimiento WiFi.