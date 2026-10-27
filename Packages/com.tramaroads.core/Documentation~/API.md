# API de Core — preview

Esta referencia describe el código actual, con prioridad de uso en el editor. No promete una API estable ni certificación vial. Los modelos centrales no requieren URP/HDRP; los materiales y shaders se eligen en el paquete visual correspondiente.

| Tipo | Contrato principal |
| --- | --- |
| `RoadSection` | Dimensiones, curva, perfil vertical, materiales y señalización de un tramo. |
| `RoadSection.EvaluatePath(station)` | Muestra mundial con posición, tangente creciente, lateral, normal y pendiente. Estación en metros horizontales. |
| `PathLength` / `SpatialLength` | Longitud horizontal compatible con datos antiguos / longitud real del recorrido 3D. |
| `StartConnector` / `EndConnector` | Identidad del puerto, posición, orientación exterior y firma de carriles/veredas. `Tangent` siempre apunta hacia estación creciente. |
| `TryRebuild(out error)` | Reconstrucción transaccional; en error conserva la geometría anterior. No incorpora Undo del editor. |
| `TryRebuildWithUndo(out error)` | Registra reemplazo de objetos y mallas para Undo. Agrupar las modificaciones de parámetros con la operación externa. |
| `RoadSectionEditor.TryRebuildWithUndo` | Reconstruye tramos solicitados, descendientes y finales activos como una operación. |
| `RoadNetwork.SynchronizeFromLegacyConnections()` | Sincroniza grafo versionado desde enlaces existentes, cruces y estructuras. La migración conserva identificadores. |
| `RoadNetwork.TryValidateTopology(out error)` | Detecta conflictos de conectividad antes de construir. |
| `RoadNetworkEditor.TryRebuildWithUndo(network, allowTerrainChanges, out error)` | Transacción de escena que incluye calles, cruces, estructuras y finales; `false` prohíbe excavación/restauración automática. |
| `RoadJunction` | T/X ortogonal con lista de accesos, señalización por acceso y movimientos de carriles identificados. No simula tráfico. |
| `RoadStructureSpan` | Intervalo de una sección y kit de puente/túnel. |
| `RoadStructureBuildUtility.TryBuild(span, out error)` | Construcción explícita con Undo y respaldo reversible de Terrain cuando esté configurado. |
| `RoadBridgeCutEnds` | `None`, `Start`, `End`, `Both`; asignar a `RoadStructureSpan.BridgeCutEnds`. Los túneles solo admiten `None`. |
| `RoadEndCapKind` | `CurbBar` (valor predeterminado), `RubbleBerm`, `CulDeSac`. Selecciona `RoadEndCap.CapKind`. |
| `RoadEndCap` | Cierre de puerto libre sin enlace topológico. `CulDeSacOuterRadius` / `CulDeSacIslandRadius` configuran el retorno; `TryRebuild`, `TryRebuildWithUndo` y `ClearGeneratedWithUndo` administran geometría y colliders propios. |
| `RoadDamagePatchFeature` | Entrada serializable en `RoadSection.damagePatches`: `enabled`, `station`, `length`, `lateralOffset`, `width`, `depth`, `rubbleAmount`, `severe`, `blockTraffic`. Material opcional `RoadSection.roadDamageMaterial`. |
| `RoadDamageMeshBuilder` | Builder puro de parches, grietas, bloques y superficie recortada, con muestreo local 3D. El llamador posee las mallas devueltas; entradas inválidas producen `ArgumentException`. |
| `RoadColliderSettings` | Superficies transitables y opciones de cocción/material físico. Los colliders siguen las mallas nuevas. |
| `SpeedLimitFeature` | Valor, estación, cartel circular y/o pintura en un carril; representaciones combinables. |
| `RoadAutoRefresh` | Cola de edición diferida. `Request` solicita actualización; `Observe` establece el estado inicial sin construir. |
| `RoadVfxController` | Reserva limitada de efectos, actualización por cámara y contactos de rueda. |

## Crear un tramo en el editor

El siguiente ejemplo se coloca en una carpeta `Editor`. El llamador entrega siete materiales del pipeline activo; no genera materiales temporales.

```csharp
using System;
using TramaRoads;
using UnityEditor;
using UnityEngine;

public static class MyRoadFactory
{
    public static RoadSection Create(Material[] palette)
    {
        if (palette == null || palette.Length != 7 || Array.Exists(palette, item => item == null))
            throw new ArgumentException("Provide asphalt, sidewalk, curb, white, yellow, red and black materials.");
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        var go = new GameObject("Street");
        Undo.RegisterCreatedObjectUndo(go, "Create street");
        RoadSection road = Undo.AddComponent<RoadSection>(go);
        Undo.AddComponent<RoadColliderSettings>(go);
        road.length = 60f;
        road.laneCount = 2;
        road.laneWidth = 3.5f;
        road.asphaltMaterial = palette[0]; road.sidewalkMaterial = palette[1];
        road.curbMaterial = palette[2]; road.whiteMarkingMaterial = palette[3];
        road.yellowMarkingMaterial = palette[4]; road.signBorderMaterial = palette[5];
        road.signTextMaterial = palette[6];
        road.speedLimits.Add(new SpeedLimitFeature {
            kilometersPerHour = 30, distance = 20f,
            signEnabled = true, roadMarkingEnabled = true, laneIndex = 1
        });
        if (!road.TryRebuildWithUndo(out string error)) {
            Undo.RevertAllDownToGroup(group);
            throw new InvalidOperationException(error);
        }
        Undo.CollapseUndoOperations(group);
        return road;
    }
}
```

## Muestreo y elevación

```csharp
RoadPathSample sample = road.EvaluatePath(12f);
Vector3 lanePosition = sample.Position + sample.Lateral * 1.75f;
Quaternion frame = Quaternion.LookRotation(sample.Tangent, sample.Normal);
road.verticalProfile.keys.Clear();
road.verticalProfile.keys.Add(new RoadVerticalKey {
    station = 0f, elevation = 0f,
    tangentMode = RoadVerticalTangentMode.Manual, gradePercent = 0f
});
road.verticalProfile.keys.Add(new RoadVerticalKey {
    station = road.PathLength, elevation = 3f,
    tangentMode = RoadVerticalTangentMode.Manual, gradePercent = 0f
});
```

Registrar el estado del componente con Undo antes de editar sus parámetros y reconstruir con las herramientas del editor. El plano de referencia puede aportar pendiente además de la derivada de este perfil. Los límites provisionales son advertencia sobre 8 % y rechazo técnico sobre 20 %; no son normas argentinas.

El perfil conserva una vista ordenada no serializada para consultas repetidas, sin listas temporales tras inicializarla. Detecta exactamente cambios en las claves, su orden/referencia y longitud del tramo; no usa hashes para decidir validez. Consultar/editar estos datos autorables en el hilo principal; no compartir perfiles mutables con Jobs en paralelo.

## VFX y vehículos

```csharp
// Después de configurar RoadVfxController.section/profile:
bool emitted = vfx.EmitWheelContact(wheelId, stationInMeters, lateralInMeters, wheelVelocity);
```

El vehículo aporta estación y posición lateral del contacto. Los identificadores de rueda se reutilizan y tienen un intervalo mínimo de emisión. El controlador modula aerosol con humedad, polvo con tierra/sequedad y ondas con lluvia/humedad/charcos. `Simulate(deltaTime, camera)` permite una previsualización determinista. `ClearEffects()` vacía la reserva. Los efectos no agregan colliders ni editan Terrain.

`EffectiveRainImpactsPerSecond` expone la tasa potencial `rainImpactsPerSecond × rainfall × wetness × puddleCoverage` para el tramo completo, antes de cámara/techo/saturación. `EstimatedSteadyStateRainParticles` multiplica esa tasa por la vida útil y limita el resultado al presupuesto compartido. `ActiveRainParticleCount` cuenta solo ondas simuladas; `ActiveParticleCount` incluye también aerosol/polvo. La máscara del shader puede recortar ondas activas, por lo que estos contadores no representan cantidad de efectos visibles.

Las ondas comparten máscara, escala y umbral de charcos del perfil sin leer texturas desde CPU. Las UV de cada onda se aproximan al plano tangente local sobre curvas/pendientes; no reemplazan el muestreador de calzada. Un raycast opcional impide lluvia bajo techo. Aerosol/polvo usan profundidad suave y requieren profundidad de cámara; todavía faltan iluminación física, refracción y orden de transparencia de producción.

## Propiedad de recursos y límites

Las mallas generadas pertenecen al componente: no destruir ni compartir sin acordar su propiedad. Las herramientas de reconstrucción registran objetos, mallas y referencias con Undo. Un objeto de Unity recuperado por Undo puede recibir otro wrapper administrado; la identidad nativa y las referencias de malla son las comprobaciones relevantes.

La generación runtime de redes completas sigue siendo una etapa posterior. No hay dividir/unir tramos, transiciones de cantidad de carriles, peralte, cruces oblicuos ni tráfico simulado. La excavación no se ejecuta desde OnValidate. Una edición inválida informa el problema y preserva la última geometría válida.
