# VFX por calle

Seleccionar un `RoadSection` y usar **Tools > Trama Roads > VFX > Agregar VFX al tramo seleccionado**. Instalar el paquete visual correspondiente, URP o HDRP; el workspace de desarrollo también puede copiar su shader al consumidor. La acción agrega `RoadVfxController`, un perfil reutilizable y tres materiales. La creación de objetos se puede deshacer; los assets reutilizables permanecen en el proyecto.

En `RoadVfxProfile` se pueden activar simultáneamente **Rain Ripples**, **Vehicle Spray** y **Vehicle Dust**, o desactivar cada efecto por separado. Para configuraciones diferentes por calle, duplicar el perfil y asignarlo a la sección correspondiente. Ajustar vida útil, color, diámetro, velocidad mínima, distancia de visibilidad y presupuesto de partículas. El límite técnico es 8–512; el valor inicial es 128. El controlador no agrega colliders ni modifica Terrain.

Para lluvia, subir **Rainfall** en el controlador y **Wetness / Puddle Coverage** en la sección. Las ondas usan la textura, escala y umbral de charcos del `RoadSurfaceProfile` sin exigir texturas legibles por CPU. Un raycast hacia arriba impide impactos bajo techo; configurar su altura y capas de oclusión. El seguimiento de UV sobre curvas se aproxima al plano tangente de cada onda. La calzada conserva su muestreo completo; no se altera su malla.

Los efectos avanzan automáticamente durante Play. En el editor, **Previsualizar 1 segundo** permite una prueba explícita desde la cámara de SceneView; **Limpiar** vacía la reserva. No se generan efectos desde OnValidate. En URP, habilitar la textura de profundidad de la cámara/pipeline para la transición suave de aerosol y polvo contra las superficies.

El vehículo debe comunicar sus contactos de rueda. `EmitWheelContact(wheelId, station, lateral, velocity)` recibe un identificador estable de rueda, estación y desplazamiento lateral en metros del recorrido vial, y velocidad mundial en m/s. No pasar posición mundial como estación. El controlador rechaza contactos fuera de calzada, velocidades insuficientes y emisiones demasiado frecuentes; la reserva y el registro de ruedas tienen límites.

```csharp
// Tras resolver el contacto físico contra una sección y sus coordenadas viales:
roadVfx.EmitWheelContact(wheelId, stationMeters, lateralMeters, wheelVelocity);
```

El agua depende de humedad; el polvo depende de tierra y se atenúa con humedad. Un mismo contacto puede producir ambos. El controlador todavía no resuelve automáticamente la posición de las ruedas de un vehículo externo.

Las capturas de revisión están en `Reports/Validation/EditorSigns20261008`. Estos efectos tienen validación funcional; siguen pendientes iluminación física de aerosol/polvo, refracción, orden de transparencia, recorrido de vehículos y medición de overdraw/CPU/GPU. El código implementado no constituye una aprobación AAA.
