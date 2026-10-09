# Densidad y contador de lluvia

**Fecha:** 2026-10-09. **Base:** ad3ce95. **Resultado:** 191/191 EditMode en URP y HDRP CleanAcceptance, cero fallos/omisiones. Unity 6000.6.4f1; shaders y geometría sin cambios en este ajuste.

El perfil del consumidor principal guardaba 12 impactos/s y duración 0,8 s. La tasa del tramo se multiplica por Rainfall, Wetness y Puddle Coverage: a 0,5 cada uno resultan 1,5 impactos/s y aproximadamente 1,2 ondas simultáneas. Esto explica una configuración dispersa; no determina los valores no guardados que el usuario haya ajustado durante Play. El contador del inspector tampoco solicitaba repintado continuo durante Play.

Se conserva la tasa serializada y sus valores iniciales. El inspector del controlador ahora edita los controles de densidad del perfil con SerializedObject/Undo, advierte que el perfil es compartido y muestra tasa efectiva, estimación y ondas activas separadas del total. Solicita repintado continuo durante Play. La tasa potencial es común a emisión y diagnóstico y evita datos no finitos; no requiere lectura CPU de máscara ni reconstrucción de calzada.

Dos regresiones nuevas comprueban:

- Una simulación de 3 segundos a 60 pasos/s con los ajustes dispersos mantiene 1–2 ondas; al subir a 200 impactos/s, Rainfall 1, Wetness 0,8 y Puddle Coverage 0,6, la estimación es 76,8 y la simulación mantiene entre 73 y 78 ondas, dentro del presupuesto de 128.
- Estimación limitada al presupuesto compartido, lluvia desactivada y valores de humedad no finitos sin emisión.

XML: `urp-test-results.xml` y `hdrp-test-results.xml`. `regression.json` compara las 189 pruebas anteriores, todas conservadas y aprobadas. Las capturas/build/mediciones del ciclo previo permanecen como evidencia histórica; no se repitieron porque el shader y la geometría no cambiaron.

La estimación precede a techos, cámara, distancia y saturación por otros efectos. La máscara recorta dibujo en GPU: ondas activas no equivalen a ondas visibles. Se trata de impactos/ondas en charcos; gotas atmosféricas pendientes. Los valores de 200 impactos/s son una prueba de densidad, no un preset certificado ni aceptación de rendimiento/AAA. No se editaron ni incluyeron en este commit los assets o escenas del consumidor principal.
