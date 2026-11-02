using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TramaRoads.Editor
{
    [CustomEditor(typeof(RoadJunction))]
    public sealed class RoadJunctionEditor : UnityEditor.Editor
    {
        private readonly Dictionary<RoadSection, RoadJunctionRoadProfile> profileDrafts =
            new Dictionary<RoadSection, RoadJunctionRoadProfile>();
        private RoadJunction draftJunction;
        private string cachedMouthPreviewSignature;
        private RoadJunctionGeometryData cachedMouthPreview;
        private string cachedMouthPreviewReason;
        private bool hasCachedMouthPreview;
        private bool hasMisalignedMouth;
        private string profileApplyStatus;
        private MessageType profileApplyStatusType;

        public override void OnInspectorGUI()
        {
            RoadAutoRefresh.DrawControls(targets);
            EditorGUI.BeginChangeCheck();
            serializedObject.Update();
            if (targets.Length == 1)
            {
                RoadJunction junction = (RoadJunction)target;
                if (draftJunction != junction)
                {
                    profileDrafts.Clear();
                    draftJunction = junction;
                    InvalidateMouthPreview();
                    profileApplyStatus = null;
                }
                _ = junction.StableId; // Ensure access IDs before editing the serialized list.
                DrawPropertiesExcluding(serializedObject, new[] { "m_Script", "accesses", "laneMovements" }
                    .Concat(RoadSurfaceInspector.Fields).ToArray());
                DrawAccesses(serializedObject, junction);
                serializedObject.ApplyModifiedProperties();

                // Adding an access creates its stable ID on the component. Refresh the
                // SerializedObject before lane movement pickers read those IDs.
                _ = junction.StableId;
                serializedObject.Update();
                DrawLaneMovements(serializedObject, junction);
                serializedObject.ApplyModifiedProperties();
            }
            else
            {
                DrawPropertiesExcluding(serializedObject, new[] { "m_Script", "laneMovements" }
                    .Concat(RoadSurfaceInspector.Fields).ToArray());
                serializedObject.ApplyModifiedProperties();
                EditorGUILayout.HelpBox("Edit lane movements on one junction at a time.", MessageType.Info);
            }
            RoadSurfaceInspector.Draw(serializedObject, targets);

            if (EditorGUI.EndChangeCheck())
                foreach (UnityEngine.Object item in targets) RoadAutoRefresh.Request(item);
            EditorGUILayout.HelpBox(
                "Access directions point from the junction centre toward each road section. The selected RoadSection connector must face back toward the junction and sit on the generated mouth.",
                MessageType.Info);
            EditorGUILayout.HelpBox(
                "For an inclined junction, every access must share this transform's plane normal through RoadSection.referencePlaneNormal and have zero vertical-profile grade at its connector (0.01% tolerance). Profile elevation may be non-zero if the section transform compensates it so the connector and both edges meet the plane within 1 mm. The junction does not generate variable crossfall.",
                MessageType.Info);
            EditorGUILayout.Space();
            if (GUILayout.Button("Reconstruir cruce"))
            {
                foreach (RoadJunction junction in targets.Cast<RoadJunction>())
                {
                    if (!RebuildWithUndo(junction, out string reason))
                        Debug.LogWarning("Trama Roads could not rebuild this junction: " + reason, junction);
                }
            }
        }

        private void DrawAccesses(SerializedObject serialized, RoadJunction junction)
        {
            SerializedProperty accesses = serialized.FindProperty("accesses");
            if (accesses == null || !accesses.isArray)
            {
                EditorGUILayout.HelpBox("No se pudo leer la lista de salidas del cruce.", MessageType.Error);
                return;
            }

            int expectedCount = serialized.FindProperty("shape").enumValueIndex == (int)RoadJunctionShape.Tee ? 3 : 4;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Salidas del cruce", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Cada salida muestra el perfil de su calle y permite proponer carriles, ancho y veredas. Aplique todo con un solo clic: se calculan las bocas y se registra una operación de Deshacer. Solo se admiten componentes de cruces T/X con calles rectas, horizontales y sin claves de perfil vertical; se rechazan estructuras asociadas, conexiones ConnectedFrom y sus secciones dependientes. Se conserva el extremo libre; si se desplaza el inicio, señales, pasos y cocheras conservan su estación medida desde ese inicio y cambian de posición mundial. El ajuste rechaza los que queden fuera del nuevo largo.",
                MessageType.Info);

            int removeIndex = -1;
            for (int i = 0; i < accesses.arraySize; i++)
            {
                SerializedProperty access = accesses.GetArrayElementAtIndex(i);
                SerializedProperty direction = access.FindPropertyRelative("direction");
                SerializedProperty section = access.FindPropertyRelative("section");
                SerializedProperty end = access.FindPropertyRelative("end");

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Salida " + (i + 1) + " — " + GetDirectionLabel(direction.enumValueIndex), EditorStyles.boldLabel);
                if (accesses.arraySize > 3 && GUILayout.Button("Quitar", GUILayout.Width(64f)))
                    removeIndex = i;
                EditorGUILayout.EndHorizontal();

                DrawLocalizedEnum(direction, "Dirección local", new[] { "Norte", "Este", "Sur", "Oeste" });
                EditorGUILayout.PropertyField(section, new GUIContent("Calle"));
                DrawLocalizedEnum(end, "Extremo de la calle", new[] { "Inicio", "Final" });

                RoadSection road = section.objectReferenceValue as RoadSection;
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(road == null))
                    {
                        if (GUILayout.Button("Seleccionar calle", GUILayout.Width(140f)))
                        {
                            Selection.activeGameObject = road.gameObject;
                            EditorGUIUtility.PingObject(road.gameObject);
                        }
                    }
                }

                if (road != null)
                {
                    RoadConnectorEnd connectorEnd = end.enumValueIndex == (int)RoadConnectorEnd.Start
                        ? RoadConnectorEnd.Start : RoadConnectorEnd.End;
                    RoadConnector connector = road.GetConnector(connectorEnd);
                    EditorGUILayout.LabelField("Perfil efectivo en el extremo: " + connector.LaneCount +
                        " carriles × " + connector.LaneWidth.ToString("0.##") + " m; veredas izq./der. " +
                        connector.LeftSidewalkWidth.ToString("0.##") + "/" +
                        connector.RightSidewalkWidth.ToString("0.##") + " m (sentido de la calle).");

                    RoadJunctionRoadProfile currentProfile = RoadJunctionRoadProfile.From(road);
                    RoadJunctionRoadProfile draft = GetDraftProfile(road, currentProfile);
                    EditorGUI.BeginChangeCheck();
                    int proposedLaneCount = EditorGUILayout.IntField("Carriles propuestos", draft.LaneCount);
                    float proposedLaneWidth = EditorGUILayout.FloatField("Ancho de carril (m)", draft.LaneWidth);
                    float proposedLeftSidewalk = EditorGUILayout.FloatField("Vereda izquierda (m)", draft.LeftSidewalkWidth);
                    float proposedRightSidewalk = EditorGUILayout.FloatField("Vereda derecha (m)", draft.RightSidewalkWidth);
                    if (EditorGUI.EndChangeCheck())
                        draft = new RoadJunctionRoadProfile(proposedLaneCount, proposedLaneWidth,
                            proposedLeftSidewalk, proposedRightSidewalk);

                    if (draft.Matches(road))
                        profileDrafts.Remove(road);
                    else
                        profileDrafts[road] = draft;

                    if (profileDrafts.TryGetValue(road, out draft))
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            EditorGUILayout.LabelField("Perfil propuesto para toda la calle", EditorStyles.miniBoldLabel);
                            if (GUILayout.Button("Restablecer", GUILayout.Width(84f)))
                                profileDrafts.Remove(road);
                        }
                    }
                }
                else
                {
                    EditorGUILayout.HelpBox("Asigne una calle para consultar y proponer su perfil.", MessageType.Info);
                }

                EditorGUILayout.Space(2f);
                EditorGUILayout.PropertyField(access.FindPropertyRelative("cornerRadiusOverride"), new GUIContent("Radio de esquina (-1 hereda)"));
                EditorGUILayout.PropertyField(access.FindPropertyRelative("sidewalkCornerRadiusOverride"), new GUIContent("Radio de vereda (-1 hereda)"));
                EditorGUILayout.PropertyField(access.FindPropertyRelative("crosswalkEnabled"), new GUIContent("Paso peatonal"));
                if (access.FindPropertyRelative("crosswalkEnabled").boolValue)
                {
                    EditorGUILayout.PropertyField(access.FindPropertyRelative("crosswalkOffsetFromMouth"), new GUIContent("Distancia del paso a la boca"));
                    EditorGUILayout.PropertyField(access.FindPropertyRelative("crosswalkDepth"), new GUIContent("Profundidad del paso"));
                    EditorGUILayout.PropertyField(access.FindPropertyRelative("crosswalkStripeDepth"), new GUIContent("Ancho de franja"));
                    EditorGUILayout.PropertyField(access.FindPropertyRelative("crosswalkGap"), new GUIContent("Separación de franjas"));
                }
                EditorGUILayout.PropertyField(access.FindPropertyRelative("stopLineEnabled"), new GUIContent("Línea de detención"));
                if (access.FindPropertyRelative("stopLineEnabled").boolValue)
                {
                    EditorGUILayout.PropertyField(access.FindPropertyRelative("stopLineDistanceFromMouth"), new GUIContent("Distancia a la boca"));
                    EditorGUILayout.PropertyField(access.FindPropertyRelative("stopLineDepth"), new GUIContent("Profundidad de línea"));
                }
                EditorGUILayout.EndVertical();
            }

            if (removeIndex >= 0)
                accesses.DeleteArrayElementAtIndex(removeIndex);

            if (accesses.arraySize < expectedCount && GUILayout.Button("Agregar salida"))
                AddAccess(accesses, accesses.arraySize);

            DrawAccessMouthPreview(serialized, junction, accesses);
            if (!string.IsNullOrEmpty(profileApplyStatus))
                EditorGUILayout.HelpBox(profileApplyStatus, profileApplyStatusType);

            bool hasDraftChanges = false;
            for (int i = 0; i < accesses.arraySize; i++)
            {
                RoadSection section = accesses.GetArrayElementAtIndex(i)
                    .FindPropertyRelative("section").objectReferenceValue as RoadSection;
                if (section != null && !GetDraftProfile(section, RoadJunctionRoadProfile.From(section)).Matches(section))
                    hasDraftChanges = true;
            }

            if (hasDraftChanges && GUILayout.Button("Aplicar perfiles y realinear bocas", GUILayout.Height(28f)))
                ApplyDraftProfiles(serialized, junction, accesses, useCurrentProfiles: false);
            else if (!hasDraftChanges && hasMisalignedMouth &&
                     GUILayout.Button("Realinear bocas y reconstruir con perfiles actuales", GUILayout.Height(28f)))
                ApplyDraftProfiles(serialized, junction, accesses, useCurrentProfiles: true);
        }

        private void ApplyDraftProfiles(SerializedObject serialized, RoadJunction junction,
            SerializedProperty accesses, bool useCurrentProfiles)
        {
            serialized.ApplyModifiedProperties();
            _ = junction.StableId;
            var requestedProfiles = new Dictionary<RoadSection, RoadJunctionRoadProfile>();
            for (int i = 0; i < accesses.arraySize; i++)
            {
                RoadSection section = accesses.GetArrayElementAtIndex(i)
                    .FindPropertyRelative("section").objectReferenceValue as RoadSection;
                if (section == null)
                    continue;
                RoadJunctionRoadProfile current = RoadJunctionRoadProfile.From(section);
                if (useCurrentProfiles)
                {
                    requestedProfiles[section] = current;
                    continue;
                }

                RoadJunctionRoadProfile draft = GetDraftProfile(section, current);
                if (!draft.Matches(section))
                    requestedProfiles[section] = draft;
            }

            if (requestedProfiles.Count == 0)
            {
                profileApplyStatus = "No hay cambios de perfil para aplicar.";
                profileApplyStatusType = MessageType.Info;
                serialized.Update();
                return;
            }

            if (RoadJunctionEditingUtility.TryApplyProfilesAndRealign(junction, requestedProfiles,
                    out string reason))
            {
                profileDrafts.Clear();
                profileApplyStatus = useCurrentProfiles
                    ? "Las bocas se realinearon y las calles y cruces se reconstruyeron en una sola operación de Deshacer."
                    : "Los perfiles se aplicaron y las calles y cruces se reconstruyeron en una sola operación de Deshacer.";
                profileApplyStatusType = MessageType.Info;
            }
            else
            {
                profileApplyStatus = "No se aplicó ningún cambio. " + reason;
                profileApplyStatusType = MessageType.Warning;
            }

            serialized.Update();
            InvalidateMouthPreview();
        }

        private void DrawAccessMouthPreview(SerializedObject serialized, RoadJunction junction,
            SerializedProperty accesses)
        {
            string signature = BuildMouthPreviewSignature(serialized, junction, accesses);
            if (!hasCachedMouthPreview ||
                Event.current.type == EventType.Layout && signature != cachedMouthPreviewSignature)
            {
                bool valid = TryBuildAccessPreview(serialized, accesses, out cachedMouthPreview,
                    out cachedMouthPreviewReason);
                hasCachedMouthPreview = true;
                cachedMouthPreviewSignature = signature;
                if (!valid)
                    cachedMouthPreview = null;
            }

            hasMisalignedMouth = false;
            if (cachedMouthPreview == null)
            {
                EditorGUILayout.HelpBox("No se pudo calcular la boca esperada: " + cachedMouthPreviewReason,
                    MessageType.Warning);
                return;
            }

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Perfil efectivo y alineación de bocas", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "La vista previa compara los centros. Al aplicar se validan también orientación y bordes de calzada/vereda antes de cambiar mallas.",
                MessageType.Info);
            for (int i = 0; i < accesses.arraySize && i < cachedMouthPreview.Accesses.Length; i++)
            {
                SerializedProperty access = accesses.GetArrayElementAtIndex(i);
                RoadSection section = access.FindPropertyRelative("section").objectReferenceValue as RoadSection;
                if (section == null)
                    continue;

                RoadConnectorEnd end = (RoadConnectorEnd)access.FindPropertyRelative("end").enumValueIndex;
                RoadConnector connector = section.GetConnector(end);
                Vector3 expectedLocal = cachedMouthPreview.Accesses[i].MouthLocalPosition;
                Vector3 actualLocal = junction.transform.InverseTransformPoint(connector.Position);
                float offset = Vector3.Distance(actualLocal, expectedLocal);
                string direction = GetDirectionLabel(access.FindPropertyRelative("direction").enumValueIndex);
                RoadJunctionRoadProfile current = RoadJunctionRoadProfile.From(section);
                RoadJunctionRoadProfile draft = GetDraftProfile(section, current);

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField("Salida " + direction, EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Perfil vigente: " + connector.LaneCount + " carriles × " +
                    connector.LaneWidth.ToString("0.##") + " m; veredas: izquierda " +
                    connector.LeftSidewalkWidth.ToString("0.##") + " m, derecha " +
                    connector.RightSidewalkWidth.ToString("0.##") + " m (mirando en el sentido de la calle).");
                if (!draft.Matches(section))
                    EditorGUILayout.LabelField("Perfil propuesto: " + draft.LaneCount + " carriles × " +
                        draft.LaneWidth.ToString("0.##") + " m; veredas: " +
                        draft.LeftSidewalkWidth.ToString("0.##") + "/" +
                        draft.RightSidewalkWidth.ToString("0.##") + " m.");
                EditorGUILayout.LabelField("Boca esperada, local al cruce: X " + expectedLocal.x.ToString("0.###") +
                    " m, Z " + expectedLocal.z.ToString("0.###") + " m.");
                EditorGUILayout.LabelField("Extremo actual: X " + actualLocal.x.ToString("0.###") +
                    " m, Z " + actualLocal.z.ToString("0.###") + " m; desfase " + offset.ToString("0.###") + " m.");
                if (offset > RoadJunctionGeometry.ConnectorPositionTolerance)
                {
                    hasMisalignedMouth = true;
                    EditorGUILayout.HelpBox(
                        "La boca esperada se desplazó. El botón de aplicación calculará la realineación si mantiene el rumbo; de lo contrario rechazará el cambio antes de tocar las mallas.",
                        MessageType.Warning);
                }
                EditorGUILayout.EndVertical();
            }
        }

        private bool TryBuildAccessPreview(SerializedObject serialized, SerializedProperty accesses,
            out RoadJunctionGeometryData data, out string reason)
        {
            data = null;
            reason = null;
            var profiles = new List<RoadJunctionAccessProfile>(accesses.arraySize);
            for (int i = 0; i < accesses.arraySize; i++)
            {
                SerializedProperty access = accesses.GetArrayElementAtIndex(i);
                RoadSection section = access.FindPropertyRelative("section").objectReferenceValue as RoadSection;
                if (section == null)
                {
                    reason = "asigne una RoadSection a la salida " + (i + 1) + ".";
                    return false;
                }

                RoadConnectorEnd end = (RoadConnectorEnd)access.FindPropertyRelative("end").enumValueIndex;
                if (end != RoadConnectorEnd.Start && end != RoadConnectorEnd.End)
                {
                    reason = "el extremo de la salida " + (i + 1) + " no es válido.";
                    return false;
                }

                RoadJunctionRoadProfile roadProfile = GetDraftProfile(section, RoadJunctionRoadProfile.From(section));
                float leftSidewalkWidth = roadProfile.LeftSidewalkWidth;
                float rightSidewalkWidth = roadProfile.RightSidewalkWidth;
                if (end == RoadConnectorEnd.End)
                {
                    float swap = leftSidewalkWidth;
                    leftSidewalkWidth = rightSidewalkWidth;
                    rightSidewalkWidth = swap;
                }

                profiles.Add(new RoadJunctionAccessProfile(
                    (RoadJunctionDirection)access.FindPropertyRelative("direction").enumValueIndex,
                    roadProfile.LaneCount,
                    roadProfile.LaneWidth,
                    leftSidewalkWidth,
                    rightSidewalkWidth,
                    access.FindPropertyRelative("cornerRadiusOverride").floatValue,
                    float.NaN,
                    access.FindPropertyRelative("crosswalkEnabled").boolValue,
                    access.FindPropertyRelative("crosswalkOffsetFromMouth").floatValue,
                    access.FindPropertyRelative("crosswalkDepth").floatValue,
                    access.FindPropertyRelative("crosswalkStripeDepth").floatValue,
                    access.FindPropertyRelative("crosswalkGap").floatValue,
                    access.FindPropertyRelative("stopLineEnabled").boolValue,
                    access.FindPropertyRelative("stopLineDistanceFromMouth").floatValue,
                    access.FindPropertyRelative("stopLineDepth").floatValue,
                    access.FindPropertyRelative("sidewalkCornerRadiusOverride").floatValue));
            }

            RoadJunctionShape shape = (RoadJunctionShape)serialized.FindProperty("shape").enumValueIndex;
            return RoadJunctionGeometry.TryBuild(shape, profiles,
                serialized.FindProperty("cornerRadius").floatValue,
                serialized.FindProperty("sidewalkCornerRadius").floatValue,
                out data, out reason);
        }

        private RoadJunctionRoadProfile GetDraftProfile(RoadSection section,
            RoadJunctionRoadProfile currentProfile)
        {
            return section != null && profileDrafts.TryGetValue(section,
                out RoadJunctionRoadProfile draft) ? draft : currentProfile;
        }

        private string BuildMouthPreviewSignature(SerializedObject serialized,
            RoadJunction junction, SerializedProperty accesses)
        {
            var signature = new StringBuilder(512);
            signature.Append(junction.StableId).Append('|')
                .Append(serialized.FindProperty("shape").enumValueIndex).Append('|');
            AppendFloat(signature, serialized.FindProperty("cornerRadius").floatValue);
            AppendFloat(signature, serialized.FindProperty("sidewalkCornerRadius").floatValue);
            signature.Append(accesses.arraySize).Append('|');
            for (int i = 0; i < accesses.arraySize; i++)
            {
                SerializedProperty access = accesses.GetArrayElementAtIndex(i);
                RoadSection section = access.FindPropertyRelative("section").objectReferenceValue as RoadSection;
                signature.Append(section != null ? section.StableId : string.Empty).Append('|')
                    .Append(access.FindPropertyRelative("direction").enumValueIndex).Append('|')
                    .Append(access.FindPropertyRelative("end").enumValueIndex).Append('|')
                    .Append(access.FindPropertyRelative("crosswalkEnabled").boolValue).Append('|')
                    .Append(access.FindPropertyRelative("stopLineEnabled").boolValue).Append('|');
                AppendFloat(signature, access.FindPropertyRelative("cornerRadiusOverride").floatValue);
                AppendFloat(signature, access.FindPropertyRelative("sidewalkCornerRadiusOverride").floatValue);
                AppendFloat(signature, access.FindPropertyRelative("crosswalkOffsetFromMouth").floatValue);
                AppendFloat(signature, access.FindPropertyRelative("crosswalkDepth").floatValue);
                AppendFloat(signature, access.FindPropertyRelative("crosswalkStripeDepth").floatValue);
                AppendFloat(signature, access.FindPropertyRelative("crosswalkGap").floatValue);
                AppendFloat(signature, access.FindPropertyRelative("stopLineDistanceFromMouth").floatValue);
                AppendFloat(signature, access.FindPropertyRelative("stopLineDepth").floatValue);
                if (section != null)
                {
                    RoadJunctionRoadProfile currentProfile = RoadJunctionRoadProfile.From(section);
                    RoadJunctionRoadProfile draft = GetDraftProfile(section, currentProfile);
                    signature.Append(draft.LaneCount).Append('|');
                    AppendFloat(signature, draft.LaneWidth);
                    AppendFloat(signature, draft.LeftSidewalkWidth);
                    AppendFloat(signature, draft.RightSidewalkWidth);
                }
            }
            return signature.ToString();
        }

        private static void AppendFloat(StringBuilder target, float value)
        {
            target.Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('|');
        }

        private void InvalidateMouthPreview()
        {
            cachedMouthPreviewSignature = null;
            cachedMouthPreview = null;
            cachedMouthPreviewReason = null;
            hasCachedMouthPreview = false;
            hasMisalignedMouth = false;
        }

        private static void AddAccess(SerializedProperty accesses, int index)
        {
            accesses.InsertArrayElementAtIndex(index);
            SerializedProperty access = accesses.GetArrayElementAtIndex(index);
            access.FindPropertyRelative("stableId").stringValue = string.Empty;
            access.FindPropertyRelative("section").objectReferenceValue = null;
            access.FindPropertyRelative("end").enumValueIndex = (int)RoadConnectorEnd.End;
            access.FindPropertyRelative("direction").enumValueIndex = index % 4;
            access.FindPropertyRelative("cornerRadiusOverride").floatValue = -1f;
            access.FindPropertyRelative("sidewalkCornerRadiusOverride").floatValue = -1f;
            access.FindPropertyRelative("crosswalkEnabled").boolValue = true;
            access.FindPropertyRelative("crosswalkOffsetFromMouth").floatValue = 0.8f;
            access.FindPropertyRelative("crosswalkDepth").floatValue = 2.5f;
            access.FindPropertyRelative("crosswalkStripeDepth").floatValue = 0.4f;
            access.FindPropertyRelative("crosswalkGap").floatValue = 0.4f;
            access.FindPropertyRelative("stopLineEnabled").boolValue = true;
            access.FindPropertyRelative("stopLineDistanceFromMouth").floatValue = 3.5f;
            access.FindPropertyRelative("stopLineDepth").floatValue = 0.16f;
        }

        private static void DrawLocalizedEnum(SerializedProperty property, string label, string[] options)
        {
            property.enumValueIndex = EditorGUILayout.Popup(label, property.enumValueIndex, options);
        }

        private static string GetDirectionLabel(int directionIndex)
        {
            switch (directionIndex)
            {
                case (int)RoadJunctionDirection.North: return "Norte";
                case (int)RoadJunctionDirection.East: return "Este";
                case (int)RoadJunctionDirection.South: return "Sur";
                case (int)RoadJunctionDirection.West: return "Oeste";
                default: return "Dirección no válida";
            }
        }

        private static void DrawLaneMovements(SerializedObject serialized, RoadJunction junction)
        {
            string junctionStableId = junction.StableId; // Ensure new accesses receive IDs before they appear in the pickers.
            SerializedProperty movements = serialized.FindProperty("laneMovements");
            if (movements == null || !movements.isArray)
            {
                EditorGUILayout.HelpBox("The lane movement list is unavailable.", MessageType.Error);
                return;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Lane movements", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Movements are explicit directed links on junction " + junctionStableId + ". Choose the source and destination access and zero-based lane index; the junction does not infer traffic direction.",
                MessageType.Info);

            int removeIndex = -1;
            for (int i = 0; i < movements.arraySize; i++)
            {
                SerializedProperty movement = movements.GetArrayElementAtIndex(i);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Movement " + (i + 1), EditorStyles.boldLabel);
                if (GUILayout.Button("Remove", GUILayout.Width(72f)))
                    removeIndex = i;
                EditorGUILayout.EndHorizontal();
                DrawMovementEndpoint(junction, movement, "fromAccessId", "fromLaneIndex", "From");
                DrawMovementEndpoint(junction, movement, "toAccessId", "toLaneIndex", "To");
                SerializedProperty stableId = movement.FindPropertyRelative("fromAccessId");
                SerializedProperty stableLane = movement.FindPropertyRelative("fromLaneIndex");
                SerializedProperty targetId = movement.FindPropertyRelative("toAccessId");
                SerializedProperty targetLane = movement.FindPropertyRelative("toLaneIndex");
                EditorGUILayout.LabelField("Stable movement ID",
                    BuildLaneMovementId(stableId.stringValue, stableLane.intValue, targetId.stringValue, targetLane.intValue),
                    EditorStyles.miniLabel);
                EditorGUILayout.EndVertical();
            }
            if (removeIndex >= 0)
                movements.DeleteArrayElementAtIndex(removeIndex);

            if (GUILayout.Button("Add lane movement"))
            {
                int index = movements.arraySize;
                movements.InsertArrayElementAtIndex(index);
                SerializedProperty movement = movements.GetArrayElementAtIndex(index);
                string firstId = junction.accesses != null && junction.accesses.Count > 0 && junction.accesses[0] != null
                    ? junction.accesses[0].StableId : string.Empty;
                string secondId = junction.accesses != null && junction.accesses.Count > 1 && junction.accesses[1] != null
                    ? junction.accesses[1].StableId : firstId;
                movement.FindPropertyRelative("fromAccessId").stringValue = firstId;
                movement.FindPropertyRelative("fromLaneIndex").intValue = 0;
                movement.FindPropertyRelative("toAccessId").stringValue = secondId;
                movement.FindPropertyRelative("toLaneIndex").intValue = 0;
            }
        }

        private static void DrawMovementEndpoint(RoadJunction junction, SerializedProperty movement,
            string accessPropertyName, string lanePropertyName, string label)
        {
            SerializedProperty accessId = movement.FindPropertyRelative(accessPropertyName);
            SerializedProperty laneIndex = movement.FindPropertyRelative(lanePropertyName);
            var labels = new List<string>();
            var choices = new List<RoadJunctionAccess>();
            if (junction.accesses != null)
            {
                foreach (RoadJunctionAccess access in junction.accesses)
                {
                    if (access == null)
                        continue;
                    string sectionName = access.section != null ? access.section.name : "Unassigned section";
                    string shortId = string.IsNullOrEmpty(access.StableId)
                        ? "missing ID" : access.StableId.Substring(0, Mathf.Min(6, access.StableId.Length));
                    labels.Add(access.direction + " — " + sectionName + " [" + shortId + "]");
                    choices.Add(access);
                }
            }

            int selected = choices.FindIndex(access => access.StableId == accessId.stringValue);
            if (selected < 0)
            {
                labels.Insert(0, string.IsNullOrEmpty(accessId.stringValue)
                    ? "<select access>" : "<missing: " + accessId.stringValue + ">");
                choices.Insert(0, null);
                selected = 0;
            }
            if (labels.Count == 0)
            {
                labels.Add("<no accesses>");
                choices.Add(null);
                selected = 0;
            }

            int next = EditorGUILayout.Popup(label + " access", selected, labels.ToArray());
            if (next >= 0 && next < choices.Count && choices[next] != null)
                accessId.stringValue = choices[next].StableId;
            else if (next != selected && next >= 0 && next < choices.Count)
                accessId.stringValue = string.Empty;

            RoadJunctionAccess selectedAccess = FindAccess(junction, accessId.stringValue);
            int laneCount = 0;
            if (selectedAccess != null && selectedAccess.section != null &&
                (selectedAccess.end == RoadConnectorEnd.Start || selectedAccess.end == RoadConnectorEnd.End))
                laneCount = selectedAccess.section.GetConnector(selectedAccess.end).LaneCount;
            laneIndex.intValue = EditorGUILayout.IntField(label + " lane (zero based)", laneIndex.intValue);
            if (laneCount > 0)
                EditorGUILayout.LabelField("Valid range: 0–" + (laneCount - 1), EditorStyles.miniLabel);
            else
                EditorGUILayout.LabelField("Connect this access to a RoadSection to validate its lane.", EditorStyles.miniLabel);
        }

        private static RoadJunctionAccess FindAccess(RoadJunction junction, string accessId)
        {
            if (junction.accesses == null)
                return null;
            return junction.accesses.FirstOrDefault(access => access != null && access.StableId == accessId);
        }

        private static string BuildLaneMovementId(string fromId, int fromLane, string toId, int toLane)
        {
            var movement = new RoadLaneMovement
            {
                fromAccessId = fromId,
                fromLaneIndex = fromLane,
                toAccessId = toId,
                toLaneIndex = toLane
            };
            return string.IsNullOrEmpty(movement.StableId) ? "<incomplete>" : movement.StableId;
        }

        /// <summary>Rebuilds only after validation and mesh staging succeed, with one undo step.</summary>
        public static bool RebuildWithUndo(RoadJunction junction, out string reason)
        {
            reason = null;
            if (junction == null)
            {
                reason = "A RoadJunction is required.";
                return false;
            }
            if (!junction.TryBuildGeometry(out RoadJunctionGeometryData data, out reason))
                return false;
            if (!junction.TryCreateStagedHierarchy(data, out GameObject stagedRoot, out Mesh[] newMeshes, out reason))
                return false;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Rebuild road junction");
            try
            {
                Undo.RegisterCompleteObjectUndo(junction, "Rebuild road junction");
                Transform oldRoot = junction.transform.Find("__TramaJunctionGenerated");
                Mesh[] oldMeshes = junction.GetGeneratedMeshesSnapshot();
                junction.ClearGeneratedMeshOwnershipForEditorTransaction();
                stagedRoot.name = "__TramaJunctionGenerated";
                Undo.RegisterCreatedObjectUndo(stagedRoot, "Rebuild road junction");
                foreach (Mesh mesh in newMeshes)
                    if (mesh != null)
                        Undo.RegisterCreatedObjectUndo(mesh, "Rebuild road junction");
                if (oldRoot != null)
                    Undo.DestroyObjectImmediate(oldRoot.gameObject);
                foreach (Mesh mesh in oldMeshes)
                {
                    if (mesh != null)
                        Undo.DestroyObjectImmediate(mesh);
                }

                junction.CommitStagedHierarchy(stagedRoot, newMeshes);
                EditorUtility.SetDirty(junction);
                reason = null;
                return true;
            }
            catch (Exception exception)
            {
                try
                {
                    Undo.RevertAllDownToGroup(group);
                }
                catch (Exception rollbackException)
                {
                    Debug.LogError("Trama Roads could not fully roll back an editor junction rebuild: " + rollbackException.Message, junction);
                }
                if (stagedRoot != null)
                    junction.DestroyStagedHierarchy(stagedRoot, newMeshes);
                reason = "The editor could not commit the junction rebuild: " + exception.Message;
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(group);
            }
        }

        /// <summary>Creates a junction whose centre and cardinal frame are inferred from selected road connectors.</summary>
        public static bool TryCreateFromSections(IReadOnlyList<RoadSection> sections, out RoadJunction junction,
            out string reason)
        {
            junction = null;
            reason = null;
            if (sections == null || (sections.Count != 3 && sections.Count != 4))
            {
                reason = "Select three RoadSections for a T junction or four for a cross.";
                return false;
            }

            RoadSection[] uniqueSections = sections.Where(section => section != null).Distinct().ToArray();
            if (uniqueSections.Length != sections.Count)
            {
                reason = "Each selected road must be a different RoadSection.";
                return false;
            }

            if (!TryFindAccessFrames(uniqueSections, out RoadConnector[] connectors, out RoadConnectorEnd[] ends,
                    out Vector3 centre, out Vector3 planeUp, out Quaternion rotation, out reason))
                return false;

            var newObject = new GameObject(uniqueSections.Length == 3 ? "T Junction" : "Cross Junction");
            newObject.transform.SetPositionAndRotation(centre, rotation);
            RoadJunction created = newObject.AddComponent<RoadJunction>();
            created.shape = uniqueSections.Length == 3 ? RoadJunctionShape.Tee : RoadJunctionShape.Cross;
            created.accesses.Clear();

            float inferredRadius = float.PositiveInfinity;
            for (int i = 0; i < uniqueSections.Length; i++)
            {
                Vector3 fromCentre = (connectors[i].Position - centre).normalized;
                Vector3 localDirection = Quaternion.Inverse(rotation) * fromCentre;
                if (Mathf.Abs(localDirection.y) > 0.005f)
                {
                    reason = "Selected connector directions do not share one junction plane.";
                    DestroyImmediate(newObject);
                    return false;
                }
                RoadJunctionDirection direction = RoadJunctionGeometry.ClosestDirection(localDirection);
                Vector2 expected2 = RoadJunctionGeometry.DirectionVector(direction);
                Vector3 expected = new Vector3(expected2.x, 0f, expected2.y);
                if (Vector3.Angle(localDirection, expected) > 0.5f)
                {
                    reason = "Selected accesses are not perpendicular cardinal approaches.";
                    DestroyImmediate(newObject);
                    return false;
                }

                created.accesses.Add(new RoadJunctionAccess
                {
                    section = uniqueSections[i],
                    end = ends[i],
                    direction = direction
                });
            }

            // Infer a shared curb-return radius from the connector mouths and perpendicular profiles.
            for (int i = 0; i < created.accesses.Count; i++)
            {
                RoadJunctionAccess access = created.accesses[i];
                float distance = Vector3.Distance(centre, connectors[i].Position);
                float perpendicularHalfWidth = 0f;
                foreach (RoadJunctionAccess other in created.accesses)
                {
                    if (other == access)
                        continue;
                    Vector2 a = RoadJunctionGeometry.DirectionVector(access.direction);
                    Vector2 b = RoadJunctionGeometry.DirectionVector(other.direction);
                    if (Mathf.Abs(Vector2.Dot(a, b)) < 0.001f)
                        perpendicularHalfWidth = Mathf.Max(perpendicularHalfWidth, other.section.RoadWidth * 0.5f);
                }
                inferredRadius = Mathf.Min(inferredRadius, distance - perpendicularHalfWidth);
            }
            created.cornerRadius = Mathf.Max(0f, inferredRadius);
            created.StableId = Guid.NewGuid().ToString("N");
            // The junction joins the parent of the roads it connects.
            RoadHierarchyUtility.Place(newObject, uniqueSections[0].transform.parent);

            Undo.RegisterCreatedObjectUndo(newObject, "Create road junction");
            Selection.activeGameObject = newObject;
            if (!RebuildWithUndo(created, out reason))
            {
                Undo.DestroyObjectImmediate(newObject);
                junction = null;
                return false;
            }
            junction = created;
            return true;
        }

        [MenuItem("Tools/Trama Roads/Create Junction From Selected Road Sections")]
        private static void CreateFromSelection()
        {
            RoadSection[] selected = Selection.gameObjects
                .SelectMany(gameObject => gameObject.GetComponents<RoadSection>())
                .Distinct()
                .ToArray();
            if (!TryCreateFromSections(selected, out _, out string reason))
                RoadEditorFeedback.Warning(reason);
        }

        [MenuItem("Tools/Trama Roads/Create Junction From Selected Road Sections", true)]
        private static bool CanCreateFromSelection()
        {
            int count = Selection.gameObjects
                .SelectMany(gameObject => gameObject.GetComponents<RoadSection>())
                .Distinct()
                .Count();
            return count == 3 || count == 4;
        }

        [MenuItem("GameObject/Trama Roads/Road", false, 9)]
        private static void CreateRoad(MenuCommand command)
        {
            Vector3 point = RoadStandaloneCreationUtility.GetPlacementPoint(out float yaw);
            if (!RoadStandaloneCreationUtility.TryCreateStraight(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene(),
                    point, yaw, RoadCreationSettings.Active.straightLength, RoadTypePresetLibrary.Active, out _, out string reason))
                RoadEditorFeedback.Warning(reason);
        }

        [MenuItem("GameObject/Trama Roads/T Junction", false, 10)]
        private static void CreateT(MenuCommand command) => CreateCompleteJunction(RoadConnectionCreationType.TeeRight);

        [MenuItem("GameObject/Trama Roads/Cross Junction", false, 11)]
        private static void CreateCross(MenuCommand command) => CreateCompleteJunction(RoadConnectionCreationType.Cross);

        [MenuItem("GameObject/Trama Roads/Roundabout", false, 12)]
        private static void CreateRoundaboutObject(MenuCommand command) => RoadNetworkPieceEditor.CreateRoundabout();

        [MenuItem("GameObject/Trama Roads/Empty T Junction (manual setup)", false, 30)]
        private static void CreateEmptyT(MenuCommand command)
        {
            CreateEmptyJunction(RoadJunctionShape.Tee, new[]
            {
                RoadJunctionDirection.North,
                RoadJunctionDirection.East,
                RoadJunctionDirection.South
            }, command.context as GameObject);
        }

        /// <summary>T or X junction with a road on every access, centred on the Scene view pivot.</summary>
        private static void CreateCompleteJunction(RoadConnectionCreationType type)
        {
            Vector3 point = RoadStandaloneCreationUtility.GetPlacementPoint(out float yaw);
            if (!RoadStandaloneCreationUtility.TryCreateJunction(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene(),
                    point, yaw, type, RoadTypePresetLibrary.Active, RoadCreationSettings.Active, out _, out string reason))
                RoadEditorFeedback.Warning(reason);
        }

        private static void CreateEmptyJunction(RoadJunctionShape shape,
            IEnumerable<RoadJunctionDirection> directions, GameObject parent)
        {
            var junctionObject = new GameObject(shape == RoadJunctionShape.Tee ? "T Junction" : "Cross Junction");
            if (parent != null)
                junctionObject.transform.SetParent(parent.transform, false);
            if (SceneView.lastActiveSceneView != null)
                junctionObject.transform.position = SceneView.lastActiveSceneView.pivot;

            RoadJunction junction = junctionObject.AddComponent<RoadJunction>();
            junction.shape = shape;
            junction.accesses = directions.Select(direction => new RoadJunctionAccess { direction = direction }).ToList();
            Undo.RegisterCreatedObjectUndo(junctionObject, "Create road junction");
            Selection.activeGameObject = junctionObject;
        }

        private static bool TryFindAccessFrames(RoadSection[] sections, out RoadConnector[] selectedConnectors,
            out RoadConnectorEnd[] selectedEnds, out Vector3 centre, out Vector3 planeUp,
            out Quaternion rotation, out string reason)
        {
            selectedConnectors = null;
            selectedEnds = null;
            centre = Vector3.zero;
            planeUp = Vector3.up;
            rotation = Quaternion.identity;
            reason = null;
            double bestScore = double.PositiveInfinity;
            int combinations = 1 << sections.Length;

            for (int mask = 0; mask < combinations; mask++)
            {
                var connectors = new RoadConnector[sections.Length];
                var ends = new RoadConnectorEnd[sections.Length];
                for (int i = 0; i < sections.Length; i++)
                {
                    ends[i] = (mask & (1 << i)) == 0 ? RoadConnectorEnd.Start : RoadConnectorEnd.End;
                    connectors[i] = sections[i].GetConnector(ends[i]);
                }

                if (!TryIntersectConnectorRays(connectors, out Vector3 candidateCentre, out double score))
                    continue;
                Vector3 up = connectors[0].Rotation * Vector3.up;
                bool coplanarFrames = true;
                for (int i = 1; i < connectors.Length; i++)
                {
                    Vector3 candidateUp = connectors[i].Rotation * Vector3.up;
                    if (Vector3.Angle(up, candidateUp) > 0.5f)
                    {
                        coplanarFrames = false;
                        break;
                    }
                }
                if (!coplanarFrames)
                    continue;

                Vector3 firstOutward = connectors[0].OutwardDirection.normalized;
                Vector3 towardSection = Vector3.ProjectOnPlane(-firstOutward, up).normalized;
                if (towardSection.sqrMagnitude < 0.99f)
                    continue;
                Quaternion candidateRotation = Quaternion.LookRotation(towardSection, up);
                bool cardinal = true;
                var usedDirections = new HashSet<RoadJunctionDirection>();
                for (int i = 0; i < connectors.Length; i++)
                {
                    Vector3 fromCentre = (connectors[i].Position - candidateCentre).normalized;
                    Vector3 local = Quaternion.Inverse(candidateRotation) * fromCentre;
                    RoadJunctionDirection direction = RoadJunctionGeometry.ClosestDirection(local);
                    Vector2 axis = RoadJunctionGeometry.DirectionVector(direction);
                    if (Mathf.Abs(local.y) > 0.005f ||
                        Vector3.Angle(local, new Vector3(axis.x, 0f, axis.y)) > 0.5f ||
                        !usedDirections.Add(direction))
                    {
                        cardinal = false;
                        break;
                    }
                }
                if (!cardinal || score >= bestScore)
                    continue;

                bestScore = score;
                selectedConnectors = connectors;
                selectedEnds = ends;
                centre = candidateCentre;
                planeUp = up;
                rotation = candidateRotation;
            }

            if (selectedConnectors == null)
            {
                reason = "Could not find three or four perpendicular connector rays that meet at one centre.";
                return false;
            }
            return true;
        }

        private static bool TryIntersectConnectorRays(RoadConnector[] connectors, out Vector3 centre, out double score)
        {
            centre = Vector3.zero;
            score = double.PositiveInfinity;
            float closestAngle = 0.99f;
            Vector3 firstPoint = Vector3.zero;
            Vector3 secondPoint = Vector3.zero;
            bool foundPair = false;
            for (int i = 0; i < connectors.Length && !foundPair; i++)
            {
                for (int j = i + 1; j < connectors.Length; j++)
                {
                    Vector3 firstDirection = connectors[i].OutwardDirection.normalized;
                    Vector3 secondDirection = connectors[j].OutwardDirection.normalized;
                    float dot = Vector3.Dot(firstDirection, secondDirection);
                    if (Mathf.Abs(dot) > closestAngle)
                        continue;

                    Vector3 offset = connectors[i].Position - connectors[j].Position;
                    float d = Vector3.Dot(firstDirection, offset);
                    float e = Vector3.Dot(secondDirection, offset);
                    float denominator = 1f - dot * dot;
                    if (denominator < 0.0001f)
                        continue;
                    float firstDistance = (dot * e - d) / denominator;
                    float secondDistance = (e - dot * d) / denominator;
                    firstPoint = connectors[i].Position + firstDirection * firstDistance;
                    secondPoint = connectors[j].Position + secondDirection * secondDistance;
                    foundPair = true;
                    break;
                }
            }
            if (!foundPair)
                return false;

            centre = (firstPoint + secondPoint) * 0.5f;
            double residualSquared = 0d;
            for (int i = 0; i < connectors.Length; i++)
            {
                Vector3 direction = connectors[i].OutwardDirection.normalized;
                Vector3 delta = centre - connectors[i].Position;
                float alongRay = Vector3.Dot(delta, direction);
                Vector3 closestPoint = connectors[i].Position + direction * alongRay;
                float residual = Vector3.Distance(centre, closestPoint);
                if (alongRay <= 0.01f || residual > RoadJunctionGeometry.ConnectorPositionTolerance)
                    return false;
                residualSquared += residual * residual;
            }
            score = residualSquared;
            return true;
        }
    }
}
