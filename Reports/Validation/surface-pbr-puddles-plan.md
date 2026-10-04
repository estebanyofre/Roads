# Plan de superficies PBR y charcos

**Estado:** contrato e incremento URP implementados como prototipo; gates AAA y HDRP pendientes.  
**Base auditada:** URP 17.6.0, Unity 6000.6.3f1, estado verificado al 2026-09-28.  
**Alcance:** definir el próximo incremento visual de Trama Roads sin declarar el prototipo como AAA.

## Estado real y límite del prototipo

La demo URP tiene mapas base de asfalto y vereda v1, mapas técnicos normal/AO derivados y controles de humedad, tierra y cobertura de charcos por sección. `RoadSurfaceProfile` está integrado a `RoadSection` y se aplica mediante un `MaterialPropertyBlock` reutilizado. El shader `Trama Roads/URP/Road Surface` consume una máscara espacial determinista, clear coat, suavidad, atenuación de micro normal y reflejo Fresnel configurable. No existe todavía una escena HDRP.

Los dos mapas base actuales son texturas generadas de 1254 × 1254 px. El control de bordes registrado mide diferencias normalizadas de 0,08 en asfalto y 0,08–0,09 en vereda; sirven para una demo, pero no aprueban repetición cercana de calidad AAA. El batching redujo la escena de 53 a 17 renderers. Hay 740 vértices renderizados y 636 vértices conservados en 47 MeshFilters fuente sin renderer. La línea base no mide tiempo de CPU/GPU ni draw calls reales.

Hay una brecha de portabilidad que debe resolverse en implementación: el perfil existente aplica slots mediante aliases de propiedades comunes y describe un único mapa de máscara, pero URP Lit y HDRP Lit no tienen un contrato idéntico para todos los canales ni para la activación de funciones del material. El `MaterialPropertyBlock` tampoco reemplaza keywords, opciones de workflow ni configuración del material.

## Contrato de mapas URP/HDRP

El asset de superficie define valores físicos neutrales y referencias a texturas. Un adaptador por pipeline los asigna a un material compartido URP o HDRP. Las texturas de datos se importan en espacio lineal, los colores base en sRGB y la repetición se expresa en metros. El tamaño en píxeles, filtrado, mipmaps, compresión y formato de normal se fijan por plataforma y quedan registrados con el recurso.

| Mapa canónico | URP Lit | HDRP Lit | Importación y autoría |
| --- | --- | --- | --- |
| Base color | Base Map | Base Color Map | sRGB activado; sin iluminación, sombra, brillos ni oclusión horneados. El alfa queda reservado salvo que el shader declare otro uso. |
| Normal | Bump Map, espacio tangente | Normal Map, espacio tangente | Tipo Normal Map; sin sRGB; orientación Y documentada. Usar BC5/BC7 según plataforma y comprobar la convención verde del pipeline. |
| Máscara empaquetada | Metallic + Occlusion; R metálico, G AO, B sin uso, A suavidad | Mask Map; R metálico, G AO, B máscara de detalle, A suavidad | Lineal, con alfa preservado. Para esta calzada dieléctrica, el metal debe ser casi cero y el AO no debe oscurecer falsamente la textura. |
| Altura, opcional | Height Map si el shader la utiliza | Height Map si el shader y el modo de desplazamiento la utilizan | Lineal, con amplitud física anotada. No incorporarla al primer shader de charcos sin justificar su coste y beneficio. |
| Máscara de charco | Entrada explícita del Shader Graph o función compartida | Entrada explícita del Shader Graph o función compartida | No reutilizar B silenciosamente: HDRP lo interpreta como máscara de detalle. La primera versión puede usar una textura de máscara compartida separada o una máscara procedural de bajo coste. |

El formato común de los tres primeros mapas permite compartir las imágenes fuente: el canal B es reservado en URP y tiene significado de detalle en HDRP. El adaptador debe comprobar que el detalle HDRP esté desactivado o preservar una máscara de detalle real. No se debe asignar una misma textura a aliases por nombre y asumir paridad visual. El material de cada pipeline debe declarar el workflow metálico, la fuente de suavidad y las opciones necesarias; el adaptador valida esas condiciones y muestra un diagnóstico si no se cumplen.

Las UV siguen metros y arco de camino. La repetición propuesta por defecto continúa siendo 3 × 3 m, compatible con la densidad actual `posición / 3`, pero no se fija como escala universal para todos los materiales. En curvas, la coordenada longitudinal usa distancia de arco; en secciones conectadas, la fase se propaga o se calcula de forma estable para no reiniciar las vetas y la máscara justo en el conector. Las máscaras de ruido también deben permanecer estables en la unión. La geometría actual es plana: el primer patrón de charcos será artístico, no una simulación de drenaje. Para charcos físicamente guiados faltan corona, pendientes transversales y datos de elevación/camber.

## Autoría y generación de pruebas

Cada material se entrega como un conjunto coherente: base color, normal, máscara y, cuando aporte algo visible, altura y máscara de charcos. Se conserva la fuente editable o el procedimiento reproducible junto a sus mapas exportados, prompt/procedencia, licencia, escala en metros, versión, fecha e import settings. La generación de base color existente no se considera una fuente automática válida de los mapas restantes: normal, suavidad y AO se derivan o crean con un proceso PBR y se revisan por canal antes de empaquetarlos.

La receta de validación futura prepara una escena de materiales con una carta neutra, una superficie plana y una sección recta y curva. Cada captura fija resolución, cámara, exposición, balance de blancos, tone mapping, intensidad/rotación de luces y reflexión disponible. La misma receta se ejecuta en URP y HDRP con materiales equivalentes; las capturas no se comparan por valor de píxel entre pipelines sin compensar sus diferencias de iluminación y exposición.

La matriz de superficies debe cubrir seco; mojado uniforme; suciedad; mojado más suciedad; charcos dispersos; charcos densos; charcos con suciedad; y cambios de estado en dos secciones conectadas. Incluye plano cercano, vista a nivel de calle y vista oblicua, además de el asfalto, la vereda y el encuentro con cordón. Se inspeccionan escala de árido/juntas, repetición, costuras en UV y conectores, detalle de normales, saturación y manchas que parezcan albedo horneado.

Antes de aceptar una textura se comprueba que las cuatro esquinas y bordes repitan a lo largo de los mipmaps, que la información se encuentre en los canales documentados, que no haya gradientes direccionales ni patrones reconocibles que delaten repetición y que la compresión no destruya los canales de datos. Se fija tamaño final después de medir calidad y memoria en los destinos acordados; 2K puede ser un candidato inicial, no una garantía AAA. El umbral actual de diferencia de bordes 0,08 se conserva como diagnóstico del prototipo, no como umbral de aprobación final.

## Charcos configurables y combinables por sección

El modelo mantiene los valores actuales de `wetness` y `dirtAmount` y agrega controles independientes de charcos. Ninguno representa un modo excluyente: un mismo tramo puede estar húmedo, sucio y tener charcos. El perfil de superficie da valores por defecto compartidos; cada `RoadSection` guarda sus valores o los hereda. La arquitectura aún no tiene reglas comunes por calle lógica, así que la herencia entre tramos conectados es una tarea futura y no debe fingirse con copias manuales.

Control implementado en el tramo:

- `puddleCoverage`, combinado con `wetness`; cero desactiva las pozas sin desactivar la película húmeda.

Controles futuros para arte final:

- semilla/fase estable y transición entre perfiles conectados;
- escala y variación de la máscara y fuerza de normal específica del agua;
- factor con que tierra/sedimento rompe o reduce la cobertura.

El perfil compartido ya controla máscara, borde suave, oscurecimiento, suavidad y el tinte/intensidad del reflejo Fresnel.

La implementación actual calcula `effectiveCoverage = wetness * puddleCoverage`; ese valor desplaza un umbral sobre la máscara y las regiones seleccionadas alcanzan la respuesta completa de agua. El material mezcla seco/húmedo/tierra y luego aplica charco localizado. Si `wetness` vale cero, no quedan charcos; con cobertura cero puede existir película húmeda sin pozas. La interacción explícita de sedimento sobre la forma de la poza sigue pendiente.

En tramos conectados con perfil y estado iguales, semilla, UV y máscara deben continuar sin cortes. Si un usuario cambia el estado por sección, la diferencia se conserva como override explícito y el editor puede ofrecer una zona de transición acotada en el conector. Una semilla distinta por tramo no se usa para esconder costuras.

## Estrategia visual sin instanciar materiales

Los materiales se crean como assets compartidos por pipeline y por familia de superficie. Los datos del tramo se aplican mediante un `MaterialPropertyBlock` reutilizable, sin acceder a `Renderer.material`, clonar un `Material` por sección ni reconstruir el bloque cada vez que cambia un slider. El perfil debe quedar integrado en el punto de generación y en el refresco del inspector, con una política clara de propiedad/merge del bloque.

Los controles por sección se limitan a unos pocos valores uniformes; las variaciones de humedad y charcos se resuelven espacialmente con la máscara en el shader. Así se evita generar un renderer por poza. Para una cadena grande se mide si esos property blocks conservan el comportamiento de batching deseado; no se da por hecho que la ausencia de instancias de material equivalga a cero coste. Cuando haga falta, se comparan bloques por renderer, geometría combinada por estado compatible e instancing, respetando culling por zonas.

El primer prototipo de charcos recomendado es opaco y usa una máscara estable en el shader del asfalto para variar localmente color, suavidad y normal. Evita transparencia, geometría coplanar y ordenamiento de transparencias. La apariencia depende de un entorno de reflexión legible; elevar suavidad con una escena sin luces/reflejos sólo produce asfalto oscuro, no agua convincente.

## Shader Graph, shader y Decal

| Enfoque | Ventaja | Coste/riesgo | Uso propuesto |
| --- | --- | --- | --- |
| Shader Graph Lit por pipeline | Permite mezclar base color, normal, suavidad y máscara dentro del renderer vial; no agrega geometría ni proyectores por poza. Es inspeccionable por artistas. | Los graphs URP y HDRP son assets distintos; pueden aumentar instrucciones, lecturas de textura y variantes. Hay que mantener las mismas entradas y comprobar el resultado en ambos. | Recomendado para el primer prototipo espacial integrado. Extraer funciones HLSL comunes sólo cuando la lógica quede estable. |
| Shader HLSL propio | Control fino de canales, keywords, ramas, precisión e integración de la máscara; permite compartir funciones matemáticas. | Mantención y depuración más exigentes; compilación y compatibilidad explícitas en cada pipeline y versión de Unity. | Elegido para el prototipo URP. Compila en URP 17.6.0; falta variante/adaptador HDRP y presupuesto medido. |
| Decal / Decal Projector | Bueno para manchas localizadas diseñadas a mano y daños hero; HDRP permite afectar color, normal y suavidad con material decal. | Configuración y soporte difieren por pipeline; proyectores solapados agregan coste, requieren límites y pueden recortar o deformar sobre curvas. No garantizan continuidad de una calzada larga. | No recomendado como sistema masivo de pozas. Evaluarlo para detalles manuales de pocas unidades, tras probar URP y HDRP. |
| Malla superpuesta | Control geométrico y material simple. | Riesgo de z-fighting, renderer y collider accidental, cortes en curva y más objetos que generar, guardar y deshacer. | Sólo para una excepción artística justificada; no como solución base. |

## Validaciones visuales, día/noche y rendimiento

Las capturas automatizadas actuales incluyen día, noche controlada y primer plano con entorno de reflexión temporal registrado. Confirman máscara y legibilidad, pero aún faltan día nublado, luminarias/faros, reflection probes de producción y evaluación con/sin sombras. El test final debe comprobar que el material seco conserve árido legible, que la película húmeda no parezca plástico y que los charcos destaquen bajo luces rasantes sin parecer emisión o espejo negro.

La medición de rendimiento requiere un build y hardware objetivo fijados, Unity Profiler y Frame Debugger o métricas equivalentes por pipeline. Se compara la misma escena seca y con charcos dispersos/densos, resolución y calidad iguales, anotando CPU, GPU, draw calls, pases, variantes, memoria de texturas y renderers. La línea base estática actual de 17 renderers sirve para seguir complejidad de jerarquía, pero no prueba presupuesto de frame. Se miden una sección simple, la demo conectada y un barrio representativo; las propuestas actuales de hasta 8 renderers por recta de 30 m y 8 materiales son límites provisionales aún sin ratificar. El objetivo de frame y la plataforma tienen que quedar acordados antes del gate de rendimiento.

La regeneración y reapertura de escena no deben clonar materiales, perder bloques ni cambiar albedo/estado. Los cambios en inspector deben poder deshacerse; la salida debe ser determinista para iguales parámetros y semilla. Después de capturar se revisan costuras entre secciones, parpadeo, manchas que cruzan veredas/cordones y diferencias por cambio de pipeline.

## Fases pequeñas y gates

| Fase | Entrega acotada | Aceptación |
| --- | --- | --- |
| 1. Cerrar contrato | Perfil neutral, aliases por pipeline, import settings y validador/documentación de canales. | Un recurso de prueba muestra los valores esperados en URP; ningún slot con significado dudoso se enlaza automáticamente. El perfil se integra a `RoadSection` sin clonar materiales. |
| 2. Cerrar el set PBR URP | Revisar escala y seamless; crear normal y máscara coherentes para asfalto y vereda; conservar procedencia. | Los mapas pasan inspección de canales, escala, seams y mipmaps; seco se ve correcto bajo las tres condiciones de día/noche definidas. |
| 3. Variantes de estado URP | Aplicar perfil, humedad y tierra combinadas por sección, con bloques reutilizables y Undo/regeneración coherentes. | Se captura la matriz seca/húmeda/sucia; dos secciones mantienen independencia y mismo estado unido sin saltos; contador de instancias de material no aumenta al regenerar. |
| 4. Máscara de charcos URP | Máscara determinista en shader, controles mínimos de sección y preview del editor. | Cobertura cero reproduce el tramo húmedo sin pozas; combinaciones húmedo+tierra+charco funcionan a la vez; curva y conectores no exponen cortes obvios. |
| 5. Gate visual y coste | Comparativa de capturas, medición de build y presupuesto fijado por hardware. | Capturas y métricas son reproducibles; se aprueba legibilidad de día/noche y coste de la densidad acordada. Los fallos visuales tienen muestras de referencia y registro. |
| 6. Adaptador HDRP | Proyecto consumidor separado, materiales y shader graph HDRP equivalentes. | Importación limpia, misma escena lógica sin shader rosa, canales verificados y matriz visual equivalente documentada. No se afirma igualdad exacta de píxeles entre pipelines. |
| 7. Gate AAA | QA de escala, repetición cercana, curvas, perfiles combinados, plataforma objetivo y paquete distribuible. | Se cierran los gates de calidad visual, rendimiento, soporte URP/HDRP, instalación y procedencia. Una demo aislada no basta para declarar la librería AAA. |

## Qué es prototipo y qué falta para AAA

| Área | Prototipo actual | Falta para AAA |
| --- | --- | --- |
| Texturas | Base color, normal/AO técnicos y máscara artística v1 con procedencia y hashes. | Set PBR coherente y medido, seams de calidad cercana, resolución/formato por destino y desgaste controlado. |
| Respuesta ambiental | Perfil compartido integrado; humedad, tierra y charcos combinables por sección mediante bloques reutilizados. | Calibración artística/física, herencia por calle lógica, transiciones y paridad HDRP. |
| Charcos | Máscara y shader URP funcionales; clear coat, suavidad, micro normal y Fresnel; capturas día/noche/primer plano. | Bordes/sedimento/normales de agua, continuidad larga, reflection probes finales y coste de build. El drenaje físico necesita geometría y pendientes que hoy faltan. |
| Pipelines | URP 17.6.0, aprobado como prototipo visual. | Adaptador y escena HDRP, pruebas de canal/función por versión, materiales equivalentes y flujo limpio de instalación. |
| Rendimiento | Batching validado: 53 → 17 renderers; geometría renderizada y fuente medidas por separado. | Eliminar duplicación innecesaria, presupuesto por hardware, CPU/GPU/draw calls/memoria y escena de barrio. |

**Estado al actualizar este plan:** perfil, shader, máscara, batching y capturas están implementados y validados en Unity. Permanecen abiertos el set PBR final/seamless, continuidad y arte final de charcos, perfilado de build, presupuesto por hardware y proyecto HDRP.

## Referencias de trabajo

- Estado y fases: [PLAN_IMPLEMENTACION.md](../../PLAN_IMPLEMENTACION.md), [aaa-readiness.md](aaa-readiness.md), [performance-baseline.md](performance-baseline.md).
- API y contrato actual: [README.SurfaceProfiles.md](../../Packages/com.tramaroads.core/README.SurfaceProfiles.md), `Packages/com.tramaroads.core/Runtime/RoadSurfaceProfile.cs` y `RoadSection.cs`.
- Procedencia y diagnóstico de repetición: [AssetProvenance.md](../AssetProvenance.md).
- Unity Manual: [URP Lit channel-packed textures](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/shaders-in-universalrp-channel-packed-texture.html) y [HDRP Mask Map and Detail Map](https://docs.unity3d.com/Packages/com.unity.render-pipelines.high-definition@10.4/manual/Mask-Map-and-Detail-Map.html). Confirmar rutas y opciones contra la versión de HDRP elegida al implementar.
