# Relevamiento y mejoras — Trama Roads

**Fecha:** 2026-10-30. **Versión analizada:** 0.3.0-preview.1 (`main`, commit `c2ad867`).

Este documento resume el relevamiento completo del paquete `Packages/com.tramaroads.core`, los visuales `com.tramaroads.urp`/`com.tramaroads.hdrp` y los consumidores `Unity/TramaRoadsURP` y `Unity/TramaRoadsHDRP`. Agrupa los hallazgos en tres ejes: **usabilidad del editor**, **calidad visual AAA** y **optimización**. Cada eje termina con una hoja de ruta priorizada.

Decisiones tomadas para el trabajo siguiente:

1. Prioridad: **editor completo** (Fase 1), luego optimización (Fase 2) y visual AAA (Fase 3).
2. El trazado libre usa el **sistema propio** (`RoadAlignment`/`RoadPathSampler`: rectas, arcos y clotoides), sin agregar Unity Splines.
3. Las mejoras visuales mantienen **paridad URP/HDRP**.
4. La interfaz del editor queda en **inglés con localización al español** (seleccionable en *Preferences > Trama Roads*).

---

## 1. Usabilidad y herramientas del editor

### Lo que ya funciona bien

- Crecer la red desde un conector libre: punto clicable en la escena → menú recta, curva, T/X, elevación, depresión, puente, túnel o final (`RoadSectionEditor.cs`, `RoadConnectionCreationUtility.cs`).
- Undo/Redo transaccional en creación, reconstrucción, rampas, rulos y rotondas; si una reconstrucción falla se conserva la geometría anterior.
- Auto-refresh con debounce que distingue cambios de superficie (sin regenerar mallas) de cambios de geometría.
- Kits de puente/túnel, perfiles de superficie y VFX como ScriptableObjects reutilizables.

### Brechas encontradas

| Área | Situación | Impacto |
| --- | --- | --- |
| Punto de entrada | No había una ventana o paleta principal; las piezas se repartían entre menús Tools, GameObject, Assets, inspectores y ventanas sueltas. | Alto: el usuario no descubre qué puede crear. |
| Dibujo libre | No existía herramienta clic-para-colocar; las calles solo crecían desde un conector existente o desde *Create Starter Roads* (dos rectas fijas). | Alto |
| Snapping | Solo "conectar inicio activo a final seleccionado" desde un menú; sin snapping por proximidad. | Alto |
| Parámetros de creación | Valores fijos: recta 30 m, radio de curva `max(35, ancho+10)`, radio de esquina 3 m, elevación ±3 m en 60 m. | Medio |
| Tipos de calle | Sin presets reutilizables de sección transversal (local, avenida, autopista, rural). | Medio |
| Piezas sin herramienta | Autopista completa (solo en `HighwayDemoBuilder`, que reemplazaba la escena abierta sin avisar); rotonda creada en el pivote de la vista sin enlace a calles; T/X del menú GameObject quedaba vacía y sin construir. | Alto |
| Handles en escena | Solo existían en conectores, estación de rampa y radio de isla de rotonda. Sin handles para largo/radio de tramo, claves verticales, rango de puentes/túneles, finales, cocheras, daños, señales ni accesos de rotonda. | Alto |
| Movimiento | Mover un tramo con la herramienta Move no actualizaba los vecinos: el auto-refresh solo observaba campos serializados del componente. | Medio |
| Feedback | Errores en la consola (`Debug.LogWarning`); menús sin validación; *Include in build* modificaba `EditorBuildSettings` sin confirmar ni deshacer. | Medio |
| Idioma | Mezcla de inglés, tú, usted y voseo en la misma interfaz. | Medio |
| Tooltips | Ausentes en `RoadRamp`, `RoadStructureSpan`, `RoadEndCap`; pocos en `RoadRoundabout`. | Bajo |
| Documentación | Botón documentado como "Build / Update Structure" pero rotulado "Build Structure"; README enlazaba el manual 0.2; aviso de bake mencionaba `RoadWorldManifest` en vez de `RoadBakeManifest`. | Bajo |
| Atajos | Ningún `[Shortcut]`. | Bajo |

### Fase 1 — Editor completo (implementada el 2026-10-30)

1. **Base común:** localización EN/ES de menús, ventanas, botones e inspectores (`RoadText`, *Preferences > Trama Roads*); avisos en la vista de escena (`RoadEditorFeedback`); presets `RoadTypePreset` integrados (calle local, avenida, mano única, rural, tierra, calzada de autopista de 2 y 3 carriles) y guardables como asset. Los mensajes de validación de las APIs conservan su texto original.
2. **Parámetros de creación configurables** (`RoadCreationSettings`): largo de recta, ángulo y radio de curva, radio de esquina y largo de ramas de cruces, largo y desnivel de rampas, estilos de puente/túnel y tipo de final. Las llamadas por código sin ajustes conservan los valores originales.
3. **Paleta Road Builder** (`Tools > Trama Roads > Road Builder`, `Alt+Shift+B`): todas las piezas en un solo lugar, tipo de calle activo, parámetros, validación de red con problemas clicables, horneado con tamaño de sector y carpeta, y alta en Build Settings con confirmación (no se puede deshacer con Undo porque Build Settings no es un objeto serializado de escena).
4. **Herramienta de dibujo** (`RoadDrawTool`, `Alt+Shift+R`): clic sobre colliders/Terrain/plano, esquinas clotoide-arco-clotoide con radio ajustado automáticamente, vista previa con radio mínimo y pendiente, enganche a extremos libres con herencia de perfil, rumbo y pendiente, grilla/ángulo con Ctrl, calzadas separadas y un solo paso de Undo. Los puntos quedan en `RoadPathAuthoring` y se editan arrastrándolos.
5. **Handles en escena:** largo, ángulo y radio de tramos, elevación de claves verticales, estación de cocheras/daños/sendas/señales, inicio y fin de puentes/túneles, radio de cul-de-sac y ángulo de accesos de rotonda.
6. **Operaciones de red:** dividir y unir tramos conservando identidad y elementos; insertar un cruce T/X en el medio de una calle recta; cruces T/X y rotondas completos con calles en cada acceso (también desde *GameObject > Trama Roads*); seguimiento de movimientos con la herramienta Move; el ejemplo de autopista confirma antes de reemplazar la escena.
7. **Pulido:** tooltips en ramales, estructuras, finales y rotondas; `AddComponentMenu`; atajos; menús en inglés con validación; documentación y nombres de botones corregidos.

**Verificación:** 343/343 pruebas EditMode en URP y 343/343 en HDRP (322 anteriores + 21 nuevas de `RoadEditorToolingEditModeTests`), Unity 6000.6.7f1. La interacción manual en la vista de escena (dibujo con mouse, arrastre de handles) no está cubierta por pruebas automáticas.

---

## 2. Calidad visual (objetivo AAA)

Estado declarado por el propio proyecto: "Calidad visual: PENDIENTE" (`Reports/Validation/aaa-readiness.md`); el catálogo `Reports/VisualQuality/approved-assets.json` está vacío.

### Brechas encontradas

1. **Materiales:** PBR solo en asfalto y vereda, con texturas de 1254 px (no potencia de 2) y la máscara PBR desactivada en el perfil URP. Cordón, pintura, hormigón, metal y señales usan Lit de color plano. Los sets 2K coherentes (albedo, normal, máscara, height de 16 bits) están en `ArtSource/Textures/ProductionCandidates/PBR-v1/` sin integrar.
2. **Repetición:** sin anti-tiling (stochastic, macro variación ni detail normal). Los charcos usan la misma UV que la base y repiten cada 2 m.
3. **Decals:** no se usan. URP no tiene la Decal feature y el shader propio no soporta DBuffer; HDRP tiene `enableDecals: 0`.
4. **Marcas viales:** tiras opacas elevadas 1,5–2,5 cm que proyectan sombra; el patrón de trazos reinicia en cada sección; sin desgaste, retrorreflexión, flechas ni textos.
5. **UVs:** discontinuas entre secciones (V por estación local) y en cruces (proyección XZ rotada); paredes de cordón sin extensión U; parches de daño con UV local.
6. **Geometría:** cordones de caja sin bisel ni cuneta (en rectas, cubos primitivos estirados); cordón de rotonda 0,18 m frente a 0,12 m en el resto; sin bombeo por defecto; calles sin LOD; sin UV2 de lightmap ni static flags.
7. **Clima:** humedad uniforme solo en asfalto (marcas, cordones y veredas nunca se mojan); sin ripples, lluvia con estelas, niebla ni volumétricos; SSR apagado en HDRP; ninguna escena tiene reflection probes.
8. **Iluminación:** URP en LDR, sin MSAA/TAA, sombras a 50 m; el shader URP ignora lightmaps y probe volumes y usa `UsePass` (incompatible con SRP Batcher). HDRP sin cielo físico, tonemapping ni bloom. Noche con postes primitivos y luces puntuales sin sombra.
9. **Props:** no hay guardrails, New Jersey, bolardos, semáforos, biblioteca de señales, bocas de tormenta, tapas ni luminarias reales. Los 17 módulos FBX de estructuras son prototipos con colores técnicos.

### Fase 3 — Hoja de ruta visual (paridad URP/HDRP)

1. Integrar PBR-v1 2K (potencia de 2, BC7/BC5, mips) para asfalto, vereda, hormigón y metal; crear PBR de cordón y pintura; usar el canal de detalle y la height (parallax).
2. Anti-tiling stochastic/hex con macro variación y detail normal; UV de charcos independiente en espacio mundo.
3. Capa de decals (URP Decal feature + DBuffer en el shader, HDRP decals): grietas, parches, aceite, neumáticos, tapas y bocas de tormenta.
4. Marcas con textura y desgaste, sin sombra, depth offset en lugar de elevarlas, patrón continuo entre secciones por estación global, flechas/textos y respuesta retrorreflectiva nocturna.
5. UVs continuas entre sección y cruce; UV correcta en paredes de cordón y parches.
6. Cordón con bisel y cuneta, bombeo, LOD de calles, UV2 de lightmap, static flags y soporte de lightmaps/probe volumes en el shader URP.
7. Clima: humedad por máscara en todos los materiales, ripples y agua corriendo, lluvia con estelas iluminadas, niebla y volumétricos.
8. Escena de referencia día/noche/lluvia con reflection probes/APV, SSR (HDRP), cielo físico, HDR + tonemapping, TAA y sombras a mayor distancia.
9. Luminarias reales con perfiles IES y sombras; iluminación de túneles.
10. Biblioteca de props y arte final de los 17 módulos estructurales.

---

## 3. Optimización

Medidas actuales (RTX 3050 Laptop, Ryzen 7 4800H): autopista URP ≈198 draw calls en escena frente a ≈64 horneada, p95 CPU 7–8 ms; HDRP p95 CPU 11–12 ms. No hay presupuesto ni hardware objetivo aprobados.

### Brechas encontradas

1. **Rebuild completo:** cualquier edición reconstruye toda la red cuando la escena tiene un `RoadNetwork` (`RoadAutoRefresh.cs` → `RoadNetworkEditor.TryRebuildWithUndo`). Los cruces se generan dos veces por rebuild (validación y staging).
2. **Mallas duplicadas en la escena:** tras combinar por material, las mallas fuente quedan serializadas. `HighwayDemo.unity` pesa 19,7 MB con 2500 mallas; `NetworkDemo.unity`, 12,9 MB.
3. **Búsquedas O(N²):** `FindObjectsByType<RoadRamp>` en cada vereda/cordón/línea; `DestroyGeneratedMeshIfUnshared` recorre todas las secciones por cada malla; cuatro búsquedas de escena en la validación de `RoadEndCap`.
4. **Generación:** un GameObject + Mesh por trazo o dígito; `RecalculateNormals/Tangents` por tira aunque el muestreador ya conoce la normal; API de arrays legacy; sin Jobs, Burst ni `MeshDataArray`.
5. **SRP Batcher roto** por `MaterialPropertyBlock` en asfalto, cruces, piezas y dígitos; las líneas de borde no entran en ninguna categoría de batch.
6. **Sin static flags** ni occlusion culling; sin GPU instancing en props; colliders no convexos que comparten la malla de render.
7. **Bake:** no suelda vértices (3 por triángulo); el LOD1 es la misma malla sin detalles.
8. **Runtime:** `RoadWorldStreamer.Update` recorre todos los chunks cada frame aunque no cambie de sector; `RoadVfxController` evalúa el trazado 9 veces por frame y transforma cada vértice dos veces.
9. **Higiene:** `RoadSection.cs` tiene 2036 líneas; la lógica stage→commit→destroy está duplicada en cuatro clases y `CreateMesh` en seis; ~30 `.log` versionados en `Reports/Validation`; sin pruebas PlayMode ni de rendimiento.
10. **Disco local:** los proyectos de aceptación `Unity/TramaRoadsUPM*` ocupan ≈8,2 GB y `TramaRoadsURPValidation` 1 GB (ignorados por Git); tres copias de `ReleaseFeatureAcceptance.cs` están desactualizadas.

### Fase 2 — Hoja de ruta de optimización

1. Rebuild incremental por objeto y dependientes; eliminar la doble generación de cruces.
2. Contexto de rebuild con las búsquedas de escena cacheadas.
3. Marcas acumuladas por material en una malla por sección; eliminar mallas fuente; normales desde el muestreador; `MeshDataArray`, luego Jobs + Burst.
4. Mallas generadas como assets opcionales para reducir el peso de las escenas.
5. SRP Batcher: humedad/suciedad por material compartido; quitar `UsePass` del shader URP; batch de líneas de borde.
6. Static flags, occlusion culling, instancing de props y colliders simplificados.
7. Bake con vértices soldados, LOD1 simplificado y `UploadMeshData(true)`.
8. Streamer que solo recalcula al cambiar de sector; VFX con test de frustum barato.
9. Dividir `RoadSection`; unificar stage→commit y `CreateMesh`; dejar de versionar `.log`; pruebas PlayMode y de rendimiento.
10. Proyectos de aceptación temporales (uno por pipeline, borrados al terminar) que referencien `Tools/UpmAcceptance` en vez de copiarlo.
11. Fijar hardware y presupuesto (draw calls, ms CPU/GPU, memoria) y medirlos en build.
