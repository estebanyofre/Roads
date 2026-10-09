# Trama Roads — control de preparación AAA

**Fecha:** 2026-10-09.

**Resultado:** V0, redes/recorrido 3D/estructuras, menú, cocheras y superficies URP/HDRP verificados como prototipos. Cordones exclusivos, retornos T/X redondeados y perfiles por acceso verificados. Preview UPM local aceptada; publicación con calidad AAA no aprobada.

Este control separa la implementación verificable de los requisitos de producción. El núcleo común ya incluye HDRP, grafo ramificado, T/X, puentes, túneles y Terrain reversible. Arte, iluminación nocturna, rendimiento de destino, accesibilidad y publicación siguen pendientes.

**Ciclo funcional anterior:** colliders desde conexiones, elevación/depresión/túneles en menú, señales circulares/pintadas, auto-refresh y finales rectos validados; **191/191 en cada pipeline** tras el ajuste de densidad y contador de lluvia. [Regresión más reciente](RainDensity20261009/README.md). VFX de lluvia/aerosol/polvo con límites, techo, máscara compartida y profundidad suave; caché vertical sin asignaciones tras calentamiento. Cuatro candidatos PBR originales 2K/16 mapas/16 capturas permanecen fuera del paquete sin aprobación AAA. Exportación final bloquea recursos históricos no aprobados. La comparación previa dio 27/28 hashes coincidentes con el respaldo inicial; NetworkDemo URP cambió y se conserva fuera del commit. [Evidencia del ciclo](editor-signs-vfx-cycle.md).

**Entrega actual:** 0.2.0-preview.1, manual portable y materiales de vereda por lado; 197/197 desde tarballs en consumidores nuevos URP/HDRP y builds Windows64 Development PASS en ambos. [Evidencia](UserRelease20261009/README.md). Arte final, normativa y objetivo AAA continúan pendientes.

Objetivo Windows/URP 1080p/60 FPS. Build de 996 m con VFX y render a 1080p PASS; CPU de envío 1,040/1,358 ms medio/p95 en la muestra del 2026-10-09. GPU/draw calls/FPS no disponibles en offscreen, por lo que el presupuesto sigue abierto. Las capturas y medidas del barrio de los ciclos anteriores conservan su carácter histórico.

| Gate | Estado | Evidencia actual | Cierre requerido |
| --- | --- | --- | --- |
| Geometría y red | PASS PROTOTIPO | Esquema 2, marcos 3D, T/X redondeados, bandas exclusivas de cordón y final recto; barrio de 996 m | Transiciones, retornos vehiculares, cruces arbitrarios y peralte |
| Pruebas de regresión | PASS | 197/197 desde tarballs 0.2.0-preview.1 en consumidores nuevos URP/HDRP 6000.6.4f1; las 191 anteriores y 28 originales siguen PASS. La aceptación previa por tarball tiene 135/135 | Ampliar al siguiente alcance y probar versión publicada |
| Flujo de editor | PASS PROTOTIPO | Menú de curvas/T/X/elevación/depresión/túneles/puentes/final, colliders heredados, perfiles por acceso y auto-refresh con Undo/Redo | Previsualización, parámetros de creación, dividir/unir y revisión manual de UX |
| Puentes y túneles | PASS PROTOTIPO | Cuatro kits de puente, tres de túnel; 17 FBX originales, colliders y último LOD que conserva envolvente | Arte/silueta de proxies finales, apoyos complejos, recorrido completo y gálibo certificado |
| Terrain | PASS PROTOTIPO | Excavación explícita reversible; alturas/holes/vegetación, persistencia y conflictos de prototipos | Más resoluciones/casos de producción y UX al eliminar objetos |
| Física y accesibilidad | PARCIAL | Colisiones 3D/estructuras/rampas; 624 sondas de T/X y encastres por pipeline en base/cambio/Undo/Redo | Circulación integral, garajes/contexto y accesibilidad |
| URP | PASS PROTOTIPO | Shader propio, PBR y charcos; barrio y creación desde conector sin shader de error | Materiales finales, probes e iluminación de destino |
| HDRP | PASS PROTOTIPO | Shader propio, charcos localizados PASS, Lit fallback, EV100 14 y barrio equivalente | SSR/arte final, batching y ajuste artístico entre pipelines |
| Calidad visual | PENDIENTE | 52 capturas históricas de red; cordones/esquinas corregidos. Ciclo actual: 18 capturas editor/VFX y 16 PBR; cuatro conjuntos originales 2K fuera del paquete y catálogo de aprobación vacío | Compresión/mips, repetición/desgaste, probes/noche, arte estructural y aprobación de materiales/VFX |
| Rendimiento | PARCIAL | Builds PASS, complejidad/memoria y CPU de envío medidas; render standalone probado con PNG/callbacks | GPU/draw calls disponibles, recorrido, optimización y presupuesto en hardware de destino |
| Perfil Argentina | PENDIENTE | Metros, km/h, circulación por derecha; valores de pendiente/gálibo provisionales | Normativa, señalética, accesibilidad y presets con fuentes |
| Distribución | PASS PREVIEW LOCAL | MIT, tres tarballs con inventario, Starter portable, documentación y aceptación URP/HDRP con visuales/Core solo; GUID sin duplicados ni referencias pendientes | Publicación real, URL Git/otro equipo, actualización y API estable |

## Evidencia reproducible

- [Cierre de distribución UPM](upm-distribution-cycle.md): aceptación desde tarballs finales, 135/135, cuatro capturas Starter, auditoría de 270 archivos y preservación de escenas/kits. La excepción de fingerprint del manifiesto instalado y el dirty flag de la escena vacía de QA se registran explícitamente; no equivalen a cambios de una escena del usuario.

- `Reports/Validation/prototype-validation.md`: medidas, señalización, conexiones, superficie compartida y máscara de charcos.
- `Reports/Validation/editmode-results.xml`: 191 aprobadas, 0 fallidas y 0 omitidas. XML por pipeline y comparación con las 189 anteriores en `RainDensity20261009`. `EditorSigns20261008` y `editor-signs-regression.json` conservan el ciclo de 189 frente a 135; `curb-junction-regression.json` es la comparación histórica de 135 frente a 112.
- `Reports/Validation/network-structures-urp.md` y `network-structures-hdrp.md`: 16 secciones, 996 m y 9 estructuras; mismo fingerprint de línea central. No equivale a comparar todas las mallas/píxeles.
- `Reports/Validation/connection-workflow-urp.md` y `connection-workflow-hdrp.md`: creación real de recta/X, materiales y Undo en cada consumidor.
- `Reports/Validation/network-complexity-*.md`: 811 MeshRenderers, 105.400 instancias de triángulos, 523 mallas únicas y 4.687.176 bytes de mallas, incluyendo fuente/LOD/proxies. Son conteos, no draw calls. Los retornos precisos aumentan triángulos/memoria frente a la base anterior de 92.848 triángulos y 3.052.728 bytes; requiere presupuesto de producción.
- `Reports/VisualQA/README.md`: matriz de 52 capturas y límites de la revisión visual.
- `Reports/Validation/clean-import.md`: importación sin Library previa, Network PASS en ambos consumidores y regresión final de curvas desde Start/End.
- `Reports/Validation/network-runtime-validation.md`: CPU del envío medio/p95 URP 0,857/0,996 ms y HDRP 1,821/2,008 ms; GPU/draw calls no disponibles. El bucle no se interpreta como FPS ni como mejora controlada frente a la muestra anterior.
- `Reports/Validation/network-demo-sync.json`: sincronización histórica del 2026-10-03, hashes iguales y cero GUID sin resolver en YAML copiado; no es una auditoría de todos los campos transitivos del template. En este ciclo no se sincronizaron demos: `main-scenes-preserved-curb-cycle.json` demuestra que las cinco escenas principales conservaron sus hashes.
- [Cierre actual de cordones y cruces](curb-junction-cycle.md): perfiles por salida, pruebas, colliders, capturas/builds y límites. [Guía de perfiles](../../Packages/com.tramaroads.core/README.JunctionProfiles.md).
- `Reports/Validation/junction-profile-workflow-*.md` y `geometry-colliders-*.md`: edición real 2→4, IDs/materiales y Undo/Redo con 624 sondas por consumidor.
- `Reports/Validation/surfaces-driveways-cycle.md`: cierre histórico del 2026-10-03 de cocheras, textura v2, noche y shader HDRP.
- `unity-tests.log`, `unity-network.log` y `unity-hdrp-network.log`: cierre con Unity 6000.6.4f1; resultados anteriores de 6000.6.3f1 en `Reports/Validation/History/2026-10-02-unity-6000.6.3`.

Las pruebas del menú cubren ambos extremos y Undo/Redo, curvas, cruces inclinados, puertos ocupados, siete estilos y recarga de kits/conexiones. La interfaz visual del menú no se capturó automáticamente. Los kits reutilizables permanecen como assets después de Undo. Los movimientos internos de carriles se configuran manualmente.

La auditoría `urp-template-reference-audit.md` identifica once GUIDs sin resolver en datos antiguos del template, fuera del YAML de Trama copiado. Cuatro son subassets huérfanos y siete pertenecen a recursos de probes obsoletos. Importación/limpieza de esos datos pendientes antes de publicar; los builds aprobados no equivalen a una auditoría global de referencias.

## Límites materiales observados

Las fuentes históricas de color tienen 1254 × 1254 px y conservan diferencias de borde; su normal/AO no describen el albedo v2 ni representan adquisición física. Los candidatos nuevos de Blender sí tienen canales coherentes nativos 2K, pero permanecen sin aceptación artística ni integración final. La máscara de charcos es artística, funciona en ambos shaders y repite visiblemente a 2 m. HDRP no es compatible con SRP Batcher en esta implementación. Los modelos siguen siendo de prueba. La noche mejora, pero conducción/bajo puente y las vistas próximas de T/cordón HDRP siguen oscuras; túneles requieren revisión de facetas y portal. Las capturas estáticas no certifican todo recorrido ni ausencia de parpadeo en movimiento. No se declara una validación sin advertencias. Las primeras importaciones UPM sin Library son del 2026-10-05; las cuatro variantes finales reutilizan esos consumidores. El barrio principal conserva su evidencia anterior; la nueva build VFX se generó en QA.

El gálibo se calcula mediante muestreo y envolventes aproximadas, no mediante una certificación de todas las intersecciones estructurales. El objetivo 5,5 m y las pendientes 8/20 % no se presentan como normas argentinas. Las puertas técnicas son módulos cerrados sin corredor de evacuación. Los respaldos antiguos sin identidad de prototipos no deben sobrescribir vegetación. Restaurar Terrain antes de eliminar una estructura excavada.

## Prioridad de cierre

1. Fijar presupuestos y medir GPU/draw calls y recorrido en hardware de destino; una vista elevada fija y CPU de envío no sustituyen el perfil completo ni pruebas nocturnas.
2. Completar PBR coherente/seamless, escala independiente de charcos y arte/iluminación final del catálogo.
3. Optimizar partición, batching, LOD y memoria de fuentes; medir culling y circulación en build.
4. Implementar transiciones, retornos vehiculares, perfiles geométricos de vereda y accesibilidad; ampliar edición y terreno. Materiales por lado ya están aprobados funcionalmente como parte de la preview. Final recto y cocheras/rebajes ya tienen prototipo probado.
5. Validar perfiles argentinos e instalación del paquete publicado en otro equipo antes de una versión pública.
