# Trama Roads Core

Biblioteca de edición de calles para Unity, gratuita y de código abierto bajo MIT. Esta versión es una preview: genera rectas, curvas, cruces T/X, recorridos verticales, puentes y túneles con calzada, veredas y señalización combinable. La aprobación de producción/AAA sigue pendiente.

## Instalar y empezar

[Manual de usuario 0.4.0-preview.1](Documentation~/UserManual.md): instalación, Road Builder y recorrido completo para crear y configurar calles en un proyecto propio. [Veredas por lado](Documentation~/SidewalkMaterials.md).

Entorno de referencia: **Unity 6000.6.7f1**, URP/HDRP **17.6.0**. Instalar `com.tramaroads.core` desde su `package.json`, archivo `.tgz` o URL Git con la ruta del paquete. Para los materiales incluidos, agregar después `com.tramaroads.urp` o `com.tramaroads.hdrp` de la misma versión, según el pipeline del proyecto. [Guía de instalación](Documentation~/Installation.md).

Usar **Tools > Trama Roads > Create Starter Roads** para agregar dos tramos a la escena activa. No reemplaza la escena, cambia el pipeline ni configura cámaras o luces. Si no se instala el visual opcional, se crean materiales Lit básicos del pipeline presente; los charcos localizados requieren el shader visual correspondiente. Las carpetas de materiales nuevos pertenecen al proyecto consumidor. Los materiales creados se conservan después de deshacer la creación de los objetos, igual que los kits reutilizables.

La extensión actual incorpora grafo vial, perfil vertical Hermite, cruces T/X y estructuras con excavación reversible. Seleccionar una calle y pulsar **Agregar desde inicio/final**, o su punto en SceneView, para elegir recta, curva, cruce, puente o túnel. Consultar [README.NetworkStructures.md](README.NetworkStructures.md) para construir la muestra y editar redes/estructuras.

Cada sección también admite varias entradas de cochera por lado, con rebaje de cordón y rampa de vereda sobre el recorrido 3D. Sus intervalos se validan antes de reemplazar la geometría. Consultar [README.Driveways.md](README.Driveways.md); estas rampas siguen siendo un prototipo y no certifican accesibilidad normativa.

El núcleo Runtime y sus assemblies no dependen de URP ni de HDRP. Los menús históricos de **Create Visual Demo**, captura y validación del barrio corresponden a los consumidores de desarrollo; la creación de demos se deshabilita cuando el paquete está instalado fuera de ese workspace. Los resultados de diagnóstico se mantienen dentro del consumidor si no se identifica el workspace local.

Los Inspectores actualizan los cambios automáticamente tras una pausa breve, con Undo/Redo. Humedad/tierra/charcos actualizan la superficie sin reemplazar mallas. Los botones **Rebuild section** y **Rebuild road network** siguen disponibles. Las estructuras con Terrain modificado requieren Build/Update explícito. Para conectar secciones existentes, seleccionar dos, dejar activa la sección posterior y usar **Tools > Trama Roads > Connect Active Road Start To Other Selected Road End**. Los tramos creados desde un conector reciben `RoadColliderSettings` y colliders; el menú incluye elevación, depresión, túneles y final cerrado. [Guía de edición](Documentation~/Editing.md), [carriles distintos por salida](README.JunctionProfiles.md).

Cada límite de velocidad permite cartel circular y pintura circular por carril, simultáneamente. **Tools > Trama Roads > VFX > Add VFX to Selected Section** agrega ondas de lluvia, aerosol de rueda y polvo con activación independiente, reserva limitada y suspensión por distancia. Los vehículos comunican contactos mediante `EmitWheelContact`; URP requiere profundidad para bordes suaves. [API y límites](Documentation~/API.md). La refracción/iluminación final de VFX y el presupuesto en hardware siguen pendientes.

Desde el ciclo 2026-10-08, la entrega final solo admite recursos visuales aprobados y con hashes registrados. Los materiales anteriores son históricos/de desarrollo y no se han reclasificado como AAA. La exportación final se bloquea mientras el catálogo aprobado esté vacío; las previews de desarrollo son explícitas. Las fuentes PBR nuevas se revisan fuera del paquete antes de sustituir referencias de escenas existentes.

El paquete se distribuye bajo licencia MIT, incluida en `LICENSE.md`. [Procedencia de recursos y dependencias](<Third Party Notices.md>), [cambios](CHANGELOG.md). Los recursos externos que se agreguen en el futuro deberán registrar por separado su procedencia y licencia compatible. Las dependencias oficiales de Unity conservan sus propias licencias.
