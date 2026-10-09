# Instalación de Trama Roads

Versión preview: **0.2.0-preview.1**. Entorno de referencia: **Unity 6000.6.4f1**, URP/HDRP **17.6.0**. UPM resuelve las dependencias declaradas; las herramientas no configuran el asset del pipeline, cámara, iluminación o ajustes gráficos. [Manual completo](UserManual.md).

## Paquetes

| Paquete | Contenido |
| --- | --- |
| `com.tramaroads.core` | Geometría, grafo, editor, recorridos verticales, cruces y estructuras. No instala URP/HDRP |
| `com.tramaroads.urp` | Shader de superficie, materiales y texturas de prueba para URP |
| `com.tramaroads.hdrp` | Shader de superficie, materiales y texturas de prueba para HDRP |

Instalar primero Core y después el paquete visual del pipeline que use el proyecto. Los visuales dependen de la misma versión de Core y de su pipeline 17.6.0. Core solo permite usar materiales propios; las superficies localizadas de charcos requieren el shader visual correspondiente.

## Desde una carpeta

1. Abrir el proyecto destino y **Window > Package Management > Package Manager**.
2. En el botón **+**, elegir **Install package from disk** (en algunas versiones, **Add package from disk**).
3. Seleccionar `package.json` dentro de `Packages/com.tramaroads.core` de la descarga de Trama Roads.
4. Repetir con el paquete visual correspondiente si se desean los materiales incluidos.

Esta instalación referencia la carpeta original. Mantenerla disponible y no copiar scripts sueltos a `Assets`: se perderían la estructura de ensamblados y la identidad del paquete.

## Desde un archivo .tgz

En Package Manager, **+ > Install package from tarball**, elegir primero `com.tramaroads.core-0.2.0-preview.1.tgz` y luego el `.tgz` del pipeline correspondiente. Instalar Core y solo uno de los dos visuales, ambos de la misma versión. El inventario y SHA256 de la distribución permiten comprobar su contenido.

## Desde Git

Cuando exista un repositorio remoto accesible, usar **+ > Install package from git URL**. Ejemplo de formato, no un repositorio ya publicado:

```text
https://github.com/TU_USUARIO/TU_REPOSITORIO.git?path=/Packages/com.tramaroads.core#v0.2.0-preview.1
```

Después instalar el paquete visual con el mismo formato, cambiando `com.tramaroads.core` por `com.tramaroads.urp` o `com.tramaroads.hdrp`. La etiqueta indicada tiene que existir en el remoto. Fijar una versión evita que una edición futura de la rama cambie la biblioteca instalada. Los repositorios privados requieren credenciales de Git configuradas en el equipo.

## Primer uso

Usar **Tools > Trama Roads > Create Starter Roads** para agregar dos tramos conectados a la escena activa. Esta acción no reemplaza la escena ni configura el render pipeline. Materiales propios pueden asignarse directamente en `RoadSection`. Las herramientas de regeneración y creación desde conectores usan Undo/Redo.

Sin el paquete visual, el ejemplo crea materiales Lit básicos en `Assets/TramaRoadsUser/StarterMaterials`. Estos recursos reutilizables permanecen después de deshacer la creación de las calles. La herramienta no reemplaza materiales existentes y solo admite una red vial en la escena activa.

Los menús históricos **Create Visual Demo**, captura y validación del barrio corresponden a los consumidores del repositorio. La creación de esas demos se deshabilita en una instalación externa. Sus recursos y configuración gráfica no se incluyen como un proyecto completo en Core. El ejemplo portable es **Create Starter Roads**; no requiere descargar todos los proyectos del repositorio.

Las escenas existentes mantienen sus mallas guardadas. Usar **RoadNetwork > Rebuild road network** para adoptar las correcciones de generación. [Carriles por acceso](../README.JunctionProfiles.md), [estructuras y Terrain](../README.NetworkStructures.md), [cocheras](../README.Driveways.md).

## Límites de la preview

Prioridad de uso: editor. Final recto, señales circulares/pintadas, auto-refresh y VFX están implementados. La simulación de tráfico, generación runtime de redes, transiciones de ancho/carriles, dividir/unir, arte e iluminación finales, accesibilidad, normativa argentina y presupuesto GPU siguen pendientes. Los valores de pendiente y gálibo son provisionales.

Los consumidores del repositorio ya contienen copias de los recursos visuales originales. No agregarles encima los nuevos paquetes visuales sin migrar esas copias: sus GUID se preservan para mantener referencias y podrían duplicarse. En proyectos nuevos, instalar Core y solo el visual correspondiente. No se modifica automáticamente ningún material existente.

Las pruebas de superficie escogen el shader del pipeline activo. La distribución se verifica por separado en consumidores URP y HDRP. Built-in y otras versiones del editor/pipeline no tienen aceptación de esta preview.

## Referencias oficiales

[Instalación por carpeta](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-ui-local.html), [tarball](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-ui-tarball.html) y [Git](https://docs.unity3d.com/6000.0/Documentation/Manual/upm-ui-giturl.html).
