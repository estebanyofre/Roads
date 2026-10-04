# Verificación del prototipo

- Resultado: PASS.
- Unity: 6000.6.4f1
- UTC: 2026-10-03T21:36:54.1276105Z
- Anchos geométricos: 5, 10 y 12 m. Longitud: 30 m.
- Dos sendas simultáneas; desactivar una preserva la otra, el cartel y las líneas.
- Cambio de longitud preserva posición de señal dentro del tramo.
- Regenerar libera la malla anterior y recorta las líneas ante sendas activas.
- Curva circular teselada y longitud de arco verificadas.
- Conexión persistente propaga cambios aguas abajo; ciclos y perfiles incompatibles se rechazan.
- Estados por sección preservados: seco, húmedo con tierra y tierra.
- Perfil de asfalto compartido preservado y aplicado mediante MaterialPropertyBlock.
- Mapas técnicos normal, AO y máscara de charcos preservados; shader URP específico aplicado.
- Cobertura de charcos efectiva combina humedad y cobertura por sección sin instanciar materiales.
- Quince colliders de superficie preservados: calzada, veredas y cordones por sección.
- Escena reabierta: tres secciones conectadas, una curva, dos sendas y mallas presentes.

Pendientes: grafo ramificado, accesibilidad, colliders simplificados, presupuestos de rendimiento y HDRP.
