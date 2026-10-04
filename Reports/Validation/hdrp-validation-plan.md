# Plan de validación del consumidor HDRP

**Base auditada:** Unity 6000.6.3f1, paquete core `0.1.0`, URP 17.6.0.  
**Estado:** plan histórico anterior a la implementación, conservado como referencia. Las descripciones de scaffold y comandos futuros de abajo corresponden a esa revisión, no al estado actual.

**Actualización 2026-10-03:** consumidor, adaptador y shader HDRP propio implementados. Verify, comparación localizada de charcos y Network PASS; exposición calibrada, 20 capturas HDRP y creación desde conector validados. Core declara Physics, Terrain, TerrainPhysics, JSONSerialize e ImageConversion; los scripts admiten `-ProjectPath`, Network y NetworkBuild y resuelven la versión del proyecto. La suite compartida ejecutada en URP tiene 112/112 PASS; los consumidores tienen validadores separados. Builds y render standalone PASS en 6000.6.4f1, con CPU de envío medida y GPU/draw calls no disponibles. La importación desde Library vacía pasó en el ciclo anterior; este ciclo reutilizó los consumidores. Usar los comandos reales del [README principal](../../README.md) y el [informe de superficies](surfaces-driveways-cycle.md), no los nombres futuros de las secciones históricas de este archivo.

## Estado actual y límites

- Hay dos proyectos consumidores. `Unity/TramaRoadsURP` usa el paquete local `file:../../../Packages/com.tramaroads.core`, fija URP 17.6.0 y declara el paquete como testeable. El scaffold recién creado `Unity/TramaRoadsHDRP` conserva esa ruta local, fija HDRP 17.6.0 y declara el paquete como testeable. Ambos apuntan a Unity 6000.6.3f1; el core declara compatibilidad desde 6000.0 y sólo depende de Physics.
- `Tools/Invoke-Unity.ps1` apunta al Editor instalado en `C:\Program Files\Unity\Hub\Editor\6000.6.3f1\Editor\Unity.exe`, pero fija el proyecto URP. Sus acciones existentes son `Verify`, `Capture`, `CreateDemo`, `DayNight`, `Tests` y `Performance`; aún no acepta una ruta de proyecto.
- `Verify` regenera `VisualDemo.unity`, ejecuta `PrototypeValidation`, captura una imagen y sobrescribe `Reports/Validation/prototype-validation.md`. `Capture` produce `Reports/VisualQA/visual-demo-urp.png`; `DayNight` produce las capturas URP de día, noche y primer plano de charcos.
- `PrototypeValidation` ya comprueba geometría básica, conectores, estados, perfil compartido y colliders, pero exige explícitamente el shader `Trama Roads/URP/Road Surface` y rutas de texturas URP. No sirve sin adaptar para validar HDRP.
- `RoadSurfaceProfileEditModeTests` verifica valores del perfil y `MaterialPropertyBlock`, pero dos pruebas requieren `Universal Render Pipeline/Lit` y `Trama Roads/URP/Road Surface`. La suite existente no demuestra que HDRP consuma los alias o los parámetros de charcos.
- `Tools/generate_pbr_test_maps.py` crea mapas deterministas y por defecto escribe dentro del consumidor URP. Acepta `--asset-dir` para apuntar a una carpeta de texturas del consumidor HDRP.
- El scaffold HDRP ya tiene `ProjectSettings`, manifiesto/lock y recursos globales HDRP. En la revisión aún no había escena demo, materiales Trama Roads, validador, pruebas ni capturas HDRP. Tampoco hay un template HDRP extraído en `Tools`.

## Gates de aceptación

### 1. Importación limpia y resolución del paquete local

Ejecutar desde un checkout fresco del cambio, sin `Library` preexistente. Mantener la misma profundidad de carpetas (`Unity/TramaRoadsHDRP`) hace que `file:../../../Packages/com.tramaroads.core` siga apuntando al paquete del repositorio. El manifiesto HDRP debe fijar `com.unity.render-pipelines.high-definition` en 17.6.0 para coincidir con Unity 6000.6.3f1 y el URP de referencia.

**Aprobar si:** el Editor resuelve todos los paquetes, importa `com.tramaroads.core@0.1.0`, compila Runtime, Editor y pruebas sin errores C#, y no registra errores de importación/compilación de shaders. Guardar el log de importación y el `Packages/packages-lock.json` resuelto.

### 2. Escena lógica equivalente

La escena HDRP debe generarse con el mismo `RoadSection` y las mismas entradas lógicas que `VisualDemoBuilder`; sólo cambian el pipeline asset, los materiales y la captura. No llamar directamente al builder URP, que configura sus propios shaders y materiales.

Registrar un fingerprint JSON por sección en ambos consumidores y comparar campos y geometría dentro de tolerancia:

| Dato esperado | Valor de la demo URP de referencia |
| --- | --- |
| Tramos conectados | 3; recta de 24 m, curva circular de radio 18 m y ángulo 55°, salida recta de 18 m |
| Perfil vial | 2 carriles de 3 m, veredas de 2 m a cada lado, en los tres tramos |
| Elementos | Dos sendas a 7 m y 18 m; señal de 40 km/h a 13 m; una curva |
| Estados | Curva: humedad 0.78, tierra 0.08, charcos 0.72; salida: tierra 0.55 |
| Conectores | Cadena persistente en orden; distancia entre extremos < 0.001 m y producto punto de direcciones < -0.999 |
| Recursos generados | Mallas presentes; 15 colliders de superficie en total; un perfil de asfalto compartido por los tres tramos |

Comparar también cantidad de vértices, índices y bounds de las mallas generadas por el core, con tolerancia de 0.002 m donde corresponda. Materiales y shaders no forman parte del fingerprint geométrico. Reabrir la escena guardada y volver a ejecutar el validador para detectar datos que sólo existan en memoria.

**Aprobar si:** los dos fingerprints coinciden en topología y parámetros, la geometría queda dentro de tolerancia y la escena reabierta conserva conexiones, mallas, colliders y estados.

### 3. Contrato de `RoadSurfaceProfile` en HDRP

Crear una prueba de integración HDRP con `HDRP/Lit` y con el shader HDRP de Trama Roads que consuma charcos. Comprobar los valores serializados y el resultado tanto del cálculo como del renderer:

- Mapas y tiling: `baseColorMap`, `normalMap`, `maskMap`, `puddleMask` y `tileSizeMeters`; los mapas técnicos deben importar en espacio lineal, el normal como `NormalMap`, y el albedo en sRGB.
- Respuesta seca, húmeda y sucia: colores, suavidad y fuerza normal; verificar mezcla húmedo+tierra y el clamp de NaN/Infinity y valores fuera de rango. `TryValidate` debe rechazar tamaños físicos no válidos y respuestas fuera de rango.
- Parámetros de agua: suavidad, oscurecimiento, borde, tinte e intensidad de reflejo. Confirmar que el shader HDRP de la demo declara y usa las propiedades `_TramaPuddle*`; `HDRP/Lit` por sí solo no demuestra el efecto de charco.
- Aplicación: revisar alias HDRP (`_BaseColorMap`, `_NormalMap`, `_MaskMap`, `_BaseColor`, `_Smoothness`, `_NormalScale`) mediante `MaterialPropertyBlock`; UV scale esperado para el perfil 3 × 3 m con densidad UV 1/3; `MergeWithExisting` conserva una propiedad ajena y `ReplaceExisting` aplica el perfil. La humedad cero debe hacer que `_TramaPuddleCoverage` sea cero aunque el tramo tenga cobertura.
- Propiedad y estabilidad: el material compartido no cambia, el renderer conserva el mismo `sharedMaterial` y regenerar varios tramos no crea una instancia de material por tramo.

El adaptador HDRP debe configurar las opciones estáticas del material que HDRP requiera para consumir Base Color, Normal y Mask Map. Que `Material.HasProperty` dé `true` no basta para aprobar un canal. Comparar el alfa de suavidad y los canales de la máscara en el material HDRP; el canal B tiene semántica de detalle en HDRP y no se debe conectar como charco.

Separar las pruebas comunes del perfil de las que requieren shaders URP. La suite URP actual sigue siendo el baseline del core; la suite HDRP debe tener un assembly propio para poder ejecutarse en el consumidor HDRP sin depender de shaders URP ausentes.

### 4. Shaders válidos y ausencia de rosa

El validador debe confirmar que el proyecto tiene asignado un `HDRenderPipelineAsset`, que cada `MeshRenderer` de la escena tiene materiales y shaders no nulos, que cada shader usado está soportado y que los slots/keywords de HDRP necesarios están activos. Fallar ante mensajes de compilación de shader o material de error en el log.

Capturar la escena después de compilar shaders sincrónicamente y revisar la imagen: ninguna calzada, vereda, marca o señal debe aparecer rosa/magenta por shader ausente. El chequeo de metadatos y el log detectan errores de carga; la inspección de la captura confirma el resultado renderizado.

### 5. Capturas equivalentes y evidencia

Producir en URP y HDRP imágenes de 1280 × 720 con cámara en (24, 21, -10), apuntando a (5, 0, 27), FOV 50°. Capturar día, noche controlada y primer plano de charcos. En HDRP fijar explícitamente Exposure, Volume, tone mapping, intensidad/rotación de luz, cielo/reflexiones, resolución y opciones temporales para que la evidencia se pueda repetir. Desactivar resolución dinámica y usar el mismo encuadre; no exigir igualdad exacta de píxeles entre pipelines.

Guardar las salidas en `Reports/VisualQA/visual-demo-hdrp-day.png`, `visual-demo-hdrp-night.png` y `visual-demo-hdrp-puddles.png`. Registrar en un manifiesto la versión de Unity/HDRP, resolución, escena, método de captura y hash SHA-256 de cada PNG. Aprobar sólo si se distinguen estados seco, húmedo+tierra y charcos, se leen las marcas/señales y no hay superficies magenta, negras por mapas inválidos ni cortes en conectores.

## Comandos PowerShell en este entorno

El Editor indicado existe en esta máquina y coincide con `ProjectVersion.txt`. `Unity/TramaRoadsHDRP` y los entrypoints de validación HDRP todavía deben crearse; las llamadas marcadas como futuras sólo quedan ejecutables al añadir esos métodos y el assembly HDRP.

```powershell
$unityExe = 'C:\Program Files\Unity\Hub\Editor\6000.6.3f1\Editor\Unity.exe'
$repoRoot = 'D:\PROYECTOS\Games\Roads'
$hdrpProject = Join-Path $repoRoot 'Unity\TramaRoadsHDRP'
$validationDir = Join-Path $repoRoot 'Reports\Validation'
$logFile = Join-Path $validationDir 'hdrp-import.log'

# Importación fría: ejecutar sobre un checkout fresco, con Unity cerrado.
& $unityExe -batchmode -projectPath $hdrpProject -quit -logFile $logFile
if ($LASTEXITCODE -ne 0) { throw "Falló la importación HDRP; revisar $logFile" }

# Suite de integración HDRP (assembly futuro: TramaRoads.HDRPValidationTests).
$testResults = Join-Path $validationDir 'hdrp-editmode-results.xml'
$logFile = Join-Path $validationDir 'hdrp-tests.log'
& $unityExe -batchmode -force-d3d11 -projectPath $hdrpProject `
    -runTests -testPlatform EditMode -assemblyNames TramaRoads.HDRPValidationTests `
    -testResults $testResults -logFile $logFile
if ($LASTEXITCODE -ne 0) { throw "Fallaron las pruebas HDRP; revisar $logFile y $testResults" }

# Validador de escena futuro: debe escribir fingerprint y fallar con excepción si un gate falla.
$logFile = Join-Path $validationDir 'hdrp-scene-validation.log'
& $unityExe -batchmode -force-d3d11 -projectPath $hdrpProject `
    -executeMethod TramaRoads.Editor.HDRPValidation.Run -quit -logFile $logFile
if ($LASTEXITCODE -ne 0) { throw "Falló el validador HDRP; revisar $logFile" }

# Captura futura: no agregar -nographics, ya que el método renderiza la escena.
$logFile = Join-Path $validationDir 'hdrp-capture.log'
& $unityExe -batchmode -force-d3d11 -projectPath $hdrpProject `
    -executeMethod TramaRoads.Editor.HDRPVisualCapture.CaptureDayNight -quit -logFile $logFile
if ($LASTEXITCODE -ne 0) { throw "Falló la captura HDRP; revisar $logFile" }
```

El comando actual para preservar el baseline de EditMode es `& .\Tools\Invoke-Unity.ps1 -Action Tests`; usa el proyecto URP fijado por el wrapper y escribe `Reports/Validation/editmode-results.xml`. El wrapper no acepta `-ProjectPath`, así que no es todavía una forma de dirigir la validación al consumidor HDRP. Para generar mapas en una copia HDRP, una vez copiados los PNG fuente y creada la carpeta de destino:

```powershell
python .\Tools\generate_pbr_test_maps.py --asset-dir (Join-Path $hdrpProject 'Assets\TramaRoads\Textures\Generated')
```

## Evidencia mínima de cierre

Entregar logs de importación, pruebas, validador y captura; `hdrp-editmode-results.xml`; fingerprints URP/HDRP y su comparación; manifiesto de capturas; las tres imágenes HDRP y una revisión visual lado a lado con las capturas URP. Un gate sólo pasa si el log y los artefactos corresponden al mismo commit, versión de Unity y estado del paquete local.
