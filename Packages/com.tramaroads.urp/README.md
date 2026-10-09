# Trama Roads URP

Version 0.2.0-preview.1. Includes the surface and pooled road VFX shaders; install matching Core first. The Spanish user manual is included in Core at Documentation~/UserManual.md. Materials remain development examples, without final AAA approval.

Optional URP visual assets for com.tramaroads.core. This package includes the Trama Roads URP road surface shader, the example asphalt surface profile, and the asphalt, sidewalk, curb, marking, sign, and context-ground materials.

Install com.tramaroads.core and this package in a clean Unity project using Unity 6000.6.4f1 and URP 17.6.0. The shared source textures live in Core at Runtime/Art/Textures; the package materials and profile reference them by GUID. The package does not select or replace the project's render pipeline, create scenes, or include demo builders.

Do not add this package to the existing in-repository URP demo project while its matching assets remain under Assets/TramaRoads. Those legacy copies use the same historical GUIDs. Keep that project on its current assets or perform an explicit migration first.
