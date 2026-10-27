# Migración a Unity 6000.6.7f1

Fecha: 2026-10-27. Resultado: **PASS**. Versión objetivo: **6000.6.7f1**, revisión **b22767f04f04**.

## Configuración actualizada

- `Unity/TramaRoadsURP`, `Unity/TramaRoadsHDRP` y la copia local `Unity/TramaRoadsURPValidation`: versión y revisión del editor unificadas.
- `com.tramaroads.core`, `com.tramaroads.urp` y `com.tramaroads.hdrp`: `unity: 6000.6` y `unityRelease: 7f1`. La versión de la preview permanece en `0.2.0-preview.1`.
- Herramientas de aceptación UPM: guardia de versión del consumidor, versión esperada por el harness C#, mensajes y auditoría del mínimo declarado actualizados.
- Plantilla del ZIP, README, manual, instalación, guía de distribución, guía de publicación y plan principal actualizados. El plan de piezas nuevas incorpora la instrucción posterior de usar este editor.
- Los wrappers resuelven el ejecutable instalado desde `ProjectVersion.txt`; los tres proyectos apuntan al editor correcto.

URP/HDRP permanecen fijados en **17.6.0**. No se alteraron las versiones de esos paquetes para realizar este cambio de editor.

## Pruebas e integridad

| Verificación | Resultado | Evidencia |
| --- | --- | --- |
| Suite EditMode del consumidor URP con 6000.6.7f1 | 249/249, cero fallos y omisiones; salida 0 | [XML](editmode-unity-6000.6.7f1-urp.xml), [log](unity-6000.6.7f1-urp-tests.log) |
| Importación y suite EditMode del consumidor HDRP con 6000.6.7f1 | 249/249, cero fallos y omisiones; salida 0 | [XML](editmode-unity-6000.6.7f1-hdrp.xml), [log](unity-6000.6.7f1-hdrp-tests.log) |
| Auditoría de tarballs regenerados contra las fuentes | PASS: 321 archivos, 166 definiciones GUID, ninguna incidencia | [Auditoría](upm-archive-integrity-2026-10-27.json) |
| ZIP regenerado y comprobado por lectura de sus tarballs | Los tres mínimos son 6000.6.7f1; instrucciones de instalación correctas | [Inventario del ZIP](UserRelease20261027/bundle.json) |
| Sintaxis y configuración | Herramientas PowerShell válidas, scripts Python analizados y ejecutados; tres manifiestos y tres ProjectVersion comprobados | Árbol de trabajo y herramientas ejecutadas |

La suite URP se ejecutó entre 12:02:32Z y 12:03:00Z; la suite HDRP entre 12:02:41Z y 12:03:20Z. Ambos logs confirman el editor 6000.6.7f1. URP estaba abierto en el primer intento y se verificó después del cierre confirmado por el usuario.

## Preview local

Paquetes y ZIP actuales regenerados en `Releases/`, sin publicación:

- `com.tramaroads.core-0.2.0-preview.1.tgz`
- `com.tramaroads.urp-0.2.0-preview.1.tgz`
- `com.tramaroads.hdrp-0.2.0-preview.1.tgz`
- `TramaRoads-0.2.0-preview.1.zip`

SHA256 del ZIP: `2ca45655d64fecc411a5a1f9f60f9cd4c198673d24a0889835fd55f718d6e734`.

La preview anterior se respaldó en `Releases/History/2026-10-27-before-unity-6000.6.7f1/`. Las referencias a editores anteriores en reportes, bitácoras, entradas de changelog publicadas y archivos históricos describen ejecuciones reales anteriores; no se reescribieron como si hubieran usado este editor.

El generador de ZIP ahora admite `--date YYYY-MM-DD` y guarda su evidencia en la carpeta de esa fecha. La ejecución actual usó `--date 2026-10-27`; el inventario histórico `UserRelease20261009/bundle.json` conserva su contenido original.

No se repitieron builds Windows ni una instalación de los tarballs nuevos en consumidores externos. La copia desechable URPValidation quedó configurada con el editor objetivo; las suites se ejecutaron en los dos proyectos principales. El alcance verificado es cambio de editor, compilación/pruebas de ambos consumidores e integridad de los instalables locales.
