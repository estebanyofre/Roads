# Trama Roads — validación de redes, estructuras y conexiones

Este informe conserva el cierre del 2026-10-02. La evidencia actualizada de superficies, cocheras, 112 pruebas y 40 capturas está en [surfaces-driveways-cycle.md](surfaces-driveways-cycle.md); el snapshot anterior de sus artefactos está archivado en `History/2026-10-03-before-surfaces-cycle`.

**Fecha de sesión:** 2026-10-02. **Estado:** prototipo funcional, importación limpia, builds y render standalone verificados; CPU de envío medida, GPU/presupuesto y AAA pendientes.

## Resultado funcional

Unity 6000.6.4f1 y SRP 17.6.0 consumen el mismo paquete neutral en el cierre actual. EditMode: **106/106 PASS**, cero fallos/omitidas, repetidas en URP limpio; se mantienen las 28 pruebas originales. Network pasa en ambos consumidores limpios. Verify había pasado en URP/HDRP con 6000.6.3f1; sus antecedentes se conservan. Los seis fallos de la suite anterior de 85 casos están resueltos. Ver [importación limpia](clean-import.md).

| Área | Evidencia |
| --- | --- |
| Datos y migración | Grafo esquema 2, IDs estables, migración idempotente al abrir escenas antiguas, serialización y protección de mallas compartidas |
| Recorrido 3D | Hermite por estación horizontal, longitud espacial, marcos ortonormales; crestas/valles, alturas negativas, límites de pendiente y errores no finitos |
| T/X | Calzada y vereda a ≤1 mm, anchos distintos, rotación global/plano inclinado, accesos de vereda asimétricos y señalización combinable |
| Reconstrucción | Última geometría válida preservada, rollback por dependencias y referencias de estructura recuperadas mediante Undo/Redo |
| Puentes | Cuatro estilos, módulos, apoyos/exclusiones, LOD/proxies; nuevas regresiones para gálibo bajo vigas y capiteles |
| Túneles | Tres estilos, portales/servicio/ventilación/luminarias; collider del techo abovedado deja libre la circulación |
| Terrain | Uno y varios Terrain, restauración de alturas/holes/detalles/árboles, persistencia, idempotencia y preflight de conflictos; identidad/orden de prototipos protegidos |
| Menú de conexiones | 13 casos nuevos: ambos extremos y Undo/Redo, cuatro curvas, T/X inclinados, ocupado, siete estilos y guardado/recarga |

Los tests están en [editmode-results.xml](editmode-results.xml). Los assets y módulos siguen siendo de prototipo; esta evidencia no certifica normas, accesibilidad ni comportamiento de tráfico.

## Uso del menú nuevo

Seleccionar una calle y usar **Agregar desde inicio/final** en el inspector o los puntos de SceneView. También está **Tools → Trama Roads → Crear desde una conexión libre**. Se puede elegir recta, curvas, T izquierda/derecha, X, cuatro tipos de puente y tres de túnel.

La creación coloca y conecta la pieza, hereda anchos/veredas/marcas/superficie/materiales y selecciona el resultado. Los puertos ocupados se deshabilitan y los incompatibles muestran un motivo. Las sendas, carteles y movimientos internos de carriles se configuran aparte. Las dimensiones iniciales se editan después: sección 30 m, curva 35° y radio de cruce 3 m. Izquierda/derecha se refiere al crecimiento hacia afuera desde el extremo elegido; se corrigió la inversión del inicio y los cuatro casos ahora verifican espacialmente el lado de crecimiento y que el tramo existente conserva su transform. Todos pasan en la suite final.

Los puentes/túneles generan geometría sin excavar Terrain. Los kits se guardan en `Assets/TramaRoadsUser/Kits`; permanecen como assets reutilizables después de Undo. Si su estilo fue personalizado y contradice la etiqueta elegida, se rechaza antes de crear objetos, mostrando esperado/actual y preservando el asset; hay dos regresiones específicas. La excavación requiere configuración y Build/Update explícito. Una T/X no fuerza cambios en la pendiente residual de la calle existente.

Pruebas reales de consumidores: [URP](connection-workflow-urp.md) y [HDRP](connection-workflow-hdrp.md), creación de recta/X, materiales y Undo. La interfaz del menú se auditó en código; no hay captura automatizada de su interacción gráfica.

## Escenas y revisión visual

Cada consumidor tiene 16 secciones, **996 m** y 9 estructuras, T/X, dos/cuatro carriles, elevación/depresión, vía inferior independiente y túnel excavado. Escenas en `Unity/TramaRoadsURP` y `Unity/TramaRoadsHDRP`, subcarpeta `Assets/TramaRoadsNetwork/Scenes/NetworkDemo.unity`.

Fingerprint de línea central/carriles igual en ambos: `0BD02E43C8EFA81F0E1C5A94CF1A45CD1D929B39230B255A2EB19771B43EB83E`. El hash usa muestras de línea central; no compara todas las mallas ni píxeles. Informes [URP](network-structures-urp.md) y [HDRP](network-structures-hdrp.md).

Hay 28 capturas de 1280 × 720: siete cámaras, día/noche y ambos pipelines. Conversión sRGB verificada con gris lineal 0,18. HDRP usa sol 80.000 lux y exposición diurna EV100 14. La [revisión visual](../VisualQA/README.md) registra noche demasiado oscura, materiales/modelos de prueba, facetas del túnel y paridad de charcos pendiente.

Tras la reparación de LOD se sincronizó únicamente `Assets/TramaRoadsNetwork` a los consumidores principales: 29 archivos URP y 31 HDRP, más sus metas de carpeta; hashes idénticos. Las escenas finales tienen 48/52 GUID referenciados respectivamente, todos resueltos entre Assets, Core, dependencias SRP 17.6.0 y recursos incorporados de Unity. Evidencia: [network-demo-sync.json](network-demo-sync.json). El Volume propio del barrio evita sustituir el perfil de la demo anterior. No se copió Library ni configuración de usuario.

## Complejidad y rendimiento

| Medida de escena | URP | HDRP |
| --- | --- | --- |
| MeshRenderers, incluidos fuentes/LOD/proxies | 808 | 808 |
| Instancias de triángulos, incluidos todos los LOD | 90.620 | 90.620 |
| Mallas únicas | 511 | 511 |
| Memoria de mallas reportada por Unity | 2.960.568 bytes | 2.960.568 bytes |
| Reconstrucción por dependencias + Undo | 1.223,24 ms | 1.128,00 ms |
| Reconstrucción explícita de 9 estructuras/excavación | 762,88 ms | 661,73 ms |

Los tiempos son una muestra de editor sin controlar carga externa; los conteos no son draw calls ni rendimiento GPU. Ver [URP](network-complexity-urp.md) y [HDRP](network-complexity-hdrp.md).

Builds finales **Windows64 Development PASS**: [URP](network-build-urp.md), 188.768.292 bytes, 4 advertencias; [HDRP](network-build-hdrp.md), 218.726.422 bytes, 2 advertencias. La repetición incremental tras reparar LOD usó caché y duró 12,31/14,53 s; las primeras builds en las copias limpias habían durado 4:59/7:45. No son tiempos comparables de una compilación sin caché global. Los logs registran, entre otras, la advertencia del helper privado `DestroyObject` que oculta el nombre heredado de Unity.

El benchmark final confirma render offscreen con 240 callbacks, PNG reciente y diferencia de píxeles al ocultar calles. CPU del envío medio/p95: URP 0,843/0,998 ms; HDRP 1,859/2,139 ms, en RTX 3050 Laptop/Ryzen 7 4800H. GPU y draw calls no disponibles (`-1`), no coste cero. El bucle del player no representa FPS ni ejecución GPU; el envío excluye presentación de ventana. Durante la inspección se encontró y reparó descarte temprano de estructuras: el proxy final ahora permanece visible a distancia, con dos regresiones nuevas y demos/builds regeneradas. Detalle, capturas y límites en [network-runtime-validation.md](network-runtime-validation.md).

## Pendientes de producción

Charcos HDRP propios, PBR seamless y materiales/modelos/proxies finales, noche/interior y probes; transiciones/finales/cocheras/rebajes; partición/culling/batching/memoria; recorrido, GPU/draw calls y presupuestos en hardware objetivo; normativa argentina e instalación del paquete publicado en otro equipo. La importación local limpia ya pasó. Gálibo muestreado de 5,5 m y límites 8/20 % son parámetros provisionales. Puertas técnicas visuales sin corredor. Restaurar Terrain antes de eliminar la estructura.

Checklist de continuación: [CICLO_REDES_ESTRUCTURAS.md](../../CICLO_REDES_ESTRUCTURAS.md) y [PLAN_IMPLEMENTACION.md](../../PLAN_IMPLEMENTACION.md).
