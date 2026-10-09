# VFX por calle

Seleccionar un `RoadSection` y usar **Tools > Trama Roads > VFX > Agregar VFX al tramo seleccionado**. Instalar el paquete visual correspondiente, URP o HDRP; el workspace de desarrollo también puede copiar su shader al consumidor. La acción agrega `RoadVfxController`, un perfil reutilizable y tres materiales. La creación de objetos se puede deshacer; los assets reutilizables permanecen en el proyecto.

En `RoadVfxProfile` se pueden activar simultáneamente **Rain Ripples**, **Vehicle Spray** y **Vehicle Dust**, o desactivar cada efecto por separado. Para configuraciones diferentes por calle, duplicar el perfil y asignarlo a la sección correspondiente. Ajustar vida útil, color, diámetro, velocidad mínima, distancia de visibilidad y presupuesto de partículas. El límite técnico es 8–512; el valor inicial es 128. El controlador no agrega colliders ni modifica Terrain.

Para lluvia, subir **Rainfall** en el controlador y **Wetness / Puddle Coverage** en la sección. Las ondas usan la textura, escala y umbral de charcos del `RoadSurfaceProfile` sin exigir texturas legibles por CPU. Un raycast hacia arriba impide impactos bajo techo; configurar su altura y capas de oclusión. El seguimiento de UV sobre curvas se aproxima al plano tangente de cada onda. La calzada conserva su muestreo completo; no se altera su malla.

Los efectos avanzan automáticamente durante Play. En el editor, **Previsualizar 1 segundo** permite una prueba explícita desde la cámara de SceneView; **Limpiar** vacía la reserva. No se generan efectos desde OnValidate. En URP, habilitar la textura de profundidad de la cámara/pipeline para la transición suave de aerosol y polvo contra las superficies.

## Ajustar densidad de lluvia

En el inspector de `RoadVfxController`, **Densidad de ondas de lluvia** permite editar impactos por segundo, duración y máximo de partículas del perfil asignado. Es un perfil compartido: duplicarlo y reasignarlo si la configuración debe afectar solo a una calle. El contador se actualiza continuamente durante Play; el botón de previsualización en edición deja una muestra estática al terminar.

La cantidad emitida se calcula para todo el tramo, no por metro cuadrado:

```text
impactos efectivos/s = impactos/s × Rainfall × Wetness × Puddle Coverage
ondas simultáneas estimadas = impactos efectivos/s × duración en segundos
```

Con el valor inicial de 12 impactos/s, Rainfall/Wetness/Puddle Coverage en 0,5 y duración 0,8 s, la estimación es solo 1,2 ondas simultáneas. No es un límite de una partícula. Para una prueba más densa:

| Componente | Ajuste | Valor de prueba |
| --- | --- | --- |
| RoadVfxController | Rainfall | 1 |
| Perfil VFX, accesible desde el controlador | Impactos por segundo (tramo) | 200 |
| Perfil VFX | Duración de cada onda (s) | 0,8 |
| Perfil VFX | Máximo de partículas | 128 |
| RoadSection | Wetness | 0,8 |
| RoadSection | Puddle Coverage | 0,6 |

La estimación es 76,8 ondas simultáneas. Techos, distancia y falta de cámara detienen/reducen emisión; salpicaduras y polvo comparten la reserva. La máscara de charcos recorta el dibujo, por lo que una onda activa no garantiza píxeles visibles. Una cobertura o humedad de cero anula las ondas. Las secciones largas reparten los impactos sobre mayor superficie, por lo que una misma tasa se ve menos densa.

El máximo es un límite, no una tasa: aumentarlo por sí solo no produce más lluvia. El inspector muestra impactos efectivos/s y la estimación antes de oclusión, además de contadores separados de ondas y partículas totales. Este efecto representa ondas al impactar en charcos; las gotas atmosféricas que caen aún no están implementadas.

El vehículo debe comunicar sus contactos de rueda. `EmitWheelContact(wheelId, station, lateral, velocity)` recibe un identificador estable de rueda, estación y desplazamiento lateral en metros del recorrido vial, y velocidad mundial en m/s. No pasar posición mundial como estación. El controlador rechaza contactos fuera de calzada, velocidades insuficientes y emisiones demasiado frecuentes; la reserva y el registro de ruedas tienen límites.

```csharp
// Tras resolver el contacto físico contra una sección y sus coordenadas viales:
roadVfx.EmitWheelContact(wheelId, stationMeters, lateralMeters, wheelVelocity);
```

El agua depende de humedad; el polvo depende de tierra y se atenúa con humedad. Un mismo contacto puede producir ambos. El controlador todavía no resuelve automáticamente la posición de las ruedas de un vehículo externo.

Las capturas de revisión están en `Reports/Validation/EditorSigns20261008`. Estos efectos tienen validación funcional; siguen pendientes iluminación física de aerosol/polvo, refracción, orden de transparencia, recorrido de vehículos y medición de overdraw/CPU/GPU. El código implementado no constituye una aprobación AAA.
