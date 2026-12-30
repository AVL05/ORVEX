# Relevo

## 2026-12-30 · Separación de identidad (rama `feature/orvex-identity-decoupling`)

Diseño, migración y exclusiones: [IDENTITY.md](IDENTITY.md). El relevo anterior está en [el histórico](../history/HANDOFF.md).

**Verificado en el PC de desarrollo:** suite .NET, comprobaciones Kotlin en JVM, prueba de `Install-Orvex.ps1`, paquete de Windows con smoke test y `tools/check-identity.py`.

**Sin verificar:**

- Android (lint, build y tests de Gradle): no hay Android SDK en este PC.
- `ORVEX.iss`: no hay Inno Setup; lo compila y prueba la CI.
- Migración sobre una instalación real y APK nueva en la tablet: solo hay pruebas con ficheros sintéticos.
- Revisión independiente de `LegacyMigration.cs`, el arranque en `Program.cs` y los instaladores.

**Referencias restantes a la identidad anterior:** las excepciones de `tools/check-identity.py`, cada una limitada a un patrón de línea: licencia y atribución, `docs/history/`, y los nombres que la migración necesita reconocer.

La release 1.0.0 sigue detenida hasta cerrar lo anterior.
