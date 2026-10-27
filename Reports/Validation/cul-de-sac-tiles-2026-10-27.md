# Baldosas del cul-de-sac

Fecha: 2026-10-27. Unity: 6000.6.7f1. Corrección del tamaño y continuidad de las baldosas entre la calle y el retorno mostrado por el usuario.

La vereda de RoadSection usa una repetición de textura por cada 3 m. El cul-de-sac usaba una por metro, haciendo sus cuadros tres veces más pequeños. Además, el retorno comenzaba sus coordenadas longitudinales en cero; cuando la longitud del tramo no era un múltiplo del período de textura, el patrón saltaba en la unión.

RoadEndCap ahora usa la misma escala de 3 m y suma la estación del conector a la proyección del marco 3D. La vereda exterior, isla y anillo comparten esa escala. Se regeneran las tangentes de las mallas para el sombreado de sus materiales.

## Verificación

| Corrida URP | Resultado | Evidencia |
| --- | --- | --- |
| Reproducción del defecto | Cinco casos fallan: escala y continuidad en Start/End, recta/curva con pendiente | [XML anterior](cul-de-sac-tiles-before.xml), [log](cul-de-sac-tiles-before.log) |
| Corrección de escala aislada | Tres casos aprobados; los dos End aún detectan el desfase longitudinal | [XML intermedio](cul-de-sac-tiles-scale-only.xml), [log](cul-de-sac-tiles-scale-only.log) |
| Corrección completa y regresiones | **49/49 aprobadas**, cero fallos/omisiones; salida 0 | [XML final](cul-de-sac-tiles-after.xml), [log](cul-de-sac-tiles-after.log) |

La corrida final incluye RoadCulDeSacEditModeTests, RoadEndCapEditModeTests, RoadEndCapVariantsEditModeTests y RoadSidewalkMaterialEditModeTests. Los casos nuevos comparan el tamaño físico de repetición con la malla real de la calle y las UV de ambos bordes de ambas veredas en la unión, con cap transformado, recta, curva de 35 grados y pendiente.

El control de la ventana HDRP abierta fue detenido por el usuario con Esc antes de reconstruir la pieza. Para aplicar la corrección al retorno ya generado, seleccionar su objeto con RoadEndCap y pulsar **Build / update end cap**; luego guardar la escena. La escena abierta conserva sus cambios. No se realizó una comprobación visual posterior en esa ventana ni se regeneró el ZIP de distribución en este ajuste.
