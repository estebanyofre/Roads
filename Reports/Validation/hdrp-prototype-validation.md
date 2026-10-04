# Verificación del prototipo HDRP

- Resultado estructural: PASS.
- Unity: 6000.6.4f1
- UTC: 2026-10-03T21:41:57.3100656Z
- Pipeline: HDRP 17.6.0 con HDRenderPipelineAsset asignado.
- Paquete local: com.tramaroads.core.
- Escena: tres secciones conectadas, una curva, dos sendas y límite de 40 km/h.
- Materiales: shader HDRP propio de Trama Roads sin shader de error; perfil compartido aplicado por MaterialPropertyBlock.
- Charcos: máscara y propiedades locales configuradas por MaterialPropertyBlock; la comparación visual se registra en hdrp-puddle-localization.md.
- Adaptador: remapeo de suavidad HDRP verificado para MaskMap.
