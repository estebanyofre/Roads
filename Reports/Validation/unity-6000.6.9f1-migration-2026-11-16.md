# Migración a Unity 6000.6.9f1

Fecha: 2026-11-16. Editor: 6000.6.9f1, revisión 8c45277fb9c5.

Los proyectos URP y HDRP, los mínimos de los tres paquetes y las herramientas de aceptación se actualizaron a esta versión. URP/HDRP permanecen en 17.6.0. Las evidencias de versiones anteriores se conservan.

- URP: 351/351 pruebas EditMode aprobadas, sin omisiones; salida 0. [Resultados](editmode-unity-6000.6.9f1-urp.xml) · [Log](unity-6000.6.9f1-urp-tests.log).
- HDRP: 351/351 pruebas EditMode aprobadas, sin omisiones; salida 0. [Resultados](editmode-unity-6000.6.9f1-hdrp.xml) · [Log](unity-6000.6.9f1-hdrp-tests.log).
- La compilación advierte que FindFirstObjectByType está obsoleto en RoadStreamingAcceptanceDriver; no impidió ejecutar la suite.

No se regeneraron ni validaron tarballs, ZIP o builds de jugador en esta migración. Las entregas anteriores siguen siendo evidencia de su versión original.