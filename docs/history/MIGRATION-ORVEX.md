# Migración e integración de ORVEX

## Base del repositorio

ORVEX comienza con un único commit raíz que contiene el piloto funcional de fase 09, el prototipo 10B, los recursos de marca y la documentación. La atribución a PhoneBox, de Ersin KOÇ, se conserva en el README, la licencia MIT original y los avisos de terceros. La copia de seguridad local conserva el historial previo de la migración.

| Rama o remoto | Función |
| --- | --- |
| develop | Rama activa y base para la fase 11. |
| main | Parte del mismo commit inicial y queda reservada al futuro canal estable. ORVEX todavía no tiene una versión de producción. |
| origin | https://github.com/AVL05/ORVEX.git |

## Recursos listos para revisión

El paquete de `assets/brand/` se conserva byte a byte. La [lámina](../../assets/brand/previews/orvex-brand-preview.png) y la [galería](../../assets/brand/previews/index.html) reúnen todos los recursos. La aprobación visual precede a la activación de la identidad en las aplicaciones.

| Superficie | Activo y punto previsto |
| --- | --- |
| Logotipo principal | `svg/dark/orvex-logo-horizontal.svg` y `svg/dark/orvex-symbol.svg`. Para la composición con el lema, usar `orvex-logo-tagline.svg` en el mismo directorio. |
| Cabecera y navegación | `web/dashboard/orvex-header-dark.svg` (92 × 24 px) y `orvex-nav-dark.svg`. La cabecera de referencia es `design/orvex/js/shell.js`. Para el panel del piloto, el punto de entrada visual actual vive en `android/app/src/main/assets/www/jarvis.js`. |
| Sin conexión y Acerca de | `web/dashboard/orvex-disconnected-dark.svg` y `orvex-about-dark.svg`. En 10B revisar `design/orvex/js/settings.js` y la vista de reloj sin conexión. Mantener el mensaje de estado junto al símbolo. |
| Android | Combinar las carpetas `res/` de `android/adaptive/`, `launcher/`, `notification/` y `splash/` dentro de `android/app/src/main/res`. Las referencias aprobables son `@mipmap/ic_orvex`, `@mipmap/ic_orvex_round`, `@drawable/ic_orvex_splash` y `@drawable/ic_orvex_notification`. Las carpetas `preview-density` son para revisión. |
| Windows | `windows/orvex-executable.ico` para `ApplicationIcon` y `windows/installer/orvex-installer.ico` para el futuro instalador. Revisar la sección piloto de `agent/PhoneBox.Agent/Tray.cs` para conectar los recursos claros y oscuros y los estados de `windows/tray/`. |
| Web | `web/favicon/` trae SVG, PNG e ICO. `web/app-icons/` trae touch icon y recursos PWA. Revisar `design/orvex/index.html` y la demo web al aprobar su activación. |
| README | `social/orvex-readme-header.png` se muestra como propuesta para revisión. Se incluyen variantes GitHub Social y Open Graph para una futura publicación. |

## Identificadores y compatibilidad pendientes

| Área | Identidad vigente y trabajo posterior |
| --- | --- |
| Android | `net.oxog.phonebox.deskpanel` en el paquete y el namespace. Deberán planificarse identificador, autoridades de proveedores, enlaces, almacenamiento y migración de preferencias. Cambiar el ID genera una instalación separada. Una actualización sobre la instalación actual requiere conservar la misma identidad y firma compatible. |
| Windows | `PhoneBoxAgent.exe`, ensamblado `PhoneBoxAgent`, namespace `PhoneBox.Agent`, claves del instalador, accesos directos y rutas como `%LOCALAPPDATA%\PhoneBoxPilot`. Preparar una transición reversible del inicio automático, los perfiles y el estado local. |
| Transporte | Se mantienen `/jarvis`, `/api/jarvis/*`, el valor DTO `product: "JARVIS"`, los headers `X-PhoneBox-*`, el enlace USB, las claves locales, el esquema de emparejado heredado y el puente Android. Cualquier migración futura necesita una ventana de compatibilidad para el agente y el APK. |
| Distribución | Revisar ID de WinGet, instalador Inno Setup, manifiestos, metadatos de actualización, fuentes, procedencia de firmas, canal Android y enlaces históricos antes de la primera release. La clave TLS de `androidTest` es un fixture de pruebas heredado. |

## Automatización y primer push

Los workflows de compilación, iOS, artefactos, instalación programada, Pages, firma y publicación se conservan como referencia en [docs/upstream/workflows](../upstream/workflows). Dependabot está archivado junto a ellos. Los instaladores, scripts y manifiestos heredados aún apuntan a PhoneBox. El actualizador del agente queda desactivado bajo el perfil piloto. Fuera de ese perfil conserva la lista heredada, que solo admite `AVL05/phonebox`. El actualizador Android continúa sujeto al canal del agente y al perfil existente. El cambio a un feed ORVEX será una decisión de distribución posterior.

El remoto ORVEX era público y estaba vacío al iniciar la migración. Tras autorización explícita, comprobar que sigue vacío y revisar el contenido destinado a publicación. Propuesta inicial desde el clon nuevo, sin transferir etiquetas:

```powershell
git push -u origin develop
```

Subir `main` por separado cuando se decida promover la primera base estable. Preparar CI de ORVEX en un cambio posterior antes de reactivar cualquier publicación, firma o despliegue.
