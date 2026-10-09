# Cómo distribuir Trama Roads en Unity

**Actualizado:** 2026-10-07. Preview local **0.1.1-preview.1** exportada y validada. Esta guía no equivale a una publicación ni a la aprobación AAA del producto.

La biblioteca es el contenido de `Packages/`, mientras que `Unity/TramaRoadsURP` y `Unity/TramaRoadsHDRP` son proyectos consumidores de ejemplo. Para instalar la biblioteca en otro juego se usan paquetes UPM, sin cargar toda la carpeta de proyectos.

## Distribución directa, gratuita y abierta

| Paquete | Uso |
| --- | --- |
| `com.tramaroads.core` | Código, editor, geometría y recursos compartidos; sin dependencia de un pipeline |
| `com.tramaroads.urp` | Materiales y shader de prueba para URP 17.6.0 |
| `com.tramaroads.hdrp` | Materiales y shader de prueba para HDRP 17.6.0 |

Instalar primero Core y después el visual del proyecto. [Instrucciones completas de instalación](Packages/com.tramaroads.core/Documentation~/Installation.md). El entorno actualmente comprobado es Unity 6000.6.4f1; no declarar soporte de versiones anteriores por haber escrito un número menor en el manifiesto.

Para generar archivos instalables en `Releases/`:

```powershell
.\Tools\Export-UpmPackages.ps1 -DevelopmentPreview
```

La herramienta genera un `.tgz` por paquete y un manifiesto de SHA256/inventario. Se preservan `.meta`, código, arte y documentación; se excluyen cachés y backups. Los tarballs son reproducibles con la misma implementación de Python/zlib y contenido idéntico. Si una salida existente difiere, se necesita la opción explícita `-Force`. Los archivos de distribución son regenerables y se excluyen de Git.

Desde el 2026-10-08, omitir `-DevelopmentPreview` solicita una **entrega final**: se verifica el catálogo de recursos aprobados y se rechaza cualquier material/textura sin revisión o modificado desde ella. El catálogo sigue vacío; los materiales históricos no pasan ese control. La preview explícita es únicamente de desarrollo. Los tarballs 0.1.1-preview.1 del cierre anterior no contienen los cambios de edición/señales/VFX de este ciclo.

La preview pasó instalación real de Core + visuales y de Core solo en consumidores separados URP/HDRP, con creación, Undo/Redo, colliders y capturas verificadas; **135/135 pruebas** aprobadas desde el tarball final. [Informe de aceptación y hashes](Reports/Validation/upm-distribution-cycle.md). Para revisar los archivos sin extraerlos: `python Tools/Verify-UpmRelease.py --date AAAA-MM-DD`; para repetir la aceptación de Unity: `Tools/Invoke-UpmAcceptance.ps1 -Pipeline urp -Mode Smoke` (o `hdrp`).

En otro proyecto Unity, abrir **Window > Package Management > Package Manager**, botón **+ > Install package from tarball**, instalar Core y luego URP o HDRP. Usar **Tools > Trama Roads > Create Starter Roads** para agregar calles a la escena activa. Esta instalación no cambia los ajustes gráficos, cámaras o luces. Unity también permite seleccionar el `package.json` con **Install package from disk**. [Guía oficial de instalación](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-ui-tarball.html).

Usar un proyecto nuevo para estos visuales. Sus materiales/shaders conservan GUID de las copias antiguas en los proyectos principales; antes de agregarlos allí se necesita una migración explícita de esas copias. Core solo crea materiales básicos persistentes, sin las texturas/shader propios del paquete visual.

## Publicar en GitHub u otro servidor Git

El repositorio local ya existe en `main`. Todavía se necesita definir la URL remota y si será público o privado. Para distribución abierta, un repositorio público permite descargar código, recursos y versiones sin credenciales; un privado requiere configurar acceso de Git.

Pasos de publicación cuando el destino esté definido:

1. Revisar y guardar los cambios de esta preparación sin incorporar kits o archivos ajenos al alcance.
2. Conectar el remoto y subir el código.
3. Crear una etiqueta de versión después de verificar la preview; todavía no se creó ni publicó la etiqueta propuesta.
4. Adjuntar los tres `.tgz` y su inventario a la release y publicar su guía de instalación y limitaciones.

También se instala directamente desde Git. Ejemplo de formato que deberá reemplazarse por el remoto real:

```text
https://github.com/TU_USUARIO/TU_REPOSITORIO.git?path=/Packages/com.tramaroads.core#v0.1.1-preview.1
```

Repetir después para el visual del pipeline con la misma etiqueta. La opción `?path=` es necesaria porque `package.json` está en una subcarpeta. Esto no agrega automáticamente la biblioteca al registro oficial de Unity ni al Asset Store. [Instalación por Git](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-ui-giturl.html).

## Publicar en el Unity Asset Store

Es una publicación separada de GitHub. Crear la cuenta de publisher en el [Publisher Portal](https://publisher.unity.com/), preparar el producto con categoría, descripción, compatibilidad real, documentación, imágenes/capturas y soporte, y configurar su distribución gratuita. Subir el contenido por el flujo de publicación elegido y enviarlo a revisión de Unity.

Los requisitos actuales contemplan distribución UPM con inscripción/verificación de publisher y validación específica de paquetes, además de los requisitos de contenido del Asset Store. El manifiesto debe identificar al publisher real, versión y compatibilidad. Las dependencias, limitaciones y contenido generado con ayuda de IA deben declararse. No presentar materiales provisionales como arte final ni anunciar una compatibilidad o aprobación que no se haya verificado. Consultar las [reglas oficiales de publicación](https://assetstore.unity.com/publishing/submission-guidelines).

La distribución Git directa del proyecto usa MIT. Para el Asset Store, revisar las condiciones aplicables y el tratamiento de una licencia alternativa con Unity antes del envío; no asumir que una publicación allí conserva automáticamente los mismos términos que una descarga Git.

## Pendientes antes de una versión pública

- Probar instalación en otro equipo, URL Git real y build del juego consumidor con los paquetes exportados. La instalación local por tarball ya está validada; las variantes finales reutilizaron los consumidores de prueba.
- Completar ejemplos/documentación pública y compatibilidad de actualización. La preview no incluye todos los proyectos de demostración.
- Resolver los gates de arte, iluminación, accesibilidad, normativa y rendimiento de producción antes de anunciar calidad AAA.
- Definir remoto, publisher y canal de soporte. No se han creado cuentas, subido archivos ni enviado una solicitud de publicación durante esta preparación.

Checklist y estado verificable: [CICLO_DISTRIBUCION_UPM.md](CICLO_DISTRIBUCION_UPM.md), [plan de implementación](PLAN_IMPLEMENTACION.md).
