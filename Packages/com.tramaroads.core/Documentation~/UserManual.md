# Manual de usuario de Trama Roads

**Versión documentada:** 0.4.0-preview.1
**Entorno de referencia:** Unity 6000.6.7f1, URP o HDRP 17.6.0.

Trama Roads crea y edita calles, cruces y estructuras dentro del Editor de Unity. Las dimensiones se expresan en metros; mantén la escala de los objetos en `(1, 1, 1)`. Esta versión es una preview de desarrollo: sus materiales son provisionales y no representa una entrega AAA, una certificación normativa ni una garantía de rendimiento.

## Instalar los paquetes

Elige los archivos `.tgz` de una misma versión. Core se instala primero; después instala el visual que coincida con el pipeline del proyecto.

1. Abre **Window > Package Management > Package Manager** en el proyecto destino.
2. Pulsa **+ > Install package from tarball** y selecciona `com.tramaroads.core-0.4.0-preview.1.tgz`.
3. Espera a que Unity termine de importar y resolver dependencias.
4. Repite **+ > Install package from tarball** con **uno** de estos paquetes:
   - `com.tramaroads.urp-0.4.0-preview.1.tgz` para URP 17.6.0.
   - `com.tramaroads.hdrp-0.4.0-preview.1.tgz` para HDRP 17.6.0.

El proyecto debe usar la versión indicada del pipeline correspondiente. Core aporta la geometría, las herramientas de edición y los componentes compartidos. El paquete visual aporta materiales y shaders de superficie y VFX; UPM resuelve su dependencia del pipeline 17.6.0. Las herramientas no configuran el asset de renderizado, la cámara, la iluminación ni los ajustes gráficos del proyecto. Preparar primero una escena URP o HDRP con cámara y luz permite ver el ejemplo.

## Road Builder: todas las piezas en una ventana

Abre **Tools > Trama Roads > Road Builder** (atajo `Alt+Shift+B`). La ventana reúne todas las piezas y operaciones; cada acción es un único paso de **Edit > Undo**.

- **Road type**: tipo de calle activo (calle local, avenida, mano única, rural, tierra, calzada de autopista de 2 o 3 carriles). **Save as asset…** guarda una copia editable (`RoadTypePreset`) que luego aparece en la lista. El tipo se aplica a las calles dibujadas, a las piezas independientes y con **Apply road type** a la calle seleccionada.
- **Parameters**: radio de esquina y transición clotoide del dibujo, calzadas separadas con ancho de cantero, radio de enganche y los valores de las piezas creadas desde un conector (largo de recta, ángulo y radio de curva, radio de esquina y largo de ramas de los cruces, rampas de elevación/depresión, estilos de puente y túnel y tipo de final).
- **Draw road** (atajo `Alt+Shift+R`): haz clic en la vista Scene para colocar puntos sobre colliders, Terrain o el plano horizontal. Cada vértice se redondea con clotoide-arco-clotoide; si dos curvas no entran, el radio se reduce y la vista previa se pone roja cuando la esquina es demasiado cerrada para el ancho de la calle o la pendiente supera el máximo técnico. `Ctrl` ajusta a la grilla y al ángulo, `Backspace` quita el último punto, `Enter` termina y `Esc` cancela. Un punto cerca de un extremo libre se engancha a él: la calle nueva hereda su perfil, posición, rumbo y pendiente, y queda conectada. Si el último punto se engancha, la calle se crea al instante. Con **Dual carriageway** se crean dos calzadas opuestas de mano única.
- **From the selected free connector**: elige inicio o final del tramo seleccionado y crea recta, curvas, rampas, cruces T/X, puente, puente cortado, túnel o final de calle con los parámetros configurados.
- **Standalone pieces**: calle recta, cruce T o X completo (con una calle en cada acceso) y rotonda de 3–8 accesos con sus calles de acceso alineadas, ubicados en el centro de la vista Scene.
- **Highway**: **Highway here** crea dos calzadas de mano única con cantero central (2 × 2 o 2 × 3 carriles, largo configurable). Con una calzada seleccionada elige el lado y crea en un clic **Exit**, **Entrance**, salida o incorporación con rulo de 270° a la izquierda o derecha, o una **Collector road**: una calle paralela de mano única que sale por un ramal de salida y vuelve por uno de incorporación. El sentido de circulación se toma de los carriles de la calzada y **Find a free station** busca un tramo libre; si lo desactivas, eliges la estación y la vista Scene marca el tramo que se va a usar. Con un ramal seleccionado agrega su rulo. La ventana avanzada de salidas e incorporaciones sigue disponible.
- **Surface & weather**: humedad, tierra, charcos, perfil de superficie y lluvia comunes a toda la red. **Apply to whole network** los aplica a todas las calles, cruces, ramales y rotondas; **Apply to selection** solo a lo seleccionado (si seleccionas una carpeta, a todo lo que contiene). **Add VFX to every piece** agrega el VFX de lluvia y polvo donde falte y **Use for new pieces** hace que las piezas sin calle de origen nazcan con esos valores.
- **Features on the selected section**: agrega cochera, daño de pavimento, senda peatonal, límite de velocidad o VFX en una estación libre; divide al medio, une con el tramo siguiente o inserta un cruce T/X en el medio de una calle recta.
- **Network**: **Organize hierarchy** mueve a las carpetas de la red las piezas sueltas en la raíz de la escena; reconstruye la red, valida la escena (la lista de problemas selecciona el objeto al hacer clic), hornea sectores con tamaño y carpeta configurables y agrega los sectores a Build Settings tras confirmar.

**Jerarquía**: cada pieza nueva queda bajo un padre común. Lo que crece desde una calle (con **Agregar desde inicio/final**, el conector en Scene, la sección del Road Builder, ramales, rulos, colectoras o una calle dibujada desde un extremo) se agrega dentro del mismo padre que esa calle, aunque sea un objeto armado por ti. Si la calle está suelta en la raíz, se mueve junto con la pieza nueva a la carpeta de su tipo. Las piezas sin calle de origen van a su carpeta dentro de **Trama Roads Network**: *Roads*, *Junctions*, *Highways*, *Roundabouts* o *End caps* (con el idioma en español: *Calles*, *Cruces*, *Autopistas*, *Rotondas*, *Finales*). Un solo **Undo** deshace la pieza, las carpetas creadas y el cambio de padre.

Las calles dibujadas guardan sus puntos en `RoadPathAuthoring`. Con la calle seleccionada, arrastra los puntos en Scene; `Shift`+clic sobre la calle agrega un punto y `Ctrl`+clic sobre un punto lo quita. Si el inicio está conectado, el primer punto queda fijo.

Con un tramo seleccionado, la vista Scene muestra controles arrastrables (desactivables con **Scene handles**): largo de rectas, ángulo y radio de curvas, elevación de las claves verticales y estación de cocheras, daños, sendas y límites de velocidad. También hay controles para el inicio y fin de puentes y túneles, el radio del cul-de-sac y el ángulo de los accesos libres de una rotonda. Mover un tramo con la herramienta Move actualiza las piezas conectadas cuando la actualización automática está activa.

El menú **GameObject > Trama Roads** crea calle, cruce T o X completos y rotonda. **Preferences > Trama Roads** permite elegir el idioma del editor (inglés o español), la actualización automática, el radio de enganche, la grilla y los parámetros de piezas nuevas. Los mensajes de validación conservan su texto original. Este manual nombra los botones en español; con el idioma en inglés aparecen con su nombre en inglés (por ejemplo, **Add from end**).

**Dividir/unir**: el Inspector de `RoadSection` (sección **Section tools**) divide en una estación, une con el tramo siguiente o inserta un cruce. La parte inicial conserva la identidad del tramo; las cocheras, daños, sendas y señales pasan a la parte que las contiene y se informa cuáles se quitaron por quedar sobre el corte. Unir requiere curvatura continua en la unión. Estas operaciones no están disponibles en tramos con puente o túnel ni en la calzada sobre la que se apoya un ramal. Las calles colgadas del extremo libre de un ramal (colectoras, rulos) sí se pueden dividir y admiten cruces: la parte final conserva la incorporación. El VFX de la calle se copia a las partes nuevas. Insertar un cruce requiere un tramo recto y sin pendiente.

## Autopistas, rotondas y mundo abierto

Esta preview incorpora trazados `Composite` con rectas, arcos y clotoides, sección transversal y sentidos por carril. Declara los sentidos explícitamente, incluso en calles de un único sentido. Para insertar una rampa, selecciona la calle y usa **Tools > Trama Roads > Highway > Insert Exit or Entrance Ramp**. El intervalo debe caber en la sección y no solaparse con rampas, cocheras ni estructuras; el Inspector indica incompatibilidades. El componente permite agregar un rulo y reconstruir o eliminar con Undo/Redo.

**Tools > Trama Roads > Highway > Create Roundabout** crea una rotonda horizontal de dos carriles y cuatro accesos, cada uno con su calle de acceso alineada; el Road Builder permite elegir 1–4 carriles y 3–8 accesos. Si agregas accesos después, **Crear calles de acceso en los accesos libres** completa las calles que falten. Configura ángulos, carriles, secciones y extremos; usa **Alinear accesos conectados** si corresponde. Una lista vacía de movimientos conecta los accesos al carril circular exterior; si se especifican movimientos, solo se permiten los enumerados y el índice 0 identifica el carril interior. El sistema no determina prioridades ni simula tráfico.

Para un mundo abierto, guarda la escena, selecciona su `RoadNetwork` y usa **Tools > Trama Roads > Open World > Bake Selected Network**. Se generan sectores de 512 m por defecto y un manifiesto. Selecciónalo y usa **Tools > Trama Roads > Open World > Add Manifest Sectors to Build Settings** (pide confirmación); configura `RoadWorldStreamer` con el manifiesto y su objetivo en la escena principal. El streamer carga escenas horneadas de forma asíncrona. Para un desplazamiento de origen, coordina el resto del mundo y llama `ShiftOrigin(delta)`. La generación completa de la red en runtime aún no está implementada. Consulta la [guía de autopistas](../README.Highways.md) para límites y pasos detallados.

## Crear las primeras calles

Abre una escena normal y elige **Tools > Trama Roads > Create Starter Roads**. La acción agrega dos tramos conectados a la escena activa; no reemplaza los objetos existentes. Se puede deshacer con **Edit > Undo**.

Si está instalado el paquete visual del pipeline activo, el ejemplo reutiliza sus materiales. Si solo está instalado Core, crea materiales Lit de respaldo dentro de `Assets/TramaRoadsUser/StarterMaterials`. Esos materiales son assets del proyecto y permanecen después de deshacer la creación. El comando no está disponible desde Prefab Mode; vuelve a una escena normal.

Guarda la escena con **File > Save** o `Ctrl+S` después de revisar el resultado. Para que los materiales de charcos localizados y los VFX funcionen, instala también el paquete visual adecuado.

## Editar calles y extender la red

Selecciona un objeto con `RoadSection`. En el Inspector puedes editar el tipo de trazado, largo, radio y ángulo de curva, cantidad y ancho de carriles, veredas, marcas, superficie y perfil vertical. **Rebuild section** reconstruye manualmente la geometría. El control **Actualizar automáticamente**, visible en los Inspectors compatibles, agrupa los cambios y reconstruye tras una breve pausa. Un valor inválido muestra un diagnóstico y conserva la última geometría válida.

Para continuar desde un extremo, pulsa **Agregar desde inicio** o **Agregar desde final**, o selecciona el punto de conexión en la vista Scene. También puedes abrir **Tools > Trama Roads > Add From Free Connector**, elegir el tramo y usar uno de esos botones. El menú crea una pieza conectada y ofrece rectas, curvas izquierda/derecha, cruces T/X, puentes, túneles y presets de elevación/depresión. Un puerto ocupado no se puede reutilizar hasta liberar la conexión.

Las piezas creadas desde una conexión reciben configuración de colisión para calzada, veredas y cordones. **Final de calle cerrado** agrega una tapa baja recta en un extremo libre; no crea una conexión ni una rotonda. Para liberar el puerto, selecciona `RoadEndCap` y pulsa **Clear generated end cap**.

Para conectar calles que ya existen, selecciona las dos, deja activa la calle cuyo inicio se conectará y usa **Tools > Trama Roads > Connect Active Road Start To Other Selected Road End**. Cruzar dos calles visualmente no las conecta por sí solo.

## Cruces T/X y perfiles por salida

Para generar un cruce desde calles preparadas, selecciona tres secciones para una T o cuatro para una X y elige **Tools > Trama Roads > Create Junction From Selected Road Sections**. Los conectores deben mirar al centro del cruce y coincidir con las bocas calculadas. Un cruce T/X inicial es ortogonal; si la unión no cumple la alineación, Unity muestra el motivo y mantiene la geometría anterior.

Selecciona el objeto `RoadJunction`. En **Salidas del cruce**, cada acceso muestra la calle, su extremo y el perfil efectivo. Para proponer cambios, edita **Carriles propuestos**, **Ancho de carril (m)**, **Vereda izquierda (m)** y **Vereda derecha (m)** en cada salida. Después pulsa **Aplicar perfiles y realinear bocas**. La operación ajusta los perfiles de las calles completas, calcula las bocas y reconstruye con Undo/Redo. **Restablecer** descarta el borrador de una calle. Si editaste los perfiles de las calles por separado y las bocas quedaron desalineadas, usa **Realinear bocas y reconstruir con perfiles actuales**.

Los accesos también ofrecen **Paso peatonal** y **Línea de detención**, con controles para distancia y dimensiones. Se pueden activar ambos. Los movimientos de carril, cuando se configuran, son conexiones explícitas entre carriles: el paquete no infiere sentidos, prioridades, reglas de tránsito ni tráfico simulado.

La edición automática de perfiles del cruce tiene un alcance limitado: admite calles rectas y horizontales sin estructuras ni claves verticales, y rechaza dependencias heredadas `ConnectedFrom`. No genera transiciones graduales de ancho o carriles. Consulta [Perfiles por salida](../README.JunctionProfiles.md) para los requisitos detallados.

## Curvas, elevación y depresión

En `RoadSection`, el campo **Shape** permite elegir recta o curva circular. Ajusta **Curve Radius** y **Curve Angle Degrees**; los ángulos positivos giran a la derecha y los negativos a la izquierda mirando desde el inicio. Si el radio solicitado es demasiado pequeño para el ancho de calzada y veredas, el generador puede elevar el radio efectivo para evitar pliegues.

En **Vertical profile > Keys**, cada clave usa una estación horizontal en metros desde el inicio, una elevación relativa al origen y una tangente automática o manual. La geometría, las marcas y las colisiones siguen el recorrido 3D. Sin claves, el perfil es plano. Las opciones **Elevación +3 m (rampa de 60 m)** y **Depresión −3 m (paso bajo nivel, 60 m)** del menú de conexiones son presets editables, no diseños normativos.

El perfil advierte pendientes mayores a aproximadamente 8 % y rechaza una pendiente técnica superior a 20 %. Esos límites pertenecen al generador y no certifican diseño vial. En una boca de cruce, la pendiente residual respecto del plano común del cruce debe llegar a cero para que el acceso pueda alinearse. Ese plano común puede estar inclinado; no hay peralte variable.

## Sendas, límites de velocidad, veredas y cocheras

### Sendas peatonales y líneas

En `RoadSection > Markings > Crosswalks`, agrega una entrada y activa **Enabled**. **Distance** ubica la senda en la estación del tramo; **Depth**, **Stripe Width** y **Stripe Gap** controlan sus dimensiones. En un cruce, se configura por salida con **Paso peatonal** y los campos de distancia, profundidad, ancho y separación de franjas. También puede habilitarse la **Línea de detención**.

### Carteles y pintura de velocidad

En `RoadSection > Markings > Speed Limits`, agrega una entrada, activa **Enabled**, escribe **Kilometers Per Hour** (por ejemplo, 20 o 30) y elige **Distance**. **Sign Enabled** crea el cartel circular vertical; **Road Marking Enabled** pinta el número dentro de un círculo en la calzada. Se pueden activar los dos en la misma entrada.

Para la pintura, **Lane Index** cuenta desde cero empezando por la izquierda al mirar del inicio al final: en una calle de dos carriles, el carril derecho es el índice 1. **Marking Direction** define hacia qué sentido se lee el número. Ajusta **Marking Diameter** para que el círculo entre en el carril. Para el cartel, **Sign Side**, **Sign Diameter** y **Sign Center Height** controlan lado, diámetro y altura. La pintura no se recorta silenciosamente: si invade una senda, una línea central, el borde del carril o el extremo del tramo, corrige su posición o tamaño y reconstruye.

Los carteles y marcas son elementos visuales; no tienen collider ni certifican señalización reglamentaria.

### Veredas y entradas de cochera

`Left Sidewalk Width` y `Right Sidewalk Width` controlan cada vereda. El cordón ocupa una franja de hasta 0,16 m dentro de ese ancho; el resto es superficie de vereda. Para crear una entrada, agrega una entrada en `RoadSection > Driveways`: elige **Side**, ubica **Station** en el centro de la abertura, define **Width**, **Transition Length** y **Height**. La rampa rebaja el cordón y reemplaza la vereda en ese intervalo. El valor de altura admitido es 0–0,12 m.

En materiales, **Sidewalk Material** es el material común. **Left Sidewalk Material** y **Right Sidewalk Material** permiten elegir materiales distintos por lado; dejarlos vacíos conserva el material común. Los lados se observan mirando del inicio al final. Las rampas de cochera y el final recto usan el material del lado correspondiente. Al extender desde un extremo, se heredan esos materiales. El centro y los retornos de un cruce conservan el material propio de `RoadJunction`: configurarlo también para dar continuidad visual. [Materiales de vereda](SidewalkMaterials.md).

Una entrada necesita vereda en ese lado y debe quedar dentro del tramo. En el mismo lado, su abertura y transiciones no pueden solaparse con las de otra entrada. El generador conserva la geometría anterior si encuentra un conflicto. Estas rampas son geometría de cochera de prototipo; no certifican accesibilidad ni normativa local. Más detalles en [Entradas de cochera](../README.Driveways.md).

### Colliders

`RoadColliderSettings` permite activar colliders de calzada, veredas y cordones por separado. En calles antiguas sin ese componente, agrégalo al mismo objeto que `RoadSection`, reconstruye el tramo y pulsa **Rebuild road colliders**. Con la actualización automática activa, los cambios de colisión se procesan tras la pausa de edición; **Rebuild road colliders** permite hacerlo manualmente. **Clear generated road colliders** elimina los colliders generados. En `RoadJunction`, **Generate Colliders** controla las colisiones del cruce. Las marcas pintadas y los números no generan colisión.

## Escena de ejemplo: ciudad completa

**Tools > Trama Roads > Create City Example Scene** crea y guarda `Assets/TramaRoadsCity/Scenes/CityExample.unity` usando solo piezas del paquete: autopista de dos calzadas con colectoras (salidas e incorporaciones), puente sobre la Avenida Central y túneles gemelos bajo una colina; avenidas de cuatro carriles; zona comercial con veredas anchas, accesos a cocheras y centro comercial; barrio con cocheras por casa, cul-de-sacs, rotonda y un bache severo; dos puentes sobre un río y un túnel cubierto bajo un parque. El terreno se modela alrededor de las calles (terraplenes, trincheras y cauce). Reemplaza la escena abierta después de ofrecer guardarla.

El objeto **Clima y vistas** tiene el componente **Weather Presets** (`RoadWeatherPresets`): botones **Normal**, **Lluvioso** y **Seco con tierra** que cambian humedad, charcos, tierra, lluvia de los VFX, sol y niebla de todas las piezas de la escena. En el Inspector funcionan en edición (con Deshacer); en Play aparecen en pantalla junto a los botones de **Vistas** (`RoadDemoCameraViews`) para recorrer autopista, túneles, zona comercial, barrio, puentes y rotonda. El componente sirve en cualquier escena con piezas Trama Roads; cada preset es editable. La lluvia que cae solo se crea en URP con el módulo Particle System activo; la niebla usa `RenderSettings`, que HDRP ignora (allí usa un Volume).

## Superficie seca, mojada, tierra y charcos

Calles, cruces, ramales y rotondas muestran el mismo bloque **Surface & weather** en el Inspector: **Wetness**, **Dirt**, **Puddles** y **Surface profile**, cada valor entre 0 y 1, más el VFX de la pieza (agregarlo o ajustar su lluvia) y **Copy to the whole network**. Con los mismos valores y material, todas las piezas se ven igual. Para dar el mismo clima a toda la red usa la sección **Surface & weather** del Road Builder. Cero humedad representa el material seco; la tierra puede combinarse con humedad. La cobertura efectiva de charcos es `Wetness × Puddle Coverage`, por lo que una cobertura alta no dibuja charcos si **Wetness** está en cero.

El perfil compartido **Surface Profile** define colores, mapas y respuesta de los estados. Los campos de vista previa pertenecen a cada tramo; compartir el perfil no hace que sus valores de humedad/tierra/cobertura se compartan. Los cambios de estado actualizan el material sin reconstruir las mallas. La máscara de charcos es artística y depende de que el shader activo admita las propiedades Trama Roads; no simula drenaje, relieve ni acumulación física. Los materiales y mapas incluidos son de preview, no arte final. Consulta [Perfiles de superficie](../README.SurfaceProfiles.md).

## VFX de lluvia, agua de ruedas y polvo

Instala primero el paquete visual de tu pipeline. Selecciona una pieza (calle, cruce, ramal o rotonda) y usa **Tools > Trama Roads > VFX > Add VFX to Selected Section**, o el botón **Add rain and dust VFX** del bloque de superficie. En `RoadVfxProfile`, **Rain Ripples**, **Vehicle Spray** y **Vehicle Dust** se activan por separado. Si distintas calles necesitan tasas distintas, duplica el perfil y asígnalo a la calle correspondiente.

La tasa potencial de lluvia se calcula para todo el tramo:

```text
impactos efectivos por segundo = impactos por segundo × Rainfall × Wetness × Puddle Coverage
ondas simultáneas estimadas = impactos efectivos por segundo × duración de onda
```

El valor inicial de **Impactos por segundo (tramo)** es 12. **Máximo de partículas** es una reserva compartida por ondas, agua de ruedas y polvo, con rango 8–512 e inicial 128; subir el máximo no aumenta por sí solo la tasa. La estimación de ondas también queda limitada por esa reserva.

Para una prueba densa, usa **Rainfall = 1** en `RoadVfxController`; en su perfil configura **Impactos por segundo (tramo) = 200**, **Duración de cada onda (s) = 0,8** y **Máximo de partículas = 128**. En la calle establece **Wetness = 0,8** y **Puddle Coverage = 0,6**. La estimación es `200 × 1 × 0,8 × 0,6 × 0,8 = 76,8` ondas simultáneas, antes de oclusión, distancia, máscara de charcos y competencia por la reserva. Es un valor de prueba, no un objetivo de rendimiento.

En edición, **Previsualizar lluvia durante 1 segundo** usa la cámara asignada o la cámara activa de Scene; **Limpiar previsualización** vacía la muestra. En Play, el controlador emite efectos automáticamente según visibilidad y perfil. La lluvia representa ondas en charcos, no gotas atmosféricas. Los vehículos externos deben enviar contactos de rueda mediante `EmitWheelContact`: en calles, con ID estable, estación y desplazamiento lateral medidos en el tramo y velocidad en m/s; en cualquier pieza, con ID, posición y normal en mundo y velocidad; el paquete no resuelve por sí solo la posición de ruedas de un vehículo. Para bordes suaves de spray/polvo en URP, habilita la textura de profundidad de cámara/pipeline. Los techos con colliders pueden bloquear las ondas si está activa la comprobación de oclusión.

## Puentes, túneles y terreno

Desde una conexión libre, elige un estilo de **Puente** o **Túnel**. La acción coloca la estructura y sus kits de trabajo; no excava Terrain automáticamente. Selecciona el objeto con `RoadStructureSpan`, revisa **Kind**, estaciones de inicio/final y el kit asignado, y pulsa **Build Structure**. Ajusta el gálibo, apoyos y dimensiones antes de usar la pieza como diseño definitivo.

Para excavar un túnel, abre **Excavation**, activa **Enabled** y configura las opciones necesarias, por ejemplo **Lower Heightmap**, **Excavation Depth**, **Cut Portal Holes** o **Cut Terrain Holes**. Después pulsa **Build Structure**. La construcción explícita guarda un respaldo de las regiones de Terrain que modifica. Guarda la escena para conservar el túnel y ese respaldo juntos.

Pulsa **Restore / Remove** para retirar la estructura y restaurar el terreno desde el respaldo. La restauración comprueba que las regiones afectadas todavía correspondan al resultado que generó Trama Roads. Si hubo cambios externos en esas regiones, cambió la resolución de Terrain o se sustituyeron/reordenaron prototipos de árboles o detalles, la operación se detiene con un diagnóstico para evitar sobrescribir esos cambios. Conserva la escena con el componente y su respaldo hasta completar la restauración. **Undo/Redo** también registra las acciones de construcción compatibles.

## Puentes cortados

El menú de una conexión libre ofrece **Puente cortado — Losas**. Crea un tramo y un `RoadStructureSpan` construido, con el corte en el extremo libre (también al extender desde el inicio). En un puente existente, configura **Bridge Cut Ends** como **None**, **Start**, **End** o **Both** y pulsa **Build / Update Structure**. Los túneles rechazan cortes.

El extremo cortado omite estribo y apoyos de extremo, remata las barreras antes del borde y agrega una cara quebrada, fierros expuestos y escombros deterministas debajo. El kit permite materiales opcionales **Rubble Material**, **Rebar Material** y densidad **Cut Rubble Amount**; sin overrides usa concreto/acero existentes. Los escombros del puente son decorativos y no tienen collider. El corte no abre un hueco en la calzada de `RoadSection` ni modifica Terrain. Es geometría de prototipo, sin simulación de colapso.

## Finales de calle y retorno vehicular

Desde una conexión libre elige **Final de calle cerrado**, **Final de calle con escombros** o **Final de calle con retorno (cul-de-sac)**. En `RoadEndCap`, **Cap Kind** selecciona **CurbBar**, **RubbleBerm** o **CulDeSac**; usa **Build / update end cap** para reconstruir y **Clear generated end cap** para liberar el puerto. Cada creación admite una sola operación Undo/Redo y persiste al guardar la escena.

**CurbBar** conserva el cierre bajo de cordón y las tapas de vereda. **RubbleBerm** añade un montículo de 0,8 m con bloques y colliders que bloquean la calzada; **Rubble Amount** regula la cantidad. **CulDeSac** genera un anillo transitable, isla elevada con collider, cordón y vereda exterior de al menos 1 m, con entrada abierta al ancho de la calle. Sigue el marco 3D del conector en curvas y pendientes. Los radios predeterminados son 9 m exterior y 3,5 m de isla. El exterior debe medir al menos 5 m, la isla al menos 1 m, y su diferencia al menos 2 m y 0,75 veces el ancho de calzada. Una configuración inválida conserva la geometría anterior.

Las variantes ocupan un puerto libre sin crear nodo, enlace de red ni `ConnectedFrom`. No modifican Terrain ni comprueban espacio libre contra edificios/calles cercanas. El retorno es geometría transitable de prototipo; el paquete no calcula trayectorias ni certifica radios de giro de vehículos.

## Pavimento roto por sección

En `RoadSection > Damage > Damage Patches`, agrega entradas combinables con las otras listas del tramo. **Station** es el centro en metros desde el inicio; **Length**, **Width** y **Lateral Offset** delimitan el rectángulo. **Depth** admite 0,02–0,35 m y **Rubble Amount** 0–1. Activa **Severe** para profundizar el cráter (hasta 0,35 m) y elevar sus labios. **Road Damage Material** es opcional y usa **Asphalt Material** si está vacío. Reconstruye la sección o usa la actualización automática.

Cada parche genera depresión, grietas y escombros deterministas por ID estable e índice. La superficie visible de asfalto se recorta para mostrar el hundimiento; la calzada física original se conserva. El daño es visual por defecto: **Block Traffic** agrega MeshColliders no convexos al parche y a sus bloques elevados. El obstáculo depende de esos bloques; no simula un pozo físico ni garantiza un cierre de todo el ancho para cualquier vehículo.

Los parches habilitados deben quedar dentro del tramo y del ancho de calzada, sin solapes de sus rectángulos (tolerancia de 0,01 m). Los errores conservan la última geometría válida. No se validan contra sendas, cocheras o marcas: ubícalos manualmente para evitar pintura suspendida u otras intersecciones. El daño no modifica Terrain ni materiales compartidos y su arte es de prototipo.

## Guardar, actualizar escenas y deshacer

Guarda la escena después de crear calles, editar conexiones o perfiles y, especialmente, después de construir una estructura que modifica Terrain. Los assets auxiliares, como materiales de respaldo, perfiles y kits, se guardan en el proyecto consumidor. Las operaciones de creación, reconstrucción, conexión y perfiles del cruce admiten **Undo/Redo**; si hay un error de validación, se mantiene la geometría anterior para que puedas corregir los parámetros.

Una escena existente conserva las mallas que ya tenía al instalar o actualizar el paquete. Para regenerar la red guardada, selecciona `RoadNetwork` y pulsa **Rebuild road network**; para piezas individuales, usa **Rebuild section** o **Reconstruir cruce**. La carga de escena no reconstruye automáticamente todas las mallas. Si agregas `RoadColliderSettings` a una sección vieja, genera de nuevo sus colliders después de reconstruirla.

Instala las actualizaciones mediante UPM; no copies scripts sueltos a `Assets`. Antes de una actualización importante, guarda una copia de la escena y mantén intactos los componentes que contienen respaldos de Terrain.

## Solución de problemas

| Síntoma | Qué revisar |
| --- | --- |
| No aparece **Create Starter Roads** o un Inspector personalizado | Confirma que `com.tramaroads.core` terminó de importarse y que Unity no muestra errores de compilación. Usa una escena normal, fuera de Prefab Mode. |
| Materiales rosas o charcos sin patrón | Instala el paquete visual correspondiente a URP o HDRP 17.6.0 y verifica que el proyecto use ese pipeline. Un material Lit de respaldo no aporta la máscara de charcos localizada. |
| No se agrega una pieza desde el inicio/final | Verifica que el extremo esté libre, que el tramo seleccionado sea válido y que la salida no tenga una pendiente residual incompatible con el cruce. Lee el mensaje que muestra el menú. |
| Una T/X no reconstruye o un perfil no se aplica | Revisa que las bocas estén alineadas, las secciones sean rectas y horizontales y no haya estructuras, claves verticales ni dependencias heredadas en las calles afectadas. El diagnóstico explica las restricciones. |
| No aparecen las sendas o marcas de velocidad | Activa la entrada, verifica estación y carril, ajusta el diámetro para que quepa y resuelve solapes con sendas, líneas u otras marcas. Pulsa **Rebuild section**. |
| No hay colliders | Comprueba `RoadColliderSettings`, las casillas de superficies y pulsa **Rebuild road colliders** después de reconstruir la calle. Los números y pinturas no tienen collider. |
| La lluvia no se ve | Comprueba que el VFX Profile y sus materiales estén asignados, que **Rain Ripples** esté activo, **Rainfall**, **Wetness** y **Puddle Coverage** sean mayores que cero, y que haya una cámara cerca del tramo. Revisa el límite de partículas, máscara de charcos y oclusión por techos. |
| No hay spray o polvo de un vehículo | Confirma que la integración llame `EmitWheelContact` con estación y desplazamiento lateral del tramo, un ID estable por rueda y una velocidad superior al mínimo del perfil. El polvo disminuye al aumentar la humedad. |
| La restauración de Terrain se detiene | Conserva el respaldo y revisa el diagnóstico. La herramienta no restaura regiones con cambios externos detectados ni prototipos/resoluciones incompatibles. No borres ni recrees el `RoadStructureSpan` antes de resolverlo. |

## Alcance de esta preview

Trama Roads está orientado a crear y editar geometría en el Editor. La simulación de tráfico y la generación de redes en runtime quedan pendientes. También están pendientes las transiciones graduales entre perfiles de carril/ancho, las operaciones de dividir/unir carriles y las reglas compartidas de circulación. Los movimientos de carril configurados son datos explícitos, no un sistema de tráfico.

Las pendientes, gálibos, sendas y rampas no certifican normas argentinas ni accesibilidad. Los modelos y superficies son provisionales. No hay aprobación AAA, medición de GPU ni certificación de 60 FPS en hardware objetivo. La apariencia final depende del pipeline, materiales, iluminación, cámara y contenido del proyecto.

Para detalles de API del paquete, consulta [API](API.md); para instalación resumida, [Instalación](Installation.md) y para el flujo de edición, [Edición](Editing.md). Estos documentos y las guías enlazadas arriba forman parte del paquete Core.
