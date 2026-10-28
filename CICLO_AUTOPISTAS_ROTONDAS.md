# Rulos, ramales, rotondas y sectores — 0.3.0-preview.1

Actualizado: 2026-10-28. Unity 6000.6.7f1, URP/HDRP 17.6.0. Implementación con agentes GPT-6.1 Terra Medium y revisión principal.

## Funciones implementadas

- Trazado compuesto de rectas, arcos y clotoides; perfil transversal por estación y muestreo compartido para superficie, pintura, colisiones y carriles.
- Salidas e incorporaciones de uno o dos carriles, carril auxiliar, separación progresiva, zona triangular y conexión con ramales/colectoras. La calle original conserva identidad y conexiones.
- Rulos de ambos lados, preset de 270°, radio/ángulo/transiciones editables, perfiles verticales y colisiones. La edición de medidas conserva el anclaje del ramal.
- Rotondas convencionales de uno a cuatro carriles y tres a ocho accesos, entradas/salidas asimétricas, islas con colisión, movimientos configurables y cambios entre carriles adyacentes.
- Red esquema 3 con migración desde esquema 2, identificadores persistidos, grafo dirigido separado del orden de reconstrucción y ciclos de circulación válidos.
- Validación previa y conservación de la geometría anterior ante errores; creación, edición, eliminación y reconstrucción con Deshacer/Rehacer.
- Sectores de 512 m, clipping de tramos largos, piezas atómicas completas, mallas locales agrupadas por material/estado, colisión independiente del LOD y manifiesto de conectividad.
- Cargador aditivo asíncrono con margen de descarga, estado de disponibilidad de carriles y desplazamiento de origen sin regenerar mallas.
- Ejemplos URP/HDRP de 10 km de ejes de secciones, dos rulos, cuatro ramales y cuatro rotondas. Las rotondas son fixtures separados de la autopista; longitudes de superficies de ramales y anillos no se suman a los 10 km.
- Manual, herramientas de captura, prueba funcional de streaming en player y benchmark rasterizado con estados día/noche y seco/mojado.

## Evidencia

| Comprobación | Resultado |
| --- | --- |
| Regresión desde instalables | 322/322 en URP y 322/322 en HDRP; `Reports/Validation/UserRelease20261028/0.3.0-preview.1/{urp,hdrp}/upm-*-editmode-results.xml` |
| Capturas de geometría/materiales | 22 capturas de 1920 × 1080 en `Reports/VisualQA/highway-*` |
| Integridad UPM | PASS, 367 archivos y 189 GUID; `Reports/Validation/upm-archive-integrity-2026-10-28.json` |
| Horneado y conservación de estados | PASS en URP/HDRP; `highway-{pipeline}-world-final.log` |
| Builds, streaming e instalación desde tarballs | PASS en ambos pipelines; [entrega](Reports/Validation/UserRelease20261028/0.3.0-preview.1/README.md) |
| Rendimiento 1080p60 y presupuesto incremental | Frame p95 <16,67 ms observado en los 16 escenarios renderizados; certificación incremental PENDIENTE |
| Aprobación visual AAA | PENDIENTE; materiales y escena de referencia provisionales |

## Uso y límites

Consultar [guía de autopistas](Packages/com.tramaroads.core/README.Highways.md), [ejemplo y mediciones](Packages/com.tramaroads.core/README.HighwayDemo.md) y [manual](Packages/com.tramaroads.core/Documentation~/UserManual.md).

La conectividad no simula tráfico ni prioridades. Las rotondas requieren un plano horizontal y resuelven las pendientes en sus aproximaciones. Los sentidos heredados desconocidos deben configurarse antes de incorporarlos al grafo dirigido. El horneado exige escenas guardadas y escala mundial unitaria. Rechaza colliders convexos y referencias de iluminación/probes que no puede transferir sin pérdida; la iluminación se prepara después del bake. La previsualización no modifica Terrain.

Las mediciones del player registran CPU/GPU, llamadas de dibujo, memoria y pausas cuando los contadores están disponibles. No certifican el percentil 95 incremental: faltan replay pareado, igualdad de residencia de sectores y comprobación visual de los estados mojado/nocturno. Las capturas de editor y las pruebas sin dispositivo gráfico no validan rendimiento. No se declara aprobado el objetivo de 60 FPS.

Quedan fuera simulación de tráfico, rotondas turbo, distribuidores completos automáticos y arte final. La preparación implementada requiere validación de rendimiento y aprobación visual en el juego de destino antes de considerarse producción AAA.
