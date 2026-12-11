# Plan MVP v0 - SpenTablet personal (Android S Pen -> Windows 10)

## 1. Objetivo
Construir un MVP usable para dibujar en Windows 10 usando el S Pen de un Samsung S23 Ultra como lápiz digitalizador, con conexión USB-only y sin driver de kernel en Windows.

## 2. Decisiones confirmadas
- Apps objetivo: **Photoshop, Krita, Clip Studio Paint, OneNote**.
- Conexión: **USB-only**.
- Driver Windows: **no** (MVP sin driver de kernel).
- Distribución: **uso personal**.
- Plataforma MVP: **Android (S23 Ultra) + Windows 10**.

## 3. Alcance del MVP v0

### Incluye
- Captura de entrada S Pen en Android: posición, presión, hover (in-range), tilt, botón del lápiz, borrador (si el dispositivo lo reporta).
- Envío de eventos al PC por USB usando túnel ADB (`adb forward`).
- Servidor Windows que recibe eventos y los inyecta como **pen sintético** usando Windows Pointer Injection API.
- Mapeo de área del teléfono a un monitor seleccionado.
- UI mínima de estado: conectado/desconectado, monitor destino, prueba de presión.
- Latencia suficientemente baja para dibujo (prioridad USB, protocolo binario).

### No incluye (post-MVP)
- WiFi / autodescubrimiento LAN.
- Driver HID virtual (VHF/UMDF/KMDF).
- Firma/instalador para distribución pública.
- macOS/Linux/iOS.
- Rotación/twist (no prioritario; depende de soporte del dispositivo/API).
- Gestos avanzados multitouch, palm rejection avanzado configurable.

## 4. Arquitectura

```text
[Samsung S23 Ultra / Android app]
  Captura MotionEvent (S Pen)
    -> Normaliza evento (x,y,pressure,tilt,hover,buttons,eraser,timestamp)
    -> Cliente TCP local (127.0.0.1:PORT)
            |
            | USB físico
            | adb forward tcp:PORT tcp:PORT
            v
[Windows 10 / server .NET]
  Escucha TCP (127.0.0.1:PORT)
    -> Decodifica protocolo binario
    -> Mapea coordenadas normalizadas -> monitor seleccionado
    -> Inyecta PointerPenInfo (CreateSyntheticPointerDevice / InjectSyntheticPointerInput)
    -> UI de estado/configuración
```

### Por qué este diseño
- **USB-only + personal**: ADB evita escribir driver USB propio y simplifica transporte.
- **Sin driver kernel**: Pointer Injection API permite entregar un MVP rápido; riesgo bajo frente a un driver HID.
- **Binario**: menor overhead/latencia que JSON para eventos de alta frecuencia.

## 5. Componentes

### 5.1 Android (`/android-app`, Kotlin)
**Responsabilidades**
- Pantalla de "canvas" de entrada (área activa).
- Capturar eventos stylus:
  - `ACTION_DOWN/MOVE/UP`
  - `ACTION_HOVER_ENTER/MOVE/EXIT`
  - `ACTION_BUTTON_PRESS/RELEASE`
  - `getPressure()`, `AXIS_TILT` / `AXIS_X_TILT` / `AXIS_Y_TILT`
  - `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER`
- Filtrar dedo (opcional en MVP: ignorar touch no-stylus en el área).
- Enviar paquetes al server.
- UI mínima: IP/puerto local, estado, botón conectar/desconectar, indicador de presión.

**Notas S23 Ultra**
- Probar flags de botón (`BUTTON_STYLUS_PRIMARY`) y borrador.
- Mantener pantalla activa mientras se usa.
- Desactivar gestos que interfieran en el área de dibujo cuando sea posible.

### 5.2 Windows Server (`/windows-server`, C# .NET 8)
**Responsabilidades**
- Iniciar servidor TCP y mostrar estado.
- (Opcional cómodo) ejecutar/gestionar `adb forward`; si no, mostrar comando manual.
- Decodificar paquetes y mantener último estado del puntero.
- Inyectar entrada pen en Windows:
  - `CreateSyntheticPointerDevice(POINTER_FEEDBACK_INDIRECT, 1)`
  - construir `POINTER_TYPE_INFO` / `POINTER_PEN_INFO`
  - `InjectSyntheticPointerInput(...)`
- Selección de monitor destino y mapeo de coordenadas.
- Log básico (conexión, paquetes/s, último error).

**Requisitos**
- Windows 10 1809+ (requisito de Pointer Injection API; validar en la máquina objetivo).
- .NET 8 runtime/SDK para desarrollo.

### 5.3 Protocolo (`/protocol`)
- Mensajes binarios little-endian, tamaño fijo para eventos de puntero.
- Ver especificación: `protocol/PROTOCOL-v0.md`.

## 6. Mapeo de entrada (Android -> Windows)

| Android (MotionEvent) | Protocolo | Windows (POINTER_PEN_INFO) |
|---|---|---|
| X/Y dentro del área | xNorm/yNorm (0..1) | position (px en desktop/monitor) |
| `getPressure()` | pressure (0..1) | `pressure` (0..1024) + `PEN_FLAG_PRESSURE` |
| `ACTION_DOWN/UP` | contact | `POINTER_FLAG_INCONTACT` / `POINTER_FLAG_UP` |
| `ACTION_HOVER_*` | inRange + !contact | `POINTER_FLAG_INRANGE` / `POINTER_FLAG_UPDATE` |
| `ACTION_BUTTON_*` / stylus button | barrel | `PEN_FLAG_BARREL` |
| `TOOL_TYPE_ERASER` | eraser | `PEN_FLAG_ERASER` / `PEN_FLAG_INVERTED` (validar) |
| `AXIS_TILT` / X/Y tilt | tiltX/tiltY | `tiltX/tiltY` + `PEN_FLAG_TILT_X/Y` |

Notas:
- Enviar coordenadas normalizadas para desacoplar resolución del teléfono.
- El server recorta al área del monitor seleccionado.
- Aplicar coalescing: si llegan muchos MOVE, procesar el más reciente.

## 7. Plan de implementación (fases)

### Fase 0 - PoC técnica (1-2 días de trabajo efectivo)
- [ ] Android: app mínima que muestre pressure/tilt/hover/botón del S Pen en pantalla.
- [ ] Windows: consola/app mínima que mueva un pen sintético y dibuje con presión en Paint/OneNote.
- [ ] Definir y congelar paquete de protocolo v0.
- [ ] Prueba manual de loopback local (sin Android) con paquetes simulados.

**Criterio de salida:** presión y movimiento visibles en Windows mediante inyección sintética.

### Fase 1 - MVP USB end-to-end (3-7 días)
- [ ] Android: captura + serialización + cliente TCP + reconexión simple.
- [ ] Android: UI mínima (estado, conectar, área de dibujo).
- [ ] Windows: listener TCP + decoder + inyección.
- [ ] Windows: selector de monitor y mapeo de área.
- [ ] USB: script/comando `adb forward` documentado (y botón opcional en UI).
- [ ] Prueba con S23 Ultra real por USB.

**Criterio de salida:** se puede dibujar con presión en al menos 2 apps objetivo (ej. Krita + OneNote) por USB.

### Fase 2 - Robustez personal (1-3 días)
- [ ] Suavizado opcional / descarte de paquetes viejos por secuencia.
- [ ] Ajuste de curva de presión (simple).
- [ ] Indicador de latencia/paquetes por segundo.
- [ ] Manejo de desconexión/reconexión.
- [ ] Guardar configuración local (monitor, puerto, curva).

**Criterio de salida:** uso diario cómodo sin reinicios frecuentes.

## 8. Pruebas de aceptación (MVP)
- [ ] Conexión USB estable mediante `adb forward`.
- [ ] El cursor se mueve al hover (sin tocar) cuando la app lo reporta.
- [ ] Al tocar dibuja; al soltar deja de dibujar.
- [ ] La presión cambia el trazo en **Krita**.
- [ ] La presión funciona en **OneNote** y **Photoshop** (o se documenta limitación).
- [ ] Botón del S Pen mapeado (ej. clic derecho / botón de barril) funciona en al menos una app.
- [ ] El borrador se detecta (o fallback documentado).
- [ ] Sin input fantasma al desconectar.

## 9. Riesgos y mitigaciones
- **Compatibilidad de Pointer Injection API con apps**: validar temprano en las 4 apps objetivo; si alguna falla, evaluar driver HID en una fase futura.
- **Hover/tilt/botón varían por dispositivo**: registrar eventos reales del S23 Ultra en PoC.
- **Latencia por WiFi** (fuera de MVP): evitada al usar USB-only.
- **ADB no instalado/ruta**: para uso personal, permitir configurar ruta a `adb.exe` o usar platform-tools local.
- **Gestos del sistema Android**: usar pantalla completa y área dedicada.
- **Coordenadas/mapeo incorrecto**: normalizar a 0..1 y calibrar con una cuadrícula de prueba.

## 10. Entregables técnicos propuestos
- `android-app/`: proyecto Android Studio (Kotlin).
- `windows-server/`: solución .NET 8 (WinForms/WPF simple).
- `protocol/PROTOCOL-v0.md`: formato de paquetes.
- `docs/`: setup USB/ADB, troubleshooting, resultados de pruebas por app.

## 11. Setup esperado (uso personal, USB)
1. Habilitar **Opciones de desarrollador** y **Depuración USB** en el S23 Ultra.
2. Conectar por USB y aceptar la huella RSA.
3. En PC: `adb forward tcp:17777 tcp:17777`.
4. Abrir server Windows y dejarlo en “Listening”.
5. Abrir app Android y presionar “Conectar”.
6. Seleccionar monitor y probar trazo/presión.
