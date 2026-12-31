# Relevo

## 2026-12-30 · Separación de identidad (rama `feature/orvex-identity-decoupling`)

Diseño, migración y exclusiones: [IDENTITY.md](IDENTITY.md). El relevo anterior está en [el histórico](../history/HANDOFF.md).

**Verificado** (PC de desarrollo y CI): suite .NET, Android (lint, build Debug y Release sin firmar, tests en variante completa y mínima), Playwright completo, instalador Inno Setup, migración de extremo a extremo en un runner desechable, `check-identity` sobre fuentes y artefactos, `check-release`, `check-secrets` y auditoría de dependencias.

**Auditoría independiente** (subagente de seguridad, tres pasadas, solo lectura): sin hallazgos críticos; los señalados están corregidos en esta rama. La última corrección (el `data.json` temprano se aparta renombrando la carpeta) tiene prueba negativa, pero no otra revisión.

**Sin verificar:** la [sesión única con la tablet](VALIDATION-1.0.md) (V26–V30) y la migración sobre la instalación real del propietario.

**Referencias restantes a la identidad anterior:** las excepciones de `tools/check-identity.py`, cada una limitada a una frase exacta (los documentos archivados, fijados por contenido): licencia y atribución, `docs/history/`, y los nombres que la migración necesita reconocer.

La release 1.0.0 sigue detenida hasta cerrar lo anterior.
