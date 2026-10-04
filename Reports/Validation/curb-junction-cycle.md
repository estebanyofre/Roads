# Trama Roads — cierre de cordones, esquinas y perfiles

**Fecha:** 2026-10-04. **Resultado:** correcciones verificadas como prototipo en URP y HDRP 17.6.0 con Unity 6000.6.4f1. Calidad AAA de producción pendiente.

El cordón y la vereda tienen superficies exclusivas. Los cruces T/X usan contornos redondeados en lugar de escalones por celdas. El inspector permite cambiar carriles, ancho por carril y veredas de cada salida, realinear los accesos afectados y deshacer o rehacer toda la operación.

## Implementación y uso

La banda de cordón ocupa `min(0,16 m, ancho de vereda)` desde el borde de calzada, con altura de 0,12 m. La vereda empieza después de esa banda y conserva su borde exterior. Las rampas de cochera reemplazan el cordón dentro de su intervalo. Una vereda más estrecha que la banda queda consumida por el cordón.

Los retornos T/X comparten los vértices de sus bordes. Los arcos se muestrean con error máximo de cuerda de 0,25 mm y la triangulación usa intersecciones en doble precisión. Hay retornos asimétricos, radio cero y radios personalizados con empalmes a las bocas. Las tapas y paredes tienen normales separadas; las paredes curvas siguen el retorno.

Para configurar una salida: **RoadJunction → Salidas del cruce → Carriles propuestos → Aplicar perfiles y realinear bocas**. También permite ancho por carril y veredas. El ajuste incorpora los T/X conectados mediante calles compartidas y conserva identificadores, materiales, centros de cruces, rumbos y extremos libres. Los cambios se aplican después de validar y preparar las mallas; los casos rechazados conservan la geometría anterior. Señales y sendas mantienen su estación desde el inicio del tramo, por lo que pueden cambiar de posición mundial al realinearlo.

El ajuste automático admite inicialmente calles rectas horizontales de escala unitaria, sin claves verticales, estructuras ni dependencias de la cadena heredada. Cada sección conserva un perfil uniforme; no crea una transición gradual de carriles. [Guía y restricciones](../../Packages/com.tramaroads.core/README.JunctionProfiles.md).

Las cinco escenas principales conservaron sus hashes: [comprobación](main-scenes-preserved-curb-cycle.json). Se trabajó en consumidores CleanAcceptance y no se reemplazaron las escenas del usuario. Para regenerar sus mallas guardadas con el código nuevo, seleccionar **RoadNetwork → Rebuild road network**. Si un cambio de radio necesita más espacio para su boca, usar la realineación de perfiles actuales antes de reconstruir.

## Validación final

| Verificación | Resultado y evidencia |
| --- | --- |
| EditMode | 135/135 PASS, cero fallos/omitidas. Las 112 anteriores, incluidas las 28 originales, conservadas: [XML](editmode-results.xml), [comparación de regresión](curb-junction-regression.json) |
| Casos nuevos | Cinco de cordones, siete de geometría T/X y once de edición de perfiles |
| Editor integrado | Cambio real 2→4 carriles en calle compartida, materiales/IDs y Undo/Redo: [URP](junction-profile-workflow-urp.md), [HDRP](junction-profile-workflow-hdrp.md) |
| MeshCollider | 624 sondas por pipeline: 156 en base, cambio de perfil, Undo y Redo. Una superficie esperada por muestra, altura dentro de 1 mm y normal con producto escalar >0,99 |
| Escenas/capturas | 16 secciones, 996 m, dos cruces, nueve estructuras y cinco cocheras; 52 PNG. Doce vistas nuevas próximas revisadas: [matriz](../VisualQA/README.md) |
| Build Windows64 Development | PASS: [URP](network-build-urp.md), tres advertencias; [HDRP](network-build-hdrp.md), una advertencia |
| Render standalone | Ambas capturas y métricas finales verificadas; CPU de envío medida, GPU/draw calls no disponibles: [informe](network-runtime-validation.md) |

Sondas por estado: [URP base](geometry-colliders-urp.md), [perfil](geometry-colliders-urp-profile.md), [Undo](geometry-colliders-urp-profile-undo.md), [Redo](geometry-colliders-urp-profile-redo.md); [HDRP base](geometry-colliders-hdrp.md), [perfil](geometry-colliders-hdrp-profile.md), [Undo](geometry-colliders-hdrp-profile-undo.md), [Redo](geometry-colliders-hdrp-profile-redo.md). Son muestras de la fixture, no certificación de toda circulación o de cualquier perfil.

Comparación cercana URP: [esquina X anterior](../VisualQA/History/2026-10-03-before-curb-junction-fixes/network-urp-day-cross-corner.png) y [esquina X corregida](../VisualQA/network-urp-day-cross-corner.png). Las vistas diurnas muestran contornos redondeados y la banda exclusiva del cordón; no se observa el color de shader de error. Las vistas próximas HDRP nocturnas de T y cordón siguen demasiado oscuras para aprobar su detalle. Una captura estática no certifica ausencia de parpadeo en todo recorrido.

## Costo y pendientes

Ambos barrios registran 811 MeshRenderers, 105.400 instancias de triángulos, 523 mallas únicas y 4.687.176 bytes de mallas. La base anterior tenía 92.848 triángulos y 3.052.728 bytes: la mayor precisión añade 12.552 triángulos y 1.634.448 bytes. Los conteos incluyen fuentes y todos los LOD; no son draw calls. La reconstrucción editor fue 1598,26 ms URP y 1307,76 ms HDRP, una muestra sin control de carga externa. [Complejidad URP](network-complexity-urp.md), [HDRP](network-complexity-hdrp.md).

Siguiente alcance funcional: transiciones de ancho/carriles y finales de calle. Continúan abiertos materiales coherentes/seamless, iluminación nocturna, arte de estructuras, accesibilidad, normativa argentina, perfil GPU y presupuesto en hardware objetivo. [Control AAA](aaa-readiness.md), [plan para retomar](../../PLAN_IMPLEMENTACION.md).

Los intentos intermedios y la base anterior se conservan en `History/2026-10-03-before-curb-junction-fixes`. La importación sin Library del ciclo anterior es histórica; este ciclo reutilizó las Library de aceptación. Los logs finales de Unity están en la raíz del proyecto; no se observaron errores de compilación ni advertencias de objetos generados sin registro/dangling en las verificaciones finales de Tests/Network.

Revisión de cierre de archivos: los enlaces locales de los ocho documentos de uso/plan/evidencia revisados resuelven; no hay GUID duplicados en el paquete Core ni `.meta` ausentes en los seis recursos nuevos. Las escenas de aceptación guardadas no contienen jerarquías temporales de preparación. Los hashes principales se volvieron a comprobar después del cierre documental, sin cambios.
