# Catálogo de estructuras — fuentes originales

**Fecha:** 2026-09-30. **Herramienta:** Blender 5.2.2 LTS.

El script original `Tools/generate_structure_catalog.py` genera 17 módulos métricos, UV automáticas, bordes biselados y materiales por función. El origen de cada FBX coincide con el inicio del módulo longitudinal; las piezas auxiliares usan un pivote base. Blender usa Z arriba/Y longitudinal; la exportación FBX convierte a Y arriba/Z longitudinal para Unity.

- Fuente editable: `ArtSource/Blender/trama_roads_structures.blend`.
- Inventario de dimensiones y geometría: `ArtSource/Blender/structure-catalog.json`.
- Exportaciones: `Packages/com.tramaroads.core/Runtime/Art/Structures`.
- Vista de inspección: `Reports/VisualQA/structure-catalog-blender.png`.

## Contenido

Losas y tablero, barrera de hormigón, baranda metálica, cabezal/pilar/estribo, apoyo elastomérico, junta, vigas premoldeada/metálica; túneles rectangular/cut-and-cover/abovedado, paso técnico, luminaria y alojamiento de ventilación. Los kits pueden consumir prefabs exportados y conservan geometría procedural continua como respaldo.

## Reproducción

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe' --background --factory-startup --python Tools/generate_structure_catalog.py
```

No hay modelos descargados de terceros. El script, los modelos fuente y exportaciones son recursos originales de Trama Roads bajo MIT. Los materiales de hormigón/metal son colores técnicos de prueba; no son materiales artísticos finales ni mediciones PBR. La exportación completó 17 FBX y el render de catálogo. Blender registró un fallo de miniatura del archivo, que no afectó el guardado `.blend`, FBX ni PNG.

## Validación y gates abiertos

- [x] Importar los 17 FBX en URP/HDRP; probar compensación de pivote longitudinal y escala de un módulo conocido, incluso con yaw de 45°.
- [x] Corregir el proxy LOD abovedado y comprobar que conserva la sección de arco.
- [ ] Revisar tránsito y contactos físicos bajo todos los kits en una build, además de los tests geométricos actuales.
- [ ] UV dedicadas/texel density, hormigón/metal PBR final, desgaste, juntas y detalles cercanos.
- [ ] Renders peatonales/nocturnos y revisión artística antes de declarar AAA.
