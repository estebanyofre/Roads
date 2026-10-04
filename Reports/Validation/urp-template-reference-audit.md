# URP template reference audit

**Scope:** read-only audit of the 11 unresolved GUIDs reported under `Unity/TramaRoadsURP/Assets/Settings`. No Unity import or runtime check was run, and no assets were changed.

## Findings

The 11 references fall into two different cases; they should not be treated as one global dependency failure.

### Four missing VolumeComponent scripts: orphan subassets

`UniversalRenderPipelineGlobalSettings.asset:415-418` points the active `URPDefaultVolumeProfileSettings` at `DefaultVolumeProfile.asset` (profile GUID `ab09877e2e707104187f6f83e2f62510`). The four serialized component documents below have missing script GUIDs, but their local file IDs are absent from the profile root's `components` list at `DefaultVolumeProfile.asset:451-465`. They therefore are not members of the default volume profile through its serialized component list.

| Subasset name | Missing script GUID | Local file ID | Asset line |
|---|---|---:|---:|
| `OutlineVolumeComponent` | `60f3b30c03e6ba64d9a27dc9dba8f28d` | `-7750755424749557576` | 78-79 |
| `TestAnimationCurveVolumeComponent` | `0fd9ee276a1023e439cf7a9c393195fa` | `-7274224791359825572` | 119-120 |
| `OasisFogVolumeComponent` | `5a00a63fdd6bd2a45ab1f2d869305ffd` | `-5139089513906902183` | 264-265 |
| `TestVolume` | `74955a4b0b4243bc87231e8b59ed9140` | `4251301726029935498` | 836-837 |

None of those script GUIDs resolves to a `.meta` file in the main URP project's `Assets` or `Library/PackageCache`, or in `TramaRoadsURPCleanAcceptance`. The same serialized subassets occur in the installed URP package's `Editor/Volume/DefaultVolumeProfile.asset` and in a Shader Graph sample profile, which supports that these are inherited template/sample documents. This does **not** prove the Unity importer silently ignores unknown-script orphan documents: it may still report missing-script/import warnings.

### Seven unresolved fields in legacy probe-resource data

`PC_Renderer.asset:21-34` serializes these unresolved resource references:

| Legacy field | GUID | Asset line |
|---|---|---:|
| `probeVolumeDebugShader` | `e5c6678ed2aaa91408dd3df699057aae` | 22 |
| `probeVolumeFragmentationDebugShader` | `03cfc4915c15d504a9ed85ecc404e607` | 24 |
| `probeVolumeOffsetDebugShader` | `53a11f4ebaebf4049b3638ef78dc9664` | 26 |
| `probeVolumeSamplingDebugShader` | `8f96cd657dc40064aa21efcc7e50a2e7` | 28 |
| `probeSamplingDebugMesh` | `57d7c4c16e2765b47a4d2069b311bffe` | 30 |
| `probeSamplingDebugTexture` | `24ec0e140fb444a44ab96ee80844e18e` | 32 |
| `probeVolumeBlendStatesCS` | `b9a23f869c4fd45f19c5ada54dd82176` | 34 |

These are not missing component scripts. `PC_Renderer` is a renderer data asset referenced by `PC_RPAsset.asset:20`; the latter is assigned to a quality tier in `ProjectSettings/QualitySettings.asset:105`. The old `ProbeVolumeResources` container and its seven fields are still declared, but marked `[Obsolete]` in URP 17.6 at `Library/PackageCache/com.unity.render-pipelines.universal@b0678dfc9e21/Runtime/Deprecated.cs:255-305`. The source marks six debug resources as moved to `ProbeVolumeDebugResources` and the blend compute shader as moved to `ProbeVolumeRuntimeResources`.

The current global settings asset contains those replacement resource groups with local resource GUIDs (`UniversalRenderPipelineGlobalSettings.asset:461-490`). The current runtime paths read `ProbeVolumeDebugResources` / `ProbeVolumeRuntimeResources` from `GraphicsSettings` (`Library/PackageCache/com.unity.render-pipelines.core@285af6b8c83f/Runtime/Lighting/ProbeVolume/ProbeReferenceVolume.Debug.cs:384-412`, `ProbeBrickPool.cs:681`); URP's renderer reads `UniversalRenderPipelineDebugShaders` (`Library/PackageCache/com.unity.render-pipelines.universal@b0678dfc9e21/Runtime/UniversalRenderer.cs:437-438`). A search of URP 17.6 runtime C# found `probeVolumeResources` only in its obsolete declaration, not as a current consumer.

That supports classifying these seven values as unresolved legacy serialized data superseded by populated current settings, rather than active resource inputs. Since the renderer asset is still referenced by a configured pipeline asset, the unresolved nested references remain an editor/import/inspector risk until checked in Unity.

## Validation scope and pending check

`Tools/Sync-ValidatedDemos.ps1:102` explicitly limits its GUID reference check to copied YAML and says the template's `Assets/Settings` is preserved; it does not validate every transitive serialized field of template/dependency assets. These findings predate and sit outside the copied demo YAML check. They must not be reported as evidence that all clean dependencies or all template references have zero unresolved GUIDs.

Pending, without changing the template assets: check a Unity import/inspector/console for warnings from the four orphan missing-script subassets and seven unresolved obsolete field values, and confirm the current volume profile and probe debug/runtime resources load from the populated replacement settings. Until then, importer-warning behavior is unknown; the source-level runtime path is the basis for the legacy-field assessment.
