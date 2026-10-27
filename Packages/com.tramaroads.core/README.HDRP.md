# Adaptador HDRP para perfiles de superficie

El workspace incluye dos consumidores separados del mismo paquete: `Unity/TramaRoadsURP` y `Unity/TramaRoadsHDRP`, ambos actualmente con Unity 6000.6.7f1 y SRP 17.6.0. La evidencia previa de 6000.6.3f1 se conserva en el registro del ciclo. El consumidor HDRP contiene un `HDRenderPipelineAsset`, el shader de asfalto `Trama Roads/HDRP/Road Surface`, materiales auxiliares `HDRP/Lit`, una escena lógica equivalente y una validación reproducible. Ejecutar:

```powershell
powershell -ExecutionPolicy Bypass -File .\Tools\Invoke-Unity-HDRP.ps1 -Action Verify
```

La demo usa iluminación física de 80.000 lux y exposición fija EV100 14 para conservar detalle tonal en la captura diurna.

El barrio `Assets/TramaRoadsNetwork/Scenes/NetworkDemo.unity` tiene 16 secciones, 996 m, T/X y 9 estructuras. El ciclo de superficies agrega cinco entradas de cochera, una cámara de rebajes y cuatro estados de superficie con la misma cámara/iluminación: `-Action Network` genera 20 PNG por pipeline; `-Action NetworkBuild` compila Windows64. El menú de conexiones comparte geometría y conserva los materiales HDRP de la calle. El consumidor de validación separado admite `-ProjectPath`; no ejecutar dos editores sobre el mismo proyecto. La noche y el arte del catálogo aún no tienen aprobación AAA.

`RoadSurfaceHdrpAdapter` aplica un `RoadSurfaceProfile` a un renderer cuyo shader tiene la etiqueta `RenderPipeline=HDRenderPipeline` y expone el contrato de propiedades de HDRP Lit. No referencia ensamblados HDRP, así que el paquete Core sigue compilando en proyectos URP y Built-in. Reutiliza el `MaterialPropertyBlock` y respeta `MergeWithExisting` y `ReplaceExisting`.

## Contrato de propiedades

| Propiedad HDRP Lit | Valor del perfil |
| --- | --- |
| `_BaseColorMap` | Mapa base, si el slot del perfil no está vacío |
| `_NormalMap` | Mapa normal, si el slot del perfil no está vacío |
| `_MaskMap` | Máscara empaquetada, si el slot del perfil no está vacío |
| `_BaseColor` | Tinte evaluado de los estados seco, húmedo y tierra |
| `_NormalScale` | Intensidad de normal evaluada para esos estados |
| `_SmoothnessRemapMin`, `_SmoothnessRemapMax` | Ambos se fijan a la suavidad evaluada para hacerla absoluta incluso con `_MaskMap` |

HDRP Lit interpreta `_MaskMap` como R metálico, G oclusión ambiental, B máscara de detalle y A suavidad. El perfil conserva ese empaquetado canónico. Al fijar los dos límites de remapeo a la suavidad evaluada, el canal A no altera la suavidad por tramo; R y G siguen aportando metal y oclusión. Si el perfil no contiene una textura de máscara, se hereda la textura del material según el modo de bloque y HDRP usa `_Smoothness` como reserva.

La repetición física del perfil se aplica mediante `_BaseColorMap_ST`, que HDRP Lit usa para las coordenadas del conjunto de mapas base. Esta ruta comparte la escala entre base, normal y máscara; no ofrece tiling independiente para esos mapas.

HDRP compila las rutas de máscara y normal como variantes locales del material. Antes de usar un perfil con `MaskMap` o mapa normal, asigna una textura de ese tipo al material HDRP Lit compartido para que su inspector active `_MASKMAP` o `_NORMALMAP`; el adaptador devuelve un error descriptivo si falta la variante. El perfil puede luego suministrar la textura por renderer con el bloque de propiedades.

Ejemplo de integración en el punto donde ya se aplica el perfil a un renderer:

```csharp
if (surfaceProfileBlock == null)
    surfaceProfileBlock = new MaterialPropertyBlock();

var state = new RoadSurfaceState(wetness, dirtAmount, puddleCoverage);
bool applied = RoadSurfaceHdrpAdapter.TryApply(
    profile,
    asphaltRenderer,
    state,
    new Vector2(1f / 3f, 1f / 3f),
    surfaceProfileBlock,
    RoadSurfacePropertyBlockMode.ReplaceExisting,
    out string error);
```

## Alcance visual

El shader propio vive en `Unity/TramaRoadsHDRP/Assets/TramaRoadsHDRP/Shaders`. Usa los includes Lit oficiales de HDRP 17.6.0 y conserva el contrato `_TramaPuddle*`. La máscara modifica localmente color, suavidad, micro normal y clear coat; `TramaRoadPuddleResponse.hlsl` comparte esa respuesta entre `ForwardOnly`, `DepthForwardOnly` y `MotionVectors`. Los dos últimos escriben los datos de normales/rugosidad necesarios para el pipeline. Los pases de sombras y transporte de luz usan `UsePass` de HDRP/Lit. No se copia código de paquetes ni se modifica PackageCache.

La comparación controlada de `-Action Verify` mantiene cámara, sol, humedad y tierra; cambia sólo cobertura. En el ciclo 2026-10-03 se observaron 357 píxeles interiores con diferencia de al menos 8/255 y cero exteriores por encima de esa tolerancia. Ver `Reports/Validation/hdrp-puddle-localization.md`; los límites proyectados son un rectángulo del asfalto, no una segmentación exacta. Una prueba extrema con máscara blanca confirma la respuesta. Compilar el shader por sí solo no cuenta como evidencia visual.

El reflejo usa iluminación, coat y probes/SSR del pipeline; el shader no agrega emisión artística. La demo no certifica fidelidad de SSR ni paridad fotométrica entre URP/HDRP. Los nombres históricos `ReflectionTint/Strength` controlan ahora un tinte suave del albedo iluminado; consultar [README.SurfaceProfiles.md](README.SurfaceProfiles.md).

HDRP/Lit permanece como fallback explícito y cubre seco, humedad y tierra. No expone `_TramaPuddle*`: la cobertura localizada queda sin efecto cuando se usa ese fallback. El builder distingue esa ruta y exige el shader propio para validar charcos. El shader de consumidor debe mantenerse junto a su include y requiere HDRP 17.6.0; Core no lo incluye ni referencia ensamblados SRP.

Los mapas y la máscara son recursos de prueba: no simulan drenaje, altura ni acumulación física de agua. El shader no es compatible con SRP Batcher por sus propiedades adicionales fuera del buffer de Lit; el uso de MaterialPropertyBlock también excluye esos renderers del batcher. Perfil, partición y presupuesto de producción siguen pendientes. `Reports/Validation/hdrp-prototype-validation.md` registra la validación estructural y el informe de localización registra la prueba visual.
