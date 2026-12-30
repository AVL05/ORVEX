# Contribuir a ORVEX

Las propuestas y los errores son bienvenidos en [Issues](https://github.com/AVL05/ORVEX/issues). Para un problema de seguridad, sigue [SECURITY.md](SECURITY.md) y no abras una incidencia pública.

## Cambios

- Ramas `feat/*`, `fix/*` o `sec/*` desde `develop`; los pull requests van contra `develop`.
- Commits en inglés y en formato Conventional Commits.
- Todo lo que amplíe lo que la tablet puede hacer se aplica en el agente, no en la interfaz, y lleva pruebas negativas.
- Sin secretos ni configuraciones reales en el repositorio.

## Pruebas

```bash
dotnet test agent/PhoneBox.Agent.Tests
```

```bash
cd android && ./gradlew lintDebug testDebugUnitTest
```

```bash
cd tools/ui-tests && npm ci && npx playwright test
```

La guía detallada del proyecto original está en [upstream/CONTRIBUTING-phonebox.md](upstream/CONTRIBUTING-phonebox.md).
