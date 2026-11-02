# Trama Roads — editar conexiones y señales

Proyecto de trabajo: `Unity/TramaRoadsURP`. Los consumidores `CleanAcceptance` se usan para pruebas aisladas. Este ciclo modifica el paquete fuente local; los instalables `0.1.1-preview.1` todavía corresponden al código anterior.

## Road Builder y dibujo libre

**Tools > Trama Roads > Road Builder** (`Alt+Shift+B`) reúne todas las piezas: dibujar calles, crecer desde un conector, cruces T/X y rotondas completos, rampas y rulos de autopista, elementos del tramo (cochera, daño, senda, velocidad, VFX), dividir/unir, insertar un cruce en el medio de una calle, validar, reconstruir y hornear. **Draw road** (`Alt+Shift+R`) traza con clics en la vista Scene; las esquinas se redondean con clotoide-arco-clotoide y los puntos cerca de un extremo libre se enganchan y conectan. Los puntos quedan en `RoadPathAuthoring` para editarlos luego arrastrándolos. El tipo de calle (`RoadTypePreset`) y los parámetros de piezas nuevas se eligen en la misma ventana o en **Preferences > Trama Roads**, donde también se elige el idioma (inglés o español). Detalle completo en el [manual de usuario](Packages/com.tramaroads.core/Documentation~/UserManual.md#road-builder-todas-las-piezas-en-una-ventana).

## Agregar desde un extremo

Toda pieza agregada desde un extremo (recta, curva, cruce T/X con sus ramas, puente, túnel o final) se crea dentro del mismo padre que la calle de origen, así la red queda contenida en un solo lugar. Si la calle estaba suelta en la raíz de la escena, pasa junto con la pieza nueva a la carpeta *Calles* de **Trama Roads Network**. **Road Builder > Red > Organizar jerarquía** ordena las piezas sueltas que ya existían.

Seleccionar el objeto que tiene `RoadSection`. En el Inspector, usar **Agregar desde inicio** o **Agregar desde final**. También se puede pulsar el punto del extremo en Scene, o abrir **Tools > Trama Roads > Add From Free Connector**.

El menú permite calles rectas, curvas, T/X, puentes y túneles. Incluye **Elevación +3 m** y **Depresión −3 m / paso bajo nivel**: crean una rampa de 60 m, conservan el perfil en la unión y dejan cero pendiente residual al final. El plano de referencia puede aportar pendiente adicional. Son valores de trabajo editables, no parámetros normativos.

Cada sección nueva incluye `RoadColliderSettings` y colisiones de calzada, veredas y cordones. Las ramas nuevas de los cruces también. Si se agrega ese componente a una calle antigua, usar **Rebuild road colliders** una vez. Las marcas pintadas y los números de señales no necesitan collider.

**Final de calle cerrado** coloca una terminación baja de cordón y vereda en el puerto libre. Es un cierre recto en el marco del extremo, incluso si la sección es curva; no es una rotonda ni un retorno. Ocupa ese extremo hasta usar **Clear generated end cap** en `RoadEndCap`. No crea una conexión interna con otra calle.

## Elevación y túnel

La elevación se configura en **Vertical profile > Keys** del `RoadSection`. Cada clave usa estación horizontal en metros, elevación relativa al origen y tangente automática o pendiente manual. La calzada, las marcas y sus colliders siguen el mismo recorrido 3D. El Inspector informa datos inválidos y conserva la última geometría válida.

Las opciones **Túnel** del menú agregan la sección y su `RoadStructureSpan`. Desde ese componente se puede cambiar kit, intervalo y opciones de estructura. Para excavar Terrain, configurar **Excavation** y ejecutar **Build/Update Structure**. La elección del túnel en el menú no excava automáticamente el suelo. Revisar el diagnóstico antes de construir y usar la restauración del respaldo cuando corresponda.

## Cartel de 20 o número de 30 pintado

En `RoadSection`, desplegar **Speed limits**, agregar una entrada y configurar:

| Campo | Función |
| --- | --- |
| Enabled | Activa esa entrada completa. |
| Kilometers per hour | Número mostrado, por ejemplo 20 o 30. |
| Distance | Estación de la señal, en metros desde el inicio del tramo. |
| Sign enabled | Cartel circular con borde rojo, cara blanca y cifras negras. |
| Road marking enabled | Círculo blanco y cifras pintados en la calzada. |
| Sign side / diameter / center height | Lado, diámetro y altura del cartel vertical. |
| Lane index | Carril de la pintura, contado desde la izquierda con índice 0 al mirar hacia el final del tramo. |
| Marking direction | Sentido desde el que se lee el número. |
| Marking diameter | Diámetro exterior de la pintura, que debe caber dentro del carril. |

Se pueden activar **Sign enabled** y **Road marking enabled** simultáneamente, o agregar varias entradas en estaciones distintas. Para dos carriles de doble mano, el carril derecho al mirar hacia el final es el índice 1; la lectura hacia el final usa `IncreasingStation`. El lado izquierdo del cartel se orienta hacia quienes circulan en sentido decreciente.

Mantener la pintura alejada de sendas, líneas centrales y extremos. Los conflictos se diagnostican; no se recorta silenciosamente el círculo. La geometría toma colores de `Sign border material`, `White marking material` y `Sign text material` del tramo. Estos carteles reproducen el estilo solicitado y siguen siendo arte de prototipo.

## Redibujado automático

**Actualizar automáticamente**, activado por defecto, aparece en los Inspectores de calles, cruces, superficies, colliders, estructuras y finales. Espera aproximadamente 0,2 segundos para agrupar la edición. Radio, ángulo, dimensiones y señalización reconstruyen la geometría; humedad, tierra y charcos actualizan el material sin reemplazar mallas. Las calles conectadas y finales activos se actualizan por dependencia.

Deshacer y Rehacer recuperan parámetros y geometría en la misma operación cuando no hubo otra edición intermedia. Los botones manuales siguen disponibles para actualizar geometría guardada en escenas anteriores. Cargar una escena no reconstruye automáticamente sus objetos.

En Play se permite la vista de superficie; la geometría se edita fuera de Play. Los prefabs aislados y las escenas de previsualización no se reconstruyen con esta cola. Una red con excavación activa o un respaldo de Terrain pendiente requiere **Build/Update** explícito: mover un control no debe sobrescribir el terreno.

Para carriles distintos por acceso de T/X, consultar [la guía de perfiles de cruce](Packages/com.tramaroads.core/README.JunctionProfiles.md). La transición longitudinal entre dos y cuatro carriles sigue pendiente.

## VFX

Seleccionar la pieza (calle, cruce, ramal o rotonda) y usar **Tools > Trama Roads > VFX > Add VFX to Selected Section** o el botón del bloque **Superficie y clima** del Inspector. Para que toda la red tenga la misma tierra y lluvia, usar **Road Builder > Superficie y clima > Aplicar a toda la red**. Lluvia, agua de ruedas y polvo se configuran de forma independiente en su perfil. Consultar [GUIA_VFX.md](GUIA_VFX.md) para activar la previsualización, conectar vehículos y conocer los límites de la implementación.
