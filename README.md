# SpenTablet (personal)

Proyecto personal para usar un **Samsung S23 Ultra (S Pen)** como tableta digitalizadora en **Windows 10**.

## Estado
- Fase: **planificación / MVP v0**
- Uso: personal

## Decisiones del MVP v0
- **Dispositivo cliente:** Android (Samsung S23 Ultra, S Pen).
- **Host:** Windows 10.
- **Apps objetivo:** Photoshop, Krita, Clip Studio Paint, OneNote.
- **Conexión:** **USB-only** (vía ADB / port-forward TCP).
- **Modo de entrada en Windows:** **sin driver de kernel** (Windows Pointer Injection API / pen sintético).
- **Fuera de alcance (por ahora):** WiFi, driver HID virtual, macOS/Linux/iOS, instalador público/firma.

## Estructura
```text
/android-app/      # App Android (Kotlin) - captura S Pen y envío
/windows-server/   # Servidor Windows (.NET/C#) - receptor + inyección de lápiz
/protocol/         # Especificación del protocolo
/docs/             # Plan y notas técnicas
```

## Documentos
- [Plan MVP v0](docs/PLAN-MVP-v0.md)
- [Protocolo v0](protocol/PROTOCOL-v0.md)
