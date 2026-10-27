# Publicar Trama Roads en Unity Asset Store

**Actualizado:** 2026-10-08. **Estado:** guía de preparación; ciclo de código/publicación en curso; no hay cuenta de publisher, paquete enviado ni aprobación de Unity.

La preview local previa es UPM **0.1.1-preview.1**: Core y dos paquetes visuales opcionales (URP/HDRP), instalados por tarball en consumidores de prueba. Esa versión obtuvo 135/135 pruebas y verificó las cuatro combinaciones URP/HDRP con y sin visuales; es evidencia anterior a este ciclo y no verifica los cambios de código en curso. La versión probada allí es Unity 6000.6.4f1 y los paquetes SRP son 17.6.0. Los tarballs locales no equivalen a validar con las herramientas del Asset Store ni a publicar. Referencia de estado previo: [informe de distribución](Reports/Validation/upm-distribution-cycle.md).

En el ciclo actual se integran la actualización automática del editor, la creación con colisiones/elevaciones, las representaciones del límite de velocidad y la tapa recta de fin de calle. La tapa tiene un prototipo de código, pero la validación Unity y la integración siguen pendientes. Esperar a que el ciclo cierre con evidencia antes de exportar y enviar una versión nueva.

## Pasos de publicación

1. **Solicitar la cuenta de publisher.** Entrar al [Publisher Portal](https://publisher.unity.com/) y completar el alta con la identidad legal de la persona o empresa que será dueña de la publicación. Definir quién responderá por el producto, soporte, pagos y datos comerciales.

2. **Reservar el namespace técnico.** Solicitar el namespace de organización antes de cambiar los nombres. Unity debe aprobarlo para ese publisher. Los manifiestos actuales usan `com.tramaroads.core`, `com.tramaroads.urp` y `com.tramaroads.hdrp`; `author.name` dice `Trama Roads contributors`. El namespace y el autor reales deberán coincidir con los datos aprobados. Actualizar en una sola versión los nombres de carpeta, los `package.json`, las dependencias, las referencias de los consumidores y las herramientas de exportación/aceptación; luego volver a exportar y probar los tres paquetes.

3. **Preparar el producto.** En la ficha del Asset Store indicar que la distribución es gratuita y que se entrega como UPM. Un solo producto puede contener Core y los paquetes opcionales URP/HDRP. Describir compatibilidad verificada, dependencias, instalación, contenido, limitaciones y contacto de soporte. El mínimo declarado es **Unity 6000.6.7f1** con SRP **17.6.0**; consultar la [verificación de la migración](Reports/Validation/unity-6000.6.7f1-migration-2026-10-27.md) antes de afirmar compatibilidad comprobada.

4. **Revisar arte, contenido y licencias.** Preparar icono, imágenes de galería y, si corresponde, video que muestren el producto dentro de Unity. Antes de enviar, revisar las fuentes, permisos y licencias de cada recurso. MIT es la decisión actual para las descargas Git del proyecto; confirmar con Unity el tratamiento aplicable a la publicación del Asset Store y no asumir que la ficha conserva automáticamente esos términos. Los materiales y modelos actuales se describen como prototipos: no anunciar arte final, cumplimiento vial argentino ni calidad AAA.

5. **Declarar el uso de IA con precisión.** Completar el campo de descripción de IA del envío. Indicar que las texturas originales de prueba incluyen albedo generado con OpenAI ImageGen y que parte del código recibió asistencia de Codex. Especificar qué recursos o partes corresponden a cada caso y mantener la procedencia junto al paquete; el inventario existente está en [Reports/AssetProvenance.md](Reports/AssetProvenance.md). No presentar la asistencia como una certificación del contenido.

6. **Validar los paquetes UPM.** Instalar las [Asset Store Publishing Tools](https://docs.unity.com/en-us/asset-store/publishing/upm-packages/publish). En el Validator escoger el tipo **UPM**, validar Core y cada paquete visual, y resolver todos los errores y requisitos aplicables. El [procedimiento oficial de validación UPM](https://docs.unity.com/en-us/engine/6000.3/manual/assets-and-media/asset-store/publishing/upm/validate) es la referencia. La guía vigente exige soporte con **Domain Reload Disabled** en Unity 6.6 y no usar API obsoletas. El ciclo 2026-10-08 prueba el reinicio de la cola de edición con esa opción, pero no equivale a certificar todo el paquete ni a ejecutar el Validator. Completar esos controles antes del envío.

7. **Subir los paquetes.** En Uploader elegir **UPM Packages** y cargar los paquetes validados. Completar en el portal la ficha, dependencias, categoría, compatibilidad, precio gratuito, imágenes y descripción. No reutilizar los tarballs locales como evidencia de que el Uploader ya los aceptó.

8. **Enviar a revisión y publicar manualmente.** Revisar el paquete y la ficha en Publisher Portal, usar la acción de envío indicada por el flujo **Submit**, y responder a las observaciones de Unity. Tras la aprobación, revisar el producto final y completar la publicación manual desde el portal. La aprobación de un paquete no debe describirse como obtenida hasta que Unity la confirme.

## Antes de empezar el envío

- [ ] Cuenta de publisher aceptada, identidad legal y persona de soporte definidas.
- [ ] Namespace técnico aprobado por Unity.
- [ ] Los tres manifiestos y carpetas usan el namespace aprobado; el autor coincide con el publisher.
- [ ] Licencias y procedencia revisadas para el canal Asset Store; contenido asistido por IA declarado.
- [ ] Galería, ficha gratuita, documentación, dependencias y limitaciones listas.
- [ ] Cada paquete pasa Validator UPM; se verificaron Domain Reload Disabled y las API obsoletas con la versión y herramienta vigentes.
- [ ] Uploader acepta los paquetes y Unity aprueba el envío.
- [ ] Publicación manual completada y enlace del producto comprobado.

El alta, la reserva de namespace, el envío y la aprobación siguen pendientes. Para revisar el resto del trabajo de producto, ver [PENDIENTES_PLAN_ORIGINAL.md](PENDIENTES_PLAN_ORIGINAL.md) y el [ciclo de distribución](CICLO_DISTRIBUCION_UPM.md).

## Fuentes oficiales consultadas el 2026-10-08

- [Publisher Portal](https://publisher.unity.com/)
- [Publicar paquetes UPM](https://docs.unity.com/en-us/asset-store/publishing/upm-packages/publish)
- [Solicitar publicación UPM](https://docs.unity.com/en-us/asset-store/publishing/upm-packages/apply)
- [Enviar paquetes UPM](https://docs.unity.com/en-us/asset-store/publishing/upm-packages/submit)
- [Validar un paquete UPM](https://docs.unity.com/en-us/engine/6000.3/manual/assets-and-media/asset-store/publishing/upm/validate)
- [Reglas de envío al Asset Store](https://assetstore.unity.com/publishing/submission-guidelines)
