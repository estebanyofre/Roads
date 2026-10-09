# Materiales de vereda por lado

`RoadSection.sidewalkMaterial` sigue siendo el material compartido para ambos lados. Los campos opcionales `leftSidewalkMaterial` y `rightSidewalkMaterial` permiten reemplazarlo por separado; si un campo queda vacío, ese lado usa `sidewalkMaterial`. Así, las escenas existentes conservan su aspecto sin cambios.

Los materiales elegidos se aplican a las veredas y a las rampas de cocheras del mismo lado. Los finales de calle también usan el material de su vereda correspondiente. La reconstrucción conserva la generación de colliders; el material visual no cambia el material físico configurado en `RoadColliderSettings`.

Al crear un tramo desde una conexión libre, se copian los dos overrides. El lado se define mirando en la dirección de estación creciente, por lo que el giro de una conexión creada desde el inicio no intercambia los materiales físicos.

`RoadJunction` conserva un único material compartido para las veredas del cruce y sus radios de esquina. Al crear un cruce desde un tramo con overrides por lado, el cruce mantiene su material común existente; los materiales laterales independientes se aplican a los tramos conectados.
