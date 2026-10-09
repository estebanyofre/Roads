# Registro de procedencia de recursos

## Ciclo 2026-10-08 — candidatos y VFX

Las fuentes ImageGen nuevas `ArtSource/Textures/ProductionCandidates/asphalt-albedo-v3.png` y `sidewalk-albedo-v2.png` se generaron opacas, sin referencias, mediante la herramienta integrada. Prompts exactos junto a cada archivo; hashes/diagnósticos en `Reports/VisualQuality/*-source.json`. Ambas tienen 1254 × 1254 px, sin reescalado ni aprobación de producción. No se incorporan a los paquetes ni se les atribuye altura/rugosidad física.

`ArtSource/Textures/ProductionCandidates/PBR-v1` contiene cuatro conjuntos originales de Blender, independientes de las imágenes anteriores. 16 mapas nativos 2048 px, repetición de 2 m, relieve compartido por normal y acabado, máscara R metal/G AO/B detail/A smoothness y altura de 16 bits con rango documentado. Script `Tools/author_production_surfaces.py`, Blender 5.2.2 LTS; fuente editable `ArtSource/Blender/trama_roads_surfaces_v1.blend`. Sin imágenes externas ni reescalado. Manifiesto por mapa, hash y diagnóstico de integridad. AO artístico, no adquisición ni oclusión físicamente medida; candidatos sin aprobación final.

Los shaders de VFX usan formas y ruido procedural originales de Trama, sin atlas ni imágenes ajenas. Código/autoría original cubiertos por MIT; dependencias oficiales conservan sus licencias. Lluvia/aerosol/polvo funcionalmente validados en URP/HDRP; iluminación, refracción y rendimiento final pendientes. El catálogo de aprobación visual permanece vacío y la entrega final rechaza materiales/texturas sin revisión registrada.

## terrain-earth-basecolor-v1.png

- **Fecha:** 2026-09-30.
- **Ruta de uso:** `Packages/com.tramaroads.core/Runtime/Art/Textures/terrain-earth-basecolor-v1.png`.
- **Origen:** OpenAI ImageGen, herramienta integrada de Codex; generación nueva sin referencias.
- **Dimensiones reales:** 1254 × 1254 px. El pedido de 2048 px era condicional; la salida recibida no es 2K.
- **SHA-256:** `6F41691997800619C9FCA9027DD1ADD00E9288D78596E78BE985F72AA6E83240`.
- **Uso:** albedo de prueba del Terrain que cubre el túnel. Unity TerrainLayer con escala de repetición de 2 m, sRGB, mipmaps, repetición, trilineal y anisotropía 8.
- **Licencia del proyecto:** MIT; recurso generado específicamente para Trama Roads.
- **Estado:** prototipo, sin altura/normal/roughness medidas. No se ha certificado continuidad de los bordes ni calidad AAA.

### Prompt final

```text
Use case: stylized-concept
Asset type: seamless tileable base-color texture for Unity Terrain around road tunnel portals; technical prototype asset
Primary request: a square top-down orthographic view of compacted Argentine urban roadside earth, neutral brown soil with tiny grit and restrained irregular mineral grain. Photorealistic, physically plausible albedo, suitable for repeating across terrain.
Composition/framing: uniform scale and visual density, flat orthographic overhead crop covering approximately 2 meters square, no large focal features, seamlessly matching all edges.
Lighting: completely diffuse neutral illumination, no directional shadows, no baked ambient occlusion, no specular reflections, no perspective.
Palette: muted medium warm brown, subtle gray stone flecks; avoid near-black and washed-out bright values.
Constraints: no roads, no markings, no grass clumps, no plants, no leaves, no holes, no large stones, no text, no frame, no watermark. Output one opaque square texture, 2048x2048 if supported.
```

## Catálogo estructural Blender v1

- **Fecha:** 2026-09-30.
- **Origen:** geometría original de Trama Roads, generada mediante `Tools/generate_structure_catalog.py` en Blender 5.2.2 LTS; sin modelos externos.
- **Fuente editable:** `ArtSource/Blender/trama_roads_structures.blend`.
- **Exportaciones:** 17 FBX métricos en `Packages/com.tramaroads.core/Runtime/Art/Structures`; dimensiones y recuentos en `ArtSource/Blender/structure-catalog.json`.
- **Contenido:** tableros, vigas de hormigón/acero, barrera, baranda, pilares, estribos, apoyos, juntas, tres envolventes de túnel y elementos de servicio.
- **Licencia:** MIT, como los demás recursos originales del proyecto.
- **Evidencia:** `Reports/VisualQA/structure-catalog-blender.png`; procedimiento y limitaciones en `Reports/Validation/structure-art-catalog.md`.
- **Estado:** modelos de prototipo con biseles y UV. No son arte final AAA; faltan materiales finales, desgaste, ajuste de escala transversal, variantes y evaluación cercana en Unity.

## Control de repetición

Las dos fuentes miden 1254 × 1254 px y Unity las importa con repetición, mipmaps, filtro trilineal y anisotropía 8. Un control de diferencia RGB media normalizada entre bordes opuestos dio:

| Textura | Izquierda/derecha | Arriba/abajo | Estado |
| --- | ---: | ---: | --- |
| Asfalto v1 | 0,08 | 0,08 | Prototipo; requiere corrección seamless |
| Vereda v1 | 0,08 | 0,09 | Prototipo; requiere corrección seamless |

La cámara de la demo no exhibe una costura marcada a su distancia actual, pero estos valores son demasiado altos para aprobar un recurso AAA de repetición cercana. Además, la dimensión no es potencia de dos. Antes de publicar se deberán crear versiones 2K corregidas y volver a medirlas junto con sus mapas PBR.

## asphalt-basecolor-v1.png

- **Ruta de uso:** `Unity/TramaRoadsURP/Assets/TramaRoads/Textures/Generated/asphalt-basecolor-v1.png`
- **Fecha:** 2026-09-25
- **Origen:** OpenAI ImageGen, herramienta integrada de Codex.
- **Modo:** generación nueva, sin imágenes de referencia.
- **Uso:** textura base color de prueba para el material URP de asfalto.
- **Licencia del proyecto:** MIT; recurso generado específicamente para Trama Roads.
- **Limitación:** sólo base color. No se presenta como conjunto PBR final ni como textura normativa de una superficie argentina concreta.

### Prompt final

```text
Use case: stylized-concept
Asset type: seamless tileable base-color texture for a Unity AAA road material prototype
Primary request: top-down orthographic dark asphalt surface from an urban Argentine street, physically plausible fine aggregate, subtle tonal variation, restrained wear and tiny mineral flecks
Style/medium: photorealistic PBR-ready material source, neutral albedo only
Composition/framing: perfectly flat top-down square crop, uniform scale, seamless edges with no recognizable large features
Lighting/mood: diffuse neutral overcast illumination, no directional shadows, no specular highlights, no baked ambient occlusion
Color palette: charcoal gray with subtle cool and warm stone grains
Constraints: no lane markings, no cracks wider than a few millimeters, no potholes, no leaves, no dirt piles, no curbs, no perspective, no vignette, no text, no logos, no watermark; must tile cleanly in every direction
```

## sidewalk-basecolor-v1.png

- **Ruta de uso:** `Unity/TramaRoadsURP/Assets/TramaRoads/Textures/Generated/sidewalk-basecolor-v1.png`
- **Fecha:** 2026-09-26
- **Origen:** OpenAI ImageGen, herramienta integrada de Codex.
- **Modo:** generación nueva, sin imágenes de referencia.
- **Uso:** textura base color de prueba para el material URP de vereda.
- **Licencia del proyecto:** MIT; recurso generado específicamente para Trama Roads.
- **Limitación:** sólo base color. La baldosa visual no se presenta como preset normativo argentino ni como conjunto PBR final.

### Prompt final

```text
Use case: stylized-concept
Asset type: seamless tileable base-color texture for a Unity AAA sidewalk material prototype
Primary request: top-down orthographic Argentine urban sidewalk made of square precast concrete tiles in a restrained gray palette, regular grid joints, subtle age variation and very light wear
Style/medium: photorealistic PBR-ready material source, neutral albedo only
Composition/framing: perfectly flat top-down square crop, tiles aligned to image axes, uniform real-world scale, seamless edges in both directions
Lighting/mood: diffuse neutral overcast illumination, no directional shadows, no specular highlights, no baked ambient occlusion
Color palette: medium light warm gray concrete with small natural value variations
Materials/textures: fine concrete grain, shallow narrow grout joints, no broken or missing tiles
Constraints: no curb, no street, no grass, no leaves, no stains larger than one tile, no tactile paving, no perspective, no vignette, no text, no logos, no watermark; must tile cleanly in every direction
```

## Mapas PBR técnicos de prueba v1

- **Fecha de generación:** 2026-09-28.
- **Generador:** [`Tools/generate_pbr_test_maps.py`](../Tools/generate_pbr_test_maps.py), ejecutado con el Python integrado, Pillow 12.3.0 y NumPy 2.3.5. No usa red, recursos descargados ni números aleatorios.
- **Entradas:** los mapas `asphalt-basecolor-v1.png` y `sidewalk-basecolor-v1.png` registrados arriba. El generador convierte el RGB sRGB a luminancia lineal y conserva las dimensiones de origen: 1254 × 1254 px.
- **SHA-256 de las entradas:** asfalto `a840441a2897c0d58803c6a564658b4afcf8b0b58f25633e47744d1c37cd2903`; vereda `4e43f0f733b63879082f777a6fef37801851088d734e2ef9f8406fd355bf6ed1`.
- **Reproducibilidad:** se ejecutó dos veces con las mismas entradas y dependencias; los cuatro PNG dieron los mismos SHA-256 en ambas ejecuciones. El script conserva los `.meta` existentes y, si faltan, crea IDs estables a partir de la ruta del asset y copia los ajustes comunes del importador.
- **Importación Unity escrita en los `.meta`:** normal como `NormalMap`; máscara como `Default`; ambos con sRGB desactivado, mipmaps habilitados, repetición, filtro trilineal y anisotropía 8 heredados del importador de las fuentes. No se abrió Unity, por lo que esta configuración aún requiere inspección al importar.

El normal se deriva del detalle de luminancia tras restar un desenfoque gaussiano periódico. Diferencias centrales generan la pendiente tangente; se limita la magnitud XY máxima a 0,45 para que un borde de albedo aislado no produzca una normal casi horizontal. El sentido vertical compensa que las filas de PNG van de arriba abajo y el eje V de la textura sube. El mapa es una aproximación de detalle, sin altura física conocida.

La máscara usa el contrato canónico RGBA: **R = metálico 0**, **G = AO conservador**, **B = 0 (detalle desactivado/reservado)** y **A = suavidad**, no rugosidad. La AO reduce como máximo 0,06 en asfalto y 0,08 en vereda desde blanco; la suavidad usa bases de 0,20 y 0,28 respectivamente y disminuye como máximo 0,08 según el contraste local. Estos valores son de prueba para superficie dieléctrica; deben recalibrarse en el material y la iluminación reales.

| Material | Archivo | Canales y rango observado (8 bit) | SHA-256 |
| --- | --- | --- | --- |
| Asfalto | `asphalt-normal-v1.png` | RGB tangente; R 70–185, G 70–185, B 241–255 | `7987b252152c99e05a4aeebd17081ba5881f7d1caf72ec40d5c6054f58f5e768` |
| Asfalto | `asphalt-mask-v1.png` | RGBA; R 0, G 240–255, B 0, A 31–49 | `1d7b9a1a7eab086a4ea630bf2fee04233666a3819fc7a60a7755199b1f4d1b40` |
| Vereda | `sidewalk-normal-v1.png` | RGB tangente; R 70–185, G 70–185, B 241–255 | `e4163ede4ac2f022d9a1187c64c85b1e2bd046cb6abf4717c4a4008ad0d1d76f` |
| Vereda | `sidewalk-mask-v1.png` | RGBA; R 0, G 235–255, B 0, A 51–67 | `850983f793cc944af999a995be1919d5747860a4c7c1c59d9a360a60ea580af1` |

## Máscara artística de charcos v1

- **Archivo:** `asphalt-puddle-mask-v1.png`, 1254 × 1254 px, escala de grises.
- **Fecha de generación:** 2026-09-28.
- **Generador:** `Tools/generate_pbr_test_maps.py`; procedimiento determinista, sin red ni números aleatorios.
- **SHA-256:** `20f5afa7c16cf206d93b1b0f8eb9169402c59505cb84d3aef391b34324be1630`.
- **Rango observado:** 0–255; media 56,10; cobertura con valor ≥ 128: 22,00 %.
- **Repetición:** diferencia entre píxeles adyacentes al envolver X = 0 e Y = 0. Dos ejecuciones produjeron el mismo hash.
- **Uso:** entrada espacial de los shaders `Trama Roads/URP/Road Surface` y `Trama Roads/HDRP/Road Surface`. La cobertura por sección selecciona regiones de la máscara y se multiplica por la humedad efectiva.

La máscara describe pozas de forma artística. No proviene de altura, pendiente, corona vial, desagües ni simulación de fluidos; por lo tanto no predice dónde se acumularía agua real. Su aprobación actual se limita a validar el flujo técnico y los controles combinables.

### Limitaciones y estado

## Albedo de asfalto v2 — ciclo 2026-10-03

Generado desde cero con imagegen, sin imágenes de referencia ni retoque posterior. [Prompt exacto](../ArtSource/Textures/asphalt-basecolor-v2.prompt.md) guardado en `ArtSource/Textures`; el asset compartido está en `Packages/com.tramaroads.core/Runtime/Art/Textures/asphalt-basecolor-v2.png` y conserva su propio GUID. El original permanece en la carpeta de imágenes generadas de Codex.

Dimensiones reales **1254 × 1254**, SHA-256 `f0b6d9a098ac0f7d89ee091d1bb5333eeddf1fbf2005d4cd767b8e19004253cc`. No se reescaló a 2K. Media RGB sRGB 0,343/0,333/0,324 y lineal 0,118/0,112/0,104. Diferencia absoluta media de bordes izquierda/derecha 0,1010 y arriba/abajo 0,1005 (escala 0–1); **no es seamless certificado**. Medición de solo lectura en `Reports/Validation/asphalt-v2-source.json`.

Los builders de muestra adoptan el nuevo albedo con un tile de trabajo de 2 m. Se conservan las fuentes v1 y sus normal/AO técnicos para comparar; esos mapas no describen el relieve de la imagen nueva. Falta adquisición o autoría PBR coherente y revisión de repetición en mipmaps antes de cerrar el gate de material.

Son mapas **derivados de prueba**, no una adquisición PBR ni recursos AAA. El color no determina de forma única relieve, oclusión ni respuesta especular: áridos claros se pueden convertir en relieves que no existen y juntas oscuras en cavidades. No se simularon oclusión geométrica, desgaste, drenaje ni mediciones de rugosidad. Los bordes de los mapas base siguen teniendo las diferencias registradas al inicio de este informe; el filtrado periódico hace reproducible el cálculo en el borde, pero no arregla la costura del albedo ni certifica seamless en mipmaps. Normal/AO y la máscara de charcos se usan en ambos consumidores; la respuesta localizada HDRP pasó su comparación controlada el 2026-10-03. Falta verificar la convención verde contra una referencia física y separar la escala de charcos para reducir la repetición visible. El gate visual permanece en estado de prototipo.
