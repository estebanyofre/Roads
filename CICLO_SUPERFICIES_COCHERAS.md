# Trama Roads — superficies, noche y entradas de cochera

**Inicio y cierre:** 2026-10-03. **Estado:** prototipo funcional verificado, con agentes Luna Max y revisión de integración por el agente principal. AAA pendiente.

Base preservada: Unity 6000.6.4f1, URP/HDRP 17.6.0, 106 pruebas EditMode PASS, demos de 996 m y builds Windows64 verificados. La aprobación AAA continúa pendiente. Este archivo registra el ciclo autorizado por «continuar con el plan realizar lo más que se pueda».

## Entregables y aceptación

- [x] Shader HDRP propio con charcos localizados y contrato RoadSurfaceProfile; color/profundidad/motion vectors comparten respuesta. Comparación de cobertura PASS: 357 píxeles interiores con Δ≥8/255 y cero exteriores.
- [x] HDRP/Lit como fallback explícito, sin usarlo como evidencia de charcos.
- [x] Cuatro estados comparables por pipeline, con controles independientes; 40 capturas de barrio y medidas de sólo lectura.
- [x] Rig nocturno y variante Forward+ URP mejoran legibilidad en ambos pipelines. Conducción/bajo puente HDRP aún oscuros; arte final pendiente.
- [x] Entradas de cochera por sección: varias instancias, lados independientes, rebaje de cordón y rampa de vereda, compatibles con el trazado 3D. Cinco muestras en el barrio y seis pruebas específicas; nivel de prototipo.
- [x] Validar intervalos, datos no finitos y geometría; conservar escenas anteriores sin cambios con lista vacía/null. Transición mínima técnica 0,1 m; cualquier solape positivo del mismo lado se rechaza y conserva la última geometría.
- [x] Nueva textura de asfalto de prueba generada con imagegen, guardada en el workspace con prompt, dimensiones reales y procedencia. V2 mide 1254², sin reescalado; no certificada seamless ni PBR medida.
- [x] Asfalto v2 integrado a 2 m y revisado cerca. Fuentes v1 conservadas; máscara periódica visible y normal/AO provisionales, gate material abierto.
- [x] Regresión final 112/112 y Verify/Network/creación desde conexión PASS URP/HDRP después de congelar el código.
- [x] Capturas revisadas, builds Windows64 PASS, render standalone confirmado; demos principales sincronizadas y documentación actualizada.

## Trabajo paralelo

| Responsable | Alcance exclusivo |
| --- | --- |
| hdrp_puddles_cycle | Shader/helper del consumidor HDRP, builder HDRP, adaptador neutral y pruebas de superficie si hacen falta |
| driveway_sections_cycle | Datos de entradas, malla de sección y pruebas específicas; guía de uso |
| night_visual_cycle | Rig nocturno y captura en NetworkDemoBuilder; informe visual |
| Agente principal | Textura, integración de cambios, ejecución Unity, revisión visual, builds y registro |

No ejecutar dos editores sobre el mismo consumidor. Los agentes no ejecutan Unity: el agente principal centraliza las validaciones. Evitar editar los archivos asignados a otro agente.

## Estado para retomar

El código está congelado y no quedan editores ni players de validación abiertos. HDRP conserva `_TramaPuddle*` y MaterialPropertyBlock, sin referencias de ensamblados SRP en Core. Las entradas son optativas y no se presentan como solución normativa de accesibilidad. El menú de conexión previamente implementado se conserva.

Evidencia final: [surfaces-driveways-cycle.md](Reports/Validation/surfaces-driveways-cycle.md), XML 112/112, comparación localizada HDRP, cuatro estados, 40 capturas, builds y muestras CPU. Demos sincronizadas: 74 archivos URP/84 HDRP, hashes iguales y cero GUID sin resolver en YAML copiado. El checker no recorre todos los campos transitivos del template. Baseline anterior archivado en `Reports/Validation/History/2026-10-03-before-surfaces-cycle` y `Reports/VisualQA/History/2026-10-03-before-surfaces-cycle`.

Siguiente alcance: transición de ancho/carriles y finales de calle; después tipos de vereda y mejoras de creación/preview. Mantener separados PBR seamless/coherente, escala de charcos, noche HDRP, recorrido/GPU, normativa y publicación. La auditoría de referencias antiguas del template URP se registra por separado. No repetir la regresión/build sin nuevos cambios o fallos; actualizar este registro y PLAN_IMPLEMENTACION.md al cerrar el siguiente ciclo.
