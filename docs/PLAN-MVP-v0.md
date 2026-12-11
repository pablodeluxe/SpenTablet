# Plan MVP v0 - SpenTablet personal (lápiz activo Android -> Windows 10/11)

> **Estado (validado contra código, 2026-12-10):** MVP v0 implementado en código (Android + Windows + protocolo). Este documento se mantiene como plan/registro; la fuente de verdad operativa es `docs/PROJECT-MEMORY.md` y el código.
>
> **Nota de compatibilidad:** el S Pen del Samsung S23 Ultra es el **dispositivo de referencia**, no un requisito. El software es agnóstico al fabricante y apunta a cualquier **lápiz activo** que Android exponga como `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER` (por ejemplo USI, MPP o Wacom AES, como Lenovo Precision Pen). Los stylus capacitivos/pasivos no están soportados (se reportan como dedo y la app los ignora).

## 1. Objetivo
Construir un MVP usable para dibujar en Windows usando un **lápiz activo de una tablet/teléfono Android** como lápiz digitalizador, con conexión USB-only y sin driver de kernel en Windows. Dispositivo de referencia: Samsung S23 Ultra (S Pen); el diseño no es exclusivo de Samsung.

## 2. Decisiones confirmadas (implementadas)
- Apps objetivo: **Photoshop, Krita, Clip Studio Paint, OneNote**.
- Conexión: **USB-only** por ADB **reverse**.
- Driver Windows: **no** (MVP sin driver de kernel).
- Distribución: **uso personal**.
- Plataforma MVP: **Android con lápiz activo (referencia: S23 Ultra) + Windows 10/11**.
- Puerto por defecto: **17777**.

## 3. Alcance del MVP v0

### Incluye (implementado en código)
- Captura de entrada de **lápiz activo** en Android: posición, presión, hover (in-range), tilt, botón del lápiz, borrador (si el dispositivo lo reporta). Aplica a cualquier lápiz reportado como `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER`, no solo al S Pen.
- Envío de eventos al PC por USB usando túnel ADB (`adb reverse tcp:PORT tcp:PORT`).
- Servidor Windows que recibe eventos y los inyecta como **pen sintético** usando Windows Pointer Injection API.
- Mapeo de área del teléfono a un monitor seleccionado.
- UI mínima de estado: conectado/desconectado, monitor destino, último evento/contadores, estado ADB.
- Prioridad a baja latencia: TCP local, protocolo binario, cola acotada con descarte de paquetes viejos.

### No incluye (post-MVP)
- WiFi / autodescubrimiento LAN.
- Driver HID virtual (VHF/UMDF/KMDF).
- Firma/instalador para distribución pública.
- macOS/Linux/iOS.
- Rotación/twist (no prioritario; depende de soporte del dispositivo/API).
- Gestos avanzados multitouch, palm rejection avanzado configurable.

## 4. Arquitectura

```text
[Tablet/teléfono Android con lápiz activo (referencia: Samsung S23 Ultra / S Pen)]
  Captura MotionEvent (stylus)
    -> Normaliza evento (x,y,pressure,tilt,hover,buttons,eraser,timestamp)
    -> Cliente TCP a 127.0.0.1:PORT (en el teléfono)
            |
            | USB físico
            | adb reverse tcp:PORT tcp:PORT
            v
[Windows 10/11 / server .NET 8]
  Escucha TCP (127.0.0.1:PORT en PC)
    -> Decodifica protocolo binario
    -> Mapea coordenadas normalizadas -> monitor seleccionado
    -> Inyecta PointerPenInfo (CreateSyntheticPointerDevice / InjectSyntheticPointerInput)
    -> UI de estado/configuración + bandeja de sistema
```

### Por qué este diseño
- **USB-only + personal**: ADB evita escribir driver USB propio y simplifica transporte.
- **ADB reverse**: encaja con el modelo "app Android conecta a localhost" y evita conflicto con el puerto que el server ya ocupa en la PC.
- **Sin driver kernel**: Pointer Injection API permite entregar un MVP rápido; riesgo bajo frente a un driver HID.
- **Binario**: menor overhead/latencia que JSON para eventos de alta frecuencia.

## 5. Componentes

### 5.1 Android (`/android-app`, Kotlin)
**Implementado**
- Pantalla de entrada (área activa) que captura touch/hover stylus.
- Captura de eventos stylus:
  - `ACTION_DOWN/MOVE/UP/CANCEL`
  - `ACTION_HOVER_ENTER/MOVE/EXIT`
  - `ACTION_BUTTON_PRESS/RELEASE`
  - `getPressure()`, `AXIS_TILT` + `AXIS_ORIENTATION` (deriva tiltX/tiltY)
  - `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER`
- Filtro de dedo/palma: ignora eventos no-stylus.
- Cliente TCP a `127.0.0.1:<port>` con `tcpNoDelay`, cola acotada y batching.
- UI mínima: puerto, estado, botón conectar/desconectar, última lectura; panel colapsable al conectar.

**Notas de hardware (referencia: S23 Ultra; pendiente validar en otros lápices activos)**
- Confirmar que el lápiz se reporta como `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER` (si aparece como `TOOL_TYPE_FINGER`, es un stylus pasivo y no está soportado).
- Confirmar flags de botón (`BUTTON_STYLUS_PRIMARY`) y borrador (`TOOL_TYPE_ERASER` / secundario); varían por fabricante.
- Presión, hover y tilt solo se transmiten si el dispositivo los reporta.
- Mantener pantalla activa mientras se usa.
- Desactivar gestos que interfieran en el área de dibujo cuando sea posible.

### 5.2 Windows Server (`/windows-server`, C# .NET 8)
**Implementado**
- Listener TCP en `127.0.0.1:<port>` y UI WinForms.
- Botón único "Start server + ADB (USB)": inicia server y ejecuta `adb reverse` (con limpieza previa de reverse).
- Decodificación de hello/eventos + descarte por secuencia vieja/duplicada.
- Inyección de entrada pen en Windows:
  - `CreateSyntheticPointerDevice(PT_PEN, 1, POINTER_FEEDBACK_INDIRECT)`
  - construcción de `POINTER_PEN_INFO`
  - `InjectSyntheticPointerInput(...)`
- Selección de monitor destino y mapeo de coordenadas normalizadas a píxeles.
- Estado/diagnóstico: dispositivo ADB, último evento, contadores, último error.
- Bandeja de sistema: minimizar/cerrar oculta; salir real desde menú tray.

**Requisitos**
- Windows 10 1809+ (Pointer Injection API).
- .NET 8 (o ejecutable self-contained de `dist/`).
- ADB disponible en PATH para configuración automática USB.

### 5.3 Protocolo (`/protocol`)
- Mensajes binarios little-endian, tamaño fijo para eventos de puntero (hello 16B, evento 28B).
- Ver especificación: `protocol/PROTOCOL-v0.md`.

## 6. Mapeo de entrada (Android -> Windows)

| Android (MotionEvent) | Protocolo | Windows (POINTER_PEN_INFO) |
|---|---|---|
| X/Y dentro del área | xNorm/yNorm (0..1) | posición (px en monitor seleccionado) |
| `getPressure()` | pressure (0..1) | `pressure` (0..1024) + `PEN_MASK_PRESSURE` |
| `ACTION_DOWN/MOVE/UP` | contact/type | `POINTER_FLAG_INCONTACT` / `DOWN` / `UPDATE` / `UP` |
| `ACTION_HOVER_*` | inRange + !contact | `POINTER_FLAG_INRANGE` + `UPDATE` |
| `ACTION_BUTTON_*` / `BUTTON_STYLUS_PRIMARY` | barrel | `PEN_FLAG_BARREL` |
| `TOOL_TYPE_ERASER` / botón secundario | eraser | `PEN_FLAG_ERASER` + `PEN_FLAG_INVERTED` (validar en apps reales) |
| `AXIS_TILT` + `AXIS_ORIENTATION` | tiltX/tiltY | `tiltX/tiltY` + `PEN_MASK_TILT_X/Y` |

Notas:
- Se envían coordenadas normalizadas para desacoplar resolución del teléfono.
- El server recorta al área del monitor seleccionado.
- La latencia se controla por cola acotada en Android (drop oldest) y procesamiento del último paquete en server.

## 7. Plan de implementación (estado)

### Fase 0 - PoC técnica
- [x] Android: captura de pressure/tilt/hover/botón (implementado en `MainActivity`).
- [x] Windows: inyección de pen sintético (implementado en `PenInjector`).
- [x] Protocolo v0 definido (`protocol/PROTOCOL-v0.md`) y parseo/serialización implementados.
- [ ] Prueba manual de loopback local con paquetes simulados (no documentada en repo).

**Criterio de salida:** implementado en código; falta evidencia de validación manual registrada.

### Fase 1 - MVP USB end-to-end
- [x] Android: captura + serialización + cliente TCP.
- [x] Android: UI mínima (estado, puerto, conectar, área de dibujo).
- [x] Windows: listener TCP + decoder + inyección.
- [x] Windows: selector de monitor y mapeo de área.
- [x] USB: configuración ADB automatizada en UI (usa `adb reverse`) + script `.bat`.
- [ ] Prueba con S23 Ultra real por USB documentada.

**Criterio de salida:** código listo para prueba E2E; falta checklist de validación en hardware real.

### Fase 2 - Robustez personal
- [x] Descarte de paquetes viejos/duplicados por secuencia (server) y cola con drop-oldest (Android).
- [ ] Ajuste de curva de presión.
- [x] Indicador de paquetes/último evento (básico).
- [x] Manejo básico de desconexión/reconexión (estado UI + release de puntero).
- [~] Guardar configuración local (Android guarda puerto; Windows no persiste monitor/puerto).

**Criterio de salida:** parcialmente cumplido.

## 8. Pruebas de aceptación (MVP)
- [ ] Conexión USB estable mediante `adb reverse`.
- [ ] El cursor se mueve al hover (sin tocar) cuando la app lo reporta.
- [ ] Al tocar dibuja; al soltar deja de dibujar.
- [ ] La presión cambia el trazo en **Krita**.
- [ ] La presión funciona en **OneNote** y **Photoshop** (o se documenta limitación).
- [ ] Botón del S Pen mapeado (barrel) funciona en al menos una app.
- [ ] El borrador se detecta (o fallback documentado).
- [ ] Sin input fantasma al desconectar.
- [ ] Minimizar/cerrar server deja proceso en bandeja y "Salir" lo cierra realmente.

## 9. Riesgos y mitigaciones
- **Compatibilidad de Pointer Injection API con apps**: validar temprano en las 4 apps objetivo; si alguna falla, evaluar driver HID en una fase futura.
- **Hover/tilt/botón varían por dispositivo**: registrar eventos reales del S23 Ultra (referencia) y de otros lápices activos.
- **Lápices no soportados**: stylus capacitivos/pasivos se reportan como dedo y la app los ignora; soportarlos requeriría cambio de código.
- **ADB no instalado/ruta**: el server asume `adb` en PATH; alternativa: usar script `.bat` o instalar platform-tools.
- **Confusión ADB forward/reverse**: mitigado en código/UI (se usa `reverse`; `forward` entra en conflicto con el listener local del server).
- **Gestos del sistema Android**: usar pantalla completa y área dedicada.
- **Coordenadas/mapeo incorrecto**: normalización 0..1 y selección explícita de monitor.
- **Discrepancia de magic de hello (`VTP0` vs `SPT0`)**: riesgo de desync/protocolo; actualmente tolerado por el server, pero debe unificarse.

## 10. Entregables actuales
- `android-app/`: proyecto Android (Kotlin).
- `windows-server/`: app WinForms .NET 8 (`SpenTablet.Server`).
- `protocol/PROTOCOL-v0.md`: formato de paquetes (actualizado al comportamiento real).
- `docs/PROJECT-MEMORY.md`: memoria técnica validada contra código.
- `dist/`: artefactos locales de build/instaladores.

## 11. Setup esperado (uso personal, USB)
1. Habilitar **Opciones de desarrollador** y **Depuración USB** en el dispositivo Android (referencia: S23 Ultra).
2. Conectar por USB y aceptar la huella RSA.
3. En PC abrir `SpenTabletServer.exe` y presionar **Start server + ADB (USB)**.
   - El server escucha en `127.0.0.1:17777` y configura `adb reverse tcp:17777 tcp:17777`.
4. Abrir app Android, confirmar puerto `17777` y presionar **Connect**.
5. Seleccionar monitor y probar trazo/presión.
