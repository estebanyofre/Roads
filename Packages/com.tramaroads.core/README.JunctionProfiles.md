# Carriles distintos en cada salida de un cruce

Cada salida de `RoadJunction` referencia una `RoadSection` y uno de sus extremos. La cantidad de carriles, el ancho por carril y las veredas pertenecen a esa calle. Por ejemplo, una avenida de cuatro carriles de 3 m tiene 12 m de calzada y puede conectarse a calles de dos carriles de 3 m, con 6 m de calzada.

## Cambiar perfiles desde el cruce

1. Seleccionar el objeto que contiene **RoadJunction**.
2. En **Salidas del cruce**, identificar Norte/Este/Sur/Oeste y la calle conectada. Son direcciones locales al cruce: si se rota el objeto, rotan con él.
3. Cambiar **Carriles propuestos**, **Ancho de carril (m)** y las veredas de cada salida que se quiera modificar.
4. Pulsar **Aplicar perfiles y realinear bocas**. Los campos propuestos no modifican la calle hasta aplicar.
5. Revisar el resultado y guardar la escena. Deshacer/Rehacer comprende los perfiles, las posiciones, las longitudes, las mallas y las conexiones afectadas.

**Seleccionar calle** permite abrir el inspector de la sección. **Restablecer** descarta el borrador de perfil. El perfil es uniforme en toda esa sección; este flujo no genera una transición gradual de ancho ni un cambio de carriles dentro del tramo.

Si se cambiaron los campos directamente en `RoadSection` y las bocas quedaron desalineadas, usar **Realinear bocas y reconstruir con perfiles actuales**. Esta acción conserva los perfiles que ya tienen las calles y recalcula su encastre; tiene las mismas restricciones y soporte de Deshacer que la aplicación de borradores.

Los radios personalizados y el radio cero también pueden requerir más distancia hasta la boca para conservar las veredas completas. Si una escena anterior ya no coincide con esa distancia, el diagnóstico conserva sus mallas anteriores. Realinear con los perfiles actuales antes de reconstruir; en los casos que el ajuste automático no admite, preparar manualmente los accesos según la boca indicada.

La herramienta calcula las bocas a partir de todos los perfiles y radios del cruce. Si una calle une dos cruces, incluye los dos y sus accesos conectados en el ajuste. Mantiene los centros de los cruces, el rumbo de cada calle y los extremos libres. Ajusta el inicio y la longitud de las secciones necesarias, preservando sus identificadores, materiales, parámetros de superficie y señalización. Las señales conservan su estación relativa al inicio; si este se desplaza, también cambia su posición mundial. Un ajuste que deje señales, sendas o rampas fuera del nuevo tramo se rechaza.

## Alcance del ajuste automático

La primera versión admite T/X ortogonales, horizontalmente rotables, unidos por calles rectas y horizontales con escala unitaria. Puede editar entre 1 y 12 carriles como rango técnico; los ejemplos de dos y cuatro son los casos de referencia. Los anchos no son presets normativos argentinos.

Se rechazan curvas, cruces inclinados, claves verticales, estructuras asociadas a las calles del componente y cadenas `ConnectedFrom` o sus dependencias. También se rechazan bocas no colineales con el rumbo existente, longitudes menores que 1 m, datos no finitos, identidades duplicadas y movimientos internos que queden apuntando a carriles inexistentes. Un diagnóstico explica el motivo y se conserva la geometría anterior.

Esas variantes pueden seguir generándose y reconstruyéndose mediante sus herramientas existentes; este ajuste de perfiles todavía no resuelve sus dependencias automáticamente. Las transiciones de ancho y carriles, y la edición de perfiles en estructuras o trazados verticales, siguen en el plan.

## Actualizar mallas guardadas

Una escena guardada conserva las mallas generadas anteriormente. Después de actualizar el paquete, seleccionar el objeto **RoadNetwork** y pulsar **Rebuild road network** para regenerar calles y cruces en una operación con Deshacer. En piezas independientes, usar **Rebuild section** y **Reconstruir cruce**. No hace falta recrear la escena de ejemplo para actualizar una escena propia.

El cordón ocupa una franja exclusiva de hasta 0,16 m, incluida en el ancho total de vereda. La acera empieza en el borde exterior de esa franja; las entradas de cochera la sustituyen por una rampa. Una vereda de hasta 0,16 m queda consumida por el cordón. Los retornos T/X usan arcos continuos triangulados en lugar de escalones rectangulares. Materiales finales, accesibilidad y rendimiento de producción continúan pendientes de aprobación AAA.
