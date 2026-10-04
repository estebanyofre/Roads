# Trama Roads — importación limpia

**Registro actualizado:** 2026-10-03. **Ejecución:** 2026-10-02 UTC. **Resultado:** PASS URP/HDRP. Unity 6000.6.4f1, SRP 17.6.0, Direct3D 11.

Se crearon `Unity/TramaRoadsURPCleanAcceptance` y `Unity/TramaRoadsHDRPCleanAcceptance` copiando únicamente Assets, Packages y ProjectSettings de los consumidores de trabajo. No tenían Library, Temp, Logs ni UserSettings antes de iniciar Unity. Ambos resuelven el mismo paquete local `Packages/com.tramaroads.core`; no es aún una prueba de descarga de un paquete publicado ni de una instalación en otro equipo.

La primera importación URP detectó la dependencia faltante de `com.unity.modules.imageconversion` para `Texture2D.EncodeToPNG` en el benchmark. Se añadió el módulo integrado 1.0.0 al manifiesto del Core y se repitió la validación correctamente. HDRP ya incluía ese módulo. No se agregaron dependencias de ensamblados URP/HDRP al núcleo.

| Comprobación | URP | HDRP |
| --- | --- | --- |
| Importación y compilación del paquete | PASS tras corregir la dependencia | PASS |
| Reconstrucción de red y nueve estructuras | PASS | PASS |
| Creación desde conector de calle/X, materiales y Undo | PASS | PASS |
| Capturas de día/noche, siete cámaras | 14 PNG | 14 PNG |
| Calibración sRGB | PASS | PASS |
| Fingerprint de línea central/carriles | Igual | Igual |
| Suite EditMode completa, incluido sentido de curvas desde Start y conservación de LOD estructural | 106/106 PASS, 0 omitidas | No ejecutada en este consumidor |

La primera regresión tras importar tuvo 104/104 PASS. Después de reparar el último LOD se reconstruyó y revalidó el código en estas mismas copias; la suite final ampliada se ejecutó de 23:54:17 a 23:54:24 UTC y tuvo 106/106 PASS. Esta repetición final usó la Library recién creada por la importación inicial. Ver [resultados XML](editmode-results.xml), [red URP](network-structures-urp.md), [red HDRP](network-structures-hdrp.md), [flujo URP](connection-workflow-urp.md), [flujo HDRP](connection-workflow-hdrp.md) y [capturas](../VisualQA/README.md).

Fingerprint común: `0BD02E43C8EFA81F0E1C5A94CF1A45CD1D929B39230B255A2EB19771B43EB83E`. Es una comparación de muestras de línea central y cantidad de carriles; no de todos los vértices o píxeles.

Durante la pausa cambió la instalación: solo está disponible Unity 6000.6.4f1 y ambos consumidores principales ya indican esa versión. No se modificaron sus versiones para esta prueba. Los wrappers resuelven la versión del proyecto y admiten `-EditorPath` explícito. La evidencia anterior de 6000.6.3f1 permanece en [History/2026-10-02-unity-6000.6.3](History/2026-10-02-unity-6000.6.3).

Comandos usados desde la raíz del workspace, con Unity cerrado en cada consumidor:

```powershell
.\Tools\Invoke-Unity.ps1 -Action Network -ProjectPath .\Unity\TramaRoadsURPCleanAcceptance -EditorPath 'C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe'
.\Tools\Invoke-Unity-HDRP.ps1 -Action Network -ProjectPath .\Unity\TramaRoadsHDRPCleanAcceptance -EditorPath 'C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe'
.\Tools\Invoke-Unity.ps1 -Action Tests -ProjectPath .\Unity\TramaRoadsURPCleanAcceptance
```

La importación limpia verifica estos consumidores locales. Materiales finales, calidad AAA, distribución pública y rendimiento en hardware objetivo siguen pendientes.
