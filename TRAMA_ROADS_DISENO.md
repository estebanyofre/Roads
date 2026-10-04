# Trama Roads

Documento de visión, requisitos y diseño técnico de una librería gratuita de calles para Unity.

- **Fecha:** 25 de septiembre de 2026.
- **Versión del documento:** 0.2.
- **Estado:** diseño inicial; implementación iniciada. Seguimiento en [PLAN_IMPLEMENTACION.md](PLAN_IMPLEMENTACION.md).
- **Nombre propuesto:** Trama Roads, inspirado en la trama urbana. Nombre e identificadores sujetos a revisión de disponibilidad antes de publicar.
- **Carpeta raíz:** `D:\PROYECTOS\Games\Roads`.
- **Proyecto Unity principal previsto:** `D:\PROYECTOS\Games\Roads\Unity\TramaRoadsURP`.

## 1. Visión

Crear una herramienta de Unity que permita construir redes de calles por secciones, conectando y editando tramos de forma visual. Debe servir tanto para crear una calle sencilla rápidamente como para producir escenarios urbanos detallados destinados a juegos de alta calidad, incluidos proyectos AAA.

El usuario podrá elegir una salida de una sección, ver las piezas compatibles, previsualizar su conexión y continuar la calle. Cada tramo podrá tener su propia configuración de carriles, anchos, señalización, veredas, entradas de vehículos y estado de superficie.

La librería se distribuirá gratuitamente bajo licencia MIT, con código abierto y permiso de uso en juegos comerciales. El código y los recursos originales del proyecto quedan cubiertos por esa licencia; cada dependencia o recurso externo deberá registrar su propia licencia compatible.

La calidad AAA es un objetivo de producción que deberá demostrarse mediante escenas, mediciones y revisión visual. Este documento no afirma que exista una implementación ni una certificación de calidad alcanzada.

## 2. Requisitos confirmados y decisiones abiertas

### 2.1. Requisitos pedidos

| ID | Requisito |
| --- | --- |
| R01 | Funcionar en proyectos Unity que utilicen URP o HDRP. |
| R02 | Dibujar y extender calles fácilmente, agregando secciones desde puntos de conexión. |
| R03 | Incluir rectas, curvas, esquinas, cruces, intersecciones, finales de calle y avenidas. |
| R04 | Configurar calles de dos, cuatro o más carriles, con sentidos de circulación independientes. |
| R05 | Personalizar líneas continuas, discontinuas y dobles; blancas y amarillas. |
| R06 | Configurar anchos en metros, incluidos 5, 10 y 12 m. |
| R07 | Incluir veredas de distintos tipos por sección y entradas para cocheras. |
| R08 | Representar superficies secas, mojadas, con charcos y con tierra. |
| R09 | Diseñar con calidad visual y técnica adecuada para producciones exigentes. |
| R10 | Utilizar Unity para programación e integración y Blender para los recursos 3D. |
| R11 | Generar imágenes de prueba para desarrollar y evaluar texturas y efectos visuales. |
| R12 | Distribuir la librería gratuitamente, con código abierto y uso comercial permitido. |
| R13 | Mantener los proyectos Unity dentro de subcarpetas del repositorio. |
| R14 | Priorizar Argentina como perfil vial regional inicial. |
| R15 | Implementar construcción en el editor primero y generación durante la partida posteriormente. |
| R16 | Configurar por calle sendas peatonales, límites de velocidad y otras señales, con múltiples opciones e instancias activas simultáneamente. |

### 2.2. Decisiones confirmadas y supuestos de trabajo

El usuario confirmó las primeras cuatro decisiones. Los demás valores son propuestas de trabajo pendientes de definición técnica o artística.

| Tema | Decisión o propuesta | Estado |
| --- | --- | --- |
| Referencia vial | Argentina como perfil inicial, con perfiles regionales extensibles | Confirmado; ciudad de referencia opcional por definir. |
| «2 o 4 manos» | Significa dos, cuatro o más carriles; los sentidos se configuran por separado | Confirmado. |
| Construcción | Herramienta de editor primero; generación durante la partida en una etapa posterior | Confirmado. |
| Distribución | Gratuita, MIT, con código abierto y uso comercial permitido | Confirmado. Dependencias y recursos externos se registran por separado. |
| Unity | Una versión estable de la familia Unity 6 como candidata | Versión exacta instalada y combinación compatible de paquetes. |
| Plataformas | PC como primer entorno de validación; otros destinos según demanda | Hardware de referencia, consolas, móvil o VR. |
| Estética | Realismo urbano con envejecimiento configurable | Referencias visuales y nivel de desgaste inicial. |

## 3. Conceptos y unidades

- **Red:** conjunto de tramos, conexiones e intersecciones.
- **Sección o tramo:** unidad editable entre dos límites de la red; puede ser recta o curva.
- **Perfil vial:** corte transversal que describe carriles, separadores, cordones y veredas.
- **Carril:** franja de circulación con ancho y dirección definidos.
- **Sentido:** dirección de circulación. Una calle de doble sentido no implica necesariamente cuatro carriles.
- **Conector:** puerto de una pieza con posición, orientación y contrato de compatibilidad.
- **Intersección:** pieza con tres o más conexiones y reglas explícitas para unir sus accesos.
- **Transición:** sección que cambia gradualmente el ancho, el número de carriles o el perfil.
- **Vereda:** superficie peatonal lateral; se configura por lado.
- **Cordón:** borde entre calzada y vereda, con altura y geometría propias.
- **Bake:** generación de recursos de malla y datos listos para utilizar en una escena o build.

Una unidad de Unity representará un metro. Los anchos se expresarán en metros; las pendientes deberán mostrar claramente su unidad en la interfaz.

La calzada, los cordones y las veredas tendrán medidas independientes. El inspector mostrará tanto el ancho de calzada como el ancho total del corredor, con un esquema del corte transversal para evitar ambigüedades.

## 4. Experiencia de construcción

### 4.1. Flujo principal

1. Crear una red de Trama Roads en la escena.
2. Seleccionar un perfil y una pieza inicial.
3. Dibujar el eje mediante puntos o colocar una pieza modular.
4. Seleccionar un conector libre.
5. Elegir entre las piezas compatibles: continuación, curva, esquina, cruce, transición o final.
6. Ajustar longitud, radio, orientación, pendiente y configuración transversal.
7. Previsualizar calzada, carriles, señalización y veredas antes de confirmar.
8. Personalizar superficies y entradas de vehículos por sección.
9. Ejecutar la validación de conexiones y geometría.
10. Generar la versión final con mallas, colisiones y niveles de detalle.

### 4.2. Herramientas del editor

- Biblioteca visual con búsqueda y filtros por pieza, perfil y compatibilidad.
- Manipuladores en Scene View para puntos, tangentes, anchos y conectores.
- Ajuste a conectores, grilla y terreno, con opciones independientes.
- Vista previa de la pieza y del motivo de incompatibilidad cuando no pueda conectarse.
- Inspector con valores heredados y cambios locales claramente diferenciados.
- Duplicar, dividir, unir y eliminar tramos preservando la consistencia de la red.
- Deshacer y rehacer; guardado persistente y reconstrucción después de recargar la escena.
- Selección múltiple para aplicar perfiles y cambios visuales en bloque.
- Visualización de sentidos, alturas, límites, errores y datos de carriles.
- Reconstrucción incremental: editar un tramo debe actualizar solo sus dependencias afectadas.
- Operaciones largas cancelables, con recuperación de la última versión válida.

### 4.3. Comportamiento de las conexiones

Un conector describirá posición, tangente saliente, dirección vertical, ancho, distribución de carriles, bordes de calzada, altura de cordones y continuidad de veredas.

Se clasificará una unión como directa, realizable mediante transición o incompatible. Por ejemplo, un perfil de dos carriles y otro de cuatro no se unirán deformando sus bordes automáticamente: se ofrecerá una transición con longitud suficiente.

La cercanía espacial no creará por sí sola una conexión lógica. Dos calles que se cruzan a distinta altura permanecerán separadas. Las conexiones serán explícitas y cada puerto tendrá un estado libre u ocupado.

Cuando una modificación invalide una unión existente, el editor mostrará el problema y conservará datos editables. No reemplazará silenciosamente el diseño del usuario.

## 5. Catálogo y perfiles

### 5.1. Piezas

| Familia | Variantes previstas | Prioridad |
| --- | --- | --- |
| Tramos | Recta, curva libre y curva de radio definido | Primera versión funcional |
| Esquinas | Giro de 90° y ángulo configurable dentro de límites soportados | Primera versión funcional |
| Intersecciones | T y cruce de cuatro accesos | Primera versión funcional |
| Terminaciones | Corte de calle con remate de veredas | Primera versión funcional |
| Transiciones | Cambio de ancho y cambio de carriles | Primera versión funcional, casos controlados |
| Avenidas | Varios carriles por sentido y separador central configurable | Primera versión funcional |
| Intersecciones avanzadas | Y, cruces oblicuos y accesos asimétricos | Ampliación posterior |
| Retornos | Cul-de-sac y rotondas | Ampliación posterior |
| Infraestructura especial | Puentes, túneles y enlaces a distinto nivel | Extensiones futuras |

Una esquina vial, el redondeo del cordón y un cruce son elementos diferentes. Los radios de la calzada y de las veredas se controlarán de forma coherente, pero no se confundirán en una única medida.

### 5.2. Configuración de carriles

Cada carril tendrá identificador estable, ancho, sentido y uso. El modelo admitirá circulación, estacionamiento, bicicletas y transporte público, aunque los presets especializados podrán incorporarse después.

Ejemplos de configuración: dos carriles de un único sentido; dos carriles en doble sentido con uno por dirección; cuatro carriles en doble sentido con dos por dirección; avenida con separador central y cantidad asimétrica de carriles.

Argentina será el primer perfil regional. La configuración incluirá lado de circulación por perfil regional y permitirá dos, cuatro o más carriles sin limitar el modelo de datos a un catálogo cerrado. Las conexiones internas de carriles en cruces podrán consultarse mediante API para futuras integraciones con tráfico; la simulación de vehículos no forma parte de la primera versión.

### 5.3. Anchos

Los siguientes valores son ejemplos editables para prototipos, no especificaciones normativas ni presets viales certificados. Los valores reales se validarán contra fuentes de la región elegida antes de publicar un catálogo regional.

| Ejemplo | Calzada | Composición ilustrativa | Veredas por lado |
| --- | --- | --- | --- |
| Calle angosta | 5 m | Perfil especial a revisar; no asumir que admite dos carriles estándar | Independientes |
| Calle de dos carriles | 6 m | 2 × 3 m | Independientes |
| Calle de 10 m | 10 m | 2 × 3 m de circulación + 2 × 2 m de estacionamiento | Independientes |
| Calle de cuatro carriles | 12 m | 4 × 3 m | Independientes |
| Avenida con separador | 12 m de circulación + separador | 4 × 3 m + mediana configurable | Independientes |

El ancho total resultará de sumar todas las bandas del perfil sin contar dos veces cordones o separadores. Cada preset declarará sus límites de medición. Se admitirán valores personalizados y configuraciones asimétricas.

## 6. Señalización y reglas por calle

La señalización se generará a partir de los límites y ejes de carriles, separada de la textura de asfalto. Cambiar líneas no debe exigir crear otra textura de calzada.

### 6.1. Patrones requeridos

- Línea continua simple blanca o amarilla.
- Línea discontinua blanca o amarilla.
- Doble línea continua blanca o amarilla.
- Línea mixta continua/discontinua, con elección del lado.
- Doble discontinua como patrón adicional configurable.
- Bordes de calzada y separación entre carriles.
- Sendas peatonales configurables, incluidas variantes de franjas y líneas delimitadoras.
- Límites de velocidad pintados sobre la calzada, con valor configurable.
- Líneas de detención, flechas de dirección y marcas de PARE o CEDA EL PASO.

### 6.2. Parámetros

Ancho de trazo, separación entre líneas dobles, longitud de guion, longitud de intervalo, desplazamiento lateral, color, desgaste, opacidad y respuesta superficial. Los patrones tendrán fase longitudinal para que los guiones continúen coherentemente entre secciones conectadas.

Los perfiles regionales definirán usos y combinaciones habituales. La herramienta permitirá edición artística sin presentar todos los patrones como reglamentarios.

### 6.3. Representación

Evaluar tiras de malla o máscaras integradas para líneas extensas, y decals para marcas localizadas. Se elegirá la técnica mediante pruebas de calidad y coste en ambos pipelines.

Evitar parpadeo por superposición de superficies, discontinuidades, estiramiento en curvas y pérdida excesiva de legibilidad a distancia. En cruces, recortar líneas según la superficie de intersección y sus reglas, sin proyectar las marcas de cada acceso unas sobre otras.

### 6.4. Opciones combinables y múltiples instancias

Cada calle tendrá una colección de elementos de señalización y reglas, con activación independiente. No se modelará como una selección exclusiva: una misma calle podrá tener al mismo tiempo líneas divisorias, varias sendas peatonales, límites de velocidad, flechas y señales de detención.

El inspector permitirá agregar, duplicar, configurar, reordenar y activar o desactivar cada elemento sin borrar sus parámetros. Se admitirán varias instancias del mismo tipo en distintas posiciones. Desactivar una senda no desactivará otras sendas ni el límite de velocidad.

Una calle lógica podrá agrupar varias secciones mediante un identificador estable. Sus valores comunes se heredarán en esas secciones, con ajustes locales explícitos por tramo, sentido o carril. En una intersección, los elementos se asociarán al acceso correspondiente para evitar duplicaciones entre calles.

Cada elemento almacenará tipo, estado activo, posición longitudinal, orientación, desplazamiento lateral, alcance y estilo. Su ubicación se vinculará al trazado para acompañar la edición geométrica; dividir o unir secciones deberá preservar su identidad y ubicación sobre la calle. Si ya no cabe tras una edición, se marcará para revisión sin eliminarlo silenciosamente.

### 6.5. Sendas peatonales

Permitir sendas en cruces y a mitad de cuadra. Configurar patrón, ancho de paso, extensión transversal, ángulo, dimensiones de franjas, color y desgaste. Podrán abarcar toda la calzada o un grupo de carriles, considerando separadores e isletas.

La línea de detención será un elemento asociado opcional, con distancia configurable respecto de la senda. Las rampas peatonales y sus encuentros con la vereda se configurarán por separado; dibujar una senda no implicará que la geometría accesible ya esté resuelta.

### 6.6. Límites de velocidad y otras señales

Separar la regla vial de su representación visual. El límite tendrá valor, unidad —km/h por defecto para el perfil argentino— y alcance por calle, intervalo, sentido o carril. Podrá representarse con pintura sobre la calzada, cartel vertical, ambos o solo como dato disponible mediante API.

Varias representaciones podrán referenciar una misma regla para mantener sincronizado el valor mostrado. Ocultar un cartel no eliminará la regla; su activación y la de sus representaciones tendrán controles diferenciados. Los valores son configurables y no se presentarán como límites reglamentarios sin validar el perfil regional.

Resolver los límites efectivos mediante la prioridad documentada: calle, sección o intervalo, sentido y carril, de menor a mayor especificidad. Dos reglas contradictorias de igual prioridad y alcance superpuesto producirán un diagnóstico, sin elegir una arbitrariamente.

El catálogo será extensible para PARE, CEDA EL PASO, prohibición de estacionar, sentido único, zona escolar y otras señales. Permitir combinaciones no significa aceptar contradicciones: el validador detectará superposiciones físicas y reglas incompatibles. Aplicar estas reglas a vehículos o peatones corresponderá a las integraciones de gameplay.

Ejemplo ilustrativo: una calle de cuatro carriles puede tener doble línea amarilla, dos sendas peatonales, flechas por carril y un límite configurable de 40 km/h mostrado en pintura y carteles, todos activos a la vez. El valor del ejemplo no constituye una recomendación normativa.

## 7. Veredas y entradas de vehículos

Cada lado tendrá un perfil independiente de vereda: ancho, elevación, pendiente transversal, tipo de cordón, superficie y variantes visuales.

Materiales iniciales propuestos: hormigón continuo, baldosas, adoquines y pavimento urbano modular. Se admitirán franjas verdes, alcorques, rejillas y otros accesorios mediante extensiones.

Una sección podrá contener subtramos con diferentes superficies sin obligar a cortar la calle completa. Los cambios incluirán un límite o transición deliberados.

### Entradas para cocheras

Cada entrada almacenará posición longitudinal, lado, ancho, profundidad y perfil de rebaje del cordón. Su geometría deberá coordinar la continuidad peatonal, el acceso vehicular y la colisión.

Se validarán pendientes y encuentros para evitar escalones accidentales, huecos o interpenetraciones. La forma de adaptar la pendiente deberá contemplar la profundidad disponible en la vereda. Los criterios de accesibilidad se parametrizarán según la región; no se afirmará cumplimiento normativo sin validación específica.

Los accesos podrán orientarse respecto de la calle y conectarse visualmente con un límite de parcela. La librería no generará automáticamente el edificio o la cochera.

## 8. Superficies, clima y efectos

La superficie se describirá mediante parámetros comunes y capas combinables. La humedad y la suciedad podrán coexistir.

| Estado | Apariencia esperada | Controles |
| --- | --- | --- |
| Seco | Microtextura y variación de asfalto o pavimento | Rugosidad, desgaste y detalle |
| Mojado | Cambio controlado de color y rugosidad, continuidad entre tramos | Humedad global y máscaras locales |
| Charcos | Agua acumulada en zonas plausibles y bordes definidos | Cobertura, nivel visual, máscara y ondulación |
| Con tierra | Depósitos en bordes y áreas transitadas | Cantidad, distribución, tono y humedad |
| Deteriorado | Parches, fisuras y desgaste de pintura | Intensidad, distribución y semilla |

El control de clima tendrá valores globales de red y ajustes locales. Una transición de seco a mojado no requerirá reconstruir toda la geometría. Las variaciones por tramo evitarán cortes evidentes en los límites.

Los charcos usarán máscaras artísticas combinadas con información de altura y pendiente donde resulte viable. Se evitará colocar agua plana subiendo pendientes o atravesando cordones. El comportamiento inicial será visual; la simulación hidráulica y la modificación del agarre de vehículos serán integraciones separadas.

La reflexión tendrá una alternativa básica compatible con el perfil soportado. Las mejoras dependientes del pipeline se habilitarán según capacidades, con un coste visible. No se exigirá ray tracing para obtener una superficie mojada convincente.

Ondas por lluvia, salpicaduras de ruedas y partículas de polvo quedan previstas como módulos opcionales posteriores.

## 9. Arquitectura propuesta

### 9.1. Sistema híbrido

Combinar tramos generados sobre curvas con piezas paramétricas para intersecciones y recursos modelados en Blender para cordones, tapas, rejillas y detalles.

Las curvas permiten variar longitud y forma; las piezas de intersección ofrecen control sobre encuentros complejos. La red lógica será la fuente de verdad, y las mallas serán resultados regenerables.

Unity Splines es un candidato para la edición y evaluación de curvas. Su documentación describe herramientas de edición, formato de datos y ejemplos de carreteras; eso no sustituye el generador de intersecciones y perfiles de Trama Roads. La versión exacta se fijará durante el prototipo. [Documentación de Splines](https://docs.unity3d.com/Packages/com.unity.splines@2.8/manual/index.html).

### 9.2. Módulos

| Módulo | Responsabilidad |
| --- | --- |
| Core | Red, conectores, perfiles, unidades, validación y datos serializados |
| Geometry | Muestreo de curvas, mallas, encuentros, colisiones y LOD |
| Editor | Herramientas visuales, biblioteca, Undo/Redo y diagnóstico |
| Surfaces | Descripción común de materiales, máscaras y estado climático |
| URP | Shaders, materiales y adaptadores específicos de URP |
| HDRP | Shaders, materiales y adaptadores específicos de HDRP |
| Samples | Escenas demostrativas y perfiles de ejemplo |
| Tests | Pruebas de datos, geometría, editor e integración |

Core no referenciará paquetes de render. El código de editor se mantendrá fuera de las compilaciones del juego mediante ensamblados separados. Los adaptadores de render serán paquetes opcionales, cada uno con sus dependencias declaradas.

### 9.3. Modelo de datos

| Tipo propuesto | Datos principales |
| --- | --- |
| `RoadNetwork` | Identidad, tramos, nodos, versión de esquema y configuración global |
| `RoadStreet` | Identidad de calle lógica, secciones agrupadas y configuración común |
| `RoadSection` | Curva, perfil, conectores y modificaciones locales |
| `RoadConnector` | Transformación, firma transversal, enlace y estado |
| `RoadProfile` | Bandas, carriles, veredas, cordones y reglas |
| `LaneDefinition` | Ancho, dirección, uso e identificador |
| `JunctionDefinition` | Accesos, radios, superficie central y movimientos entre carriles |
| `MarkingProfile` | Patrones, dimensiones, fase y desgaste |
| `RoadFeatureCollection` | Elementos combinables de una calle, con múltiples instancias y activación independiente |
| `RoadFeatureInstance` | Identidad, tipo, anclaje al trazado, alcance, estilo y estado activo |
| `PedestrianCrossingDefinition` | Patrón de senda, dimensiones, ángulo, carriles abarcados y elementos asociados |
| `SpeedLimitRule` | Valor, unidad, alcance, prioridad y estado de la regla |
| `TrafficSignDefinition` | Representación pintada o vertical y referencia a la regla cuando corresponda |
| `SidewalkProfile` | Geometría y superficie por lado |
| `DrivewayDefinition` | Posición, lado, ancho y rebaje |
| `SurfaceProfile` | Mapas fuente, escala física y parámetros PBR |
| `SurfaceState` | Humedad, tierra, charcos y desgaste |
| `RegionalProfile` | Presets y convenciones regionales documentadas |
| `RoadBakeSettings` | Calidad de malla, colisiones, LOD y partición espacial |

Utilizar assets reutilizables para presets y datos propios para cada instancia. Prioridad de valores: configuración global, preset y override local. Editar un tramo no modificará accidentalmente un preset compartido.

Persistir identificadores estables y versión del esquema. Preparar migraciones, reconstrucción determinista con semilla y recuperación ante referencias faltantes. El resultado horneado conservará una referencia a los datos que lo originaron.

### 9.4. Generación de geometría

1. Validar red, perfiles y compatibilidad de conectores.
2. Muestrear curvas según curvatura, longitud y tolerancia de error.
3. Construir marcos de orientación estables, evitando giros inesperados en pendientes.
4. Resolver transiciones y fijar secciones de borde compartidas.
5. Generar calzada, cordones, veredas y accesos.
6. Recortar accesos de cruces y triangular la superficie central dentro de los casos soportados.
7. Generar señalización, UV, normales y tangentes coherentes.
8. Crear colisiones y niveles de detalle con bordes compatibles.
9. Guardar recursos y actualizar únicamente las partes afectadas.

Usar una coordenada longitudinal común para materiales y líneas. Tratar explícitamente curvas demasiado cerradas, offsets que se autointersectan, tramos de longitud cero, pendientes incompatibles y cruces degenerados. Los casos no soportados deben producir un diagnóstico útil, sin generar una malla rota.

La primera versión tendrá un rango documentado de ángulos y perfiles de intersección. La generación robusta de cruces arbitrarios será una ampliación, después de validar los casos T y X.

### 9.5. Terreno, colisiones y extensión

Permitir ajuste del trazado a una superficie y conservar el control de la pendiente. Una operación que modifique Terrain deberá ser explícita, reversible y mantener sus datos originales; el generador no aplanará terreno al seleccionar una pieza.

Separar malla visual de colisión. Los charcos representados solo con shading no agregarán pequeñas colisiones. Exponer etiquetas de superficie para sistemas externos de sonido, partículas y conducción.

La API permitirá consultar red, límites y conexiones de carriles, solicitar reconstrucciones y escuchar cambios. El módulo de tráfico, la navegación peatonal, la integración de terrenos externos y el streaming serán consumidores de estos datos.

## 10. Compatibilidad URP y HDRP

Compatibilidad significa poder instalar la misma librería y utilizar los mismos datos viales en proyectos de cualquiera de los dos pipelines. No significa renderizar con ambos simultáneamente ni utilizar un único material sin adaptación. Unity documenta que sus shaders y capacidades difieren. [Selección de pipeline](https://docs.unity3d.com/6000.0/Documentation/Manual/choose-a-render-pipeline.html).

Se mantendrán dos proyectos de validación, uno por pipeline, consumiendo los mismos paquetes locales. Así se podrá verificar que instalar URP no arrastre HDRP y viceversa.

### Contrato de materiales

Los mapas fuente tendrán significado independiente del pipeline: base color, normal, roughness, metallic, AO, altura y máscaras. Los adaptadores generarán el empaquetado requerido y sus materiales derivados.

Para los shaders Lit estándar, HDRP utiliza una Mask Map con metallic, AO, detail mask y smoothness en RGBA; URP maneja entradas y opciones diferentes para metallic, smoothness y oclusión. El importador no tratará ambos formatos como intercambiables. Los shaders propios documentarán sus canales. [Mask Map de HDRP](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@17.0/manual/Mask-Map-and-Detail-Map.html) y [Lit de URP](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/lit-shader.html).

Definir correctamente espacio de color, compresión y convención de normales. Convertir roughness a smoothness cuando corresponda y conservar los mapas originales.

| Función | Base común | Mejoras opcionales |
| --- | --- | --- |
| Geometría y carriles | Mismos datos y reglas | Ninguna dependencia de render |
| Asfalto y veredas | Material PBR con escala física | Capas y detalle según presupuesto |
| Señalización | Patrones y dimensiones compartidos | Técnica de render según pipeline |
| Mojado | Máscaras y parámetros comunes | Reflexiones disponibles en cada configuración |
| Charcos | Distribución y lectura visual equivalentes | Reflejos y ondas de mayor coste |

La paridad exigida será funcional y visualmente coherente, no igualdad píxel por píxel entre pipelines. Cada entrega publicará la combinación exacta de Unity, paquetes, plataformas probadas y limitaciones. No se prometerá compatibilidad con todas las versiones de Unity.

## 11. Producción 3D e imágenes de prueba

### 11.1. Blender

Conservar archivos `.blend` fuente fuera de `Assets`. Exportar recursos de intercambio con escala, ejes, pivotes y nombres consistentes, comprobando una pieza de un metro en Unity antes de producir el catálogo.

Cada recurso tendrá materiales por función, UV verificadas, normales correctas, geometría de colisión cuando corresponda y niveles de detalle adecuados. Evitar que el paquete instalado dependa de tener Blender disponible para importar sus recursos.

Priorizar piezas reutilizables y parámetros sobre la multiplicación de modelos casi idénticos. Las curvas de calle seguirán siendo editables; los detalles modelados complementarán la geometría generada.

### 11.2. Generación de imágenes

Generar imágenes para explorar asfalto, baldosas, hormigón, tierra, desgaste y referencias de mojado. Las imágenes conceptuales servirán para decidir el objetivo artístico; los renders de Unity demostrarán el resultado implementado.

Una imagen generada no se considerará por sí sola un material PBR completo ni una prueba de que un shader funciona. Los mapas derivados deberán revisarse y corregirse.

Proceso previsto:

1. Definir superficie, escala física, iluminación neutra y tipo de referencia.
2. Generar variantes y registrar prompt, herramienta, fecha y condiciones de reutilización.
3. Seleccionar la base y corregir perspectiva, iluminación impresa y repetición.
4. Preparar mapas consistentes; obtener relieve verificable mediante trabajo procedural o modelado cuando haga falta.
5. Empaquetar materiales para cada pipeline.
6. Evaluar bajo iluminación frontal, rasante, nublada y nocturna.
7. Probar repetición en una superficie extensa y en curvas, cruces y accesos.
8. Capturar renders comparables y aceptar o iterar.

### 11.3. Primer lote visual propuesto

| Prueba | Objetivo |
| --- | --- |
| Asfalto seco nuevo | Escala de árido, color y microdetalle |
| Asfalto gastado | Variación, parches y fisuras |
| Asfalto mojado | Respuesta de rugosidad y continuidad |
| Charcos | Máscaras, borde de agua y reflexión |
| Tierra y barro superficial | Mezcla con pavimento seco y húmedo |
| Vereda de hormigón | Juntas y encuentros con cordón |
| Vereda de baldosas | Escala y repetición modular |
| Pintura vial gastada | Legibilidad, desgaste y comportamiento mojado |

Comenzar con recursos de prueba de 2K y evaluar 4K solo cuando la densidad de texel y las cámaras lo justifiquen. Las resoluciones son una propuesta de trabajo, no una garantía de calidad. Conservar una medida física de repetición por material.

Este documento registra el plan de generación; todavía no se han generado imágenes ni modelos para la librería.

## 12. Calidad y rendimiento

### 12.1. Criterios visuales

- Sin huecos visibles entre tramos ni colisiones discontinuas en uniones válidas.
- Ancho y escala de textura consistentes en rectas, curvas y cruces.
- Normales y tangentes sin saltos de iluminación accidentales.
- Cordones y entradas de cochera con encuentros geométricos creíbles.
- Líneas legibles, continuas cuando corresponde y sin superposición inestable.
- Humedad, charcos y tierra sin cortes arbitrarios por sección.
- LOD sin grietas en límites compartidos ni desaparición temprana de marcas importantes.
- Revisión desde cámara peatonal, conducción y vista elevada.

### 12.2. Estrategia de rendimiento

Hornear por defecto las redes estáticas. Dividir geometría por zonas para permitir culling y carga parcial, evitando tanto un objeto por cada pequeño detalle como una única malla para toda la ciudad.

Medir cantidad de materiales, draw calls, memoria, coste de shaders y actualizaciones antes de elegir batching, instancing u otras optimizaciones. Los detalles repetidos y los tramos únicos podrán requerir estrategias distintas.

Jobs y Burst se evaluarán para fases de cálculo costosas; la complejidad adicional deberá justificarse con perfiles. La generación durante la partida tendrá un presupuesto propio en su etapa posterior, sin condicionar la entrega inicial centrada en el editor.

### 12.3. Escenas y mediciones

| Escena | Contenido previsto | Objetivo |
| --- | --- | --- |
| Laboratorio | Piezas, perfiles y materiales aislados | Detectar errores y comparar variantes |
| Barrio | Aproximadamente 1 km de vías con T, X, curvas y cocheras | Validar el flujo completo |
| Avenida | Cuatro carriles, mediana, señalización y transiciones | Validar perfiles complejos |
| Lluvia | La misma zona seca, mojada y con charcos | Comparar superficies y pipelines |
| Escala | Red sintética de 10 km, con una porción visible controlada | Medir reconstrucción, memoria y partición |

Registrar hardware, resolución, versión de Unity, pipeline, calidad, longitud total y visible, triángulos, materiales, CPU/GPU por frame, memoria, tiempo de bake y tiempo de edición local. Medir en build cuando corresponda, distinguiendo el coste de la librería del resto de la escena.

Objetivos provisionales: 60 FPS para el escenario de referencia en PC y respuesta de previsualización local alrededor de 100 ms para un tramo sencillo. Estos valores requieren fijar hardware y alcance; no se consideran garantías. El presupuesto específico de calles se definirá con la primera escena medida.

## 13. Pruebas y aceptación

| Área | Casos mínimos | Condición de aceptación |
| --- | --- | --- |
| Conexiones | Recta-curva, T, X, transición y final | Grafo válido y bordes coincidentes dentro de tolerancia |
| Dimensiones | Perfiles de 5, 10 y 12 m y uno personalizado | Suma de bandas y ancho final correctos |
| Carriles | Un sentido, doble sentido y cuatro carriles | Direcciones y continuidad consistentes |
| Señalización | Continua, discontinua, doble y mixta | Patrón, color y fase correctos tras editar |
| Opciones combinadas | Líneas, dos sendas, flechas y límite de velocidad en la misma calle | Todas coexisten; desactivar una instancia conserva las demás y sus parámetros |
| Reglas por calle | Herencia entre secciones, límites por sentido y overrides por carril | Valor efectivo determinista y diagnóstico de contradicciones de igual prioridad |
| Edición de señales | Mover trazado, dividir/unir tramos, guardar y recargar | Identidad, posición y referencias preservadas, sin señales duplicadas |
| Veredas | Dos materiales, lados asimétricos y acceso vehicular | Geometría y colisión transitables |
| Superficies | Seco, mojado, charcos y tierra | Cambios controlables y continuidad visual |
| Editor | Undo/Redo, duplicación, borrado y recarga | Datos recuperados sin conexiones fantasma |
| Robustez | Radio extremo, puntos repetidos y cruce inválido | Diagnóstico sin excepción ni pérdida de datos |
| Pipelines | Importación limpia y build en ambos proyectos | Sin dependencias faltantes ni materiales de error |
| Escala | Escenas de barrio y red extensa | Informe reproducible y presupuestos acordados |

Como tolerancia inicial de ensayo, proponer hasta 1 mm de separación entre bordes que deberían coincidir en una escena cerca del origen; revisar en mundos grandes y con cambios de origen. Además de la medida, se comprobará visualmente la continuidad.

Usar pruebas automatizadas para datos, serialización, conectividad, generación y regresiones importantes. Complementar con capturas de referencia de cámaras fijas, inspección visual y recorridos con un collider de prueba. Las pruebas visuales tendrán tolerancias adecuadas al entorno de render.

Cada versión candidata deberá instalarse en proyectos limpios de URP y HDRP, ejecutar sus pruebas y generar un build de muestra sin errores. Validar también que el paquete base no requiere el adaptador del pipeline ausente.

## 14. Organización del repositorio

Estructura objetivo; este documento no implica que estas carpetas y proyectos ya existan:

```text
Roads/
├── TRAMA_ROADS_DISENO.md
├── Docs/
│   ├── Architecture/
│   ├── Decisions/
│   └── ArtDirection/
├── Packages/
│   ├── com.tramaroads.core/
│   │   ├── package.json
│   │   ├── Runtime/
│   │   ├── Editor/
│   │   ├── Tests/
│   │   ├── Samples~/
│   │   └── Documentation~/
│   ├── com.tramaroads.urp/
│   └── com.tramaroads.hdrp/
├── Unity/
│   ├── TramaRoadsURP/
│   │   ├── Assets/
│   │   ├── Packages/
│   │   └── ProjectSettings/
│   └── TramaRoadsHDRP/
│       ├── Assets/
│       ├── Packages/
│       └── ProjectSettings/
├── ArtSource/
│   ├── Blender/
│   ├── GeneratedImages/
│   └── Textures/
├── Tools/
└── Reports/
    ├── VisualQA/
    └── Benchmarks/
```

Los identificadores `com.tramaroads.*` son provisionales. Los dos proyectos consumirán los paquetes del directorio `Packages` de la raíz mediante referencias locales, sin duplicar su código.

La distribución utilizará paquetes UPM y ejemplos importables. Unity documenta las convenciones de carpetas para código runtime, editor, pruebas, muestras y documentación. [Estructura de paquetes](https://docs.unity3d.com/6000.0/Documentation/Manual/cus-layout.html).

Versionar `Assets`, archivos `.meta`, manifests, locks y `ProjectSettings` de los proyectos. Excluir cachés, `Library`, `Temp`, logs y builds reproducibles. Evaluar Git LFS para fuentes artísticas grandes.

## 15. Desarrollo por etapas

### Etapa 0 — Decisiones y entorno

Partir de las decisiones confirmadas: Argentina, dos/cuatro o más carriles, editor primero y distribución gratuita con código abierto y uso comercial. Usar licencia MIT para el contenido original, fijar versión de Unity y hardware objetivo. Verificar las conexiones reales con Unity y Blender y crear los proyectos dentro de `Unity/`.

Salida: versiones fijadas, estructura inicial y escena mínima que compila en ambos pipelines.

### Etapa 1 — Recorrido completo mínimo

Crear un perfil de dos carriles, un tramo recto, una curva, conectores, veredas simples, señalización y un material básico para cada pipeline. Poder conectar, editar, guardar y hornear una pequeña calle.

Salida: herramienta utilizable de extremo a extremo y primera medición de rendimiento.

### Etapa 2 — Red modular

Agregar intersecciones T y X controladas, finales, perfiles de 5/10/12 m, cuatro carriles, avenidas, cambios de ancho, validación e historial de edición.

Salida: barrio demostrativo con red editable y uniones verificadas.

### Etapa 3 — Personalización y arte

Completar patrones de señalización, sendas peatonales, límites de velocidad, representaciones pintadas y verticales, y el inspector de opciones combinables por calle. Incorporar tipos de vereda, cocheras y lote de imágenes de prueba. Producir recursos Blender y materiales revisados.

Salida: catálogo coherente y escenas comparables URP/HDRP.

### Etapa 4 — Superficies y escala

Implementar mojado, charcos, tierra y desgaste; completar LOD, partición, colisiones y optimización según perfiles.

Salida: escenas de lluvia y escala con informes visuales y de rendimiento.

### Etapa 5 — Primera versión pública

Completar documentación, ejemplos, instalación limpia, pruebas de regresión, licencia y registro de recursos. Publicar paquetes versionados con limitaciones conocidas.

Salida: versión gratuita que cubre los requisitos iniciales dentro de los casos y plataformas documentados.

Las etapas 1 y 2 son hitos internos; la primera versión pública prevista incluye veredas personalizables, cocheras y estados de superficie. No se considera completo el pedido original solo con el prototipo geométrico.

### Evolución posterior

La generación en runtime queda acordada para una etapa posterior al editor. Otras ampliaciones previstas son cruces arbitrarios, rotondas, retornos, puentes, túneles, integraciones de tráfico, herramientas de gran escala y catálogos regionales adicionales.

## 16. Distribución gratuita y mantenimiento

Preparar un repositorio público, releases versionadas, guía de inicio, referencia de API, ejemplos y notas de cambios. La instalación y uso de los recursos incluidos no debería requerir servicios pagos de generación de imágenes o modelos.

El contenido original se publica bajo licencia MIT. Antes de cada publicación se deberá registrar por separado código, modelos, texturas, fuentes generadas y dependencias externas. Mantener procedencia y permisos de cada recurso. No incluir contenido de terceros cuya redistribución no esté permitida.

Adoptar versionado semántico y documentar cambios que afecten escenas o datos serializados. Incorporar migraciones probadas y guías para extender perfiles, piezas y superficies.

## 17. Riesgos y límites del alcance

| Riesgo | Respuesta de diseño |
| --- | --- |
| Cruces complejos producen geometría inválida | Empezar con casos soportados y ampliar con pruebas de regresión |
| Diferencias entre URP y HDRP | Núcleo independiente, adaptadores y validación en proyectos separados |
| Muchas combinaciones multiplican recursos | Perfiles paramétricos y catálogo de detalles reutilizables |
| Calidad visual excesivamente costosa | Niveles de calidad y decisiones basadas en mediciones |
| Texturas generadas con iluminación o escala incorrectas | Revisión artística, tratamiento PBR y pruebas dentro de Unity |
| Cambios rompen escenas existentes | Identificadores estables, esquema versionado y migraciones |
| Confusión entre manos, carriles y anchos | Datos separados e inspector con corte transversal |
| Generación runtime amplía mucho el trabajo | Mantenerla en la etapa posterior acordada y reservar una API de generación |

La primera versión no incluye un simulador de tráfico, un diseñador completo de ciudades ni una simulación física de agua. Esas capacidades podrán integrarse sobre los datos públicos de la red.

## 18. Estado de esta entrega y próximo paso

Quedan registrados el concepto, el nombre propuesto, los requisitos, la arquitectura, la estructura de carpetas, el plan artístico y los criterios de aceptación.

Al comenzar la documentación no existía un proyecto. Posteriormente se creó `Unity/TramaRoadsURP` con Unity 6000.6.3f1 y URP 17.6.0, un paquete local y una escena de rectas con veredas y señales provisionales. El estado de implementación y las verificaciones se mantienen en [PLAN_IMPLEMENTACION.md](PLAN_IMPLEMENTACION.md).

Las decisiones abiertas siguen en la sección 2.2. La implementación aún no representa toda la arquitectura ni el alcance de este diseño. Consultar el siguiente paso del plan antes de continuar y verificar las API contra la versión instalada.
