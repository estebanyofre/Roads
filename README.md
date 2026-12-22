# Trama Roads

Trama Roads es una biblioteca MIT para diseñar calles y redes viales en el Editor de Unity. La versión **0.4.0-preview.1** incorpora el Road Builder, dibujo libre con enganche, herramientas de edición de tramos y un generador de ciudad con presets de clima. El entorno de referencia es **Unity 6000.6.9f1** con **URP o HDRP 17.6.0**.

## Instalar en tu juego

1. Extrae la [entrega 0.4.0-preview.1](Releases/TramaRoads-0.4.0-preview.1.zip).
2. En Unity, abre **Window > Package Management > Package Manager** y usa **+ > Install package from tarball**. Instala primero Core y después el paquete visual de la misma versión que corresponda a tu pipeline.
3. En una escena con cámara y luz, abre **Tools > Trama Roads > Create Starter Roads** para agregar dos tramos conectados. Abre **Tools > Trama Roads > Road Builder** con `Alt+Shift+B` para dibujar y extender la red.

La integridad del ZIP se verificó. La aceptación de esta versión instalada desde tarballs en consumidores nuevos URP y HDRP sigue pendiente. [Registro de integridad](Reports/Validation/UserRelease20261102/0.4.0-preview.1/bundle.json).

## Abrir el proyecto de trabajo

Agrega `Unity/TramaRoadsURP` o `Unity/TramaRoadsHDRP` a Unity Hub. Los dos consumidores referencian los paquetes fuente en `Packages/`. Abre la escena VisualDemo del pipeline o genera la ciudad con **Tools > Trama Roads > Create City Example Scene**. Guarda tus escenas con nombres propios antes de regenerar demos.

## Documentación

- [Manual de usuario](Packages/com.tramaroads.core/Documentation~/UserManual.md) para la primera sesión y los recorridos avanzados.
- [Catálogo de piezas y configuraciones](Packages/com.tramaroads.core/Documentation~/ObjectCatalog.md) para consultar objetos, recursos y parámetros.
- [Instalación](Packages/com.tramaroads.core/Documentation~/Installation.md) y [API](Packages/com.tramaroads.core/Documentation~/API.md) para integrar el paquete.
- [Deuda técnica](docs/DEUDA_TECNICA.md) para consultar prioridades, límites y verificaciones pendientes.
- [Proceso de producción visual](docs/PROCESO_CALIDAD_VISUAL.md) para consultar el diagnóstico con capturas, las etapas de fotorrealismo y los criterios de aprobación.
- [Plan de implementación](PLAN_IMPLEMENTACION.md) y [diseño](TRAMA_ROADS_DISENO.md) para el historial y las decisiones del proyecto.

## Verificación y desarrollo

Desde PowerShell en la raíz, `.\Tools\Invoke-Unity.ps1 -Action Tests` ejecuta EditMode en URP. En HDRP, ejecuta EditMode desde **Window > General > Test Runner** en el consumidor HDRP. Para automatizar la captura o el build del barrio, ambos pipelines tienen scripts con las acciones `Capture` y `NetworkBuild`. Consulta [distribución y aceptación](GUIA_DISTRIBUCION_UNITY.md), [validación de la ciudad en URP](Reports/Validation/city-example-urp.md) y el [ciclo de autopistas](CICLO_AUTOPISTAS_ROTONDAS.md) para la evidencia por versión.

Los materiales y las estructuras de la preview son provisionales. La [licencia MIT](LICENSE.md) cubre Trama Roads y las dependencias de Unity conservan sus propias licencias.
