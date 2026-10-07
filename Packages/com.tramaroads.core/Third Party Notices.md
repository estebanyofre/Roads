# Procedencia de recursos y dependencias

El código y los recursos originales de Trama Roads se distribuyen con la licencia MIT incluida en `LICENSE.md`. Las dependencias de Unity conservan sus propias licencias; no se copian archivos de `PackageCache` dentro de esta distribución.

## Recursos originales

- `Runtime/Art/Structures`: 17 FBX de prototipo, generados con Blender a partir de la fuente original del catálogo. La fuente `.blend` y la herramienta reproducible se conservan en el repositorio del proyecto, fuera del paquete de uso.
- `Runtime/Art/Textures/asphalt-basecolor-v2.png`: textura de prueba generada con OpenAI ImageGen. Se conserva el prompt en el repositorio, `ArtSource/Textures/asphalt-basecolor-v2.prompt.md`. No se presenta como textura adquirida físicamente ni como material PBR final.
- `Runtime/Art/Textures/terrain-earth-basecolor-v1.png`: textura de contexto generada como recurso de prueba. La procedencia detallada del ciclo visual se conserva en el repositorio.
- Las fuentes de color v1 de asfalto/vereda y sus mapas normal/máscara/charcos se comparten en `Runtime/Art/Textures`. Se copiaron del prototipo con nuevos GUID para evitar colisiones con los consumidores anteriores. Los colores de prueba usan generación de imágenes; normales, máscaras y charcos son derivados técnicos/artísticos, no mapas físicamente adquiridos. Los hashes y la correspondencia de GUID están registrados en el informe de recursos del repositorio.
- Los paquetes opcionales URP/HDRP contienen materiales, shaders propios y texturas de prueba del mismo proyecto. Los includes de los shaders se resuelven desde los paquetes oficiales del pipeline instalado; sus licencias no se sustituyen por MIT.

Las fuentes de color de prueba tienen 1254 × 1254 px. Las normales y máscaras técnicas anteriores no describen físicamente todo el albedo actualizado. Materiales finales coherentes/seamless, desgaste, accesibilidad y validación normativa argentina siguen pendientes.

## Herramientas de asistencia

El desarrollo y la revisión incluyen asistencia de Codex; las texturas de prueba indicadas incluyen generación con ImageGen. Para una eventual publicación en el Asset Store, declarar los recursos y herramientas utilizados en la información de AI requerida por Unity. No se ha enviado el producto al Asset Store ni se declara una aprobación de su licencia alternativa allí.

No agregar recursos externos sin registrar su fuente, autor, licencia y condiciones de redistribución en este documento.
