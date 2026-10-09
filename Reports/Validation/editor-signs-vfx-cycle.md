# Trama Roads — cierre funcional de editor, señales y VFX

**Inicio:** 2026-10-08. **Actualizado:** 2026-10-09. Unity 6000.6.4f1, URP/HDRP 17.6.0, Windows. **Estado:** funcionalmente validado; arte final/AAA y presupuesto GPU pendientes. Objetivo: URP 1920 × 1080 / 60 FPS, mínimo CPU/GPU sin definir.

## Implementación validada

- `RoadColliderSettings` y colliders heredados desde conexiones libres, ramas T/X y estructuras, con Undo/Redo.
- Elevación +3 m y depresión −3 m de 60 m en menú; posición/pendiente del extremo preservadas. Túneles y puentes elegibles por estilo.
- Carteles circulares rojo/blanco/negro y pintura blanca circular por carril/sentido, combinables y sobre el recorrido 3D. Conflictos de señales se validan antes de reemplazar geometría.
- Auto-refresh diferido 0,2 s, cola segura desde OnValidate, agrupación por red, superficie sin reemplazo de mallas, protección de Terrain y Undo/Redo. La carga inicial no reconstruye. Prueba de sesión con Domain Reload Disabled; Asset Store Validator pendiente.
- Final recto independiente con colliders, seguimiento de sección, rechazo de puerto ocupado y limpieza que libera el puerto. No es un retorno vehicular ni transición de carriles.
- Lluvia, aerosol y polvo independientes, reserva 8–512 partículas (128 inicial), registro de ruedas limitado/reciclado, distancia/vida útil y cero colliders. Ondas con máscara/escala/umbral de charcos compartidos y oclusión bajo techos; aerosol/polvo con profundidad suave.
- Caché del perfil vertical no serializado: evita listas temporales al consultar repetidamente la rasante. Detecta cambios exactos de valores, referencias, orden y longitud del tramo; datos autorables para el hilo principal, sin compartir perfiles mutables con Jobs.

## Pruebas y capturas

**189/189 por pipeline al 2026-10-09, cero fallos/omisiones**, incluidas las 135 anteriores y las 28 originales. XML por pipeline en `EditorSigns20261008`; comparación en `editor-signs-regression.json`. Dos pruebas del caché verifican las ediciones y 2000 consultas sin asignaciones tras calentamiento. Tres fixtures de superficies ahora escogen aliases del pipeline activo conservando sus IDs. El caso de VFX expresa pendiente con `RoadVerticalProfile`, respetando el giro horizontal del transform. Se corrigieron winding de glifos y serialización de referencias de mallas durante Redo.

18 capturas editor/señales/VFX, nueve por pipeline, y 16 capturas PBR, ocho por pipeline, del 2026-10-08 en `../VisualQuality/PBR-v1`. Shaders sin errores y revisión manual de señal, pintura, superficies y efectos. El detector de contenido usa colores reales porque una textura gris válida puede ocupar menos de 25 bins RGB gruesos. La imagen diagnóstica se guarda antes de un fallo; el informe PASS se escribe tras todos los controles.

QA recarga el perfil persistente tras sustituir la escena; no retiene referencias descargadas durante importación. El include HDRP se adapta a la carpeta Assets únicamente en el consumidor aislado; el paquete conserva su ruta UPM.

## Fuentes y entrega visual

ImageGen produjo asfalto/vereda nuevos a 1254 px: se conservan sin reescalar y sin aprobación. Cuatro conjuntos posteriores originales de Blender contienen **16 mapas nativos 2048 px**, albedo/normal/máscara/altura a escala 2 m. Fuente editable y manifiesto por canal; altura independiente del color, AO de cavidad artístico. Diagnósticos de hashes/canales/imágenes PASS con cero fallos estructurales.

Los candidatos siguen fuera de Packages. Compresión BC7/BC5, mipmaps, repetición/desgaste, probes, día/noche, metal y rendimiento siguen abiertos. Los materiales históricos permanecen para preservar referencias. `approved-assets.json` vacío; exportación final rechaza recursos no revisados o cambiados. Rechazo de los ocho materiales URP comprobado. `-DevelopmentPreview` es solo preview interna; los tarballs 0.1.1-preview.1 anteriores no incluyen este ciclo.

## Build y rendimiento

Windows64 Development/D3D11 PASS, reconstruida el 2026-10-09: **16 secciones / 996 m**, lluvia y contactos sintéticos de ruedas para agua/polvo. 197.556.513 bytes, tres advertencias del build. La creación de la escena además registra pendientes superiores al umbral provisional y ajuste de puertas técnicas. Build y escena de QA; no reemplazan el barrio principal. `EditorSigns20261008/vfx-build-urp.md`.

`vfx-runtime-urp-1080-cache.json` y PNG del 2026-10-09: offscreen 1920 × 1080 confirmado por 240 callbacks y comparación al ocultar geometría vial. 16 controladores, **689 partículas de máximo total 2048** en la muestra. Ryzen 7 4800H / RTX 3050 Laptop / D3D11. CPU `SubmitRenderRequest` medio/p95 **1,040/1,358 ms**. **GPU, draw calls y veredicto de 60 FPS no disponibles**. Los tiempos de bucle/envío no son FPS de una partida ni coste GPU. Vista estacionaria, contactos sintéticos y materiales de prototipo: no valida PBR final, conducción o vehículo físico.

La primera muestra coincidió con capturas del editor; se archivó en `History/2026-10-08-vfx-concurrent` y se repitió al finalizar. La muestra aislada del 2026-10-08 permanece en `vfx-runtime-urp-1080.json` (704 partículas, CPU de envío 1,286/1,757 ms). Las diferencias entre ejecuciones no constituyen una comparación controlada del caché. Falta perfil visible en hardware de referencia, recorrido y presupuesto CPU/GPU/overdraw de una build representativa.

## Preservación y continuidad

Base Git `70055bc`. La comprobación inicial del 2026-10-08 registró 28/28 hashes iguales. Al cierre del 2026-10-09, **27/28 coinciden con el respaldo inicial**: NetworkDemo URP tiene otro hash y fecha local de modificación 2026-10-08 17:24:35. Un hash no determina su autoría. Se conserva la escena actual fuera del commit, sin restaurarla ni atribuir sus cambios. `editor-signs-user-preserved.json` registra la discrepancia. Los harnesses solo escribieron en CleanAcceptance; no se ejecutó una acción de guardado/reconstrucción del consumidor principal.

Guías: `../../PUBLICAR_ASSET_STORE.md`, `../../GUIA_EDICION_CALLES.md`, `../../GUIA_VFX.md`, API/edición en Documentation~ de Core. Retomar `CICLO_VISUALES_VFX.md`: arte, probes/noche, compresión, iluminación física/refracción/orden transparente y GPU. Luego transiciones, dividir/unir, reglas compartidas, accesibilidad/normativa, runtime y publicación. Plan original y AAA aún no cerrados.
