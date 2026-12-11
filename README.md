# SpenTablet (personal)

Proyecto personal para usar una **tablet/teléfono Android con lápiz activo** como tableta digitalizadora en **Windows 10/11**.

> **Dispositivo de referencia:** Samsung S23 Ultra con S Pen. El proyecto **no es exclusivo del S Pen de Samsung**: cualquier dispositivo Android que exponga un lápiz activo como `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER` vía `MotionEvent` estándar debería funcionar (ver [Compatibilidad con otros lápices activos](#compatibilidad-con-otros-lápices-activos)).

## Estado
- Fase: **MVP v0 implementado (uso personal)**.
- Componentes funcionales en código: app Android + servidor Windows + protocolo binario.
- Validación de hardware/apps reales: S23 Ultra es el dispositivo de referencia; otros lápices activos aún sin validación sistemática (ver memoria del proyecto).

## Decisiones del MVP v0 (implementadas)
- **Dispositivo cliente:** Android con **lápiz activo** (referencia: Samsung S23 Ultra, S Pen; no exclusivo de Samsung).
- **Host:** Windows 10/11 (WinForms .NET 8, API de inyección de puntero).
- **Apps objetivo:** Photoshop, Krita, Clip Studio Paint, OneNote.
- **Conexión:** **USB-only** vía ADB **reverse** (`adb reverse tcp:PORT tcp:PORT`).
  - El teléfono conecta a `127.0.0.1:PORT` localmente.
  - ADB reenvía ese puerto al servidor que escucha en `127.0.0.1:PORT` en la PC.
- **Modo de entrada en Windows:** **sin driver de kernel** (Windows Pointer Injection API / pen sintético).
- **Puerto por defecto:** `17777`.
- **Fuera de alcance (por ahora):** WiFi, driver HID virtual, macOS/Linux/iOS, instalador público/firma.

## Compatibilidad con otros lápices activos
La app Android **no usa APIs ni SDK de Samsung** y no valida marca/modelo. Captura el lápiz con APIs estándar de Android (`MotionEvent`, `getToolType`, `getPressure`, `AXIS_TILT`/`AXIS_ORIENTATION`, `buttonState`), por lo que puede funcionar con otros lápices activos (por ejemplo, lápices USI, MPP o Wacom AES, como los Lenovo Precision Pen).

Condiciones y límites:
- **Funciona** si el lápiz se reporta como `TOOL_TYPE_STYLUS` / `TOOL_TYPE_ERASER`.
- **No funciona** con stylus capacitivos/pasivos (sin digitizador activo): Android los reporta como `TOOL_TYPE_FINGER` y la app ignora dedo/palma por diseño. Soportarlos requeriría cambios de código.
- **Presión, hover, tilt, botón lateral y borrador** dependen de que cada dispositivo/lápiz los reporte por `MotionEvent`; si no, se degradan (por ejemplo, tilt en `0` o sin hover).
- Requiere **Android 8.0+** (`minSdk 26`) y **Depuración USB** para el túnel `adb reverse`.

## Flujo rápido (USB)
1. Habilitar **Depuración USB** en el dispositivo Android y aceptar la huella RSA.
2. Conectar el dispositivo por USB.
3. En PC ejecutar `SpenTabletServer.exe` y presionar **Start server + ADB (USB)**.
   - El server inicia el listener TCP y configura `adb reverse tcp:17777 tcp:17777`.
4. En la app Android configurar el mismo puerto y tocar **Connect**.
5. Dibujar con el lápiz activo en el área de entrada.
6. Al minimizar/cerrar la ventana del server, queda en la bandeja del sistema (menú: Mostrar / Iniciar-Detener / Salir).

## Estructura
```text
/android-app/      # App Android (Kotlin) - captura lápiz activo (stylus) y envío TCP
/windows-server/   # Servidor Windows (.NET 8 WinForms) - receptor + inyección de lápiz
/protocol/         # Especificación del protocolo
/docs/             # Plan, memoria y notas técnicas
/dist/             # Artefactos locales de build/instaladores (no fuente de verdad)
```

## Documentos
- [Memoria del proyecto (validada contra código)](docs/PROJECT-MEMORY.md)
- [Plan MVP v0](docs/PLAN-MVP-v0.md)
- [Protocolo v0](protocol/PROTOCOL-v0.md)
