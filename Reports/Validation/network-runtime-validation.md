# Trama Roads — muestra standalone final

**Fecha:** 2026-10-04. **Resultado:** render y costo CPU de envío del ciclo de cordones/cruces/perfiles verificados; GPU, draw calls y presupuesto AAA pendientes. El informe del 2026-10-03 está archivado en `History/2026-10-03-before-curb-junction-fixes`.

Windows64 Development, Unity 6000.6.4f1, URP/HDRP 17.6.0 y D3D11. Hardware: NVIDIA RTX 3050 Laptop, Ryzen 7 4800H, 16 procesadores lógicos y 32.173 MB de RAM. Las muestras se ejecutaron por separado, después de terminar ambas builds, desde una cámara elevada fija a 1280 × 720. Cada una tuvo 90 frames de preparación y 240 de muestra.

La ventana oculta no entregó draw calls positivos. El script repitió mediante `RenderPipeline.StandardRequest`. El resultado final exige 240 callbacks de la cámara, píxeles no uniformes, renderers de calles dentro del frustum, una diferencia visible al ocultarlos y una captura PNG reciente. Las dos imágenes fueron inspeccionadas: muestran la red y sus estructuras, sin el color de error de shader. El conteo de renderers dentro del frustum incluye los distintos LOD; no equivale a objetos efectivamente dibujados ni draw calls.

| Medida | URP | HDRP |
| --- | --- | --- |
| CPU dentro de SubmitRenderRequest, media | 0,857 ms | 1,821 ms |
| CPU dentro de SubmitRenderRequest, p95 | 0,996 ms | 2,008 ms |
| Muestras de envío / callbacks de cámara | 240 / 240 | 240 / 240 |
| Píxeles muestreados distintos del fondo | 7.560 / 14.400 | 7.647 / 14.400 |
| Muestras de píxeles distintas al ocultar las calles | 212 | 530 |
| MeshRenderers de secciones dentro del frustum | 664 | 664 |
| Memoria asignada reportada por Unity antes del readback | 149.438.071 bytes | 217.269.450 bytes |
| GPU / draw calls | No disponibles | No disponibles |

El cronómetro mide tiempo de pared dentro de la llamada de envío CPU, que puede incluir esperas. **No mide ejecución GPU, presentación de ventana ni FPS de la escena.** `meanFrameMs` y `p95FrameMs` describen el bucle del player y no se usan como costo de render. GPU y draw calls se guardan como `-1` con sus indicadores de disponibilidad en falso. La memoria no es VRAM ni RSS del proceso. Es una muestra de prototipo, sin control de carga externa ni recorrido completo. URP usa calidad PC con lodBias 2; HDRP Ultra con lodBias 1: no se presenta como una comparación a idéntica calidad visual.

Evidencia final: [JSON URP](network-runtime-urp.json), [PNG URP](network-runtime-urp.render.png), [JSON HDRP](network-runtime-hdrp.json), [PNG HDRP](network-runtime-hdrp.render.png). Timestamps UTC del 2026-10-04: URP 21:37:18; HDRP 21:38:23. Los players se ejecutaron secuencialmente después de terminar ambas builds. Las dos imágenes se inspeccionaron después de su generación. No se interpreta la diferencia entre muestras como una mejora de rendimiento: no hay control de carga externa ni idéntica calidad entre pipelines.

## Reparación del ciclo anterior, preservada

El 2026-10-02, la primera captura standalone mostró envolventes descartadas demasiado pronto en HDRP. El grupo anterior tenía detalle a 0,55 y proxy a 0,12; este último valor descartaba toda la estructura. `lod1ScreenRelativeHeight` define ahora la transición de detalle a proxy y el último LOD tiene umbral 0. Se conservan dos regresiones para umbrales descendentes y cobertura de tablero, paredes y techo. Ese ciclo cerró con 106 pruebas; superficies/cocheras con 112 y el actual con 135/135 PASS.

Después de aquel cambio se regeneraron las escenas, builds y muestras de ambos pipelines, y se sincronizaron las demos principales. Es evidencia histórica; este ciclo preservó las cinco escenas principales sin sobrescribirlas y validó en CleanAcceptance. [Hashes preservados](main-scenes-preserved-curb-cycle.json). Las mallas guardadas requieren **RoadNetwork > Rebuild road network** para adoptar las correcciones geométricas actuales; las estructuras antiguas requieren Build/Update para adoptar el LOD. Las pruebas y capturas de la reparación anterior están en [History/2026-10-02-before-LOD-fix](History/2026-10-02-before-LOD-fix).

URP registra mensajes informativos sobre shaders Gaussian/Bokeh Depth of Field y Panini Projection eliminados de la build; esos efectos no están activos en la muestra. HDRP registra una advertencia al asignar su sistema de reflexión durante el inicio. No se observaron excepciones ni materiales de calle con shader de error. El detalle y la silueta de los proxies aún requieren arte final; el render offscreen no valida una respuesta SSR de producción ni toda la escena nocturna.

Para reproducir después de una nueva build:

```powershell
.\Tools\Invoke-NetworkBenchmark.ps1 -Pipeline urp
.\Tools\Invoke-NetworkBenchmark.ps1 -Pipeline hdrp
```

No repetir estas muestras salvo cambios, nuevos fallos o una medición con condiciones controladas. Para cerrar el gate de producción faltan GPU/draw calls disponibles, recorrido peatonal/vehicular, día/noche, resoluciones objetivo y presupuesto en hardware definido.
