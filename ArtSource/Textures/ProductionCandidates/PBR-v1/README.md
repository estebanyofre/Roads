# Conjuntos PBR v1 — candidatos de producción

**Fecha:** 2026-10-08. **Estado:** candidatos, sin aprobación AAA ni inclusión en los paquetes públicos.

Cuatro conjuntos originales: asfalto, baldosas de vereda, hormigón para cordones/estructuras y metal galvanizado. Cada uno contiene albedo, normal tangente, máscara y altura a **2048 × 2048 nativos**, con repetición de **2 × 2 m**. Vereda: cuatro baldosas de 50 cm por eje, juntas de 4 mm y hombro redondeado. No hay reescalado de las fuentes de ImageGen.

Fuente editable: `ArtSource/Blender/trama_roads_surfaces_v1.blend`. Autoría reproducible: `Tools/author_production_surfaces.py`, Blender 5.2.2 LTS. El ruido se evalúa en un toro 4D para periodicidad; la normal proviene del Bump del mismo relieve, y los acabados se construyen a partir de los mismos campos. El color no se usa como una medición de altura. Los mapas AO representan una cavidad artística, no una adquisición ni oclusión trazada físicamente.

`manifest.json` contiene escala, resolución, convención de normal, rango de altura y SHA-256 por mapa. Máscara: **R metallic / G AO / B detail / A smoothness**. Altura: PNG lineal de 16 bits; `heightMeters = (value − 0.5) × 2 × heightRangeMeters[1]`. No está conectada a desplazamiento en los shaders de calle actuales; conserva la fuente para acabados posteriores.

En Unity, importar albedo con sRGB, normal como Normal Map sin invertir verde, máscara/altura sin sRGB, Repeat y mipmaps. Usar el shader de superficie propio y un `RoadSurfaceProfile`; la máscara conserva variación de suavidad por texel alrededor del valor seco del perfil. URP usa `_MetallicGlossMap` y `_OcclusionMap`; HDRP usa `_MaskMap`. La incorporación es optativa mediante `_TramaPbrMaskEnabled`; los materiales sin este control conservan su comportamiento previo.

Revisiones iniciales: `Reports/VisualQuality/PBR-v1`, ocho capturas por pipeline: calle seca/mojada, asfalto cercano, cordón/vereda y 3 × 3 repeticiones de cada conjunto. QA usa texturas sin compresión para aislar el contenido fuente; aún debe compararse BC7/BC5 y revisar mipmaps, densidad, textura próxima, desgaste/variación, probes y día/noche. El metal necesita un entorno de reflejos adecuado antes de una aprobación visual. No declarar estas capturas como aprobación de arte final.

La biblioteca final no incluirá este directorio hasta completar su revisión y registrar aprobaciones en `Reports/VisualQuality/approved-assets.json`. Su tamaño fuente no es la memoria GPU comprimida de una entrega final. Las fuentes y scripts originales de Trama están cubiertos por MIT; las dependencias Blender/Unity conservan sus propias licencias.
