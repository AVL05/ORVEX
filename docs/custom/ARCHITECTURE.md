# Arquitectura

Resumen de lo propio de ORVEX; el detalle heredado está en [docs/DEVELOPMENT.md](../DEVELOPMENT.md).

## Componentes

| Parte | Tecnología |
| --- | --- |
| Agente (`agent/PhoneBox.Agent`) | C#, ASP.NET Core y Kestrel en .NET 10; TFM `net10.0-windows10.0.19041.0` y `net10.0` |
| App (`android/`) | Kotlin, JVM 17, compile/target SDK 35, minSdk 21; el WebView carga los assets del APK |
| Panel (`android/app/src/main/assets/www`) | HTML, CSS y JavaScript sin framework |

## Canales

| Canal | Autenticación | Alcance |
| --- | --- | --- |
| Local `127.0.0.1:8765` | Proceso cliente del mismo usuario de Windows | Administración (`/jarvis`, ajustes) |
| USB (`adb reverse`, TLS con huella fijada) | Clave creada por la app | Lista cerrada de `PilotProfile` |
| Wi-Fi (puerto propio, solo si se activa) | TLS con huella fijada y token por tablet | La misma lista, más permisos por dispositivo |
| Tubería con nombre | Usuario actual y ejecutable del agente en ambos extremos | Gancho `PermissionRequest` de Claude Code |

El puerto Wi-Fi heredado de PhoneBox (8766) no se abre con el perfil piloto.

## Puntos de cambio de autorización

`PilotProfile.cs` (lista de rutas), `RequestGate.cs`, `WirelessLink.cs`, `PilotApi.cs`, `PilotApprovals.cs`, `PilotApprovalPolicy.cs`, `PilotDeck.cs`, `Program.cs` (orden de los middleware) y `AndroidManifest.xml`. Un cambio en ellos lleva pruebas negativas.

## Pruebas

`agent/PhoneBox.Agent.Tests` (xUnit), `tools/ui-tests` (Playwright), `tools/kotlin-tests`, pruebas JVM de Android y scripts en `tools/`.

Política de divergencia con el upstream: parches pequeños y aislados.
