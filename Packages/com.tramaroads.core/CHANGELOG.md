# Changelog

## 0.4.0-preview.1 — 2026-11-02

- Road Builder (Tools > Trama Roads > Road Builder): todas las piezas, tipos de calle (`RoadTypePreset`), parámetros de creación, validación de red, horneado y alta en Build Settings.
- Dibujo libre de calles por clics con esquinas clotoide-arco-clotoide, enganche a extremos libres, calzadas separadas y edición posterior de puntos.
- Dividir/unir tramos, insertar cruce T/X en una calle recta, cruces y rotondas completos con calles de acceso.
- Autopistas en un clic: dos calzadas, salida, incorporación, ramal con rulo de 270° y colectora paralela con cruces T/X.
- Jerarquía: las piezas que crecen desde una calle se crean bajo el mismo padre; "Organizar jerarquía" ordena escenas existentes.
- Superficie y clima comunes a calles, cruces, ramales y rotondas, con clima de red para toda la red o la selección.
- Interfaz EN/ES (Preferences > Trama Roads).
- Escena de ejemplo de ciudad (Tools > Trama Roads > Create City Example Scene): autopista con colectoras, puentes y túneles, avenidas, zona comercial, barrio con rotonda y terreno modelado.
- Componente `RoadWeatherPresets` con botones Normal / Lluvioso / Seco con tierra para toda la escena, en edición y en Play, y `RoadDemoCameraViews` para vistas predefinidas.
- Corrección: las colectoras de autopista creaban un `RoadSection` adicional sin materiales.

## 0.3.0-preview.1 — 2026-10-28

- Trazados compuestos y clotoides, sección transversal y sentidos explícitos, grafo de carriles y conectividad.
- Inserción y edición de rampas y rulos, y rotondas configurables con movimientos, islas y colliders.
- Bake de red en sectores, manifiesto y carga asíncrona de escenas con desplazamiento de origen.
- Materiales y arte provisionales; rendimiento y arte final pendientes de evaluación.

## 0.2.0-preview.2 — 2026-10-27

- Baldosas del cul-de-sac con la misma escala y continuidad de textura que las veredas de la calle; tangentes de sombreado regeneradas.
- Entorno unificado en Unity 6000.6.7f1: consumidores, mínimo declarado en Core/URP/HDRP, herramientas de aceptación y guías de instalación.
- Puentes cortados en inicio/final/ambos, con borde quebrado, fierros y escombros deterministas; omisión de estribos/apoyos de extremo y menú de creación con Undo/Redo.
- Final con montículo de escombros y retorno cul-de-sac con isla, anillo transitable y colliders propios en el marco 3D del conector.
- Parches combinables de pavimento roto, cráter severo, material opcional y bloqueo físico activable, con validación transaccional y persistencia.
- Demo de red ampliada de forma aditiva; nuevas pruebas EditMode y documentación de uso y límites.
- Paquetes Core, URP y HDRP con versión coordinada y archivos instalables separados de la preview anterior.

## 0.2.0-preview.1 — 2026-10-09

- Colliders heredados al extender desde conexiones libres, incluidos accesos de cruces y estructuras.
- Menú de elevación, depresión, variantes de puente/túnel y final recto con Undo/Redo.
- Carteles circulares y pintura de velocidad por carril, combinables.
- Actualización automática diferida de parámetros, superficie sin reemplazo de malla y protección de Terrain/Undo.
- VFX de ondas en charcos, agua de ruedas y polvo, con pool limitado, techo, profundidad suave y controles de densidad.
- Caché de muestreo vertical sin listas temporales en consultas repetidas.
- Materiales de vereda independientes por lado, con fallback al material común y herencia al extender.
- Manual de usuario completo dentro de Documentation~ y guía de materiales de vereda.
- Paquetes visuales incluyen shaders de VFX y soporte de máscara PBR coherente; las fuentes nuevas 2K siguen fuera del paquete mientras no estén aprobadas.

Preview para evaluación en otros proyectos. No se declara arte final/AAA, normativa certificada ni 60 FPS. Los materiales incluidos son históricos de desarrollo; la exportación final con recursos aprobados sigue siendo una etapa separada.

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
