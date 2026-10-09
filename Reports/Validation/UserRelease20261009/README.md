# Entrega de usuario — Trama Roads 0.2.0-preview.1

**Fecha:** 2026-10-09. Preview para evaluación en otro proyecto; aprobación AAA/publicación pendientes.

## Implementación

Materiales independientes de vereda por lado/sección, con fallback a `sidewalkMaterial`. Rampas de cochera y finales usan el material correspondiente; las conexiones heredan ambos overrides. El batching separa los materiales y conserva colliders. Se agregaron seis regresiones, incluyendo ambos extremos, curvas, cocheras y Undo/Redo. El centro/retornos del cruce conserva su material común; tipos/altura de vereda y accesibilidad siguen pendientes.

Manual español portable en `Packages/com.tramaroads.core/Documentation~/UserManual.md`, con instalación, Starter, conexiones, T/X con carriles por acceso, curvas/perfil vertical, señalización combinable, veredas/cocheras, colliders, superficie, densidad/VFX y Terrain reversible. Sus enlaces locales apuntan a documentos incluidos.

## Aceptación instalada

| Pipeline | Pruebas | Origen | Starter/render | Build Windows64 Development |
| --- | --- | --- | --- | --- |
| URP | 197/197 | LocalTarball 0.2.0-preview.1 | PASS | Succeeded |
| HDRP | 197/197 | LocalTarball 0.2.0-preview.1 | PASS | Succeeded |

Los consumidores `TramaRoadsUPMURPRelease020b` y `TramaRoadsUPMHDRPRelease020b` se crearon sin Library. Resuelven Core y el visual correspondiente desde los tarballs 0.2.0-preview.1; SRP 17.6.0 y Unity 6000.6.4f1. La comparación por nombre conserva las 191 pruebas previas: 197 aprobadas, 0 fallidas, 0 omitidas en cada pipeline. Se copiaron XML y packages-lock de ambos.

El helper de funciones crea tres tramos (100 m horizontales) con 15 colliders de calzada/vereda/cordón, cartel circular de 20 km/h, dos pinturas de 30 km/h (una por carril), overrides de vereda, elevación +3 m y un final cerrado. Prueba VFX con tasa 200, duración 0,8 s, reserva 128, Rainfall 1, Wetness 0,8 y Puddle Coverage 0,6: tasa efectiva ~96/s y 68 ondas activas tras diez pasos editor de 0,1 s. No es una medición de Play, GPU ni FPS.

BuildReport: URP 3 advertencias / 185,396,320 bytes; HDRP 1 advertencias / 217,924,631 bytes. El resultado es Succeeded en ambos; no se declara una build sin advertencias.

Los builds incluyen exclusivamente `Assets/TramaRoadsGenerated/ReleaseAcceptance.unity`, con cámara/luz y Direct3D11, dentro del consumidor de QA. No contienen escenas del usuario. No representan pruebas de circulación ni del barrio completo.

## Integridad y preservación

La primera importación reveló metadatos sin salto de línea final. Se repararon 31 `.meta` conservando cada GUID y campo de importador. La auditoría rechaza este problema en futuras exportaciones. La importación final no registra errores de parser YAML, C# ni shader del paquete en los logs revisados; persisten advertencias del motor/SRP y no se declara ausencia global de advertencias.

También se corrigieron defectos del helper de QA (variable local sin inicializar, retorno de escena ya activa y orden de inicialización del informe de build); no requerían cambiar el código instalado. Los intentos fallidos de `Release020` no son la evidencia final.

Auditoría final: 309 archivos, 160 GUID sin duplicados ni referencias pendientes; contenido exportado idéntico a las fuentes. El ZIP tiene 20 entradas, CRC y SHA256 de inventario verificados. La documentación externa se extrae del Core exportado, evitando usar una copia distinta del checkout.

La comprobación durante la validación coincidió en 41/41 archivos. Al cierre coinciden 40/41: el perfil VFX del consumidor principal cambió, se conserva como está y se excluye del commit. Las escenas principales mantienen sus hashes. No se guardaron ni regeneraron sus escenas principales. Los cambios locales previos en Unity se excluyen del commit.

## Instalación

Extraer `Releases/TramaRoads-0.2.0-preview.1.zip` completo y conservar su carpeta. Desde Package Manager instalar primero Core y después solo el visual URP o HDRP. Preparar cámara, luz y pipeline en el proyecto destino y usar **Tools > Trama Roads > Create Starter Roads**. Leer `LEEME.md` y el manual incluidos; no copiar scripts sueltos ni instalar visuales sobre copias históricas con GUID duplicados.

ZIP: **25,037,722 bytes**, SHA256 `7ea90bc5624cef0a39fb053d6efbfdeab9b8838b3f16b671d7f3b854de3ca246`.

## Reproducir y retomar

```powershell
.\Tools\Export-UpmPackages.ps1 -DevelopmentPreview
python Tools/Verify-UpmRelease.py --date 2026-10-09
.\Tools\Invoke-UpmAcceptance.ps1 -Pipeline urp -Mode PlayerBuild -ConsumerSuffix Release020b
.\Tools\Invoke-UpmAcceptance.ps1 -Pipeline hdrp -Mode PlayerBuild -ConsumerSuffix Release020b
python Tools/Build-UserRelease.py --development-preview
```

`-SkipTests` solo reutiliza la suite registrada cuando cambió el harness; una modificación del paquete obliga a reexportar y ejecutar las regresiones. `-Force` permite reemplazar explícitamente una preview local con contenido distinto. Core solo mantiene evidencia histórica 0.1.1; no se repitió esa variante en este ciclo.

Siguen pendientes transiciones de ancho/carriles, dividir/unir, reglas compartidas de calle, perfiles geométricos de vereda/accesibilidad, API estable/migración entre versiones, runtime, arte final aprobado, GPU/draw calls/recorrido y hardware mínimo para 1080p60, normativa argentina, URL Git/otro equipo y publicación. No se creó remoto, etiqueta ni envío al Asset Store. El catálogo de recursos aprobados permanece vacío y la exportación final sigue bloqueada por calidad visual.
