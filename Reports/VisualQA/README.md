# Revisión visual de Trama Roads

**Actualizado:** 2026-10-04. **Entorno de las 52 capturas de red actuales:** Unity 6000.6.4f1, URP/HDRP 17.6.0, Direct3D 11, 1280 × 720. Se regeneraron en los consumidores de aceptación separados, reutilizando sus Library ya importadas. La importación limpia del ciclo anterior es evidencia histórica, no una nueva importación limpia de estos cambios. La evidencia anterior de esquinas está en `History/2026-10-03-before-curb-junction-fixes`.

## Barrio y catálogo estructural

Los dos consumidores generan el mismo barrio de 16 secciones y 996 m, con T/X, elevación, depresión, cuatro tipos de puente y tres tipos de túnel. Hay 9 estructuras, cinco entradas de cochera, un cruce de vías a distinto nivel sin conexión de red y un túnel con Terrain excavado. La geometría y los modelos son de prototipo.

| Cámara | URP día | URP noche | HDRP día | HDRP noche |
| --- | --- | --- | --- | --- |
| Elevada | [Imagen](network-urp-day-overview.png) | [Imagen](network-urp-night-overview.png) | [Imagen](network-hdrp-day-overview.png) | [Imagen](network-hdrp-night-overview.png) |
| Cruce T | [Imagen](network-urp-day-junctions.png) | [Imagen](network-urp-night-junctions.png) | [Imagen](network-hdrp-day-junctions.png) | [Imagen](network-hdrp-night-junctions.png) |
| Peatonal | [Imagen](network-urp-day-pedestrian.png) | [Imagen](network-urp-night-pedestrian.png) | [Imagen](network-hdrp-day-pedestrian.png) | [Imagen](network-hdrp-night-pedestrian.png) |
| Conducción | [Imagen](network-urp-day-driving.png) | [Imagen](network-urp-night-driving.png) | [Imagen](network-hdrp-day-driving.png) | [Imagen](network-hdrp-night-driving.png) |
| Cruce X | [Imagen](network-urp-day-cross.png) | [Imagen](network-urp-night-cross.png) | [Imagen](network-hdrp-day-cross.png) | [Imagen](network-hdrp-night-cross.png) |
| Bajo puente | [Imagen](network-urp-day-bridge.png) | [Imagen](network-urp-night-bridge.png) | [Imagen](network-hdrp-day-bridge.png) | [Imagen](network-hdrp-night-bridge.png) |
| Interior del túnel | [Imagen](network-urp-day-tunnel.png) | [Imagen](network-urp-night-tunnel.png) | [Imagen](network-hdrp-day-tunnel.png) | [Imagen](network-hdrp-night-tunnel.png) |
| Entrada de cochera | [Imagen](network-urp-day-driveways.png) | [Imagen](network-urp-night-driveways.png) | [Imagen](network-hdrp-day-driveways.png) | [Imagen](network-hdrp-night-driveways.png) |
| Esquina T cercana | [Imagen](network-urp-day-tee-corner.png) | [Imagen](network-urp-night-tee-corner.png) | [Imagen](network-hdrp-day-tee-corner.png) | [Imagen](network-hdrp-night-tee-corner.png) |
| Esquina X cercana | [Imagen](network-urp-day-cross-corner.png) | [Imagen](network-urp-night-cross-corner.png) | [Imagen](network-hdrp-day-cross-corner.png) | [Imagen](network-hdrp-night-cross-corner.png) |
| Cordón cercano | [Imagen](network-urp-day-curb-close.png) | [Imagen](network-urp-night-curb-close.png) | [Imagen](network-hdrp-day-curb-close.png) | [Imagen](network-hdrp-night-curb-close.png) |

`Tools/Invoke-Unity.ps1 -Action Network` y su equivalente HDRP reconstruyen, validan y capturan las escenas. La captura usa un target HDR lineal y conversión explícita a PNG sRGB. La prueba de gris lineal 0,18 entrega 0,4627 frente a 0,4614 esperado; ambos informes de codificación pasan. La exposición HDRP diurna es EV100 14, con sol de 80.000 lux. El perfil nocturno usa EV100 4,5; las luminarias son ejemplos, no una solución de iluminación de producción.

## Evaluación de este ciclo

- Se revisaron las doce vistas nuevas cercanas de T/X/cordón. Los contornos diurnos muestran retornos redondeados y una banda exclusiva de cordón, sin los dientes de la malla anterior. La esquina interior de vereda también sigue su retorno. Comparación en URP: [X anterior](History/2026-10-03-before-curb-junction-fixes/network-urp-day-cross-corner.png) y [X corregida](network-urp-day-cross-corner.png).
- Las vistas nocturnas HDRP de T y cordón son demasiado oscuras para certificar detalle cercano. La revisión de geometría se sustenta en día, las 135 pruebas y las sondas de colliders; el acabado nocturno sigue pendiente. Una captura estática no certifica ausencia de parpadeo en todo recorrido.
- De día se leen las calzadas, líneas, sendas y bordes. Las capturas no presentan el color de error de shader.
- Las vistas de puente muestran tablero, vigas, apoyos y una vía inferior independiente. Los detalles, material de hormigón/acero y contexto requieren arte final.
- El túnel mantiene libre la calzada; la envolvente y luminarias son visibles. Las facetas, juntas, cambios de iluminación y transición del portal requieren revisión artística.
- La noche URP permite leer mejor asfalto, bordes y marcas después de corregir las luces adicionales de Forward+. HDRP mejora especialmente en el túnel; conducción y bajo puente conservan grandes áreas oscuras. No se aprueba el acabado nocturno ni la equivalencia fotométrica entre pipelines. Ver [comparación nocturna](night-lighting-cycle.md).
- El rebaje de cochera conserva el pavimento y abre el cordón, con transiciones en ambos extremos. El contexto de la demo no incluye garajes ni una validación de accesibilidad.
- La imagen del catálogo Blender se conserva en [structure-catalog-blender.png](structure-catalog-blender.png); muestra 17 modelos originales, no modelos finales AAA.

## Demo anterior y superficies

La cadena anterior conserva [día URP](visual-demo-urp-day.png), [noche URP](visual-demo-urp-night.png), [charcos URP](visual-demo-urp-puddles.png) y [demo HDRP](visual-demo-hdrp.png), recapturadas en el ciclo de superficies del 2026-10-03. `-Action Verify` valida esa cadena; `-Action DayNight` genera sus tres vistas URP.

Los shaders propios de URP y HDRP usan máscara localizada de charcos, clear coat, suavidad y reducción de micro normal, con iluminación/probes reales y sin emisión artística. HDRP comparte su respuesta en color, profundidad y motion vectors. HDRP/Lit sigue como fallback sin máscara localizada. La comparación controlada HDRP del ciclo del 2026-10-03 registra 357 píxeles cambiados dentro del rectángulo proyectado del asfalto y cero fuera con tolerancia ≥8/255; no se repitió en este ciclo ni es una segmentación exacta o certificación de SSR.

Las siguientes cuatro capturas conservan cámara y luz dentro de cada pipeline y cambian sólo el estado de la calle:

| Estado | URP | HDRP |
| --- | --- | --- |
| Seco | [Imagen](network-urp-surface-dry.png) | [Imagen](network-hdrp-surface-dry.png) |
| Humedad | [Imagen](network-urp-surface-wet.png) | [Imagen](network-hdrp-surface-wet.png) |
| Tierra | [Imagen](network-urp-surface-dirt.png) | [Imagen](network-hdrp-surface-dirt.png) |
| Humedad y charcos | [Imagen](network-urp-surface-puddles.png) | [Imagen](network-hdrp-surface-puddles.png) |

La comparación cuantitativa del ciclo del 2026-10-03 observó cambios visibles en seco/húmedo, seco/tierra y húmedo/charcos en ambos pipelines. `Reports/Validation/surface-state-comparison.json` conserva esa evidencia histórica; no mide las capturas actuales y cubre toda la imagen, sin demostrar equivalencia física. Las fuentes de color tienen 1254 × 1254 px; los normal/AO derivados de v1 no describen el relieve de asfalto v2. La máscara de charcos se repite visiblemente a 2 m. Separar su escala, crear PBR coherente/seamless y agregar desgaste sigue pendiente.

Las capturas verifican el prototipo y permiten continuar la revisión. La aceptación AAA queda pendiente de materiales finales seamless, iluminación nocturna, ajuste artístico entre pipelines, accesibilidad y rendimiento en el hardware de destino. El menú se comprobó mediante tests y creación real de objetos; no hay captura automatizada de su ventana o menú contextual.
