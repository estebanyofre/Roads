# Comparación localizada de charcos HDRP

- Resultado: PASS.
- Shader: Trama Roads/HDRP/Road Surface.
- Cámara y sol: mismos objetos, transformaciones y parámetros en ambas capturas.
- Estado de superficie: humedad 0,780, tierra 0,080; solo cambió la cobertura localizada de 0,562 a 0 y de vuelta.
- Resolución: 1280×720; tolerancia por canal: 8/255.
- Bounds proyectado del asfalto: 39032 píxeles; cambio dentro (>0/>2/≥8): 4909/1736/357 píxeles; ≥8 equivale a 0,91%.
- Cambio fuera (>0/>2/≥8): 26658/25/0 píxeles.
- Máxima diferencia por canal en la imagen: 13/255.
- Capturas de extremo con máscara blanca, coverage 0/1 y darkening 1: hdrp-puddle-debug-coverage-0.png y hdrp-puddle-debug-coverage-1.png.
