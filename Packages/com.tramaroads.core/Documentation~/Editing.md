# Uso del editor

Seleccionar un `RoadSection` y usar **Agregar desde inicio/final**. El menú incluye recta, curvas, T/X, elevación, depresión, puentes, túneles y final cerrado. Los tramos nuevos reciben colliders. Los presets de rampa son editables en `Vertical profile`.

**Actualizar automáticamente** agrupa la edición de parámetros durante aproximadamente 0,2 s. Radio/ángulo/dimensiones reconstruyen las mallas; humedad, tierra y charcos actualizan materiales. Las escenas cargadas se observan sin reconstrucción inicial. Prefabs aislados y geometría durante Play requieren otra operación. Con excavación activa o respaldo de Terrain, usar Build/Update explícito.

En **Speed limits**, cada entrada admite cartel y pintura simultáneos. El carril 0 es el de la izquierda al mirar hacia el final. El carril derecho de un tramo de dos carriles es el índice 1; elegir la dirección de lectura adecuada. Mantener el círculo dentro del carril y lejos de sendas y líneas centrales.

Para VFX, seleccionar el tramo y usar **Tools > Trama Roads > VFX > Agregar VFX al tramo seleccionado**. Se requiere el shader del paquete visual del pipeline activo; el workspace de desarrollo puede copiar su shader a recursos del consumidor. La operación crea o reutiliza un perfil en `Assets/TramaRoadsUser/VFX`. No sobrescribe los materiales existentes del usuario.

Configurar `Rainfall`, `Wetness` y `Puddle coverage` para ondas; configurar tierra y contactos de rueda para polvo/aerosol. Fuera de Play, **Previsualizar lluvia durante 1 segundo** usa la cámara de Scene; limpiar la previsualización al terminar. Las mallas de efectos son temporales y no se guardan en la escena. Los shaders de aerosol/polvo usan profundidad suave: habilitar la textura de profundidad del pipeline/cámara. Los techos con collider pueden impedir impactos de lluvia mediante `Check rain occlusion` y su máscara de capas.

La política de entrega visual exige materiales y texturas revisados. Las fuentes de desarrollo, colores técnicos y capturas de prueba no se presentan como arte final AAA. La exportación final del workspace valida sus registros; los paquetes de desarrollo requieren `-DevelopmentPreview` explícito.
