# Entrega local 0.3.0-preview.1 — 2026-10-28

Implementación funcional verificada de rulos, ramales, rotondas y sectores. **322/322 pruebas por pipeline**, sin fallos ni omisiones, desde Core reinstalado por tarball en consumidores URP/HDRP. Creación y funciones anteriores PASS. Los hashes del Core instalado coinciden con el tarball entregado.

Windows64: builds completa y por sectores PASS en ambos pipelines. El player verifica carga/descarga asíncrona, disponibilidad, desplazamiento del origen y cierre/destrucción con operaciones pendientes. El horneado comprueba clipping, UV/normales, materiales y estados físicos/visuales, piezas atómicas, reapertura y rollback.

Los ejemplos de 10 km y sus capturas son técnicos. Las cuatro rotondas son fixtures separados de la autopista. El benchmark recorre una trayectoria acelerada de puntos de vista y no simula conducción.

## Medición renderizada

Ryzen 7 4800H, RTX 3050 Laptop, Direct3D 11, 1920 × 1080, URP/HDRP 17.6.0 y Unity 6000.6.7f1. Ventanas visibles autorizadas por el usuario. Perfil PC URP a escala 1; resolución dinámica HDRP desactivada. Cada combinación día/noche y seco/mojado registra 600 frames renderizados y al menos 300 muestras GPU únicas por pasada.

| Pipeline | Escena | Frame p95 máximo | GPU p95 máximo | Llamadas de dibujo medias | Pausas >50 ms |
| --- | --- | ---: | ---: | ---: | ---: |
| URP | Completa | 8.242 ms | 0.741 ms | 166.0–197.9 | 0 |
| URP | Sectores | 7.832 ms | 0.756 ms | 50.9–63.6 | 0 |
| HDRP | Completa | 12.027 ms | 3.107 ms | 211.1–211.1 | 1 |
| HDRP | Sectores | 11.271 ms | 3.020 ms | 74.3–74.3 | 0 |

**El objetivo de frame de 16,67 ms se observó en todos los escenarios de esta escena de referencia.** Esto no certifica los 2 ms CPU / 4 ms GPU incrementales: restar percentiles de pasadas independientes no estima el percentil incremental. Faltan replay pareado, control de residencia y comprobación/calibración visual de los estados nocturno y mojado. CPU incluye esperas; memoria son instantáneas de asignación de Unity y las pausas contabilizan frames completos. No se declara aprobado el rendimiento de un juego AAA con arte y carga finales.

## Archivos

- [Aceptación estructurada y resultados](acceptance.json), [integridad del ZIP](bundle.json).
- [Pruebas URP](urp/upm-urp-editmode-results.xml), [pruebas HDRP](hdrp/upm-hdrp-editmode-results.xml).
- [Instalación URP](urp/upm-urp-proof.json), [instalación HDRP](hdrp/upm-hdrp-proof.json).
- [Ciclo y límites](../../../../CICLO_AUTOPISTAS_ROTONDAS.md).
- [Preview ZIP](../../../../Releases/TramaRoads-0.3.0-preview.1.zip).

Los informes completos de rendimiento, streaming, builds y horneado se conservan en `Reports/Validation/highway-*`; 22 capturas técnicas en `Reports/VisualQA/highway-*` y seis ejemplos instalados junto a esta evidencia.

Para repetir la medición visible: `Tools/RunHighwayBenchmark.ps1 -Pipeline urp -ShowWindow`, o `hdrp`; agregar `-Streamed` para sectores. El modo oculto puede no renderizar y no acredita FPS.

Pendientes: certificación del presupuesto incremental, calibración ambiental y aprobación visual AAA. No se publicó ni se hizo push.
