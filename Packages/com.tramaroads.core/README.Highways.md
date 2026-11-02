# Autopistas, rotondas y mundo abierto

Esta guía describe la preview 0.3.0-preview.1 para Unity 6000.6.7f1 y URP/HDRP 17.6.0. Las dimensiones son metros. Guarda la escena y usa escala mundial `(1,1,1)`. Los materiales son provisionales; arte AAA, normativa y 60 fps no están aprobados sin evaluación y mediciones reales.

## Trazado y circulación

En `RoadSection`, el trazado **Composite** combina rectas, arcos y transiciones de curvatura (clotoides). Edita sus segmentos y perfil vertical; el Inspector valida el resultado antes de reconstruir. La sección transversal permite configurar carriles y sentidos explícitos, también para una calle de un único sentido. El grafo representa conectividad y trayectorias: no simula vehículos ni determina prioridades.

## Autopista, salidas, rulos y colectoras en un clic

En **Tools > Trama Roads > Road Builder > Highway**, **Highway here** crea dos calzadas de mano única con cantero central en el centro de la vista Scene, dentro de la carpeta *Highways* de la red. Selecciona una calzada, elige el lado y usa:

- **Exit** / **Entrance**: un ramal en el primer tramo libre (o en la estación elegida si desactivas **Find a free station**). El sentido de circulación se toma del carril exterior de la calzada.
- **Exit + loop L/R** y **Entrance + loop L/R**: el ramal con un rulo de 270° ya conectado.
- **Collector road**: una calle paralela de mano única de **Collector length** metros que sale por un ramal de salida y vuelve a la calzada por uno de incorporación. Requiere un tramo recto y a nivel de calzada. Es una calle normal: selecciónala y usa **Insert T/X** para agregar cruces en el medio; la parte final conserva la incorporación.

Cada acción es un solo paso de Undo, y los ramales, rulos y colectoras quedan bajo el mismo padre que su calzada.

## Insertar salidas e incorporaciones

Selecciona una `RoadSection` y abre **Tools > Trama Roads > Highway > Insert Exit or Entrance Ramp**. Elige calle, estación, tipo, lado, sentido y carriles y pulsa **Crear y conectar**. La herramienta reserva inicialmente 140 m, configurables después en el componente. El intervalo debe caber en la sección y no solaparse con otra rampa, cocheras ni estructuras. Los carriles y sentidos deben ser compatibles; consulta el diagnóstico del Inspector si la propuesta es inválida. Se conserva la última geometría válida. La inserción, reconstrucción y eliminación permiten Undo/Redo.

En `RoadRamp` puedes agregar un rulo izquierdo o derecho de 270° a su puerto libre, o conectar una sección compatible. Comprueba alineación, sentidos y espacio disponible. Las marcas, colliders y transiciones deben revisarse para el diseño vial concreto.

Selecciona el tramo del rulo y utiliza **Medidas del rulo** para ajustar radio, ángulo y transición por extremo. **Aplicar medidas del rulo** conserva el anclaje al ramal y permite Deshacer/Rehacer. Si el rulo tiene otras conexiones o estructuras vinculadas, prepara esas dependencias antes de cambiar sus medidas; el diagnóstico conserva el diseño anterior.

## Rotondas

Usa **Tools > Trama Roads > Highway > Create Roundabout**. El Inspector permite 1–4 carriles circulantes, 3–8 accesos, ángulos y cantidades de entrada/salida independientes. La rotonda requiere un plano horizontal; resuelve las pendientes en las aproximaciones. Las bocas no pueden superponerse. Asigna secciones y extremos compatibles y usa **Alinear accesos conectados** cuando sea necesario. El radio se edita en el Inspector o con el control de Scene.

La isla central y los separadores tienen colliders. Con la lista de movimientos vacía, cada carril de acceso se conecta al carril exterior. Para controlar los movimientos, agrega entradas con ID de acceso, tipo entrada/salida, índice de carril de acceso e índice de carril circular (0 es el interior). Una lista no vacía define únicamente los movimientos enumerados. Las conexiones no establecen prioridades automáticamente. Si una edición es inválida, corrígela usando el diagnóstico: se mantiene la geometría anterior.

Ramales y rotondas tienen el mismo bloque **Surface & weather** que las calles: humedad, tierra, charcos, perfil de superficie y VFX de lluvia y polvo. Usan propiedades por renderizador, conservan los materiales compartidos y la pintura y se restauran al reactivar o reabrir la pieza. Las piezas creadas desde una calle heredan su superficie; **Road Builder > Surface & weather** aplica un mismo clima a toda la red.

## Preparar sectores para un mundo abierto

1. Guarda la escena de autoría y reconstruye la `RoadNetwork`. Selecciona el objeto de la red.
2. Ejecuta **Tools > Trama Roads > Open World > Bake Selected Network**. La opción predeterminada divide el resultado en sectores de 512 m y crea escenas y un manifiesto `RoadBakeManifest` (`RoadWorldManifest.asset`) bajo `Assets/TramaRoadsUser`.
3. Selecciona el manifiesto y ejecuta **Tools > Trama Roads > Open World > Add Manifest Sectors to Build Settings**. Guarda la escena principal y revisa Build Settings.
4. Agrega `RoadWorldStreamer` a un objeto de la escena principal y asigna el manifiesto y el `target`. Ajusta las distancias de carga y descarga. El streamer carga y descarga escenas de sectores asíncronamente durante la ejecución; no genera la red en runtime.
5. Si el juego desplaza su origen, coordina el desplazamiento del mundo y llama `RoadWorldStreamer.ShiftOrigin(delta)` con el mismo desplazamiento. Mantén coherentes vehículos, cámara y demás sistemas.

El bake requiere escala mundial unitaria también en el objeto de la red. Conserva capas, ajustes compatibles de renderizado y colisión y el desplazamiento de contacto físico. Rechaza colliders convexos, lightmaps asignados y referencias personalizadas de probes que no puede transferir sin pérdida: prepara la iluminación después del horneado.

El bake conserva la escena de autoría y produce assets derivados; ante un error informa el motivo y retira el resultado incompleto. Repite el bake tras cambios y vuelve a incluir las escenas generadas. Comprueba en tu juego memoria, carga, colisiones y rendimiento: no hay garantía de 60 fps. La generación completa de redes durante runtime aún no está implementada.

Las pruebas de desarrollo no sustituyen pruebas de instalación limpia, GPU o rendimiento en el proyecto de destino. Consulta el [manual](Documentation~/UserManual.md) para funciones anteriores.
