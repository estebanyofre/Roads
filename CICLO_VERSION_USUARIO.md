# Versión instalable y documentación de usuario

**Inicio:** 2026-10-09. **Versión entregada:** 0.2.0-preview.1. **Estado:** ciclo local completado; versión preview de evaluación.

La entrega sirve para evaluar las herramientas en otro proyecto. Arte AAA, normativa y rendimiento final no están aprobados; no usar la exportación final para reclasificar prototipos. La generación runtime, transiciones de carriles, dividir/unir y reglas compartidas siguen pendientes. Preservar escenas/materiales del usuario en los consumidores principales.

- [x] Crear manual completo portable dentro de Core.
- [x] Alinear versiones de Core/URP/HDRP y dependencia de Core.
- [x] Implementar materiales de vereda por lado con fallback, rampas, finales y herencia de conexiones.
- [x] Revisar cambios y aprobar regresiones de veredas.
- [x] Exportar los tres tarballs como preview explícita; conservar la versión anterior.
- [x] Auditar contenido, metadatos, GUID, hashes y enlaces de documentación.
- [x] Importar los tarballs en consumidores nuevos URP/HDRP y ejecutar suite/Starter/render.
- [x] Probar señales, elevación, final, colliders y VFX desde el contenido instalado.
- [x] Compilar una build Windows del consumidor instalado.
- [x] Generar ZIP para el usuario con paquetes, manual, instalación, licencia y notas.
- [x] Actualizar plan/evidencia y guardar cambios propios en Git.

Agentes Luna Max: manual, veredas por lado y helper de aceptación. El agente principal revisa, integra, valida y exporta.

## Retomar

Base Git 3f15695. No editar/guardar `Unity/TramaRoadsURP` ni `Unity/TramaRoadsHDRP` para validar este ciclo. Usar `TramaRoadsUPMURPRelease020b` y `TramaRoadsUPMHDRPRelease020b` mediante `Tools/Invoke-UpmAcceptance.ps1 -ConsumerSuffix Release020b`. Los tarballs instalados deben corresponder al inventario exportado, no al directorio fuente. Una modificación del paquete posterior a exportar obliga a reexportar y revisar su aceptación.

El manual canónico es `Packages/com.tramaroads.core/Documentation~/UserManual.md`. La entrega final de evaluación quedará en `Releases/TramaRoads-0.2.0-preview.1.zip`. Los paquetes `.tgz` se instalan desde Package Manager, primero Core y después el visual del pipeline del proyecto.

## Cierre y siguiente ciclo

197/197 pruebas en cada pipeline desde los tarballs instalados; conserva las 191 anteriores. Starter/render, funciones recientes y builds Windows64 Development PASS en ambos. Auditoría de 309 archivos/160 GUID, ZIP de 20 entradas con CRC/hash/enlaces verificados. En la verificación previa coincidieron los 41 archivos del usuario. Al cierre coinciden 40/41: el perfil VFX principal cambió y se conserva fuera del commit; las escenas mantienen sus hashes. [Evidencia y límites](Reports/Validation/UserRelease20261009/README.md).

Siguiente: transiciones de ancho/carriles y perfiles geométricos de vereda; arte aprobado, GPU/draw calls/recorrido y hardware mínimo siguen pendientes. No se publicó Git/Asset Store ni se aprobó calidad AAA. La preview 0.1.1-preview.1 y la evidencia de sus ciclos se conservan.
