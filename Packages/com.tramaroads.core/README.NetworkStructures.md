# Redes, alturas, cruces y estructuras

El núcleo sigue siendo común a URP/HDRP. Esta extensión prioriza la edición de escenas. Los materiales pertenecen al consumidor de cada pipeline; los valores de diseño son provisionales y no constituyen normas argentinas.

## Crear la muestra

En Unity usar **Tools → Trama Roads → Create Network and Structures Demo**. Crea `Assets/TramaRoadsNetwork/Scenes/NetworkDemo.unity`, kits editables y un Terrain de demostración. Conservar una copia de las escenas propias antes de modificar sus parámetros.

La muestra incluye T/X de anchos diferentes, calles de dos/cuatro carriles, elevación, depresión, puente sobre otra vía, cuatro kits de puente y tres kits de túnel. Cruzarse en el espacio no establece conexión de red.

## Alturas y conectividad

`RoadSection.verticalProfile.keys` define estaciones horizontales en metros y elevaciones relativas al transform. Cada clave usa tangente automática o pendiente manual porcentual. `EvaluatePath(station)` devuelve posición mundial y un marco ortonormal común a superficie, marcas y colisiones. `PathLength` conserva el significado previo; `SpatialLength` mide el recorrido 3D.

Las secciones mantienen escala unitaria y rotación en torno a Y. `referencePlaneNormal` define un plano base constante en mundo (por defecto horizontal); los accesos de un cruce inclinado comparten la normal del cruce. El perfil vertical agrega elevaciones relativas a ese plano. El muestreador conserva la estación horizontal XZ y deriva marcos 3D para los bordes. No incluye un perfil de peralte variable. Sobre 8 % se muestra advertencia y sobre 20 % se rechaza la reconstrucción. Son parámetros provisionales del generador.

`RoadPathSampler` permite evaluar el trazado sin un componente de escena. `RoadSectionMeshBuilder` construye superficies y cordones desde estaciones y muestras en un mismo espacio, sin modificar jerarquía, materiales ni Terrain. El llamador conserva la propiedad de las mallas y confirma la sustitución después de generar todo correctamente.

`RoadNetwork` usa esquema 2, nodos/puertos, conexiones y estructuras con IDs estables. `SynchronizeFromLegacyConnections()` incorpora las relaciones `ConnectedFrom` y los accesos de cruces. Repetirla conserva identidades. Al abrir una escena guardada antigua, el adaptador editor añade/migra la red sin reconstruir geometría ni editar Terrain; al guardar se persiste el resultado. La validación detecta ciclos heredados y puertos ocupados por conexiones incompatibles. El inspector reconstruye calles, cruces y estructuras dependientes dentro de una operación Undo/Redo; un fallo revierte la operación y conserva los parámetros editados para corregirlos.

## Agregar desde una conexión libre

Seleccionar una calle y pulsar **Agregar desde inicio** o **Agregar desde final** en el inspector. Los puntos celeste/naranja de la vista de escena abren el mismo menú. También está disponible **Tools → Trama Roads → Crear desde una conexión libre**.

El menú ofrece calle recta, curva izquierda/derecha, cruce T izquierda/derecha, cruce X, cuatro estilos de puente y tres de túnel. Coloca la pieza, genera su geometría y conecta sus puertos. Las calles nuevas heredan anchos, veredas, marcas longitudinales, superficie y materiales; sus sendas y carteles se configuran por separado en el inspector. Una conexión ocupada queda deshabilitada. El flujo también crea la red si la escena todavía no tiene una.

Izquierda/derecha se interpreta mirando hacia afuera desde la conexión elegida, también al extender el inicio. La operación conserva la posición y orientación de la calle existente.

Los cruces crean los accesos restantes y comparten el plano de la calle. Si hay pendiente residual del perfil vertical en la boca, se rechaza la creación con un diagnóstico para preparar una transición. No se modifica el trazado existente para forzar una unión.

Puentes y túneles generan una vista inicial sin editar Terrain. Revisar elevación, gálibo, apoyos y dimensiones en el inspector antes de usar el resultado. Para excavar un túnel, configurar `Excavation` y ejecutar **Build / Update Structure**. Los kits por estilo se guardan en `Assets/TramaRoadsUser/Kits`; se reutilizan y permanecen disponibles después de deshacer una pieza. La creación de objetos, conexiones, mallas y red se deshace en una operación.

Si se cambió el estilo interno de un kit guardado y ya no coincide con la opción del menú, la creación se detiene antes de modificar la escena. El diagnóstico indica el asset, estilo esperado y actual; la herramienta conserva el kit personalizado.

## Configurar cruces

Seleccionar tres o cuatro secciones y usar **Tools → Trama Roads → Create Junction From Selected Road Sections**. Los conectores deben apuntar al centro común y estar en las bocas calculadas según los anchos y radios. La herramienta rechaza incoherencias; no ajusta silenciosamente las calles seleccionadas.

Cada acceso permite senda peatonal y línea de detención simultáneas. Radios de cordón y retorno de vereda se configuran por separado, con overrides por acceso. `sidewalkCornerRadius` mide el radio interior del recorte de la esquina: debe ser menor que el radio de cordón para dejar una franja de vereda. Un valor negativo lo calcula a partir de su ancho. Los accesos iniciales son ortogonales; las transiciones de ancho se colocarán antes del cruce. Los cruces oblicuos y las rotondas quedan fuera de esta versión.

El inspector muestra el perfil de cada salida y permite proponer carriles, ancho por carril y veredas. **Aplicar perfiles y realinear bocas** ajusta el componente de cruces conectados con Deshacer/Rehacer. **Realinear bocas y reconstruir con perfiles actuales** repara bocas después de editar una sección directamente. El ajuste inicial admite calles rectas horizontales sin estructuras ni claves verticales; consultar [perfiles de acceso](README.JunctionProfiles.md) para el flujo y sus límites.

`laneMovements` declara conexiones dirigidas entre IDs de acceso e índices de carril (desde cero). El inspector ofrece selectores y valida referencias/rangos/duplicados. Los IDs de movimiento se derivan de esos cuatro datos y se conservan al reconstruir. La lista no infiere sentidos, prioridades ni normativa y no simula tráfico.

## Puentes y túneles

Agregar `RoadStructureSpan` a una sección, seleccionar tipo e intervalo de estaciones y asignar un `RoadBridgeKit` o `RoadTunnelKit`. Ejecutar **Build / Update Structure** desde su inspector. Se conserva la geometría anterior si la nueva operación falla.

Los kits admiten módulos FBX opcionales y generación geométrica de respaldo. Los pilares permanecen verticales respecto del mundo. Se puede elegir superficie base, estaciones manuales y zonas de exclusión; revisar las advertencias de gálibo. La muestra usa 5,5 m como objetivo de trabajo.

`lod1ScreenRelativeHeight` controla el cambio de detalle a la geometría simplificada. El último LOD conserva esa geometría incluso a gran distancia; el culling de cámara sigue aplicándose. La estructura principal no debe desaparecer mientras la calle permanece visible. Para actualizar estructuras guardadas con el comportamiento anterior, ejecutar **Build / Update Structure**; las demos incluidas se regeneran durante la validación.

Los túneles incluyen envolvente, portales, pasos de servicio, alojamientos de iluminación/ventilación y puertas técnicas cerradas opcionales. Las puertas permiten seleccionar lado, dimensiones, separación y prefab; son módulos visuales sin corredor interior. Los colliders de la envolvente dejan libre la calzada. La iluminación de la muestra es un ejemplo; la configuración de luminarias de producción pertenece a cada pipeline.

## Puentes cortados, finales y pavimento dañado

El menú agrega **Puente cortado — Losas**, **Final de calle con escombros** y **Final de calle con retorno (cul-de-sac)**. Respeta puertos libres, escenas cargadas, escala unitaria y la transacción Undo/Redo existente. Los finales no agregan nodos ni conexiones de red.

En `RoadStructureSpan.BridgeCutEnds`, elegir `None`, `Start`, `End` o `Both` y ejecutar **Build / Update Structure**. Los extremos cortados omiten estribos/apoyos de extremo, acortan barreras y muestran borde quebrado, fierros y escombros deterministas. `RoadBridgeKit` admite materiales opcionales de escombros/fierros y `cutRubbleAmount`. Los escombros son decorativos sin collider; el corte no recorta la calzada física del tramo. Un túnel rechaza cortes. No se modifica Terrain.

`RoadEndCap.CapKind` permite `CurbBar`, `RubbleBerm` y `CulDeSac`. Construir/actualizar desde el inspector del final. El montículo con escombros bloquea la calzada y mantiene cierres de vereda. El retorno tiene anillo transitable, isla con collider, cordón y vereda exterior; sigue el marco 3D de curvas y pendientes. Radios exterior/isla por defecto: 9/3,5 m, mínimos 5/1 m. El anillo debe tener al menos 2 m y 0,75 veces el ancho de calzada. No se comprueba espacio libre ni trayectorias vehiculares.

En `RoadSection.damagePatches`, configurar centro `station`, `length`, `width`, `lateralOffset`, `depth`, `rubbleAmount` y `severe`; reconstruir la sección. Los rectángulos deben caber en el tramo/calzada sin solaparse (tolerancia 0,01 m). Depresión, grietas y bloques usan el ID estable e índice para reconstrucciones deterministas. `roadDamageMaterial` usa el asfalto existente como fallback. El daño visual conserva la colisión base; `blockTraffic` agrega colliders al parche y a sus bloques, sin simular un pozo físico. No valida intersecciones con crosswalks, driveways o pintura longitudinal.

La demo añade cuatro calles independientes, un final con escombros, un retorno, un puente cortado y dos parches (uno severo con bloqueo). Su verificación conserva el fingerprint de las 16 calles previas. Las piezas y superficies siguen siendo arte de prototipo. Consultar el [manual](Documentation~/UserManual.md) para parámetros y límites.

## Terrain reversible

Activar `Excavation.enabled` para modificar Terrain al ejecutar Build explícitamente. `cutPortalHoles` abre los extremos; `cutTerrainHoles` abre el corredor completo. `lowerHeightmap`, profundidad y longitud de rampa controlan el rebaje de accesos. No se excava desde `OnValidate`.

El respaldo guarda las regiones de alturas, holes y detalles, además de los árboles, en el componente. **Restore Terrain** verifica que esas regiones coincidan con el resultado aplicado y restaura el original. Si hubo cambios externos, cambió la resolución o se sustituyeron/reordenaron prototipos de vegetación, la operación se detiene con un diagnóstico. Las referencias y los identificadores de los prototipos se conservan al guardar; los respaldos antiguos sin esta información no sobrescriben vegetación. El respaldo debe conservarse al guardar la escena. Para retirar un túnel excavado, restaurar primero el Terrain desde su inspector.

## Estado visual

Los modelos y texturas son de prueba. Ambos consumidores tienen un shader propio de charcos localizados; HDRP/Lit permanece como fallback para PBR, humedad y tierra sin esa máscara. Las entradas de cochera admiten varias instancias y lados independientes; consultar [README.Driveways.md](README.Driveways.md). La aceptación AAA necesita arte final, normativa, accesibilidad, presupuesto de rendimiento y validación en hardware objetivo.
