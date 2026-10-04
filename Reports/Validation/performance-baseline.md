# Línea base de rendimiento — demo URP

- Escena analizada: `Assets/TramaRoads/Scenes/VisualDemo.unity` (D:\PROYECTOS\Games\Roads\Unity\TramaRoadsURP\Assets\TramaRoads\Scenes\VisualDemo.unity)
- Unity: 6000.6.3f1
- Fecha de análisis UTC: 2026-09-29T00:08:35.3409019Z
- Validez de datos: **VÁLIDA**
- Alcance: jerarquías `__TramaGenerated` de los `RoadSection` de la escena guardada.
- Las métricas describen complejidad estática; no son mediciones de tiempo de CPU/GPU ni draw calls del Player.

## Medidas agregadas

| Métrica | Medición |
| --- | ---: |
| Secciones viales | 3 |
| GameObjects generados (incluye cada raíz `__TramaGenerated`) | 68 |
| MeshFilters | 64 |
| MeshFilters renderizados | 17 |
| MeshFilters fuente sin renderer | 47 |
| Renderers totales | 17 |
| Renderers activos y habilitados | 17 |
| Materiales únicos referenciados por renderers activos | 7 |
| Vértices por instancia de MeshFilter | 1,376 |
| Vértices en mallas renderizadas | 740 |
| Vértices en mallas fuente sin renderer | 636 |
| Triángulos por instancia de MeshFilter | 1,050 |

Los GameObjects, MeshFilters, vértices y triángulos incluyen objetos inactivos bajo la raíz generada; el conteo de renderers activos y materiales únicos activos excluye renderers deshabilitados o inactivos. Las mallas fuente sin renderer conservan semántica y colisión después del batching, pero ocupan memoria. Una malla reutilizada se cuenta por cada MeshFilter que la presenta. El conteo de renderers sirve como indicador de granularidad, no equivale a draw calls: influyen submallas, pases, sombras, instancing y batching.

## Medición por sección

| Sección | Forma | Carriles | Ancho calzada (m) | GameObjects | MeshFilters | Fuente sin renderer | Renderers | Activos | Materiales únicos | Vértices | Triángulos |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Trama Roads Demo/01 - Calle con sendas y límite | Straight | 2 | 6 | 43 | 41 | 32 | 9 | 9 | 7 | 812 | 406 |
| Trama Roads Demo/02 - Curva circular conectada | CircularCurve | 2 | 6 | 11 | 10 | 6 | 4 | 4 | 4 | 408 | 566 |
| Trama Roads Demo/03 - Salida recta conectada | Straight | 2 | 6 | 14 | 13 | 9 | 4 | 4 | 4 | 156 | 78 |

## Datos inválidos

Ninguno detectado por este analizador.

## Límites provisionales propuestos — no aprobados y no usados como criterio de aprobación

Estos valores son propuestas para discutir y medir en hardware objetivo. No cambian el estado de validez ni hacen fallar el analizador.

| Caso | Propuesta provisional | Estado |
| --- | --- | --- |
| Tramo recto simple de 30 m, ya horneado | Hasta 8 renderers activos | Pendiente de ratificación; medir con marcas y accesorios representativos |
| Demo visual completa | Hasta 8 materiales únicos activos | Pendiente de ratificación; perfiles visuales pueden requerir más |
| Previsualización de un tramo sencillo en Editor | Objetivo orientativo de 100 ms o menos | Requiere instrumentación temporal y hardware fijado |
| Escena de barrio de 1 km | Sin umbral todavía | Definir después de perfilar un build y fijar resolución, hardware y calidad |

## Recomendaciones para reducir draw calls

- El batching por sección y material ya agrupa marcas, sendas, veredas, cordones y carteles; confirmar su reducción de draw calls en un build con Frame Debugger.
- Reducir o serializar aparte las mallas fuente sin renderer cuando una fase de horneado pueda preservar semántica y colliders sin duplicar geometría visual.
- Hornear geometría estática en zonas de tamaño controlado para equilibrar culling y cantidad de renderers; mantener colisiones en mallas simplificadas independientes.
- Reutilizar materiales compartidos y evitar crear instancias de Material durante la generación. Usar instancing para accesorios repetidos cuando el perfilado confirme beneficio.
- Confirmar draw calls, pases y coste CPU/GPU con Unity Profiler o Frame Debugger en un build; este informe no pretende sustituir esas mediciones.
