# Trama Roads — cierre de superficies y cocheras

**Fecha:** 2026-10-03. **Resultado:** PASS como prototipo funcional; aprobación AAA pendiente.

Implementación con agentes Luna Max y revisión de integración por el agente principal. Unity 6000.6.4f1, URP/HDRP 17.6.0, Windows/D3D11. Los consumidores separados reutilizaron sus Library; la importación desde cero del ciclo anterior es evidencia histórica.

## Cambios verificados

- Varias entradas de cochera por sección y lado, con apertura de cordón, rampa de vereda, transiciones y collider; siguen el recorrido 3D. Datos vacíos/null conservan el comportamiento anterior. Los intervalos inválidos mantienen la última geometría válida.
- Inspector con lados, metros y ayudas; rangos técnicos: apertura ≥0,5 m, transición por extremo ≥0,1 m, altura exterior 0–0,12 m. No son normas argentinas ni una aprobación de accesibilidad.
- Shader HDRP propio con máscara localizada, suavidad, normal atenuada y coat. Comparte la respuesta entre ForwardOnly, DepthForwardOnly y MotionVectors; sombras/META usan pases Lit oficiales. HDRP/Lit queda como fallback sin charcos localizados.
- Shader URP con luces adicionales Forward+ y sin emisión artificial de charcos. Los nombres serializados ReflectionTint/Strength se preservan, ahora como un tinte suave del albedo iluminado.
- Rig nocturno ampliado: seis luces de calle, iluminación bajo puente y menor separación en túneles. Mejora comprobada mediante capturas, sin declarar paridad fotométrica.
- Albedo asfalto v2 generado con imagegen, compartido y repetido a 2 m; dimensiones reales 1254², prompt/procedencia/hash conservados. Fuentes v1 preservadas.

## Aceptación

| Comprobación | Resultado / evidencia |
| --- | --- |
| EditMode | **112/112 PASS**, 0 fallos/omitidas; XML final 21:42:08–21:42:14 UTC. Conserva las 28 originales y añade seis casos de cocheras |
| Cadena original | Verify URP/HDRP PASS; escenas, señales, materiales y perfil compartido conservados |
| Barrio URP/HDRP | Network y creación desde conector PASS; 16 secciones, 996 m, 9 estructuras, cinco entradas |
| Red equivalente | Fingerprint común `0BD02E43C8EFA81F0E1C5A94CF1A45CD1D929B39230B255A2EB19771B43EB83E`; compara centrolineas/carriles, no todas las mallas ni píxeles |
| Charcos HDRP | Sólo cambia cobertura: 357 píxeles interiores con Δ≥8/255, 0 exteriores; extremo con máscara blanca: 6422 interiores y 0 exteriores |
| Capturas | 40 PNG de barrio: ocho vistas día/noche y cuatro estados por pipeline; cadena anterior recapturada; calibración sRGB PASS |
| Estados independientes | Seco/húmedo, seco/tierra y húmedo/charcos muestran cambios visibles en ambos pipelines; `surface-state-comparison.json` |
| Windows64 Development | URP PASS: 195.862.144 bytes, 3 advertencias. HDRP PASS: 228.213.446 bytes, 1 advertencia |
| Render standalone | 240 callbacks por pipeline, PNG no uniforme y contribución visible de calzada; GPU/draw calls no disponibles |
| CPU del envío media/p95 | URP 0,872/1,015 ms; HDRP 1,906/2,234 ms. No son tiempo GPU ni FPS |
| Demos principales | 74 archivos URP y 84 HDRP sincronizados, hashes iguales y 0 GUID sin resolver en el YAML copiado; alcance en `network-demo-sync.json` |

La comparación localizada mantiene cámara, sol, humedad y tierra. Usa un rectángulo proyectado de asfalto de 39.032 píxeles y tolerancia por canal, no una máscara exacta. Demuestra respuesta visible, no fidelidad SSR ni materiales de producción. Ver `hdrp-puddle-localization.md` y `hdrp-forward-passes-audit.md`.

Complejidad compartida: 811 MeshRenderers, 92.848 instancias de triángulos, 523 mallas únicas y 3.052.728 bytes de mallas, incluyendo fuentes y todos los LOD/proxies. Reconstrucción de red editor: URP 1092,74 ms / HDRP 1121,21 ms; nueve estructuras: 663,39 / 655,05 ms. Son muestras sin control de carga externa, no presupuestos.

Las muestras CPU finales se ejecutaron por separado después de cerrar los editores. Una muestra URP coincidió con la compilación HDRP y se descartó del informe final; está archivada como `urp-benchmark-overlapped-hdrp-build.*`.

## Límites y pendientes

Los rebajes son funcionales; faltan contexto de garajes, recorrido integral y accesibilidad. HDRP nocturno conserva áreas oscuras en conducción y bajo puente. Las luces puntuales no tienen sombras locales. La máscara de charcos repite a 2 m; el albedo v2 no está certificado seamless y sus normal/AO de v1 son provisionales.

Los floats adicionales HDRP están fuera del buffer Lit: el shader no es compatible con SRP Batcher y MaterialPropertyBlock también lo excluye. Coat usa la rugosidad SSR fija estándar HDRP. Hay advertencias de importación del shader antes de inicializar el pipeline y una de registro del sistema de reflexión HDRP al iniciar el player; el shader calentado funciona y los renderizados se verificaron. URP informa shaders de efectos inactivos eliminados de la build. No se declara un cierre sin advertencias.

La comprobación de GUID cubre Trama y referencias directas de los archivos copiados, no todos los campos transitivos del template. [urp-template-reference-audit.md](urp-template-reference-audit.md) registra cuatro subassets huérfanos de perfil y siete campos obsoletos de recursos de probes en `Assets/Settings` URP, con GUIDs sin resolver. El runtime tiene recursos reemplazo; limpiar/importar esas referencias sigue pendiente y no se declara cero referencias rotas globales. La instalación del paquete publicado en otro equipo sigue pendiente.

Continúan transiciones de ancho/carriles, finales de calle, tipos de vereda por sección, previsualización/parámetros del menú, dividir/unir, PBR final, partición/LOD y presupuesto GPU en hardware objetivo, normativa argentina y publicación gratuita.

## Continuar

Leer `PLAN_IMPLEMENTACION.md` y `CICLO_SUPERFICIES_COCHERAS.md`. No repetir pruebas/builds sin nuevos cambios o fallos. Históricos en `Reports/Validation/History/2026-10-03-before-surfaces-cycle` y `Reports/VisualQA/History/2026-10-03-before-surfaces-cycle`.

Guías del paquete: `README.Driveways.md`, `README.SurfaceProfiles.md` y `README.HDRP.md`. `Tools/Sync-ValidatedDemos.ps1` copia sólo los assets enumerados y comprueba hashes/referencias después de la validación; no copia Library ni borra contenido del usuario.
