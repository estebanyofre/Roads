# Trama Roads — edición automática, conexiones y señalización

**Inicio:** 2026-10-08. **Estado:** funcionalmente validado en URP/HDRP; arte y rendimiento de producción continúan abiertos. No confundir esta aceptación con calidad AAA.

- [x] Registrar el procedimiento de publicación en `PUBLICAR_ASSET_STORE.md`.
- [x] Revisar el plan original y registrar sus pendientes en `PENDIENTES_PLAN_ORIGINAL.md`.
- [x] Agregar configuración y colliders al crear desde conexiones, incluidas ramas de T/X y estructuras.
- [x] Exponer elevaciones, depresiones/pasos inferiores y túneles claramente en el menú.
- [x] Señales de velocidad circulares con borde rojo, fondo blanco y números negros.
- [x] Marcas de velocidad pintadas en calzada, combinables con cartel vertical.
- [x] Actualización automática diferida de geometría y superficies, con Undo/Redo y diagnóstico de valores inválidos.
- [x] Final de calle cerrado como componente independiente, con colliders y rechazo de puertos ocupados.
- [x] Validar suite previa y regresiones nuevas en consumidor separado; capturas URP/HDRP.
- [x] Actualizar las guías, el plan y la evidencia: `Reports/Validation/editor-signs-vfx-cycle.md`.

## Datos que deben preservarse

Base Git al retomar: `70055bc` (cambios del usuario posteriores al cierre UPM). El usuario tiene abierto el consumidor URP principal. Al iniciar hay modificaciones propias de `NetworkDemo.unity`, `URPProjectSettings.asset` y recursos nuevos de `TramaRoadsUser/StarterMaterials`. No reconstruir, reemplazar ni incorporar esos archivos al commit del ciclo. Las verificaciones se realizan en consumidores separados.

Los `.tgz` 0.1.1-preview.1 corresponden al cierre UPM anterior. Cambiar código fuente no actualiza esos instalables; una nueva versión requerirá nueva exportación y aceptación. La aprobación AAA, normativa y rendimiento de hardware objetivo siguen pendientes.

**Objetivo acordado en este ciclo:** PC Windows, URP, 1920 × 1080 y 60 FPS. Equipo disponible para una muestra local: Ryzen 7 4800H y RTX 3050 Laptop; no se ha fijado como hardware mínimo del producto. Una muestra oculta/offscreen no acredita FPS ni tiempo GPU de una partida visible.

## Reglas de actualización

Las notificaciones de OnValidate solo encolan trabajo; no construyen objetos ni editan Terrain. El editor procesa cambios con un breve debounce, ignora la primera observación de objetos cargados y no reemplaza las mallas recuperadas por Undo/Redo. Cambios de humedad/tierra/charcos actualizan materiales sin regenerar geometría. Las escenas prefab/preview y los assets de componentes se excluyen. Las estructuras con excavación activa o respaldo de Terrain requieren Build/Update explícito.

## Evidencia

189/189 EditMode al 2026-10-09, cero omisiones, en cada consumidor URP y HDRP. Las 135 pruebas de la preview anterior permanecen presentes y aprobadas. XML por pipeline en `Reports/Validation/EditorSigns20261008`. Las 18 capturas del 2026-10-08 cubren carteles/pintura, colliders de elevación, final, edición automática, seco/mojado y VFX. La cola recupera Undo/Redo y reinicia su sesión con Domain Reload Disabled; no equivale a aprobación del Asset Store Validator.

La selección del shader en tres fixtures heredados se adaptó al pipeline activo manteniendo sus IDs. Se corrigió un caso nuevo que usaba pitch en el transform: las calles conservan giro horizontal y expresan pendientes mediante el perfil vertical. Se corrigieron winding de glifos y serialización de referencias de mallas durante Redo.
