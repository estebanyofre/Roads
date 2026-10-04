# Trama Roads — muestra standalone final

**Fecha:** 2026-10-02. **Resultado:** render y costo CPU de envío verificados; GPU, draw calls y presupuesto AAA pendientes.

Windows64 Development, Unity 6000.6.4f1, URP/HDRP 17.6.0 y D3D11. Hardware: NVIDIA RTX 3050 Laptop, Ryzen 7 4800H, 16 procesadores lógicos y 32.173 MB de RAM. Las muestras se ejecutaron por separado, después de terminar ambas builds, desde una cámara elevada fija a 1280 × 720. Cada una tuvo 90 frames de preparación y 240 de muestra.

La ventana oculta no entregó draw calls positivos. El script repitió mediante `RenderPipeline.StandardRequest`. El resultado final exige 240 callbacks de la cámara, píxeles no uniformes, renderers de calles dentro del frustum, una diferencia visible al ocultarlos y una captura PNG reciente. Las dos imágenes fueron inspeccionadas: muestran la red y sus estructuras, sin el color de error de shader. El conteo de renderers dentro del frustum incluye los distintos LOD; no equivale a objetos efectivamente dibujados ni draw calls.

| Medida | URP | HDRP |
| --- | --- | --- |
| CPU dentro de SubmitRenderRequest, media | 0,843 ms | 1,859 ms |
| CPU dentro de SubmitRenderRequest, p95 | 0,998 ms | 2,139 ms |
| Muestras de envío / callbacks de cámara | 240 / 240 | 240 / 240 |
| Píxeles muestreados distintos del fondo | 7.600 / 14.400 | 7.646 / 14.400 |
| Muestras de píxeles distintas al ocultar las calles | 311 | 523 |
| MeshRenderers de secciones dentro del frustum | 664 | 664 |
| Memoria asignada reportada por Unity antes del readback | 146.276.957 bytes | 203.887.985 bytes |
| GPU / draw calls | No disponibles | No disponibles |

El cronómetro mide tiempo de pared dentro de la llamada de envío CPU, que puede incluir esperas. **No mide ejecución GPU, presentación de ventana ni FPS de la escena.** `meanFrameMs` y `p95FrameMs` describen el bucle del player y no se usan como costo de render. GPU y draw calls se guardan como `-1` con sus indicadores de disponibilidad en falso. La memoria no es VRAM ni RSS del proceso. Es una muestra de prototipo, sin control de carga externa ni recorrido completo. URP usa calidad PC con lodBias 2; HDRP Ultra con lodBias 1: no se presenta como una comparación a idéntica calidad visual.

Evidencia final: [JSON URP](network-runtime-urp.json), [PNG URP](network-runtime-urp.render.png), [JSON HDRP](network-runtime-hdrp.json), [PNG HDRP](network-runtime-hdrp.render.png). Timestamps UTC: URP 23:56:53; HDRP 23:57:21.

## Reparación encontrada durante la revisión

La primera captura standalone mostró envolventes de túneles y puentes descartadas demasiado pronto en HDRP. El grupo anterior tenía detalle a 0,55 y proxy a 0,12; este último valor descartaba toda la estructura por debajo de ese tamaño de pantalla. Ahora `lod1ScreenRelativeHeight` define la transición de detalle a proxy y el último LOD tiene umbral 0. La cámara conserva su culling normal. Se agregaron dos regresiones para umbrales descendentes y cobertura de tablero, paredes y techo; la suite final tiene 106/106 PASS.

Se regeneraron las escenas, builds y muestras de ambos pipelines después del cambio. Las demos principales también se actualizaron y sus hashes coinciden con las copias de aceptación. Las estructuras guardadas fuera de esas demos requieren Build/Update para adoptar el nuevo LOD. Las pruebas y capturas anteriores están en [History/2026-10-02-before-LOD-fix](History/2026-10-02-before-LOD-fix).

URP registra mensajes informativos sobre shaders Gaussian/Bokeh Depth of Field eliminados de la build; esos efectos no están activos en la muestra. El código de URP 17.6.0 los emite con `LogType.Log`. No se observaron excepciones ni materiales de calle con shader de error. El detalle y la silueta de los proxies aún requieren arte final.

Para reproducir después de una nueva build:

```powershell
.\Tools\Invoke-NetworkBenchmark.ps1 -Pipeline urp
.\Tools\Invoke-NetworkBenchmark.ps1 -Pipeline hdrp
```

No repetir estas muestras salvo cambios, nuevos fallos o una medición con condiciones controladas. Para cerrar el gate de producción faltan GPU/draw calls disponibles, recorrido peatonal/vehicular, día/noche, resoluciones objetivo y presupuesto en hardware definido.
