# Relevo

## 2026-12-31 · Validación física detenida (PR #2, `fix/physical-validation` → `develop`)

El propietario detiene la validación física de 1.0.0 para retomarla otro día. **No está superada:** resultados y pendientes en [VALIDATION-1.0.md](VALIDATION-1.0.md); pasos para seguir en [PHYSICAL-VALIDATION.md](PHYSICAL-VALIDATION.md#retomar-la-validación).

- **Corregido y con pruebas automáticas:** ocho defectos hallados en los dispositivos. Falta comprobarlos allí.
- **Instalado ahora:** agente y APK de `62a2b91`, sin esas correcciones. La APK firmada de ese commit no es la definitiva.
- **Estado del PC y la tablet:** aprobaciones remotas apagadas y sin gancho. Multimedia, OBS, accesos rápidos y Deck activados. La app y el agente anteriores siguen guardados.
- **Siguiente paso:** instalar el paquete de Windows de `develop`, firmar una sola vez la APK definitiva y completar los pendientes.
- **Sin hacer:** release, tag, `main` y revisión de Codex.

## 2026-12-30 · Separación de identidad (rama `feature/orvex-identity-decoupling`)

Diseño, migración y exclusiones: [IDENTITY.md](IDENTITY.md). El relevo anterior está en [el histórico](../history/HANDOFF.md).

**Verificado** (PC de desarrollo y CI): suite .NET, Android (lint, build Debug y Release sin firmar, tests en variante completa y mínima), Playwright completo, instalador Inno Setup, migración de extremo a extremo en un runner desechable, `check-identity` sobre fuentes y artefactos, `check-release`, `check-secrets` y auditoría de dependencias.

**Commits previos de `develop` incluidos en la PR #1.** `944d0be`: apagar «Ofrecer comandos» cancela la orden que ya esperaba en la tablet (corrección de seguridad), y reinstalar la misma versión conserva la copia de `-Rollback`. `36cc952`: solo documentación de esa auditoría. No estaban en el remoto porque aún no había permiso para subir `develop`. Se integran: son correcciones, la rama parte de ellos y ninguno añade funciones.

**Auditoría independiente final** (subagente de seguridad, solo lectura, 2026-12-31): sin hallazgos críticos ni altos. Uno medio (la app anterior conservaba su acceso Wi-Fi tras migrar) y cinco bajos, corregidos y revisados de nuevo por el mismo auditor, que los da por cerrados. No es la revisión de Codex, que sigue siendo decisión del propietario.

**Pendiente, solo con intervención del propietario:** crear la clave de firma de Android ([SIGNING.md](SIGNING.md)) y la [sesión de validación física](PHYSICAL-VALIDATION.md), que incluye migrar la instalación real.

**Referencias restantes a identidades anteriores:** las excepciones de `tools/check-identity.py`, cada una limitada a una frase exacta (los documentos archivados, fijados por contenido): licencia y atribución, `docs/history/`, los nombres que la migración necesita reconocer y la redirección local de la antigua página de administración.

La release 1.0.0 sigue detenida hasta cerrar lo anterior.
