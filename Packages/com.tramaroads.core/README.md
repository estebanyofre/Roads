# Trama Roads Core

Prototipo inicial de la librería descrita en `TRAMA_ROADS_DISENO.md`. El código genera rectas y curvas circulares conectables, con calzada, veredas y señalización combinable. Los controles y materiales son provisionales hasta completar las fases visuales del plan.

La extensión actual incorpora grafo vial, perfil vertical Hermite, cruces T/X y estructuras con excavación reversible. Seleccionar una calle y pulsar **Agregar desde inicio/final**, o su punto en SceneView, para elegir recta, curva, cruce, puente o túnel. Consultar [README.NetworkStructures.md](README.NetworkStructures.md) para construir la muestra y editar redes/estructuras.

Cada sección también admite varias entradas de cochera por lado, con rebaje de cordón y rampa de vereda sobre el recorrido 3D. Sus intervalos se validan antes de reemplazar la geometría. Consultar [README.Driveways.md](README.Driveways.md); estas rampas siguen siendo un prototipo y no certifican accesibilidad normativa.

El núcleo Runtime y sus assemblies no dependen de URP ni de HDRP. Las herramientas de **Create Visual Demo**, captura y validación incluidas en el Editor preparan la demo URP del proyecto de ejemplo; no configuran un proyecto HDRP. En ese proyecto de ejemplo, seleccionar un `RoadSection` y usar **Rebuild** tras modificar sus parámetros. Para conectar secciones, seleccionar dos, dejar activa la sección posterior y usar **Tools > Trama Roads > Connect Active Road Start To Other Selected Road End**. `RoadColliderSettings` controla colliders de calzada, veredas y cordones y se actualiza con cada rebuild.

El paquete se distribuye bajo licencia MIT, incluida en `LICENSE.md`. Los recursos externos que se agreguen en el futuro deberán registrar por separado su procedencia y licencia compatible.
