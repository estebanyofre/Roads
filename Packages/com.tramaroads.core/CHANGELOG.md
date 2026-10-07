# Changelog

## 0.1.1-preview.1 — 2026-10-05

- Preparación para distribución mediante carpeta, archivo UPM `.tgz` o URL Git.
- Compatibilidad mínima declarada ajustada a Unity 6000.6.4f1, la versión realmente verificada del ciclo actual. URP/HDRP 17.6.0 siguen siendo los casos de referencia.
- Materiales y shaders de demostración separados como paquetes opcionales por pipeline; el núcleo no instala ni referencia ensamblados URP/HDRP.
- Documentación de instalación, procedencia y distribución incluida en el paquete.
- Ejemplo portable `Create Starter Roads`, con materiales opcionales o fallback del pipeline activo y creación con Undo/Redo.
- Herramientas de demos limitadas al workspace de desarrollo; los diagnósticos de consumidores externos se escriben dentro de su proyecto.

Esta versión es una preview. Su aprobación de producción/AAA sigue pendiente. Consultar el informe de distribución del workspace para conocer qué instalaciones y flujos se verificaron realmente.

## 0.1.0 — prototipo local

- Calles rectas y curvas, grafo versionado y perfiles verticales.
- Cruces T/X ortogonales con radios de retorno y señalización por acceso.
- Cuatro estilos de puente, tres de túnel y excavación reversible de Terrain.
- Entradas de cochera, bandas exclusivas de cordón y perfiles por acceso con realineación y Undo/Redo.
- Integración local URP/HDRP; 135 pruebas EditMode aprobadas en el consumidor URP al cierre del 2026-10-04.
