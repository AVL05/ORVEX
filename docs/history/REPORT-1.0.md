# ORVEX · Informe final de la sesión «Road to 1.0» (2026-12-29)

## Veredictos

| Área | Veredicto | Motivo |
| --- | --- | --- |
| Estabilidad general | **CONDITIONAL GO** | Suites y CI en verde; sin sesiones prolongadas ni matriz física |
| Seguridad | **CONDITIONAL GO** | Hallazgos corregidos y probados; falta la revisión de Codex y el agente corregido no está instalado |
| Rendimiento Windows | **CONDITIONAL GO** | Mejora medida y modesta; ningún objetivo aspiracional de consumo alcanzado |
| Rendimiento Android | **CONDITIONAL GO** | −11 % de CPU; lejos de ≤ 25 % y ≤ 350 MiB; p95 sin medir |
| Aprobaciones remotas | **NO GO** | Desactivadas y sin operaciones decidibles; posteriores a la 1.0 |
| Distribución | **NO GO** | Sin clave de firma Android, sin firma de código Windows, sin release |
| ORVEX 1.0 | **NO GO** | Faltan auditoría independiente, validación física y distribución |
| Portfolio | **CONDITIONAL GO** | Texto, cifras y dos capturas listos; faltan capturas sin datos privados y vídeo |

## Estado por fase

| Fase | Estado |
| --- | --- |
| 00C Seguridad | Implementada y probada; auditoría **no** cerrada |
| 02A Agente | Hecha; objetivos no alcanzados |
| 02B Panel | Hecha; objetivos no alcanzados |
| 03 Funcionalidad | **Parcial**: las cinco secciones cargan en la tablet, tres defectos corregidos y variante sin permisos opcionales. Sin revisar a fondo: primer uso, emparejamiento, OBS, juego, notificaciones y reconexión |
| 04 Distribución | **Parcial**: paquete ZIP con instalación, vuelta atrás y desinstalación; guía y changelog. Sin instalador `.exe`, firma ni actualizaciones |
| 14 Portfolio | Borrador en [PORTFOLIO.md](PORTFOLIO.md) |

## Seguridad

Matriz de trazabilidad (H1, H2, M1, M2, M3, visual, auditoría y credenciales) con correcciones, pruebas y riesgo residual: [SECURITY.md](../custom/SECURITY.md), «Fase 00C».

Riesgos residuales principales: un proceso hostil del mismo usuario de Windows no está cubierto; los hooks no se han re-verificado contra las versiones instaladas; el comportamiento heredado de `orvex://pair` sin re-verificar; el agente en ejecución (`676df914…`, de `91b779a`) **no contiene las correcciones**, aunque tiene las aprobaciones remotas desactivadas.

## Rendimiento

Tablas antes/después y método: [PERFORMANCE-1.0.md](PERFORMANCE-1.0.md), «Fase 02».

- Agente: CPU en reposo −16 %, con carga −5 %, excepciones repetitivas principales eliminadas, memoria y latencia sin cambio.
- Tablet: CPU −11 %, PSS −2 %, gráficos −7 %, arranque sin cambio.
- Regresiones detectadas y corregidas antes de cerrar: animación de las barras (+9 % de CPU en la tablet) y una comprobación Kotlin en JVM rota por el cambio de credenciales (la CI estuvo en rojo en `99148de`).

## Pruebas

| Comprobación | Resultado |
| --- | --- |
| .NET Release, suite completa | 6300/6301; el fallo (`ListenWidgetTests`) pasa aislado y en CI |
| Playwright, suite completa local | 1569 pasan, 16 fallan por carga; 15 pasan al repetir y el otro pasa aislado |
| Android lint y unit tests (completa, mínima y release) | en verde |
| Scripts Kotlin en JVM, PowerShell, `check-release`, `check-secrets` | en verde |
| NuGet y npm audit | sin vulnerabilidades |
| GitHub Actions en `04f35e3` | 7/7 jobs (Android relanzado por un fallo de descarga de Maven Central) |

Dependabot sigue avisando sobre `main`, que no se ha tocado.

## Candidatos y vuelta atrás

| Componente | Ruta bajo `%USERPROFILE%\PhoneBox-pilot-artifacts\` | Estado |
| --- | --- | --- |
| APK mínima `693ff360…` | `10-02c\apk\app-debug.apk` | Instalada |
| APK anterior `109258e4…` | `10-01-91b779a\apk\app-debug.apk` | `adb install -r` para volver |
| Paquete Windows | `10-02c\windows-final\ORVEX-0.10.14-win-x64.zip` | Sin instalar |

Instalar el agente nuevo (sin `-Autostart`: tu inicio automático actual sigue sirviendo):

```powershell
Expand-Archive "$env:USERPROFILE\PhoneBox-pilot-artifacts\10-02c\windows-final\ORVEX-0.10.14-win-x64.zip" "$env:TEMP\orvex-10-02c"
```

Cierra el agente desde la bandeja y después:

```powershell
powershell -ExecutionPolicy Bypass -File "$env:TEMP\orvex-10-02c\Install-Orvex.ps1"
```

Vuelta atrás: el mismo comando con `-Rollback`.

## Acciones que solo puedes hacer tú

1. Instalar el agente nuevo y comprobar `/jarvis` y la tablet.
2. Encargar a Codex la revisión de `91b779a..develop`.
3. Ejecutar la matriz de [VALIDATION-1.0.md](../custom/VALIDATION-1.0.md), incluido el transporte USB con «USB preferido».
4. Crear y respaldar la clave de firma Android.
5. Decidir sobre Inno Setup y firma de código en Windows.
6. Revisar el material de portfolio y preparar capturas con proyectos de demostración.
