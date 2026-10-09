# Trama Roads — distribución como biblioteca Unity

> Registro histórico de la preview 0.1.1-preview.1. La entrega 0.2.0-preview.1 y el manual del usuario se registran en [CICLO_VERSION_USUARIO.md](CICLO_VERSION_USUARIO.md); las cifras de este archivo pertenecen al ciclo anterior.

**Inicio:** 2026-10-05. **Cierre local:** 2026-10-07. **Estado:** preview local verificada; publicación pendiente. El usuario pidió cómo subir la biblioteca a Unity y continuar la preparación. No existe un remoto definido ni una publicación autorizada con destino concreto.

## Alcance

Conservar la geometría y las 135 pruebas existentes. Documentar instalación por carpeta, tarball `.tgz` y URL Git; validar realmente los tarballs en consumidores separados. Mantener el núcleo sin dependencia directa de URP/HDRP. Las escenas principales y los kits locales creados por el usuario se preservan.

- [x] Auditar dependencias externas al paquete y separar preparación de biblioteca de herramientas del workspace.
- [x] Definir los recursos visuales y ejemplos necesarios para URP/HDRP sin imponer ambos pipelines.
- [x] Completar metadatos, changelog, procedencia y guía de instalación/distribución.
- [x] Crear exportador reproducible de `.tgz`, con inventario y SHA256.
- [x] Probar integridad del archivo y una instalación del paquete exportado en consumidores separados.
- [x] Verificar compilación, uso básico, Undo/Redo, colliders, render y regresión; documentar límites reales.
- [x] Validar Core solo con materiales fallback en URP y HDRP.
- [x] Preservar por hash cinco escenas principales y seis archivos de kits del usuario al retomar.
- [x] Actualizar plan y evidencia antes de cerrar el ciclo.
- [ ] Verificar una URL Git real y la instalación en otro equipo.
- [ ] Conectar un remoto y publicar una versión cuando se defina destino y alcance.
- [ ] Preparar envío al Asset Store: cuenta de publisher, datos comerciales/gráficos, revisión de contenido/licencias y aprobación de Unity.

## Responsables

| Responsable | Alcance |
| --- | --- |
| upm_portability_audit, Luna Max | Auditoría del Core y ejemplo portable; implementación congelada para aceptación |
| upm_visual_split_audit, Luna Max | Separación de los recursos/shaders por pipeline; implementación congelada |
| upm_release_tool, Luna Max | Exportador y herramientas de instalación/aceptación, sin publicación |
| Agente principal | Integración, documentación, ejemplos, revisión y aceptación |

## Estado para retomar

Git local: `main`; sin remoto. Hay kits nuevos sin seguimiento en `Unity/TramaRoadsURP/Assets/TramaRoadsUser/Kits/` y una modificación de `VisualDemo.unity` URP previa a la continuación del 2026-10-07, ajenos a esta preparación. No revertirlos ni incorporarlos automáticamente a un commit. La preservación del 2026-10-07 usa su propio respaldo; no reescribe la evidencia histórica del 2026-10-05.

Paquetes actuales: Core, URP y HDRP, versión **0.1.1-preview.1**, MIT, Unity mínimo declarado **6000.6.4f1**. Los visuales dependen de Core y su pipeline 17.6.0. Siete texturas compartidas tienen GUID nuevos en Core; materiales/shaders visuales conservan sus GUID históricos. No agregar visuales encima de los consumidores principales sin migrar sus copias originales.

Verificado: regresión **135/135 PASS desde el tarball final**, sin omisiones; exportación repetida de los tres `.tgz` idéntica. Auditoría independiente: 270 archivos, 142 GUID sin duplicados ni referencias sin resolver. Core + visuales y Core solo pasan aceptación URP/HDRP, con Undo/Redo, red, diez colliders únicos y capturas de 1280 × 720. Las primeras importaciones sin Library son del 2026-10-05; la aceptación final reutiliza esos consumidores y comprueba el nuevo inventario instalado.

Evidencia y límites: [upm-distribution-cycle.md](Reports/Validation/upm-distribution-cycle.md). `Releases/` contiene los tres instalables; se regenera con `Tools/Export-UpmPackages.ps1`. El auditor independiente es `Tools/Verify-UpmRelease.py`; la aceptación, `Tools/Invoke-UpmAcceptance.ps1`. Los proyectos UPM son de pruebas, no los proyectos de trabajo.

Siguiente paso de distribución: definir remoto/publisher, revisar el alcance público y probar una URL Git real antes de publicar. Siguiente paso funcional independiente: transiciones de ancho/carriles y finales de calle. No presentar publicación ni aprobación AAA como realizadas.

Referencias consultadas: [estructura UPM](https://docs.unity3d.com/6000.0/Documentation/Manual/cus-layout.html), [ejemplos importables](https://docs.unity3d.com/6000.0/Documentation/Manual/cus-samples.html), [instalación de tarballs](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-ui-tarball.html), [requisitos actuales del Asset Store](https://assetstore.unity.com/publishing/submission-guidelines).
