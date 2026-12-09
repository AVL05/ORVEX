# Arquitectura (resumen para el fork)

Solo puntos relevantes para el fork; el detalle está en `docs/DEVELOPMENT.md` y en la auditoría de Fase 00.

- Agente: C# / ASP.NET Core / .NET 10 (`agent/PhoneBox.Agent`), TFMs `net10.0-windows10.0.19041.0` y `net10.0`.
- Android: Kotlin, JVM 17, AGP 8.7.3, Kotlin 2.0.21, Gradle 8.11.1, compile/target SDK 35, minSdk 21. WebView carga assets del APK.
- UI: `android/app/src/main/assets/www/` (HTML/CSS/JS), compartida con la previsualización del editor.
- Canales: USB (ADB reverse → TLS loopback con pin), Wi-Fi (8766, TLS + bearer, desactivado por defecto), admin HTTP loopback 8765.
- Puntos de cambio de autorización: `RequestGate.cs`, `Lan.cs` (lista de rutas del panel, línea ~182), `Program.cs` (rutas `/api/approvals`, líneas ~1370), `ApprovalStore.cs`.
- Pruebas: 270 archivos `.cs` en `PhoneBox.Agent.Tests`, `tools/ui-tests` (Playwright), `tools/kotlin-tests`, scripts Python en `tools/`.

Política de divergencia: parches pequeños y aislados; perfiles y temas fuera del núcleo.
