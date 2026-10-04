# Trama Roads — cordones, esquinas y perfiles de acceso

**Inicio:** 2026-10-03. **Cierre:** 2026-10-04. **Estado:** implementado y verificado como prototipo. El usuario informó superposición entre vereda y cordón, esquinas T/X dentadas y dificultad para configurar carriles distintos por acceso.

Base preservada: Unity 6000.6.4f1, URP/HDRP 17.6.0, 112 pruebas aprobadas. Preservar las escenas principales, observadas abiertas durante el inicio del ciclo; validar en consumidores `CleanAcceptance`. AAA continúa pendiente.

## Entregables

- [x] Cordón con franja geométrica exclusiva; vereda recortada sin cambiar su borde exterior ni el perfil del conector. Rectas, curvas, pendientes y rampas de cochera.
- [x] T/X con contornos curvos continuos, triangulación determinista y banda exclusiva de cordón. Clasificación por celdas reemplazada por contornos y triangulación controlada.
- [x] Inspector con perfiles efectivos por acceso y selección de la calle conectada; cantidad de carriles, ancho por carril y lados de vereda.
- [x] Edición y realineación transaccional de perfiles en cruces, con límites explícitos y rechazo previo de dependencias no admitidas.
- [x] Pruebas de no superposición, curvatura, triangulación, bocas exactas y variantes asimétricas: 135/135 PASS; las 112 anteriores conservadas.
- [x] 52 capturas URP/HDRP, incluidas doce vistas próximas revisadas. Integración, builds Windows64 y render standalone PASS en ambos.
- [x] Guía de uso, evidencia y planes actualizados. Las cinco escenas principales conservan sus hashes; las mallas guardadas se regeneran con Undo desde RoadNetwork.

## Responsables

| Responsable | Archivos / alcance |
| --- | --- |
| curb_overlap_fix (Luna Max) | RoadSection, RoadSectionMeshBuilder, pruebas de cordón y rampas |
| junction_rounding_fix (Luna Max) | RoadJunctionGeometry, RoadJunction si hace falta, pruebas de cruces |
| junction_access_ux (Luna Max) | RoadJunctionEditor, interfaz de accesos y pruebas propias |
| Agente principal | Integración, utilidades separadas, capturas, Unity, revisión y documentos |

El cordón ocupa los primeros `min(0,16 m, ancho de vereda)` desde el asfalto. La superficie de vereda empieza en su borde exterior. Las rampas reemplazan esa franja cuando rebajan el cordón. No desplazar las superficies artificialmente en altura para ocultar el problema.

## Continuidad

Evidencia previa e intentos intermedios archivados en `Reports/Validation/History/2026-10-03-before-curb-junction-fixes` y `Reports/VisualQA/History/2026-10-03-before-curb-junction-fixes`. Las demos se regeneraron en CleanAcceptance; no se sincronizaron sobre las escenas principales del usuario.

**Estado verificado:** cinco casos nuevos de cordones, siete de geometría T/X y once de perfiles. Retornos elípticos para veredas asimétricas, radio cero y retornos circulares explícitos con empalmes suaves. El relleno de vereda y las normales del cordón siguen los contornos; Undo/Redo recupera referencias y nombres de las mallas generadas. Suite final: 135 aprobadas, cero fallidas y cero omitidas. Integración real de cambio 2→4 carriles con Undo/Redo y 624 sondas de MeshCollider por pipeline, repartidas entre estado base, cambio, Undo y Redo.

**Uso:** seleccionar RoadJunction → **Salidas del cruce** → cambiar **Carriles propuestos** y demás campos → **Aplicar perfiles y realinear bocas**. Los perfiles provienen de RoadSection y son uniformes en cada tramo. El ajuste automático inicial admite calles rectas horizontales sin estructuras, claves verticales ni cadena heredada; no genera transiciones. Para adoptar las correcciones en mallas guardadas: RoadNetwork → **Rebuild road network**. [Guía completa](Packages/com.tramaroads.core/README.JunctionProfiles.md).

**Evidencia de cierre:** [informe del ciclo](Reports/Validation/curb-junction-cycle.md), [regresión conservada](Reports/Validation/curb-junction-regression.json), [escenas preservadas](Reports/Validation/main-scenes-preserved-curb-cycle.json), [matriz de capturas](Reports/VisualQA/README.md) y [render standalone](Reports/Validation/network-runtime-validation.md).

**Límites:** las vistas próximas HDRP nocturnas de T y cordón siguen oscuras. Las capturas estáticas y sondas no certifican todo recorrido ni accesibilidad. La mayor precisión de curvas aumenta triángulos/memoria; GPU, presupuesto, materiales e iluminación finales mantienen abierto el gate AAA.

**Siguiente paso:** transiciones con perfiles distintos en inicio/final y finales de calle, preservando conectores y reconstrucción transaccional. Continuar después arte, iluminación y perfil de producción. No repetir estas pruebas salvo cambios o nuevos fallos.
