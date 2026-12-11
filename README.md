# SpenTablet (personal)

Proyecto personal para usar un **Samsung S23 Ultra (S Pen)** como tableta digitalizadora en **Windows 10/11**.

## Estado
- Fase: **MVP v0 implementado (uso personal)**.
- Componentes funcionales en código: app Android + servidor Windows + protocolo binario.
- Validación de hardware/apps reales: pendiente de registro sistemático (ver memoria del proyecto).

## Decisiones del MVP v0 (implementadas)
- **Dispositivo cliente:** Android (Samsung S23 Ultra, S Pen).
- **Host:** Windows 10/11 (WinForms .NET 8, API de inyección de puntero).
- **Apps objetivo:** Photoshop, Krita, Clip Studio Paint, OneNote.
- **Conexión:** **USB-only** vía ADB **reverse** (`adb reverse tcp:PORT tcp:PORT`).
  - El teléfono conecta a `127.0.0.1:PORT` localmente.
  - ADB reenvía ese puerto al servidor que escucha en `127.0.0.1:PORT` en la PC.
- **Modo de entrada en Windows:** **sin driver de kernel** (Windows Pointer Injection API / pen sintético).
- **Puerto por defecto:** `17777`.
- **Fuera de alcance (por ahora):** WiFi, driver HID virtual, macOS/Linux/iOS, instalador público/firma.

## Flujo rápido (USB)
1. Habilitar **Depuración USB** en el S23 Ultra y aceptar la huella RSA.
2. Conectar el teléfono por USB.
3. En PC ejecutar `SpenTabletServer.exe` y presionar **Start server + ADB (USB)**.
   - El server inicia el listener TCP y configura `adb reverse tcp:17777 tcp:17777`.
4. En la app Android configurar el mismo puerto y tocar **Connect**.
5. Dibujar con el S Pen en el área de entrada.
6. Al minimizar/cerrar la ventana del server, queda en la bandeja del sistema (menú: Mostrar / Iniciar-Detener / Salir).

## Estructura
```text
/android-app/      # App Android (Kotlin) - captura S Pen y envío TCP
/windows-server/   # Servidor Windows (.NET 8 WinForms) - receptor + inyección de lápiz
/protocol/         # Especificación del protocolo
/docs/             # Plan, memoria y notas técnicas
/dist/             # Artefactos locales de build/instaladores (no fuente de verdad)
```

## Documentos
- [Memoria del proyecto (validada contra código)](docs/PROJECT-MEMORY.md)
- [Plan MVP v0](docs/PLAN-MVP-v0.md)
- [Protocolo v0](protocol/PROTOCOL-v0.md)
