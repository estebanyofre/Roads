# Trama Roads — plan de implementación

**Fuente funcional:** [TRAMA_ROADS_DISENO.md](TRAMA_ROADS_DISENO.md).  
**Actualizado:** 2026-10-28; rulos, ramales, rotondas y horneado por sectores implementados en preview 0.3.0-preview.1. Arte final y aceptación de rendimiento continúan abiertos.
**Estado general:** redes 3D, cruces, estructuras, superficies/cocheras, daño por sección y nuevas piezas de autopista. Regresión final desde tarballs instalados en proyectos nuevos: **322/322 URP y 322/322 HDRP**. [Ciclo de autopistas](CICLO_AUTOPISTAS_ROTONDAS.md) registra la entrega y la evidencia final. Los informes de previews anteriores conservan su valor histórico.
**Editor actual y mínimo de los paquetes:** Unity **6000.6.7f1** (revisión `b22767f04f04`). URP, HDRP y la copia local de validación usan esa versión. SRP permanece en 17.6.0. Las versiones anteriores mencionadas en ciclos y reportes son evidencia histórica. **Blender detectado:** 5.2.

**Ciclo 2026-10-27:** puentes cortados, finales con escombros, cul-de-sac y parches de daño implementados; suite URP 249/249 y demo ampliada con 16 trazados base conservados. [Cierre de piezas](Reports/Validation/road-damage-cycle-2026-10-27.md). La migración de ambos consumidores y de la preview local a Unity 6000.6.7f1 se registra en [Unity 6000.6.7f1](Reports/Validation/unity-6000.6.7f1-migration-2026-10-27.md).

Este archivo es el registro para retomar el trabajo si se interrumpe la conversación. Marcar `[x]` solo con el archivo o prueba verificable correspondiente. Mantener `[ ]` para pendientes y agregar «En curso» en el texto cuando exista un avance parcial. Al terminar una sesión, actualizar «Estado actual», «Última verificación» y «Siguiente paso».

**Ciclo anterior (2026-10-03):** [superficies HDRP, iluminación nocturna y entradas de cochera](CICLO_SUPERFICIES_COCHERAS.md), implementado con agentes Luna Max y revisión del agente principal. Evidencia histórica en [surfaces-driveways-cycle.md](Reports/Validation/surfaces-driveways-cycle.md).

**Ciclo anterior (2026-10-04):** [cordones, esquinas T/X y perfiles de acceso](CICLO_CORDONES_CRUCES.md), con agentes Luna Max y revisión/integración del agente principal. Las 112 pruebas anteriores permanecen aprobadas; ahora 135. Se conservaron por hash las cinco escenas principales y se validó en CleanAcceptance. Evidencia: [curb-junction-cycle.md](Reports/Validation/curb-junction-cycle.md). Para actualizar mallas guardadas, usar **RoadNetwork > Rebuild road network**, sin recrear la demo. Guía: [perfiles de acceso](Packages/com.tramaroads.core/README.JunctionProfiles.md).

**Ciclo anterior (2026-10-05 a 2026-10-07):** [distribución UPM](CICLO_DISTRIBUCION_UPM.md), implementada con agentes Luna Max y revisada/integrada por el agente principal. Tres paquetes preview 0.1.1-preview.1 exportados; Starter portable y salidas confinadas al consumidor. Instalación por tarball, Undo/Redo, red, diez colliders únicos y render PASS en URP/HDRP con visuales y Core solo; regresión 135/135 desde Core final PASS. Auditoría independiente de 270 archivos y 142 GUID sin duplicados ni referencias sin resolver. [Cierre y límites](Reports/Validation/upm-distribution-cycle.md), [guía](GUIA_DISTRIBUCION_UNITY.md). Sin remoto ni publicación.

**Ciclo de entrega actual:** [versión instalable y manual del usuario](CICLO_VERSION_USUARIO.md), con agentes Luna Max y revisión del agente principal. Materiales de vereda por lado y seis regresiones nuevas; metadatos reparados sin cambiar GUID; aceptación desde tarballs en consumidores nuevos. [Manual portable](Packages/com.tramaroads.core/Documentation~/UserManual.md).

## Objetivo de la primera versión visual (V0)

Abrir `Unity/TramaRoadsURP`, ejecutar una acción del editor y ver una calle de dos carriles formada por al menos dos secciones conectadas, con calzada, veredas, líneas centrales, una senda peatonal y un límite de velocidad de ejemplo. Poder cambiar ancho, cantidad de carriles (dos o cuatro), tipo de línea, senda y límite desde componentes o inspector, y regenerar sin editar la malla manualmente.

V0 es un prototipo visual y funcional para validar la experiencia y la arquitectura. Se aceptan materiales provisionales. Su definición de terminado exige una escena guardada, compilación sin errores y una captura revisada dentro de Unity. La generación durante la partida se planifica para una etapa posterior, tal como se acordó.

## Alcance y fases

| Fase | Resultado verificable | Dependencia | Estado |
| --- | --- | --- | --- |
| 0. Base | Proyecto Unity URP en subcarpeta, paquete local y plan de trabajo | Ninguna | Completada |
| 1. Calle visible | Sección paramétrica recta con dos/cuatro carriles, veredas y materiales provisionales | 0 | Completada |
| 2. Edición por secciones | Dos tramos conectables, curva o esquina inicial y regeneración desde el editor | 1 | Completada para V0 |
| 3. Señalización combinable | Líneas, senda y límite activos a la vez; varias instancias y overrides por calle | 2 | Completada para V0; reglas compartidas quedan para una fase posterior |
| 4. Primer acabado visual | Materiales PBR de prueba, seco/mojado/tierra, charcos e iluminación comparativa | 3 | Completada como prototipo URP; gate AAA abierto |
| 5. HDRP | Segundo proyecto consumidor del mismo paquete, adaptador de materiales y escena equivalente | 4 | Prototipo PASS; shader propio de charcos y comparación localizada verificados |
| 6. Red y recorrido 3D | Grafo versionado, migración, elevaciones y depresiones | 2 | Prototipo funcional verificado |
| 7. Cruces | T/X, veredas, señalización y conexiones de carriles | 6 | Prototipo ortogonal verificado; menú de conexiones incluido |
| 8. Puentes | Cuatro kits modulares, apoyos, barreras, LOD y colisiones | 6 | Catálogo de prototipo verificado; arte y certificación pendientes |
| 9. Túneles y Terrain | Tres kits y excavación automática reversible | 6 | Prototipo funcional verificado |
| 10. Integración | Barrio equivalente URP/HDRP y matriz de aceptación | 7–9 | Escenas/tests/capturas/builds/importación limpia PASS; perfil CPU parcial, GPU/presupuesto pendientes |
| 11. Primera versión pública | Transiciones, cocheras, pruebas, documentación y licencia | 10 | Cocheras y preview UPM local verificadas; transiciones/API final/publicación pendientes |

La **V0** se obtiene al finalizar las fases 0–3. Las fases 6–10 amplían esa base con redes, estructuras y un barrio compartido. Las entradas de cochera de fase 11 ya tienen un prototipo verificado; transiciones y otros pendientes públicos continúan abiertos. El prototipo no equivale a una librería AAA terminada.

### Fase 0 — Base del proyecto

- [x] Leer el diseño y confirmar el alcance de V0.
- [x] Comprobar carpeta inicial: solo contiene `TRAMA_ROADS_DISENO.md`; no es un repositorio Git.
- [x] Identificar Unity 6000.6.3f1 y Blender 5.2 instalados.
- [x] Crear este plan con checklist y estado de continuidad.
- [x] Crear `Unity/TramaRoadsURP` con Unity CLI y completar configuración desde el template URP instalado.
- [x] Configurar URP y verificar su versión efectiva: 17.6.0.
- [x] Crear paquete local `Packages/com.tramaroads.core` y referenciarlo desde el proyecto.
- [x] Agregar `.gitignore` para archivos generados de Unity.
- [x] Ejecutar importación y compilación: `unity-demo-retry3.log`, salida Unity 0, escena guardada.

**Aceptación:** el proyecto abre con Unity 6000.6.3f1, detecta el paquete local y compila sin errores.

### Fase 1 — Calle visible

- [x] Crear datos editables de perfil: ancho de carril, número de carriles, ancho de vereda por lado.
- [x] Generar malla simple de calzada y veredas en metros, con UV de escala estable.
- [x] Asignar materiales provisionales compatibles con URP; captura final revisada con colores y marcas diferenciados.
- [x] Crear componente `RoadSection` con botón o menú de regeneración en editor.
- [x] Guardar escena de demostración con cámara y luz direccional.
- [x] Verificar anchos de 5, 10 y 12 m como valores personalizables; no declararlos presets normativos.

**Aceptación:** cambiar parámetros y regenerar modifica la geometría visible sin alterar recursos a mano.

### Fase 2 — Secciones y conexiones

- [x] Definir conectores de inicio/fin con posición, orientación y ancho.
- [x] Crear una cadena serializada de tres tramos sin hueco visible; regenerar un tramo propaga posición y malla aguas abajo.
- [x] Agregar una curva circular simple, con radio efectivo seguro y ángulo limitado a ±170°.
- [x] Conservar la configuración y las mallas de la demo al guardar y reabrir la escena.
- [x] Mostrar advertencia ante perfiles incompatibles; rechazar el encastre sin mover el tramo.
- [x] Rechazar ciclos en la cadena de secciones.

**Aceptación:** editar una sección actualiza su malla y preserva la conexión de demostración.

### Fase 3 — Señalización combinable

- [x] Generar línea central continua o discontinua, blanca o amarilla.
- [x] Permitir doble línea central.
- [x] Agregar sendas peatonales posicionables en una sección.
- [x] Agregar valor de límite de velocidad configurable en km/h por cartel.
- [x] Mostrar el límite en un cartel vertical provisional, con números geométricos.
- [x] Permitir línea, senda y límite simultáneos, con activación individual; verificación automatizada aprobada.
- [x] Permitir dos sendas independientes en posiciones distintas del mismo tramo.
- [x] Recortar líneas longitudinales ante sendas activas.
- [x] Preservar posiciones de señales dentro del tramo al extender su longitud.
- [ ] Separar regla de velocidad de sus representaciones, con herencia y overrides por calle lógica.
- [ ] Preservar identidad y posición al dividir o unir tramos y diagnosticar señales fuera del tramo tras acortarlo.
- [x] Completar Undo/Redo para regeneración y conexión/desconexión disponibles; dividir/unir se cubrirá cuando exista esa operación.

**Aceptación V0:** escena con dos secciones y señalización combinada; se puede desactivar una senda sin afectar la otra ni el límite.

### Fase 4 — Aspecto visual

- [x] Generar y guardar imágenes de prueba para asfalto y vereda, con prompts y procedencia registrados. Desgaste sigue pendiente.
- [ ] En curso: normal y AO técnicos reproducibles integrados; faltan fuentes PBR medidas, 2K seamless, desgaste y revisión de escala cercana.
- [x] Agregar controles combinables de humedad y tierra por sección; cero representa el estado seco.
- [x] Incorporar charcos visuales controlados por máscara, combinables con humedad/tierra y configurables por sección.
- [x] Comparar capturas reproducibles con iluminación diurna, nocturna y primer plano de charcos.
- [ ] Barrio de 996 m disponible y complejidad medida; completar perfil en build, presupuestos y hardware objetivo.

**Aceptación:** materiales evaluados dentro de Unity con capturas y parámetros reproducibles.

### Fase 5 — HDRP

- [x] Crear `Unity/TramaRoadsHDRP` en su subcarpeta.
- [x] Mantener el paquete de geometría libre de dependencias de URP/HDRP.
- [x] Crear el adaptador HDRP Lit para PBR/seco/humedad/tierra y shader propio de charcos localizados; HDRP/Lit queda como fallback sin máscara.
- [x] Instalar ambos proyectos por separado; compilar y abrir la misma configuración vial. HDRP PASS 2026-09-29.
- [x] Documentar diferencias visuales y funciones opcionales.
- [x] Revalidar exposición/captura y regresión URP: Verify PASS en ambos el 2026-10-03; Network PASS en ambos el 2026-10-04, 135/135 EditMode y 52 capturas de barrio. Comparación localizada HDRP anterior PASS sin bajar la tolerancia de 8/255.

**Aceptación:** misma escena lógica funciona en ambos proyectos sin materiales de error.

### Fases 6–10 — Red, cruces y estructuras

Usar [CICLO_REDES_ESTRUCTURAS.md](CICLO_REDES_ESTRUCTURAS.md) como checklist detallada y registro de integración. El usuario aprobó túneles con excavación automática de Terrain y catálogo detallado de puentes. Ninguna casilla de implementación se dará por terminada hasta que compile y exista evidencia de su prueba.

### Fase 11 — Primera versión pública

- [x] Intersecciones T y X ortogonales, probadas también en plano inclinado.
- [x] Bandas exclusivas de cordón, esquinas redondeadas y retornos asimétricos/personalizados; 23 regresiones nuevas y 624 sondas de colliders por pipeline en cuatro estados.
- [x] Edición por acceso de carriles/ancho/veredas con realineación del componente conectado de T/X, preservación de IDs y Undo/Redo. Ajuste inicial limitado a calles rectas horizontales sin estructuras, claves verticales ni cadena heredada.
- [x] Final recto como componente independiente, menú desde conexión libre, colliders, seguimiento del extremo y Undo/Redo; no es un cul-de-sac.
- [ ] Transiciones de ancho/cantidad de carriles.
- [x] Varias entradas de cochera por sección/lado, rebajes/rampas 3D y colliders; seis regresiones nuevas, no certificadas para accesibilidad.
- [x] Materiales de vereda independientes por lado/sección, con fallback del material común, rampas/finales y herencia desde conexiones; seis regresiones aprobadas.
- [ ] Perfiles de tipo/altura de vereda por lado y solución de accesibilidad.
- [ ] Perfiles argentinos documentados y valores normativos revisados.
- [ ] Colisiones, partición espacial, LOD y métricas de rendimiento.
- [x] Pruebas del alcance actual de datos, conectividad, editor e importación limpia; 135/135 y aceptación del tarball URP/HDRP. Ampliar con las funciones pendientes.
- [x] Documentación de instalación, procedencia/licencia, changelog y ejemplo portable Starter.
- [x] Exportación reproducible e instalación local por tarball de Core y visuales opcionales URP/HDRP; auditoría de GUID y hashes.
- [ ] Documentación pública de API, ejemplos completos, compatibilidad de actualización e instalación en otro equipo/URL Git real.
- [x] Elegir licencia MIT para código y recursos originales, con registro separado para contenido externo.
- [ ] Publicar versión gratuita con alcance y limitaciones explícitas.

**Aceptación:** cumple las pruebas del diseño y se instala en proyectos limpios URP y HDRP.

## Decisiones de implementación

- Prioridad regional: Argentina. «Dos o cuatro manos» se interpreta como dos o cuatro carriles, con soporte para más; los sentidos se configuran por separado.
- Prioridad de uso: edición en Unity primero; generación durante la partida después.
- Distribución: gratuita, código abierto y uso comercial bajo licencia MIT.
- La geometría será compartida. Materiales y mejoras visuales tendrán adaptadores específicos por pipeline.
- Para V0, primero una geometría paramétrica de alcance controlado; curvas, cruces y superficies avanzadas se agregan por fases.
- Los límites de velocidad son datos configurables. El ejemplo visual no constituye validación de normas argentinas.

## Estado actual

**Entrega actual:** preview local **0.3.0-preview.1**, con rulos, ramales, rotondas de uno a cuatro carriles, perfiles por estación, grafo dirigido esquema 3 y horneado/streaming por sectores. **322/322 pruebas por pipeline** desde tarballs en proyectos nuevos. Auditoría de 367 archivos y 189 GUID aprobada; ZIP con manual y guías. [Ciclo y límites](CICLO_AUTOPISTAS_ROTONDAS.md). [Evidencia instalable](Reports/Validation/UserRelease20261028/0.3.0-preview.1/README.md).

**Limpieza 2026-10-09:** eliminadas diez copias locales de validación, builds regenerables, logs ignorados, backups `.blend1` y una carpeta vacía de miniaturas. En `Unity/` quedan los dos consumidores principales. Se conservaron fuentes, escenas, recursos originales, entregas y evidencia; 639 archivos protegidos mantienen sus hashes. Aproximadamente 14 GB liberados. El auditor usa los SDK de los consumidores principales y pasó tras la limpieza. Las copias QA se recrean al validar; los paths de builds en informes anteriores son históricos. Registro: `Reports/Validation/cleanup-result-2026-10-09.json`.

**Cierre funcional histórico 2026-10-08/09:** colliders desde conexiones libres, menú explícito de elevación/depresión/túneles, carteles circulares y pintura circular por carril, auto-refresh diferido con Undo/Redo y final recto. **189/189 pruebas en cada pipeline**, sin omisiones; las 135 anteriores siguen PASS. VFX independientes de lluvia, aerosol y polvo con pool limitado, raycast bajo techo, máscara de charcos compartida y profundidad suave. Caché del perfil vertical sin asignaciones en consultas repetidas tras inicializarlo, con detección de ediciones. Ver `CICLO_EDICION_SENALES.md`, `CICLO_VISUALES_VFX.md`, `GUIA_EDICION_CALLES.md` y `GUIA_VFX.md`.

**Política visual:** entrega final solo con recursos aprobados. Los materiales históricos continúan como desarrollo; no se renombran AAA. Exportación final bloqueada mientras `Reports/VisualQuality/approved-assets.json` siga vacío. Cuatro conjuntos PBR originales de Blender, 16 mapas nativos 2K y 16 capturas URP/HDRP, permanecen fuera del paquete como candidatos. Objetivo fijado: Windows PC, URP 1080p/60 FPS; mínimo CPU/GPU y aprobación de producción pendientes.

- **Completado:** V0 y red esquema 3 con migración desde esquema 2, recorrido 3D, T/X ortogonales, cuatro kits de puente, tres de túnel y excavación reversible de Terrain.
- **Conexiones:** inspector y puntos de SceneView abren menú de recta, curvas, T/X, puente o túnel. Creación, encastre, red y mallas tienen Undo/Redo; puertos ocupados se deshabilitan. Estructuras nuevas no excavan Terrain al crearse.
- **Demos:** barrio de 16 secciones, 996 m, 9 estructuras y cinco entradas de cochera regenerado en CleanAcceptance URP/HDRP; 52 capturas. Escenas principales y cadena anterior conservadas sin sustituir sus mallas guardadas: requieren reconstrucción desde el inspector para adoptar la corrección.
- **Pruebas:** 322/322 EditMode desde los tarballs 0.3.0-preview.1 en consumidores nuevos URP/HDRP, sin fallos ni omisiones. Se conservan los XML de entregas anteriores.
- **Ajuste posterior de lluvia:** 191/191 por pipeline en `Reports/Validation/RainDensity20261009`; conserva las 189 anteriores. Densidad editable desde el controlador, tasa efectiva/estimación y contador actualizado durante Play. A 12 impactos/s y factores de 0,5, la configuración produce unas 1,2 ondas simultáneas; la guía incluye una prueba a 200 impactos/s. Los perfiles existentes conservan sus valores.
- **Superficies:** ambos shaders propios ofrecen charcos por máscara, coat, suavidad y normal atenuada, con iluminación real y sin emisión artística. HDRP comparte respuesta en color/profundidad/motion vectors; comparación localizada PASS. Asfalto v2 de imagegen a 2 m integrado; fuentes/normal/AO anteriores conservados como recursos provisionales.
- **Calidad física/editor:** reconstrucción por dependencias transaccional; Undo/Redo recupera mallas y referencias. Techo abovedado deja libre la calzada; diagnóstico de gálibo considera las caras inferiores estructurales. Restauración de Terrain persiste al guardar y rechaza conflictos externos.
- **Complejidad del barrio:** 811 MeshRenderers y 105.400 instancias de triángulos, incluyendo fuentes/LOD/proxies; 523 mallas únicas, 4.687.176 bytes. Los retornos precisos aumentan triángulos/memoria frente a la base anterior. Reconstrucción editor: 1598,26 ms URP / 1307,76 ms HDRP; nueve estructuras: 700,68 / 658,54 ms. Muestras sin control de carga externa; no son draw calls ni coste GPU.
- **Build y perfil:** Windows64 Development PASS en ambos y render offscreen probado. Muestra de CPU de envío y hardware en `Reports/Validation/network-runtime-validation.md`; GPU/draw calls no disponibles. No interpretar el bucle como FPS ni como presupuesto de producción.
- **Distribución local:** Core + visuales URP/HDRP 0.2.0-preview.1 exportados y aceptados en consumidores nuevos sin Library. Starter/render, señales, overrides de vereda, VFX, elevación/final y builds Windows64 Development PASS en ambos. ZIP con manual portable, instalación, licencia y notas; 309 archivos/160 GUID auditados y 20 entradas del ZIP con CRC/hashes verificados. Core solo conserva evidencia histórica 0.1.1, sin repetir esa variante. URL Git/otro equipo, actualización y publicación siguen pendientes.
- **Pendiente inmediato:** aprobar/reemplazar arte final; revisar compresión, mipmaps, repetición, probes/día/noche y VFX iluminados/refracción/orden transparente. Final recto y materiales de vereda por lado funcionales; transiciones y perfiles geométricos de vereda siguen abiertos. Optimización, accesibilidad, normativa y presupuesto GPU en hardware mínimo continúan pendientes.
- **Entorno:** Unity MCP no respondió. Unity CLI funciona al ejecutarse con acceso al servicio local de licencias fuera del sandbox; el primer intento restringido falló.
- **Última verificación:** 2026-10-28; paquetes instalados, creación y funciones anteriores PASS en URP/HDRP. Horneado con clipping, estados visuales/físicos y reapertura PASS. Builds finales y evidencia de player detallados en el ciclo de autopistas.
- **Siguiente paso:** completar replay pareado y comprobación visual de estados día/noche/seco/mojado para certificar el presupuesto incremental; medir residencia/cargas y aprobar arte en hardware de referencia. Perfiles geométricos de vereda, normativa/accesibilidad, URL Git/otro equipo y publicación siguen pendientes.

## Gates de calidad para objetivo AAA

“AAA” se trata como un conjunto de criterios verificables, no como una etiqueta de la V0. El estado actual es **V0 aprobada / publicación AAA no aprobada**.

| Gate | Estado | Evidencia o bloqueo |
| --- | --- | --- |
| Geometría, red y estructuras | PASS PREVIEW TÉCNICA | Barrio, alturas, T/X, estructuras/Terrain, rulos, ramales, rotondas y perfiles por estación; ejemplo de 10 km |
| Regresión automatizada | PASS | 322/322 por pipeline desde tarballs 0.3.0-preview.1 en proyectos nuevos con Unity 6000.6.7f1 |
| Flujo de editor | PARCIAL | Menú de conexiones, reconstrucción y estructuras con Undo/Redo; faltan dividir/unir y previsualización |
| Física y accesibilidad | PARCIAL | Marcos/colliders 3D, estructuras y rampas de cochera probados; faltan accesibilidad y recorrido integral |
| Render pipelines | PASS PROTOTIPO | Barrio y creación en URP/HDRP; shader HDRP propio y localización de charcos PASS |
| Calidad visual | PENDIENTE | 52 capturas históricas y defectos de cordones/esquinas corregidos; cuatro candidatos PBR 2K/16 capturas nuevos, sin aprobación. Faltan repetición/desgaste, compresión, probes/noche, modelos y VFX finales |
| Rendimiento | PARCIAL | Complejidad/builds/CPU de envío y render standalone verificados; GPU, draw calls, recorrido y presupuesto pendientes |
| Perfil Argentina | PENDIENTE | Parámetros iniciales presentes; falta revisión normativa y de accesibilidad |
| Distribución | PASS PREVIEW LOCAL / PÚBLICA PENDIENTE | Tres tarballs, Core neutral, Starter, guías, inventario y aceptación URP/HDRP con/sin visuales; faltan publicación real, otro equipo, actualización y API final |

## Archivos y comandos para retomar

| Archivo | Función |
| --- | --- |
| `Packages/com.tramaroads.core/Runtime/RoadSection.cs` | Genera rectas, veredas, líneas, sendas y carteles; datos editables por sección |
| `Packages/com.tramaroads.core/Editor/RoadSectionEditor.cs` | Inspector y botón de regeneración |
| `Packages/com.tramaroads.core/Editor/RoadSectionConnectorMenu.cs` | Conecta o desconecta secciones seleccionadas y registra Undo de la relación |
| `Packages/com.tramaroads.core/Editor/RoadConnectionCreationUtility.cs` | Menú de creación y transacción desde una conexión libre |
| `Packages/com.tramaroads.core/README.NetworkStructures.md` | Uso de alturas, cruces, estructuras, menú y Terrain reversible |
| `Packages/com.tramaroads.core/README.Driveways.md` | Entradas de cochera, intervalos, lados y límites del prototipo |
| `CICLO_SUPERFICIES_COCHERAS.md` | Evidencia histórica del ciclo de 112 pruebas |
| `CICLO_CORDONES_CRUCES.md` | Checklist del ciclo actual de 135 pruebas, 52 capturas y perfiles por acceso |
| `CICLO_DISTRIBUCION_UPM.md` | Checklist cerrado de distribución local y pendientes de publicación |
| `GUIA_DISTRIBUCION_UNITY.md` | Instalación por tarball/disco/Git y requisitos de publicación |
| `CICLO_VERSION_USUARIO.md` | Entrega instalable 0.2.0-preview.1, documentación y aceptación desde tarballs |
| `Packages/com.tramaroads.core/Documentation~/UserManual.md` | Manual portable para el usuario final |
| `CICLO_EDICION_SENALES.md` | Checklist de colliders, menú, señales, auto-refresh y final recto |
| `CICLO_VISUALES_VFX.md` | Checklist en curso de arte final, efectos y aceptación de rendimiento |
| `GUIA_VFX.md` | Activación por calle, lluvia, contactos de ruedas y límites actuales |
| `Reports/VisualQuality/REVIEW_2026-10-09.md` | Defectos visuales observados y criterios pendientes de aceptación |
| `Tools/Verify-VisualRelease.py` | Rechaza materiales/texturas sin revisión de producción al exportar |
| `Tools/Export-UpmPackages.ps1` | Genera los tres tarballs y su inventario con hashes |
| `Tools/Verify-UpmRelease.py` | Audita archivos, metadatos, GUID y fuente sin extraer los tarballs |
| `Tools/Invoke-UpmAcceptance.ps1` | Instala/verifica tarballs en consumidores de prueba separados |
| `Packages/com.tramaroads.core/README.JunctionProfiles.md` | Cómo editar carriles por salida y actualizar mallas existentes |
| `Packages/com.tramaroads.core/Editor/VisualDemoBuilder.cs` | Crea la demo y captura con shaders preparados antes de leer píxeles |
| `Packages/com.tramaroads.core/Editor/PrototypeValidation.cs` | Verifica dimensiones, independencia de señales, limpieza de mallas y recarga |
| `Packages/com.tramaroads.core/Tests/Editor/RoadSectionEditModeTests.cs` | Suite EditMode del paquete |
| `Unity/TramaRoadsURP/Assets/TramaRoads/Scenes/VisualDemo.unity` | Escena actual: recta, curva y recta conectadas, dos sendas y cartel de 40 km/h |
| `Tools/Invoke-Unity.ps1` | CLI de Verify/Tests/Network/NetworkBuild y acciones de la demo anterior |
| `Tools/Invoke-NetworkBenchmark.ps1` | Perfil standalone con rechazo de muestras sin renderizado |
| `Reports/Validation/prototype-validation.md` | Resultado de la última comprobación |
| `Reports/Validation/aaa-readiness.md` | Gate explícito de preparación para calidad y publicación AAA |
| `Reports/Validation/performance-baseline.md` | Medición estática agregada y por sección, con límites aún provisionales |
| `Reports/VisualQA/visual-demo-urp.png` | Captura real de Unity, materiales provisionales |

No ejecutar dos editores sobre el mismo proyecto. Los logs locales `unity-*.log` están ignorados por Git; los informes resumidos permanecen en `Reports`. Git local inicializado el 2026-10-04 en `main`, con exclusiones de Unity/Blender y atributos de texto/binarios; remoto pendiente de definir.

## Bitácora

- **2026-10-28 — Autopistas y mundo abierto:** preview 0.3.0-preview.1 con clotoides, perfiles por estación, rulos, ramales, rotondas de 1–4 carriles, grafo dirigido esquema 3 y streaming por sectores. Regresión 319/319 por pipeline; capturas técnicas y paquetes auditados. El [ciclo](CICLO_AUTOPISTAS_ROTONDAS.md) detalla aceptación y límites de rendimiento/arte.

- **2026-10-27 — Paquetes preview.2:** Core/URP/HDRP con versión coordinada 0.2.0-preview.2 y Unity mínimo 6000.6.7f1. Incluye baldosas corregidas. Instalación en proyectos nuevos: 254/254 pruebas por pipeline; archivos y ZIP auditados. [Entrega](Reports/Validation/UserRelease20261027/0.2.0-preview.2/README.md).

- **2026-10-27 — Unity 6000.6.7f1:** unificados los tres proyectos locales, mínimos de Core/URP/HDRP, herramientas de aceptación y guías vigentes. 249/249 pruebas en cada consumidor principal. Preview/ZIP regenerados, 321 archivos y 166 GUID auditados. Evidencia anterior preservada; sin publicación ni build nuevo. [Informe](Reports/Validation/unity-6000.6.7f1-migration-2026-10-27.md).

- **2026-10-09 — Densidad de lluvia:** diagnóstico de emisión multiplicada por intensidad/humedad/charcos y vida útil. Contador con repintado continuo durante Play; controles de perfil en el inspector del controlador, tasa/estimación y conteo de ondas. 191/191 URP/HDRP; las 189 anteriores conservadas. No se modificaron valores guardados del perfil del usuario. [Evidencia y prueba de ajuste](Reports/Validation/RainDensity20261009/README.md).

- **2026-10-09 — Muestreo y validación:** caché vertical no serializado, invalidación exacta por edición/orden/referencia/longitud y 2000 consultas sin asignaciones después de calentamiento. 189/189 URP y HDRP; nueva build URP VFX de 996 m y render 1080p PASS. CPU de envío 1,040/1,358 ms medio/p95; no constituye comparación controlada ni aprobación de 60 FPS. 27/28 hashes coinciden con el respaldo inicial; NetworkDemo URP cambió y se conserva fuera del commit. Arte final/GPU pendientes.

- **2026-10-08 — Editor y VFX:** colliders heredados al extender, elevaciones/túneles visibles en menú, límites circulares verticales/pintados, auto-refresh y finales rectos con Undo/Redo. 187/187 URP y HDRP; auditoría inicial de 28 archivos coincidentes. VFX lluvia/aerosol/polvo con reserva limitada, oclusión por techo, profundidad suave y máscara compartida. Cuatro candidatos PBR originales de Blender/16 mapas 2K/16 capturas; exportación final rechaza recursos sin aprobación. Build URP 996 m con VFX PASS; presupuesto 1080p/60 FPS y arte final pendientes. Los instalables previos no se regeneraron.

- **2026-10-07 — Distribución local:** ciclo iniciado el 2026-10-05 con Luna Max; revisión e integración principal. Core, URP y HDRP preview 0.1.1-preview.1 exportados e instalados por tarball. Core con/sin visuales PASS en ambos consumidores; Starter con Undo/Redo, red, diez colliders únicos y render. 135/135 desde el tarball final y auditoría de 270 archivos/142 GUID PASS. Escenas/kits conservados frente al respaldo al retomar; modificación previa de VisualDemo URP respetada. Sin remoto, tag ni publicación; transiciones/finales son el siguiente alcance funcional.

- **2026-10-04 — Git:** repositorio local en `main`, `.gitignore` ampliado y `.gitattributes` agregado. Se incluyen fuentes, los dos consumidores principales y evidencia; cachés, builds y copias de validación se excluyen. URL del remoto pendiente de indicación del usuario.

- **2026-09-25 — Inicio:** plan creado, proyecto en subcarpeta y paquete local configurados. Unity 6000.6.3f1 / URP 17.6.0.
- **2026-09-25 — Primera calle:** generador recto, veredas, líneas, sendas, cartel y escena compilados. El primer render se capturaba antes de preparar shaders; corregido con compilación síncrona y renders de preparación.
- **2026-09-25 — Verificación:** anchos de 5/10/12 m, independencia de señales, extensión del tramo, liberación de mallas, recorte de líneas y recarga de escena aprobados. Captura revisada. No se evaluaron todavía HDRP, curvas, conexión lógica, Undo/Redo completo ni rendimiento.
- **2026-09-25 — Fase 2 / V0:** curva circular, conectores serializados, propagación aguas abajo, rechazo de ciclos/perfiles incompatibles y menú de conexión implementados. Unity `Verify`: PASS; EditMode: 8/8; captura URP revisada. Licencia MIT agregada. Undo/Redo completo, colliders, rendimiento y HDRP siguen abiertos.
- **2026-09-26 — Fase 4 iniciada:** textura base de asfalto generada con ImageGen, procedencia registrada e importación URP configurada. Controles combinables de humedad y tierra usan `MaterialPropertyBlock`; captura revisada y EditMode 9/9.
- **2026-09-26 — Gates físicos/editoriales:** textura de vereda y suelo de contexto integrados; colliders de calzada/vereda/cordón, Undo/Redo de cadenas y analizador de complejidad incorporados. EditMode 14/14, integración PASS. Baseline: 53 renderers, 740 vértices, 556 triángulos; batching queda prioritario.
- **2026-09-28 — Batching y superficies:** mallas visuales agrupadas por material/estado; 53 → 17 renderers. Perfil compartido integrado mediante `MaterialPropertyBlock`, mapas normal/AO técnicos agregados y 28/28 pruebas aprobadas.
- **2026-09-28 — Charcos y QA visual:** máscara determinista, controles por sección, shader URP con clear coat y reflejo Fresnel, y capturas reproducibles de día/noche/primer plano. La máscara es artística y las fuentes 1254 px no superan el gate AAA.
- **2026-09-29 — HDRP:** consumidor separado 17.6.0, adaptador neutral y demo equivalente validados. La captura inicial quedó sobreexpuesta; ajuste EV100 14 implementado y pendiente de captura nueva. Interrupción por límite de uso dejó perfiles/tests verticales sin integración.
- **2026-09-30 — Ciclo ampliado:** ejecución retomada con agentes Luna Max, ownership separado para perfil/grafo, T/X y estructuras/Terrain. Checklist persistente y catálogo Blender reproducible iniciados.
- **2026-10-02 — Conexiones y revisión:** trabajo con agentes Luna Max revisado; menú de calles/curvas/T/X/puentes/túneles implementado. Corregidos gálibo bajo vigas, techo abovedado, protección de prototipos y referencias Undo/Redo. Los seis fallos previos quedan resueltos: 104/104 PASS. Verify, Network y flujo de creación PASS URP/HDRP; 28 capturas regeneradas. Antecedente del cierre siguiente.
- **2026-10-02 — Cierre con importación limpia:** el entorno cambió a 6000.6.4f1; wrappers resuelven versión del proyecto. Importación detectó/corrigió módulo ImageConversion. Corregidos sentido de curvas desde Start y descarte temprano del último LOD; suite ampliada 106/106 PASS. Demos originales sincronizadas, builds Windows64 PASS y capturas standalone verificadas. CPU del envío medida; GPU/draw calls no disponibles. Evidencia anterior guardada en History; calidad AAA continúa pendiente.
- **2026-10-03 — Superficies y cocheras:** agentes Luna Max, revisión del agente principal y 112/112 pruebas. Cinco entradas de cochera/rampas 3D en barrio, shader HDRP propio con profundidad/motion vectors coherentes, comparación localizada PASS y luces Forward+ URP corregidas. Asfalto v2 de imagegen integrado; 40 capturas, builds y render standalone PASS. Demos sincronizadas con hashes/refs directas verificadas. PBR final, noche HDRP, accesibilidad y presupuesto GPU continúan pendientes; próximo alcance funcional: transiciones/finales.
- **2026-10-04 — Cordones y cruces:** franjas exclusivas, contornos curvos T/X, retornos asimétricos y bridges de vereda; perfiles por acceso y realineación con Undo/Redo. 135/135, 624 sondas por pipeline, 52 capturas, builds y render standalone PASS. Escenas principales preservadas. Continúan pendientes las transiciones/finales y los gates AAA.

## Cómo retomar

1. Leer este archivo y el diseño vinculado.
2. Revisar archivos reales con `rg --files` y estado de Unity; no asumir que un checkbox parcial equivale a trabajo completo.
3. Continuar desde «Pendiente inmediato» y la primera casilla sin marcar de la fase activa.
4. Ejecutar la verificación de esa fase y anotar resultado, versión y ruta de logs o capturas.
5. Actualizar las casillas, la tabla de fases y «Estado actual» antes de terminar.
