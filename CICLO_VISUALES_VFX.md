# Trama Roads — materiales finales y VFX

**Inicio:** 2026-10-08. **Actualizado:** 2026-10-09. **Estado:** en curso. Objetivo: PC Windows, URP, 1920 × 1080, 60 FPS; HDRP sigue incluido en la validación visual.

## Decisión de producto

La entrega visual final solo incluirá recursos aprobados para producción. No cambiar la etiqueta de los materiales anteriores a «AAA». La historia, fuentes y escenas del usuario se conservan: retirarlos de la entrega final no implica borrar referencias de sus escenas antes de disponer de reemplazos verificados.

El catálogo `Reports/VisualQuality/approved-assets.json` empieza vacío. No hay materiales ni texturas aprobados como finales a esta fecha. La exportación final debe rechazar los recursos sin revisión, o modificados después de la revisión. Las previews de desarrollo son explícitas y no representan la entrega solicitada.

## Trabajo y aceptación

- [x] Auditar las fuentes anteriores: mapas de prototipo, bordes no certificados y albedo v2 sin correspondencia con todos los canales.
- [x] Generar una nueva fuente de asfalto con ImageGen y conservarla en `ArtSource/Textures/ProductionCandidates/asphalt-albedo-v3.png`.
- [x] Autoría original en Blender de cuatro conjuntos nativos 2K: asfalto, vereda, hormigón (cordón/estructuras) y metal galvanizado; canales coherentes y escala documentada. Candidatos fuera del paquete, sin aprobación final.
- [ ] Resolver repetición y densidad de texel; no elevar la resolución mediante un simple reescalado para declarar calidad.
- [ ] Revisar primeros planos y repetición de cada conjunto en URP/HDRP, seco/mojado, día/noche.
- [ ] Aprobar recursos finales y registrar hash, procedencia, revisor, capturas y presupuesto de rendimiento.
- [x] Habilitar exportación final exclusivamente con recursos aprobados; comprobado rechazo de los ocho materiales URP históricos. Catálogo vacío, exportación final bloqueada hasta revisión.
- [x] Validación funcional de ondas por lluvia, salpicaduras y polvo, con activación independiente por calle y capturas URP/HDRP.
- [x] Pruebas de contacto de ruedas, reciclado, vida útil, suspensión por distancia, ausencia de colliders, oclusión por techo y presupuesto de partículas.
- [x] Eliminar listas temporales del muestreo vertical repetido; validar invalidación exacta del caché y 2000 consultas sin asignaciones después de calentamiento.
- [x] Corregir contador de lluvia durante Play, exponer densidad en el controlador y mostrar tasa/estimación antes de oclusión; regresión de la configuración dispersa y ajuste a 200 impactos/s.
- [ ] Revisar aspecto, intersecciones, cobertura real de charcos, iluminación y coste de transparencia en URP/HDRP.
- [ ] Medir una build a 1080p; cerrar CPU/GPU y FPS con hardware de referencia.

## VFX implementados, pendientes de aceptación

`RoadVfxController` usa una reserva limitada de partículas y una malla dinámica con tres grupos de materiales. No depende de Particle System ni VFX Graph. Las ruedas notifican `EmitWheelContact`; el controlador no supone que exista un vehículo específico. Agua y polvo se modulan con los controles de superficie de la sección. La lluvia requiere humedad y cobertura de charcos. El trabajo fuera de distancia se suspende y las partículas vencen. No hay modificación de Terrain ni creación desde OnValidate.

Las ondas se recortan mediante la máscara/escala/umbral de charcos del perfil, sin exigir lectura CPU. Sobre curvas/pendientes usan una aproximación tangente local por onda. La profundidad suave de aerosol/polvo y el bloqueo bajo techos están implementados. La refracción de agua, iluminación física de aerosol/polvo, orden de transparencias y conexiones con vehículos reales requieren acabado y validación. No considerar cerrada la aceptación AAA de VFX por tener código y pruebas funcionales.

## Nueva fuente generada

Herramienta: ImageGen integrada. Modo: imagen nueva, sin referencias. Destino: candidato de producción, fuera del paquete público. El archivo nativo debe medirse; no asumir que el modelo respetó los 2048 px pedidos. El prompt final está en `ArtSource/Textures/ProductionCandidates/asphalt-albedo-v3.prompt.md`. No atribuir altura física ni rugosidad medida a un albedo generado.

Asfalto v3 y vereda v2 recibidos a 1254 × 1254 px; no se reescalan para aparentar 2K ni se aprueban. Prompts y diagnósticos en sus carpetas de fuente y `Reports/VisualQuality`. Los conjuntos PBR v1 posteriores son autoría procedural original de Blender, independiente de esas imágenes. Ver `ArtSource/Textures/ProductionCandidates/PBR-v1/README.md`, manifiesto por canal y fuente `.blend`.

## Evidencia de este ciclo

191/191 pruebas por pipeline al 2026-10-09, incluyendo diez casos VFX y dos del caché vertical. Última regresión: `Reports/Validation/RainDensity20261009`; las 189 anteriores siguen PASS. 18 capturas editor/señales/VFX y 16 capturas PBR del 2026-10-08 en consumidores aislados. Los recursos históricos de las escenas principales se conservan hasta contar con reemplazos aprobados. Build de aproximadamente 1 km con lluvia y contactos sintéticos de ruedas en `Reports/Validation/EditorSigns20261008/vfx-build-urp.md`; la medición no representa integración física de un vehículo ni coste de PBR final. [Uso de VFX](GUIA_VFX.md).

Render a 1920×1080 confirmado el 2026-10-09: 240 callbacks, 16 controladores y 689 partículas de máximo 2048. CPU de envío medio/p95 1,040/1,358 ms; GPU, draw calls y veredicto de 60 FPS no disponibles en ejecución oculta/offscreen. `Reports/Validation/vfx-runtime-urp-1080-cache.json`. La muestra anterior permanece en `vfx-runtime-urp-1080.json`; las diferencias entre ejecuciones no acreditan una mejora controlada. No cerrar la casilla de presupuesto. [Informe del ciclo](Reports/Validation/editor-signs-vfx-cycle.md).
