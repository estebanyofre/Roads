# Cierre: puentes cortados, finales de calle y pavimento roto

Plan: FEAT-03bdc3de-6f5c-433f-9aa0-585e01b21e6b. Fecha: 2026-10-27. Consumidor: URP, Unity 6000.6.7f1, versión ya fijada en el proyecto antes de este trabajo.

Resultado: implementación y verificación del alcance aprobadas. TASK-001 permanece cancelada y su alcance queda cubierto por TASK-008. No se cambió `package.json` ni se publicó el paquete.

## Implementación

- Puentes: cortes Start/End/Both, sin estribo/apoyos de extremo, barreras rematadas, borde quebrado, fierros y escombros decorativos deterministas. Se corrigió la doble rotación del borde en trazados girados y se probó su marco 3D. Túneles rechazan cortes.
- Finales: CurbBar conserva el cierre existente; RubbleBerm bloquea la calzada con montículo y bloques; CulDeSac añade anillo transitable, isla, cordón y vereda. Radios validados, entrada sin huecos y transiciones sin superponerse detrás del conector, también en curvas/pendientes y en ambos extremos.
- Daño: lista serializable por sección, cráter/grietas/escombros, severidad, material opcional y colliders activables. El asfalto visible se recorta y su colisión original se conserva. Dimensiones/rangos/solapes se validan antes de sustituir geometría.
- Menú, Inspector, actualización automática, Undo/Redo, persistencia y documentación integrados.
- Demo: cuatro calles adicionales, un final con escombros, un cul-de-sac, un puente cortado y dos parches (uno severo con bloqueo). La calle dañada evita pintura sobre el cráter y tiene suelo de contexto por debajo de su fondo.

## Evidencia ejecutada

| Verificación | Resultado | Evidencia |
| --- | --- | --- |
| Corrida dedicada: cuatro fixtures nuevos + end cap y sección legacy | 75/75 aprobadas, 0 fallos, 0 omitidas, salida 0 | [XML](editmode-new-road-features.xml), [log](unity-new-road-features.log) |
| `Tools/Invoke-Unity.ps1 -Action Tests` | 249/249 aprobadas, 0 fallos, 0 omitidas, salida 0 | [XML completo](editmode-results.xml), [log completo](unity-road-damage-full-tests.log) |
| `Tools/Invoke-Unity.ps1 -Action Network` | Demo regenerada, validada y capturada; salida 0 | [resumen](network-structures-urp.md), [log](unity-road-damage-network.log) |
| Revisión independiente | Tres hallazgos corregidos y revalidados | [revisión](road-damage-independent-review-2026-10-27.md) |
| Estática | `git diff --check` limpio; seis archivos C# nuevos con `.meta` y GUID único; versión del paquete intacta | Árbol de trabajo y reportes de tareas |

| Fixture | Aprobadas |
| --- | --- |
| RoadBridgeCutEditModeTests | 12/12 |
| RoadEndCapVariantsEditModeTests | 13/13 |
| RoadCulDeSacEditModeTests | 11/11 |
| RoadDamagePatchEditModeTests | 16/16 |
| RoadEndCapEditModeTests | 14/14 |
| RoadSectionEditModeTests | 9/9 |

La demo tiene 20 secciones y 10 estructuras. Las 16 secciones previas conservan el fingerprint `0BD02E43C8EFA81F0E1C5A94CF1A45CD1D929B39230B255A2EB19771B43EB83E`. Los cuatro kits de puente existentes conservan sus archivos originales; se descartó su reserialización automática de los tres nuevos campos opcionales con valores predeterminados. El ejemplo nuevo utiliza `BridgeSlabCut.asset` independiente.

Capturas diurnas revisadas visualmente: [retorno](../VisualQA/network-urp-day-cul-de-sac.png), [puente cortado](../VisualQA/network-urp-day-cut-bridge.png), [daño](../VisualQA/network-urp-day-road-damage.png), [final con escombros](../VisualQA/network-urp-day-rubble-end.png). También se generaron sus variantes nocturnas.

## Incidencias y límites

La primera corrida dedicada dio 68/72 y la segunda 71/72. Se conservaron sus XML (`editmode-new-road-features-first-run.xml` y `editmode-new-road-features-second-run.xml`). Se corrigió el labio del cráter y se repararon aserciones previas del puente: nombres con sufijos, estación frente a distancia lateral, tipo GameObject/Transform y conteo que incluía el objeto fuente. Una prueba añadida requirió sustituir una API de identidad retirada por la compatible con el Unity instalado. Las corridas finales recompilaron y aprobaron todas las pruebas.

El arranque inicial estuvo impedido por el proyecto abierto; se continuó tras el cierre confirmado por el usuario. No hay verificaciones requeridas bloqueadas al cierre. Los logs de Unity contienen advertencias de módulos rígidos y puertas técnicas de los ejemplos, sin fallo de ejecución ni shaders de error detectados por la validación.

La apariencia es de prototipo. El retorno no crea topología de red ni calcula trayectorias de vehículos. El daño no valida intersecciones con sendas/cocheras/pintura y el bloqueo depende de los colliders de los bloques; la calzada base sigue físicamente intacta. Los escombros de puente son decorativos. No se ejecutó el consumidor HDRP, QA de vehículos, publicación ni certificación de rendimiento; esas actividades quedan fuera de este ciclo URP.

Los resultados estructurados por tarea figuran en `docs/plans/evidence/FEAT-03bdc3de-6f5c-433f-9aa0-585e01b21e6b/TASK_RESULTS-2026-10-27.yaml`. Este cierre registra el trabajo de la sesión actual; no inventa asignaciones ni aprobaciones de las sesiones antiguas del orquestador.
