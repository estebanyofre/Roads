# Ciclo de legibilidad nocturna

## Diagnóstico de las capturas anteriores

Las imágenes HDRP de peatón, conducción y vista elevada pierden casi todo el barrio en negro. En el túnel aparecen algunos focos de techo, pero la calzada, los bordes y la continuidad de la bóveda se leen poco. URP conserva un horizonte azul y parte de la geometría exterior; el pavimento sigue oscuro y el túnel concentra halos pequeños en el techo. La vista del bajo puente no tenía una fuente dedicada.

## Ajustes del rig compartido

| Zona | Rig anterior | Rig implementado |
| --- | --- | --- |
| Túnel | 6.000 lm, alcance 12 m, cada 9 m | 9.000 lm, alcance 16 m, cada 6 m |
| Calles | 3 luminarias, 12.000 lm, alcance 24 m | 6 luminarias, 18.000 lm, alcance 30 m; se cubren el cruce peatonal y la aproximación norte del cruce X |
| Bajo puente | Sin fuente dedicada | 2 fuentes de 7.000 lm, alcance 18 m, a 16 m de separación bajo el tablero |

En HDRP los puntos usan `LightUnit.Lumen`; su intensidad interna para estos ejemplos se calcula como flujo dividido por `4π` para obtener candelas. En URP se mantiene la aproximación visual existente de `lumens / 2500` para la intensidad unitaria. Es un ajuste de la demo y no afirma equivalencia fotométrica entre pipelines.

La configuración nocturna de HDRP sigue usando EV100 4,5, sol de 0,2 lux y multiplicador de cielo 20. No se sube la exposición ni la luz ambiental. Las nuevas fuentes locales buscan solapar iluminación en el túnel y alcanzar las superficies peatonales, el tramo de conducción junto al cruce X y la calzada/soffit bajo el puente.

## Validación del prototipo

El barrio URP se regeneró y sus capturas ya se revisaron. La revisión detectó que el shader de asfalto omitía la variante `_CLUSTER_LIGHT_LOOP` necesaria para las luces adicionales de Forward+ en URP 17.6.0; se agregó esa variante. También se retiró la emisión artística de charcos y se integró la textura de asfalto v2. Por eso la comparación incluye varios cambios y no aísla el efecto de las luminarias.

En la región inferior central de las capturas URP, la luminancia sRGB media de peatón/conducción/bajo puente/túnel pasó de 0,114/0,015/0,097/0,044 a 0,160/0,068/0,123/0,124. La fracción de píxeles casi negros (<0,01) pasó de 55/95/52/79 % a 0 % en esas cuatro regiones. Son medidas de PNG, no lux ni una máscara exacta del pavimento. Ver `Reports/Validation/night-visual-comparison.json` y su script de lectura `Tools/inspect_visual_cycle.py`.

HDRP también se regeneró y revisó con el shader propio corregido. En peatón/conducción/bajo puente/túnel, la luminancia sRGB media pasó de 0,076/0,0003/0,0002/0,017 a 0,115/0,018/0,014/0,081. Las fracciones casi negras pasaron de 33/99/100/51 % a 12/45/56/0,6 %. El túnel muestra claramente calzada y envolvente; conducción y bajo puente siguen oscuros y requieren una solución artística mejor.

Los puntos siguen sin sombras locales ni luminarias artísticas finales; más luces agregan coste que se debe medir. La comparación verifica una mejora de legibilidad del prototipo, pero la aceptación visual AAA y la equivalencia fotométrica entre pipelines siguen pendientes.
