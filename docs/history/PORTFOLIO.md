# ORVEX: material para portfolio

Borrador para revisar antes de publicar. Todas las cifras están medidas y documentadas en [PERFORMANCE-1.0.md](PERFORMANCE-1.0.md).

## Descripción corta

Panel de escritorio en una tablet Android antigua para un PC con Windows 11: hardware en tiempo real, sesiones de Claude Code y Codex con aprobaciones opcionales, gaming, audio, OBS y un deck de atajos, con conexión exclusivamente local.

## Base y aportaciones propias

ORVEX deriva de [PhoneBox, de Ersin KOÇ](https://github.com/ersinkoc/phonebox) (licencia MIT). El agente, el catálogo de widgets y la app Android originales son suyos.

Aportaciones de ORVEX:

- Perfil piloto de mínimo privilegio aplicado en el agente (`RequestGate`), no en la interfaz, con pruebas negativas.
- Transporte Wi-Fi emparejado con TLS y permisos por dispositivo.
- Endurecimiento tras una auditoría independiente: administración local ligada al usuario de Windows, revocaciones que sobreviven a fallos de disco, registro de auditoría y aprobaciones de Claude Code desactivadas por defecto, con el comando mostrado entero antes de decidir.
- Panel propio (Inicio, Sistema, Agentes, Gaming, Multimedia, Deck), marca y sistema de diseño.
- Optimización con medición pareada, instalador verificable y variante Android sin permisos opcionales.

## Arquitectura

```text
Tablet Android (WebView) ── USB (adb reverse, TLS) ──┐
                         └─ Wi-Fi local (TLS, emparejado) ─┤
                                                           ▼
                              Agente Windows (.NET 10, Kestrel)
                              ├─ administración solo local, mismo usuario
                              ├─ RequestGate: lista cerrada de rutas
                              └─ recolectores: sistema, GPU, sesiones, audio, OBS
```

## Resultados verificables

| Mejora | Cifra |
| --- | --- |
| Excepciones repetitivas del agente | de ≈ 17/s a 0 |
| CPU del agente en reposo | 0,47 → 0,39 % |
| CPU de la app en la tablet | 46,5 → 41,4 % de un núcleo |
| Permisos declarados en Android | de 11 a 4 |

No presentar como logrados los objetivos aspiracionales: ninguno de consumo se alcanzó.

## Capturas

Reales, de la SM-T580:

- [Gaming](../custom/screenshots/1.0/gaming.png)
- [Multimedia](../custom/screenshots/1.0/multimedia.png)

Con datos de demostración: [Inicio](../custom/screenshots/1.0/1-home.png), [Sistema](../custom/screenshots/1.0/2-system.png), [Agentes](../custom/screenshots/1.0/3-ai.png), [Gaming](../custom/screenshots/1.0/4-gaming.png) y [Multimedia](../custom/screenshots/1.0/5-multimedia.png).

## Decisiones que contar

1. **No reescribir.** Medir primero mostró que el coste estaba en trabajo repetido, no en el lenguaje.
2. **No cachear la configuración.** La cifra del primer perfil no se sostuvo al instrumentar, y la caché habría retrasado revocaciones.
3. **Una optimización que empeoró.** Conservar los nodos activó una transición CSS y subió la CPU; la medición en dispositivo lo detectó.
4. **Aprobaciones remotas apagadas por defecto.** Activarlas es una decisión expresa en el PC: solo «una vez» o «rechazar», y solo si el comando se puede mostrar entero.

## Guion de vídeo (90 s)

1. Tablet antigua encendiendo el panel junto al PC (10 s).
2. Sistema: CPU, GPU y memoria reaccionando a una carga (20 s).
3. Agentes: una sesión pasa de trabajando a inactiva (20 s).
4. Gaming: FPS y tiempo de frame con un juego (20 s).
5. Seguridad: la tablet no puede administrar; prueba negativa en el PC (20 s).

## Case study: estructura

Problema → restricciones (hardware de 2016, local, mínimo privilegio) → arquitectura → auditoría → medición → resultados, incluidos los que no salieron → pendiente.
