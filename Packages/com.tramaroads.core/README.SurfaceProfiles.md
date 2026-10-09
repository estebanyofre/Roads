# Perfiles de superficie vial

`RoadSurfaceProfile` guarda apariencia compartida como `ScriptableObject`: color base, normal, máscara empaquetada, repetición física, estados seco/húmedo/tierra y parámetros de charcos. `RoadSection` conserva `wetness`, `dirtAmount` y `puddleCoverage` por tramo. La API evalúa los tres valores y escribe un `MaterialPropertyBlock` reutilizable; nunca accede a `Renderer.material` ni crea materiales por sección.

Creá un perfil desde **Assets > Create > Trama Roads > Surfaces > Road Surface Profile**. Los slots vacíos heredan las texturas del material compartido al aplicar con `ReplaceExisting`; `MergeWithExisting` conserva anulaciones previas de otros sistemas.

## Mapas y compatibilidad

El contrato canónico de máscara es **R metálico, G oclusión ambiental, B detalle/reservado y A suavidad**. La imagen se importa como dato lineal. URP Lit y HDRP Lit no interpretan todos estos canales y keywords de la misma manera, por lo que un adaptador de pipeline debe configurar el material además del bloque.

El adaptador neutral reconoce `_BaseMap`, `_BaseColorMap`, `_MainTex`, `_BumpMap`, `_NormalMap`, `_MaskMap`, `_MetallicGlossMap`, `_OcclusionMap`, `_BaseColor`, `_Color`, `_Smoothness`, `_Glossiness`, `_BumpScale` y `_NormalScale`. Los slots se aplican sólo si el shader los expone.

La demo URP usa `Trama Roads/URP/Road Surface`. El AO se asigna a `_OcclusionMap`. Desde 0.2.0-preview.1, los shaders propios usan `_TramaPbrMaskEnabled` y `_TramaPbrSmoothnessCenter` para conservar la variación espacial de suavidad del canal A alrededor del estado seco y sumar la respuesta de humedad/tierra; el perfil activa ese contrato cuando hay una máscara asignada. El fallback Lit mantiene el remapeo/multiplicador de su pipeline y no garantiza el mismo resultado. HDRP también incorpora el shader propio para charcos localizados; consultar [README.HDRP.md](README.HDRP.md).

## Contrato de charcos

Si el shader expone las siguientes propiedades, el perfil también escribe:

| Propiedad | Función |
| --- | --- |
| `_TramaPuddleMask` | Máscara espacial en escala de grises |
| `_TramaPuddleCoverage` | Cobertura efectiva: `wetness * puddleCoverage` |
| `_TramaPuddleSmoothness` | Suavidad objetivo del agua |
| `_TramaPuddleDarkening` | Oscurecimiento localizado del sustrato |
| `_TramaPuddleEdgeSoftness` | Transición al seleccionar regiones de la máscara |
| `_TramaPuddleReflectionTint` | Tinte suave del albedo iluminado del charco; nombre conservado por compatibilidad |
| `_TramaPuddleReflectionStrength` | Peso de ese tinte; nombre conservado por compatibilidad |

El shader URP selecciona regiones por cobertura sin reducir dos veces la intensidad del agua. En esas regiones atenúa la micro normal del asfalto y aplica clear coat, suavidad y oscurecimiento local. El reflejo depende de la iluminación y los probes del pipeline; el shader no agrega emisión para simularlo. Los dos nombres históricos de reflexión se conservan en los assets, pero ahora sólo controlan un tinte suave del albedo iluminado. Con humedad cero, la cobertura efectiva queda en cero aunque `puddleCoverage` sea mayor que cero.

La variante `_CLUSTER_LIGHT_LOOP` permite recibir luces adicionales en el renderer Forward+ de URP 17.6.0. La ausencia de iluminación o de probes adecuados puede producir charcos oscuros; preparar la iluminación de la escena sigue siendo necesario.

La máscara incluida es artística. No usa altura, drenaje ni pendiente transversal y no debe interpretarse como simulación física. Comparte la repetición de la textura de asfalto: la demo actual usa 2 m, lo que puede mostrar un patrón periódico. Separar su escala y sumar variación amplia queda pendiente para la calidad visual final.

## Integración

`RoadSection.ApplyAsphaltSurfaceProperties` aplica el perfil después de reconstruir y cuando cambia el preview. La demo comparte un solo `AsphaltSurfaceProfile.asset` y un solo material entre tres secciones.

Las UV de calzada actuales equivalen a posición dividida por 3. Por eso la sección pasa `new Vector2(1f / 3f, 1f / 3f)` como densidad UV. Un ejemplo mínimo:

```csharp
if (surfaceProfileBlock == null)
    surfaceProfileBlock = new MaterialPropertyBlock();

var state = new RoadSurfaceState(wetness, dirtAmount, puddleCoverage);
bool applied = profile.TryApply(
    asphaltRenderer,
    state,
    new Vector2(1f / 3f, 1f / 3f),
    surfaceProfileBlock,
    RoadSurfacePropertyBlockMode.ReplaceExisting,
    out string error);
```

Usá `ReplaceExisting` cuando el perfil sea dueño del bloque completo. Usá `MergeWithExisting` si otros sistemas escriben propiedades del mismo renderer. En modo merge, un slot nulo conserva la anulación existente.

## Rendimiento

Los bloques evitan clonar materiales, aunque los valores por renderer pueden afectar el SRP Batcher. El prototipo agrupa geometría visual por material dentro de cada sección y redujo la demo de 53 a 17 renderers. Todavía conserva 47 MeshFilters fuente sin renderer para semántica/colliders, con 636 vértices duplicados. Antes de publicar se debe perfilar un build de barrio, eliminar duplicación innecesaria y decidir partición/LOD según culling y hardware objetivo.
