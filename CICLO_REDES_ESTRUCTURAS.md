# Trama Roads — ciclo de redes, recorrido 3D y estructuras

**Aprobado por el usuario:** 2026-09-29. **Retomado:** 2026-10-02. **Registro cerrado:** 2026-10-03.

Este archivo conserva el plan de ejecución completo. `[x]` requiere resultado verificable; código parcial se describe como «En curso». No considerar AAA aprobado por aprobar geometría o tener modelos fuente.

## 1. Base HDRP y compatibilidad

- [x] Consumidor HDRP 17.6.0 separado, adaptador Lit neutral y demo equivalente funcional PASS.
- [x] Ajustar el builder a sol 80.000 lux y exposición EV100 14.
- [x] Reconciliar documentación que describía HDRP como ausente.
- [x] Capturar y revisar el resultado calibrado: exposición diurna y codificación sRGB verificadas; acabado nocturno pendiente.
- [x] Mantener las 28 pruebas URP originales y ampliar regresión: 106/106 EditMode PASS, cero omitidas.
- [ ] Shader HDRP propio para charcos localizados; Lit sigue como fallback documentado.

## 2. Grafo y perfil vertical

- [x] `RoadNetwork` esquema 2 y `RoadNode` con varios puertos e IDs estables.
- [x] Migración idempotente de `connectedFrom`, conservando escenas/señales/materiales/transforms.
- [x] Perfil vertical por estación en metros, elevación relativa y tangentes automáticas/manuales Hermite.
- [x] `EvaluatePath` común, conectores 3D y `SpatialLength`; `PathLength` conserva estación horizontal.
- [x] Calzada/veredas/cordones/marcas/colliders desde el mismo marco 3D sin peralte.
- [x] Advertencia sobre 8 %, rechazo sobre 20 %, datos no finitos/duplicados y continuidad de conectores. El 20 % exacto se admite con tolerancia numérica.
- [x] Reconstrucción que preserve última geometría válida ante errores.
- [x] Undo/Redo y serialización de la nueva red.

## 3. Cruces T/X

- [x] Componente `RoadJunction`, tres/cuatro accesos y validación ortogonal; tolerancia inicial 0,5°, más estricta que los ±2° previstos.
- [x] Calzada central determinista, bordes coincidentes ≤1 mm, winding/triángulos válidos.
- [x] Anchos distintos por acceso y perfiles de 2/4 carriles; rango técnico 1–12.
- [x] Veredas y retornos de cordón con radios independientes. El radio de vereda es el recorte interior y debe dejar una franja junto al cordón.
- [x] Sendas y líneas de detención combinables por acceso; recorte de divisorias.
- [x] IDs/conexiones internas de carriles consultables sin simulación de tráfico; movimientos configurados explícitamente.
- [x] Editor de creación/conexión/reconstrucción con Undo.
- [x] Integración explícita con nodos; pruebas de rotación global y plano inclinado, incluidos accesos de vereda asimétricos.

### Ampliación del editor solicitada el 2026-10-02

- [x] Menú sobre cada conexión libre en escena y en el inspector; ventana adicional en Tools → Trama Roads.
- [x] Elegir calle recta/curva, cruce T/X, cuatro tipos de puente o tres tipos de túnel.
- [x] Crear, colocar y conectar la elección conservando anchos/materiales y continuidad compatible.
- [x] Deshabilitar conexiones ocupadas y rechazar geometría incompatible antes de modificar la escena.
- [x] Undo/Redo único, IDs estables y persistencia al guardar/reabrir, incluidos kits nuevos. Los assets reutilizables permanecen después de Undo.
- [x] La elección de un túnel no excava Terrain; Build/Update explícito conserva el flujo reversible.

Evidencia: 13 casos nuevos del menú dentro de la suite EditMode y comprobaciones reales en ambos consumidores (`connection-workflow-urp.md`, `connection-workflow-hdrp.md`). La interfaz gráfica del menú se revisó en código; no se capturó mediante automatización de escritorio. Creación inicial: tramos de 30 m, curvas de 35° y radio de cruce de 3 m; edición posterior desde componentes. Los movimientos por carril se configuran aparte.

## 4. Puentes

- [x] `RoadStructureSpan` sobre un intervalo y `RoadBridgeKit` reusable.
- [x] Cuatro estilos: losa urbana, vigas premoldeadas, vigas metálicas, viaducto multivano.
- [x] Tablero, vigas, barreras/barandas, juntas/apoyos, estribos, pilares y drenajes como módulos de prototipo.
- [x] Apoyos automáticos/manuales, base por terreno/superficie y zonas de exclusión.
- [x] Gálibo configurable, demo de 5,5 m sin afirmación normativa; diagnóstico incluye caras inferiores de vigas, capiteles y apoyos. Es una estimación muestreada, no una certificación estructural.
- [x] LOD y colliders simplificados; continuidad en intervalos y accesos de los casos probados.
- [x] Reparar desaparición de estructuras lejanas: transición de detalle configurable y proxy final sin umbral de descarte. Dos regresiones nuevas y capturas standalone verificadas; estructuras antiguas requieren Build/Update.
- [x] Fuentes Blender y exportaciones métricas reproducibles en paquete; unidades, UV/normales/pivotes del catálogo revisados como prototipo.

## 5. Túneles y excavación automática

- [x] `RoadTunnelKit`: paso inferior rectangular, cut-and-cover y abovedado.
- [x] Portales/revestimiento/pasos técnicos, módulos de iluminación/ventilación y puertas técnicas cerradas. Las puertas son visuales, sin corredor interior ni simulación de evacuación.
- [x] Detección de uno/varios Terrain, excavación automática solo en Build/Update explícito.
- [x] Snapshot de alturas, holes, detalles y árboles; restauración exacta/Undo/Redo y persistencia en escena.
- [x] Adaptación de accesos/taludes y apertura de portales con sincronización final.
- [x] Hash de conflicto externo y protección ante sustitución/reordenamiento de prototipos de vegetación; detener antes de sobrescribir cambios externos.
- [x] Reaplicación idempotente y reconstrucción segura. Restaurar Terrain explícitamente antes de eliminar la estructura; eliminar el objeto no restaura por sí solo.

## 6. Integración y calidad

- [x] Barrio lógico compartido con T/X, 2/4 carriles, elevación/depresión, puente y vías separadas, paso inferior/túnel en Terrain: 16 secciones, 996 m y 9 estructuras.
- [x] Capturas peatonal/conducción/elevada/bajo puente/interior, día y noche en ambos pipelines: 28 imágenes de 1280 × 720.
- [x] Comparación de fingerprints de línea central URP/HDRP y ausencia de shaders de error en validación del editor. El hash no compara todos los vértices ni imágenes.
- [x] Builds de muestra Windows64 Development URP/HDRP del snapshot actual; informes `network-build-*.md`.
- [x] Importación del paquete local desde consumidores URP/HDRP sin Library previa; `Reports/Validation/clean-import.md`. Distribución pública y otro equipo aún no probados.
- [x] Red de ~1 km: conteos, memoria de mallas, reconstrucción y muestra standalone de CPU de SubmitRenderRequest con prueba visual de render y hardware registrado.
- [ ] GPU, draw calls, recorrido/culling y presupuesto de rendimiento en hardware objetivo. El modo offscreen no proporciona esas métricas.
- [ ] Materiales finales y normativa regional antes de aprobar AAA.

## Contratos y supuestos

Unity 6000.6.3f1 fue la base aprobada y conserva evidencia histórica. Durante la pausa del 2026-10-02 ambos consumidores principales pasaron a 6000.6.4f1 y solo ese editor permanece instalado; el cierre se repite en copias limpias con 6000.6.4f1. SRP continúa en 17.6.0, Argentina, circulación por derecha, editor primero. T/X inicial ortogonal; sin peralte, rotondas ni cruces arbitrarios. Puentes/túneles son estructura sobre un trazado común; cruzarse espacialmente no crea conexión de red. Terrain no representa voladizos: el revestimiento del túnel los resuelve y los holes abren su envolvente/portales. El código Core no referencia ensamblados SRP.

## Estado y continuación

**Integración funcional verificada (2026-10-02):** menú y reparaciones revisados tras trabajo con agentes Luna Max. Suite final 106/106 PASS en Unity 6000.6.4f1, incluidos sentido de curvas, Undo/Redo, gálibo, techo abovedado, vegetación y LOD lejano. Network y flujo de creación PASS en ambos consumidores de importación limpia. Verify anterior PASS con 6000.6.3f1. Las demos regeneradas se sincronizaron a ambos proyectos principales; hashes idénticos y cero GUID sin resolver. Catálogo original de 17 FBX y textura de tierra de prueba disponibles. No ejecutar dos editores sobre el mismo consumidor.

**Última evidencia:** `Reports/Validation/network-cycle-validation.md`, `clean-import.md`, `network-runtime-validation.md`, XML de 106 tests, informes de red/conexiones y `network-demo-sync.json`. Fingerprint común: `0BD02E43C8EFA81F0E1C5A94CF1A45CD1D929B39230B255A2EB19771B43EB83E`. Builds actuales PASS (URP 188.768.292 bytes; HDRP 218.726.422 bytes). Render offscreen confirmado en ambos: 240 callbacks, PNG y contribución de calles. CPU del envío medio/p95: URP 0,843/0,998 ms; HDRP 1,859/2,139 ms. GPU y draw calls no disponibles; el tiempo del bucle no representa FPS ni coste GPU. Antecedentes en `Reports/Validation/History`.

**Ciclo posterior verificado (2026-10-03):** shader HDRP propio y comparación localizada PASS, entradas de cochera/rebajes 3D, asfalto v2 e iluminación nocturna mejorada. Suite 112/112, 40 capturas y builds/render standalone PASS. Ver [CICLO_SUPERFICIES_COCHERAS.md](CICLO_SUPERFICIES_COCHERAS.md) y `Reports/Validation/surfaces-driveways-cycle.md`; los números anteriores de este archivo registran el cierre del 2026-10-02, archivado en `Reports/Validation/History/2026-10-03-before-surfaces-cycle`.

**Siguiente paso:** transiciones de ancho/carriles y finales, tipos de vereda y mejoras de creación/preview. Continúan PBR coherente/seamless, escala de charcos, noche/arte/proxies, accesibilidad, recorrido y presupuesto GPU, normativa e instalación publicada en otro equipo. No repetir el cierre sin cambios o fallos nuevos.
