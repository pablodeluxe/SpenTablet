# Memoria del proyecto (validada contra código)

> Última validación: 2026-12-10. Fuente de verdad: código en `android-app/` y `windows-server/src/SpenTablet.Server/`.

## Resumen
- **Nombre:** SpenTablet (proyecto personal).
- **Objetivo:** usar una **tablet/teléfono Android con lápiz activo** como tableta digitalizadora en **Windows 10/11**.
- **Dispositivo de referencia:** Samsung S23 Ultra (S Pen). No es exclusivo de Samsung: el código es agnóstico al fabricante y apunta a cualquier lápiz activo expuesto por Android como `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER`.
- **Estado real:** MVP v0 funcional a nivel de código (app Android + servidor Windows + protocolo binario). Hay artefactos compilados en `dist/`, pero no hay tests automatizados.
- **Repo git:** sí (`main`), commit inicial `813b724`. Cambio local pendiente al validar: `windows-server/src/SpenTablet.Server/MainForm.cs` modificado.

## Decisiones/arquitectura confirmadas por código
- **Transporte:** TCP local sobre USB mediante **ADB reverse** (el teléfono conecta a `127.0.0.1:<port>` y ADB lo reenvía al PC). Puerto por defecto **17777**.
  - Android (`PenClient.kt`) conecta a `127.0.0.1:17777` por defecto.
  - Windows (`MainForm.cs`) hace `adb reverse --remove tcp:PORT` + `adb reverse tcp:PORT tcp:PORT` tras iniciar el listener. La UI indica explícitamente que `adb forward` sería el sentido incorrecto para esta arquitectura.
- **Sin driver de kernel en Windows:** inyección por **Windows Pointer Injection API** (`CreateSyntheticPointerDevice` / `InjectSyntheticPointerInput`) en `Input/PenInjector.cs`.
- **Protocolo binario little-endian**, tamaño fijo para eventos.
- **Mapeo:** coordenadas normalizadas `[0..1]` desde el área de input Android -> píxeles del monitor seleccionado en Windows (`PenInjector.Inject`).

## Compatibilidad de dispositivos y lápices (validada contra código)
- **Sin acoplamiento a Samsung:** la app Android no importa APIs/SDK de Samsung ni valida marca, modelo o serial; usa solo `MotionEvent` estándar (`getToolType`, `getPressure`, `AXIS_TILT`, `AXIS_ORIENTATION`, `buttonState`). El servidor Windows tampoco filtra por dispositivo (usa `adb devices`/`adb reverse` genéricos) y la inyección es un puntero `PT_PEN` sintético.
- **Lápices activos compatibles (esperado):** los que Android expone como `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER` (por ejemplo USI, MPP/Microsoft Pen Protocol o Wacom AES, como Lenovo Precision Pen). El S23 Ultra es solo el dispositivo de referencia.
- **Stylus capacitivos/pasivos: no soportados.** Android los reporta como `TOOL_TYPE_FINGER` y `MainActivity` ignora dedo/palma explícitamente; requeriría cambio de código.
- **Funciones dependientes del hardware:** presión, hover, tilt, botón lateral y eraser solo se transmiten si el dispositivo/lápiz los reporta por `MotionEvent`; si no, se degradan (p. ej. tilt `0`, sin hover, sin botón).
- **Requisitos mínimos:** Android 8.0+ (`minSdk 26`) y Depuración USB habilitada (túnel `adb reverse`).

## Componentes

### Android (`android-app/`, Kotlin, AGP)
- `app/build.gradle.kts`: `com.spentablet.app`, `minSdk 26`, `targetSdk/compileSdk 34`, `versionName 0.1.0-mvp`, Java/Kotlin 17, ViewBinding.
- `AndroidManifest.xml`: permiso `INTERNET`, `MainActivity` landscape, launcher.
- `MainActivity.kt`:
  - UI: estado, puerto configurable, botón Connect/Disconnect, área de input (`FrameLayout`) que captura `onTouch`/`onHover` solo para `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER` (ignora dedo/palma). No hay lógica específica de Samsung: sirve para cualquier lápiz activo que Android reporte así.
  - Normaliza X/Y al tamaño del área, presión `getPressure()`, tilt desde `AXIS_TILT` + `AXIS_ORIENTATION`.
  - Flags: contacto, rango, `BUTTON_STYLUS_PRIMARY` -> barrel, eraser por `TOOL_TYPE_ERASER` o `BUTTON_STYLUS_SECONDARY`.
  - Envía paquetes por `PenClient`; guarda puerto en `SharedPreferences`; oculta panel al conectar.
- `PenClient.kt`: socket TCP con `tcpNoDelay`, cola acotada (2048, descarta más viejo para baja latencia), escribe hello + eventos en hilo dedicado, batching de flush.
- `Protocol.kt`: construye hello (16 bytes) y evento (28 bytes).

### Windows (`windows-server/src/SpenTablet.Server/`, C# .NET 8 WinForms)
- `SpenTablet.Server.csproj`: `net8.0-windows`, WinForms, `WinExe`, x64, manifest.
- `Program.cs`: DPI Per-Monitor V2 (`SetProcessDpiAwarenessContext`) + arranca `MainForm`.
- `MainForm.cs`:
  - UI: selector de monitor, puerto, botón Start/Stop (inicia server + configura ADB), estado, device ADB, último evento, contadores.
  - Listener TCP en `127.0.0.1:<port>`; por cliente: lee hello (16B), luego eventos (28B) en loop.
  - Valida secuencia (descarta duplicados/muy viejos), inyecta con `PenInjector`, actualiza UI ~20Hz.
  - Bandeja de sistema: minimizar/cerrar oculta a tray; menú Mostrar / Iniciar-Detener / Salir.
  - `SetupAdbAsync()` refresca dispositivo (`adb devices -l`) y aplica `adb reverse`.
  - Al desconectar/error/cancelar: `ReleaseAll()` para evitar cursor/trazo pegado.
- `Input/PenInjector.cs`: crea dispositivo pen sintético (`PT_PEN`, feedback indirecto, 1 contacto). Mapea flags/presión/tilt; presión 0..1024; tilt clamp -90..90; envía UP antes de salir de rango si estaba en contacto; `ReleaseAll()` en dispose/desconexión.
- `Input/NativeMethods.cs`: P/Invoke Win32 (`CreateSyntheticPointerDevice`, `InjectSyntheticPointerInput`, `DestroySyntheticPointerDevice`, DPI awareness).
- `Protocol/PacketParser.cs` + `PenEvent.cs`: parseo de hello/evento, clamp de valores, records/enums.

## Protocolo (según código)

### Hello (16 bytes)
- Magic 4 bytes, version uint16, maxX uint16, maxY uint16, capabilities uint16, reserved uint32.
- **Discrepancia importante:** `protocol/PROTOCOL-v0.md` y `PacketParser.cs` esperan magic `SPT0`, pero `android-app/.../Protocol.kt` construye el hello con `VTP0`. El server lo tolera (loguea "no/invalid hello, continuing") y sigue leyendo eventos; aun así hay desalineación potencial porque consume 16 bytes del hello antes de entrar al loop de eventos de 28 bytes. **Conviene unificar el magic.**

### Evento (28 bytes)
`type(1) | flags(1) | seq(2) | timestampMs(4) | x(4) | y(4) | pressure(4) | tiltX(4) | tiltY(4)`

- Tipos: 1=HOVER, 2=DOWN, 3=MOVE, 4=UP, 5=BUTTON, 6=OUT_OF_RANGE.
- Flags: bit0 inContact, bit1 inRange, bit2 barrel, bit3 eraser, bit4 primary(reservado).
- Caps declaradas por Android: pressure|hover|tilt|barrel|eraser (0x1F).

## Flujo operativo real
1. PC: ejecutar `SpenTabletServer.exe` (o build). Click **Start server + ADB (USB)**.
2. Server escucha en `127.0.0.1:17777` y ejecuta `adb reverse tcp:17777 tcp:17777`.
3. Android: abrir SpenTablet, mismo puerto, **Connect** (conecta a `127.0.0.1:17777` local del teléfono).
4. Dibujar con el lápiz activo (S Pen u otro); minimizar ventana deja server en tray.

## Artefactos / distribución local
- `dist/android/SpenTablet-android-debug.apk`
- `dist/spentablet-server/` y `dist/spentablet-server-selfcontained/` (+ `.bat` de arranque/ADB reverse)
- `dist/installers/*.zip` y README de instaladores.
- `tools/gradle/gradle-8.7/` incluido localmente.

## Gaps / riesgos observados (validados)
- **Magic hello inconsistente (`VTP0` vs `SPT0`)**: bug de compatibilidad/protocolo; server actualmente tolerante pero con riesgo de desync.
- **Sin ACK/heartbeat/backpressure real** (solo TCP). Desconexión se maneja por excepción/cierre.
- **Sin tests automatizados** (no hay proyectos de test ni suites).
- **Docs históricas** (`README.md`, `docs/PLAN-MVP-v0.md`, `protocol/PROTOCOL-v0.md`) mencionaban `adb forward`; el código actual usa `adb reverse`.
- **Compatibilidad multi-dispositivo:** el diseño es agnóstico al fabricante, pero solo el S23 Ultra está planteado como referencia; falta validar otros lápices activos (p. ej. Lenovo Precision Pen, USI/MPP/Wacom AES) y confirmar que reportan `TOOL_TYPE_STYLUS`, presión, hover, tilt y botones.
- **Stylus pasivos/capacitivos no soportados** (se reportan como dedo y la app los ignora); requeriría cambio de código.
- **Calidad/compatibilidad de hover/tilt/botón/eraser** depende del hardware real (S23 Ultra y otros lápices activos) y de las apps objetivo.
- **`dist/` y binarios** están presentes en workspace; `.gitignore` los contempla, pero conviene no commitear artefactos salvo intención explícita.
- **Cambio local no commiteado** en `MainForm.cs` al momento de esta validación.
- No hay `AGENTS.md` ni memoria previa formal además de README/PLAN/PROTOCOL.
