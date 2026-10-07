# Trama Roads — cierre local de distribución UPM

**Ciclo:** 2026-10-05 a 2026-10-07. **Resultado:** PASS para distribución local de la preview **0.1.1-preview.1** en Windows, Unity **6000.6.4f1**, URP/HDRP **17.6.0**. Publicación externa y aprobación AAA pendientes.

## Entrega

Core contiene geometría, editor y recursos compartidos, sin dependencias de assemblies o paquetes URP/HDRP. Los paquetes visuales son opcionales y dependen de Core y de su pipeline. Se preservaron los GUID históricos de materiales/shaders visuales; las siete copias compartidas de texturas v1 en Core tienen GUID nuevos. Los consumidores principales conservan sus recursos originales.

| Archivo en `Releases/` | Bytes | SHA256 |
| --- | ---: | --- |
| `com.tramaroads.core-0.1.1-preview.1.tgz` | 24.897.981 | `d57c39192100967940f972ef48b80c96e7282e11479ad15cc33ef5391d13e4dc` |
| `com.tramaroads.urp-0.1.1-preview.1.tgz` | 7.896 | `d0243ff42bb43c9be9155909dc65401dab6c92cf7cacbb85ae9bb72da8718d42` |
| `com.tramaroads.hdrp-0.1.1-preview.1.tgz` | 10.019 | `0dcbfc86a3186ed27417ed465a9b7e484a267b6c09ee13c1ef705eea03a58118` |

Los tres paquetes declaran MIT y mínimo 6000.6.4f1. El manifiesto/inventario conservado está en [UPM/release-manifest.json](UPM/release-manifest.json). La exportación repetida de la misma fuente produjo bytes idénticos con Python 3.14.5 y el mismo zlib; no se promete identidad de compresión entre versiones distintas de esas herramientas. `Releases/` se regenera y está excluido de Git.

## Aceptación del contenido instalado

Se instalaron los `.tgz` locales desde el manifiesto de cada consumidor, con `PackageSource.LocalTarball`, bajo `Library/PackageCache`. No se probó el contenido mediante referencia al directorio fuente. Las primeras importaciones URP/HDRP del 2026-10-05 se realizaron sin copiar `Library`; sus locks se conservan en `UPM/first-import/` y sus logs extensos quedan locales, excluidos de Git. Después de ajustar la protección de accesos de cruces en Starter, se reexportó Core el 2026-10-07 y se validó su inventario instalado. Estas últimas ejecuciones reutilizaron los consumidores de aceptación y sus cachés: no equivalen a cuatro importaciones desde `Library` vacía.

| Configuración | Resultado | Archivos instalados verificados | Colliders únicos al reconstruir | Píxeles con contribución de calles |
| --- | --- | ---: | ---: | ---: |
| Core + URP | PASS | 238 | 10 | 31.814 |
| Core + HDRP | PASS | 240 | 10 | 32.794 |
| Core solo, consumidor URP | PASS | 208 | 10 | 68.426 |
| Core solo, consumidor HDRP | PASS | 208 | 10 | 68.952 |

Pruebas y capturas: [full-visuals](UPM/full-visuals/) y [core-only](UPM/core-only/). Los materiales de Core solo son básicos; los visuales añaden las texturas y el shader propio del asfalto. Los seis materiales de apoyo usan Lit del pipeline; no todos los materiales del paquete utilizan el shader propio.

El harness comprobó creación de dos tramos de 20 m, Undo/Redo con IDs, transforms, enlaces y referencias de mallas; segunda creación hasta cuatro tramos reutilizando la red; preservación del contenido previo de nodos/conexiones; Undo de esa segunda creación y reconstrucción posterior. Cada tramo produce cinco colliders no convexos de calzada, veredas y cordones, asociados a las mismas mallas visibles. `colliderCount=30` en los JSON suma tres observaciones de diez colliders; `uniqueCollidersAfterRebuild=10` es el conteo único final.

Se capturaron imágenes de 1280 × 720 con render real y se compararon con otra captura desactivando los renderers de calles. El diferencial exige más de 500 píxeles y evita aprobar una imagen con solo cielo/fondo. Las cuatro imágenes se revisaron visualmente: geometría y señalización visibles, sin materiales rosados. HDRP de aceptación usa sol de 80.000 lux y EV100 fijo 14. Las cámaras/luces/volumen pertenecen al harness; Starter no modifica la configuración gráfica del juego. Estas capturas funcionales no certifican arte final, noche ni recorrido en movimiento.

**Regresión desde el tarball final:** [135/135 EditMode aprobadas](UPM/full-visuals/upm-urp-editmode-results.xml), cero fallos u omisiones. Los nombres y resultados anteriores se comparan en `upm-regression-2026-10-07.json`. La suite se ejecutó en URP; HDRP pasó la aceptación de creación, grafo, mallas, colliders, Undo/Redo y render, sin afirmar una ejecución duplicada de la suite completa allí.

## Integridad y protección de datos

[Auditoría independiente del 2026-10-07](upm-archive-integrity-2026-10-07.json): 270 archivos, 142 GUID definidos, ningún GUID duplicado ni referencia serializada sin resolver. Las 27 referencias internas se resuelven en los tres archivos; las 30 externas corresponden a cuatro GUID oficiales de Lit/AssetVersion, comprobados contra los `.meta` de los pipelines instalados. Se verificaron hashes, bytes, inventario exacto, igualdad con fuente, raíz `package/`, ausencia de enlaces y rutas peligrosas, `.meta`, licencia/documentación y dependencias. El auditor no extrae archivos. La evidencia `upm-archive-integrity.json` conserva la exportación anterior del 2026-10-05, cuyo hash Core no corresponde al artefacto final.

Unity reescribe `package.json` en PackageCache: agrega `_fingerprint` y ajusta espacios. Para ese archivo se compara el contenido del manifiesto después de excluir únicamente ese campo generado y espacios fuera de strings; la fuente original sí debe coincidir en bytes con el inventario. Los demás archivos instalados se comparan por bytes y SHA256. No se presenta el manifiesto de cache como idéntico en bytes al exportado.

Unity Undo marca como dirty también la escena base vacía del harness. Se permite y registra esa diferencia solo para la escena vacía creada por la herramienta dentro del consumidor identificado como propio. Sus raíces y archivo guardado deben permanecer iguales; no se limpia ni guarda la escena para ocultar el efecto. `emptyBaselineDirtyFlagChanged=true` explicita la excepción. Cualquier cambio de contenido, archivo o dirty en otra escena produce fallo.

[Preservación al retomar el 2026-10-07](upm-resume-2026-10-07-preserved.json): cinco escenas principales y seis archivos de kits del usuario conservan sus hashes frente al respaldo de esta continuación. `VisualDemo.unity` URP ya estaba modificada durante la pausa; no se revirtió ni se incorpora al cambio de distribución. La preservación histórica del 2026-10-05 se mantiene por separado. No se abrieron ni reconstruyeron los consumidores principales durante esta aceptación.

Las herramientas antiguas de creación de demos están deshabilitadas en consumidores externos. Las salidas de QA se confinan al proyecto consumidor y rechazan rutas absolutas/escapes. Starter agrega calles a la escena activa con Undo; los materiales fallback se guardan en una carpeta única de `Assets/TramaRoadsUser/StarterMaterials` y permanecen después de Undo, evitando recursos temporales perdidos al guardar. Los `.meta` y documentación `Documentation~` forman parte de la exportación; esa carpeta especial no necesita `.meta`.

## Repetir y continuar

Desde la raíz, con esos consumidores de prueba cerrados:

```powershell
.\Tools\Export-UpmPackages.ps1
python .\Tools\Verify-UpmRelease.py --date 2026-10-07
.\Tools\Invoke-UpmAcceptance.ps1 -Pipeline urp -Mode Smoke
.\Tools\Invoke-UpmAcceptance.ps1 -Pipeline hdrp -Mode Smoke
.\Tools\Invoke-UpmAcceptance.ps1 -Pipeline urp -Mode Smoke -WithoutVisuals
.\Tools\Invoke-UpmAcceptance.ps1 -Pipeline hdrp -Mode Smoke -WithoutVisuals
```

URP con visuales ejecuta la suite por defecto; `-SkipTests` permite repetir solo el harness cuando su código es el único cambio. Los resultados del consumidor se sobrescriben entre variantes; copiar a carpetas distintas antes de cambiar visuales. El auditor de GUID externos necesita los PackageCache oficiales de los consumidores preparados. Usar la fecha del cliente en el nombre de un informe nuevo.

**Pendientes:** remoto y publicación/tag reales; identidad del publisher y proceso del Asset Store; instalación por URL Git real y en otro equipo; API/documentación pública final y actualización de una versión instalada. No se verificaron Built-in, otros sistemas operativos/versiones de Unity, build de un juego con estos tarballs ni generación runtime. Los builds anteriores corresponden a los consumidores principales con el paquete fuente.

Para continuar el producto: transiciones de ancho/carriles y finales de calle; después arte PBR coherente/seamless, accesibilidad, normativa argentina y rendimiento GPU en hardware objetivo. Instalar los visuales en proyectos nuevos o migrar las copias originales antes: agregarlos directamente a los proyectos principales produce GUID duplicados. [Guía de distribución](../../GUIA_DISTRIBUCION_UNITY.md), [checklist del ciclo](../../CICLO_DISTRIBUCION_UPM.md), [gates AAA](aaa-readiness.md).
