# Trama Roads

Librería de calles para Unity, en desarrollo. Perfil inicial argentino, distribución gratuita, código abierto y uso comercial bajo licencia MIT.

## Continuar el desarrollo

1. Leer [PLAN_IMPLEMENTACION.md](PLAN_IMPLEMENTACION.md): fases, checklist, verificaciones y próximo paso.
2. Consultar [TRAMA_ROADS_DISENO.md](TRAMA_ROADS_DISENO.md) para requisitos y arquitectura objetivo.
3. Actualizar el plan al cerrar cada sesión. Una tarea se marca terminada cuando tiene evidencia de verificación.

## Abrir el prototipo

- Agregar `Unity/TramaRoadsURP` a Unity Hub y abrirlo con **6000.6.4f1**, versión indicada actualmente por ambos consumidores.
- Abrir `Assets/TramaRoads/Scenes/VisualDemo.unity`.
- Seleccionar una sección debajo de `Trama Roads Demo`, cambiar sus campos y pulsar **Rebuild section**.
- Para generar nuevamente el ejemplo: **Tools > Trama Roads > Create Visual Demo**. Esta acción reemplaza el archivo de escena de ejemplo; guardar las escenas propias con otro nombre.
- La captura se genera desde **Tools > Trama Roads > Capture Visual Demo**.

El paquete fuente está en `Packages/com.tramaroads.core`; ambos proyectos lo consumen por referencia local. URP y HDRP están fijados en 17.6.0. `Unity/TramaRoadsHDRP` contiene el segundo consumidor. Las carpetas Validation, CleanAcceptance y UPM son consumidores de pruebas; para trabajar usar URP o HDRP principales.

La extensión de redes agrega perfiles verticales, T/X, kits de puente y túnel, y Terrain reversible. Usar **Tools > Trama Roads > Create Network and Structures Demo** para generar `Assets/TramaRoadsNetwork/Scenes/NetworkDemo.unity`. Guía de uso y límites en [README.NetworkStructures.md](Packages/com.tramaroads.core/README.NetworkStructures.md); checklist en [CICLO_REDES_ESTRUCTURAS.md](CICLO_REDES_ESTRUCTURAS.md). El arte continúa siendo de prototipo.

Para continuar una calle, seleccionarla y pulsar **Agregar desde inicio/final** en el inspector, o su punto de conexión en la escena. El menú permite elegir recta, curva, T/X, puente o túnel. Las conexiones ocupadas se deshabilitan; la creación tiene Undo/Redo. Los túneles se crean sin excavación: activarla y ejecutar Build/Update explícitamente cuando el perfil esté preparado.

Para configurar carriles distintos en un T/X, seleccionar **RoadJunction**, cambiar **Carriles propuestos** en cada salida y pulsar **Aplicar perfiles y realinear bocas**. Guía y alcance del ajuste: [perfiles de acceso](Packages/com.tramaroads.core/README.JunctionProfiles.md). Para actualizar mallas de una escena propia después de cambiar el paquete, usar **RoadNetwork > Rebuild road network**; no es necesario recrear la demo.

Cada sección admite varias entradas de cochera por lado, editables en la lista **Driveways**, con rebaje de cordón y rampa de vereda. Guía: [README.Driveways.md](Packages/com.tramaroads.core/README.Driveways.md). Ambos consumidores incorporan charcos localizados y muestran seco/húmedo/tierra con controles combinables. El ciclo actual tiene 135 pruebas aprobadas y 52 capturas de barrio, con cordones separados y esquinas redondeadas; ver [registro del ciclo](CICLO_CORDONES_CRUCES.md). El arte y la accesibilidad siguen siendo de prototipo.

## Instalar la biblioteca en otro juego

La preview **0.1.1-preview.1** se distribuye como Core y dos paquetes visuales opcionales, URP/HDRP. Generar los `.tgz` con `Tools/Export-UpmPackages.ps1` e instalar primero Core y luego el visual del pipeline desde Package Manager. El menú **Tools > Trama Roads > Create Starter Roads** agrega dos tramos a la escena activa. [Guía de distribución](GUIA_DISTRIBUCION_UNITY.md), [instalación](Packages/com.tramaroads.core/Documentation~/Installation.md) y [checklist de aceptación](CICLO_DISTRIBUCION_UPM.md).

La instalación por tarball pasó aceptación en URP/HDRP, tanto con visuales como con Core solo: creación, Undo/Redo, red, colliders y render. **135/135 pruebas** aprobadas desde el paquete final. [Evidencia, hashes y límites](Reports/Validation/upm-distribution-cycle.md). Verificar archivos con `python Tools/Verify-UpmRelease.py --date AAAA-MM-DD`; repetir la aceptación con `Tools/Invoke-UpmAcceptance.ps1 -Pipeline urp -Mode Smoke` o `hdrp`.

Los visuales nuevos conservan GUID de los materiales originales: instalarlos en un proyecto nuevo, o migrar explícitamente las copias antiguas antes de agregarlos a los consumidores principales. No se ha publicado un remoto, release ni producto en el Asset Store.

## Control de versiones

El repositorio Git local usa la rama `main`. Se versionan el paquete compartido, los consumidores principales URP/HDRP (`Assets`, `Packages` y `ProjectSettings`), los archivos `.meta`, las fuentes Blender/texturas, las herramientas y la evidencia de `Reports`.

`.gitignore` excluye cachés de Unity, builds, configuración personal, backups de Blender y copias locales de validación. `.gitattributes` normaliza los archivos de texto y conserva los recursos binarios. Las dependencias de Unity quedan fijadas en `manifest.json` y `packages-lock.json`; no se guarda `Library`.

La conexión a un remoto se registra cuando se define su URL. No se publicó el proyecto durante la preparación del repositorio local. Las copias CleanAcceptance se recrean a partir de los dos consumidores principales para repetir una importación limpia.

## Verificación por CLI

Desde PowerShell, en la raíz:

```powershell
.\Tools\Invoke-Unity.ps1 -Action Verify
```

El comando regenera el ejemplo, comprueba medidas y señales y produce `Reports/Validation/prototype-validation.md` y `Reports/VisualQA/visual-demo-urp.png`. Requiere Unity cerrado para este proyecto y acceso normal a su servicio de licencias. No crea un build del juego.

Para capturar la escena existente sin regenerarla, usar `-Action Capture`.

Para ejecutar las pruebas EditMode y escribir `Reports/Validation/editmode-results.xml`, usar `-Action Tests`. Para medir complejidad estática de la demo y escribir `performance-baseline.md`, usar `-Action Performance`.

`-Action Network` reconstruye, valida y captura el barrio nuevo de día/noche. `-Action NetworkCapture` captura la escena de red guardada sin reconstruirla. `-Action NetworkBuild` compila su ejecutable Windows64. Para HDRP usar `Tools/Invoke-Unity-HDRP.ps1`. Ambos scripts admiten `-ProjectPath` para consumidores de validación separados y resuelven el editor instalado que coincida con `ProjectVersion.txt`. Si esa versión falta, requieren `-EditorPath`; no eligen otra silenciosamente. No abrir dos editores sobre el mismo proyecto.

Después de compilar, `Tools/Invoke-NetworkBenchmark.ps1 -Pipeline urp` (o `hdrp`) ejecuta una muestra de 240 frames a 1280 × 720, tras 90 de preparación. Guarda el hardware y la disponibilidad real de contadores en `Reports/Validation/network-runtime-*.json`. Si la ventana oculta no registra renderizado, repite con solicitudes SRP a un RenderTexture y exige callbacks de cámara, píxeles no uniformes, contribución visible de calles y una captura PNG reciente. En ese modo solo informa el costo CPU de `SubmitRenderRequest`; los tiempos del bucle del player no se interpretan como costo GPU ni FPS de la escena. GPU y draw calls ausentes figuran como no disponibles. Las medidas corresponden a una vista elevada fija de un prototipo, sin presupuesto AAA ni hardware de destino aprobado.
