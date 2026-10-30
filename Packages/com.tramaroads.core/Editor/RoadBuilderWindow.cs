using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEditor.SceneManagement;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TramaRoads.Editor
{
    /// <summary>
    /// Single entry point for every road piece: drawing, pieces grown from a free connector,
    /// standalone junctions and roundabouts, highway ramps, section tools, features and baking.
    /// </summary>
    public sealed class RoadBuilderWindow : EditorWindow
    {
        private Vector2 scroll;
        private RoadConnectorEnd selectedEnd = RoadConnectorEnd.End;
        private bool showParameters;
        private int roundaboutAccesses = 4;
        private int roundaboutLanes = 2;
        private float roundaboutIsland = 15f;
        private float sectorSize = 512f;
        private string bakeFolder = "Assets/TramaRoadsUser";
        private List<RoadNetworkIssue> issues;
        private string status;
        private MessageType statusType;

        [MenuItem("Tools/Trama Roads/Road Builder", false, 0)]
        public static void Open()
        {
            var window = GetWindow<RoadBuilderWindow>();
            window.titleContent = new GUIContent(RoadText.T("builder.title"));
            window.minSize = new Vector2(320f, 420f);
            window.Show();
        }

        [Shortcut("Trama Roads/Open Road Builder", KeyCode.B, ShortcutModifiers.Alt | ShortcutModifiers.Shift)]
        private static void OpenShortcut() => Open();

        [Shortcut("Trama Roads/Rebuild Road Network", KeyCode.N, ShortcutModifiers.Alt | ShortcutModifiers.Shift)]
        private static void RebuildShortcut()
        {
            RoadNetwork network = RoadBuilderActions.FindSceneNetwork(EditorSceneManager.GetActiveScene());
            if (network == null)
            {
                RoadEditorFeedback.Warning(RoadText.T("builder.selectNetwork"));
                return;
            }
            if (RoadNetworkEditor.TryRebuildWithUndo(network, true, out string reason))
                RoadEditorFeedback.Info(RoadText.T("network.rebuild"), network);
            else
                RoadEditorFeedback.Warning(reason, network);
        }

        private void OnEnable()
        {
            Selection.selectionChanged += Repaint;
            ToolManager.activeToolChanged += Repaint;
        }

        private void OnDisable()
        {
            Selection.selectionChanged -= Repaint;
            ToolManager.activeToolChanged -= Repaint;
        }

        private void OnGUI()
        {
            titleContent.text = RoadText.T("builder.title");
            scroll = EditorGUILayout.BeginScrollView(scroll);
            DrawRoadType();
            DrawDraw();
            DrawConnector();
            DrawStandalone();
            DrawHighway();
            DrawSectionTools();
            DrawNetwork();
            if (!string.IsNullOrEmpty(status))
                EditorGUILayout.HelpBox(status, statusType);
            EditorGUILayout.EndScrollView();
        }

        private void DrawRoadType()
        {
            IReadOnlyList<RoadTypePresetLibrary.Entry> entries = RoadTypePresetLibrary.GetAll();
            string activeId = RoadDrawSettings.PresetId;
            int index = Mathf.Max(0, entries.ToList().FindIndex(entry => entry.Id == activeId));
            using (new EditorGUILayout.HorizontalScope())
            {
                int selected = EditorGUILayout.Popup(RoadText.C("builder.roadType", "builder.roadType.tip"), index,
                    entries.Select(entry => entry.Label).ToArray());
                if (selected != index)
                    RoadDrawSettings.PresetId = entries[selected].Id;
                if (GUILayout.Button(RoadText.T("builder.savePreset"), GUILayout.Width(110f)))
                {
                    string path = EditorUtility.SaveFilePanelInProject(RoadText.T("builder.savePreset"), "RoadTypePreset", "asset", string.Empty);
                    if (!string.IsNullOrEmpty(path))
                    {
                        RoadTypePreset saved = RoadTypePresetLibrary.SaveCopy(entries[selected].Preset, path);
                        RoadDrawSettings.PresetId = AssetDatabase.AssetPathToGUID(path);
                        Selection.activeObject = saved;
                    }
                }
            }
            RoadTypePreset preset = RoadTypePresetLibrary.Active;
            EditorGUILayout.LabelField(" ", preset.laneCount + " × " + preset.laneWidth.ToString("0.##") + " m · " +
                preset.TotalWidth.ToString("0.#") + " m", EditorStyles.miniLabel);

            showParameters = EditorGUILayout.Foldout(showParameters, RoadText.T("builder.section.params"), true);
            if (!showParameters)
                return;
            using (new EditorGUI.IndentLevelScope())
            {
                RoadDrawSettings.CornerRadius = EditorGUILayout.FloatField(RoadText.C("builder.cornerRadius", "builder.cornerRadius.tip"), RoadDrawSettings.CornerRadius);
                RoadDrawSettings.TransitionLength = EditorGUILayout.FloatField(RoadText.C("builder.transition", "builder.transition.tip"), RoadDrawSettings.TransitionLength);
                RoadDrawSettings.FollowTerrain = EditorGUILayout.Toggle(RoadText.C("prefs.followTerrain", "prefs.followTerrain.tip"), RoadDrawSettings.FollowTerrain);
                RoadDrawSettings.DualCarriageway = EditorGUILayout.Toggle(RoadText.C("builder.dual", "builder.dual.tip"), RoadDrawSettings.DualCarriageway);
                using (new EditorGUI.DisabledScope(!RoadDrawSettings.DualCarriageway))
                    RoadDrawSettings.MedianWidth = EditorGUILayout.FloatField(RoadText.C("builder.median"), RoadDrawSettings.MedianWidth);
                RoadDrawSettings.SnapRadius = EditorGUILayout.FloatField(RoadText.C("prefs.snapRadius", "prefs.snapRadius.tip"), RoadDrawSettings.SnapRadius);
                EditorGUILayout.Space(4f);
                if (RoadCreationSettings.Active.DrawGui())
                    RoadCreationSettings.SaveActive();
            }
        }

        private void DrawDraw()
        {
            EditorGUILayout.Space(6f);
            bool active = RoadDrawTool.IsActive;
            GUI.backgroundColor = active ? new Color(1f, 0.8f, 0.3f) : Color.white;
            if (GUILayout.Button(new GUIContent(active ? RoadText.T("builder.drawing") : RoadText.T("builder.draw"), RoadText.T("builder.draw.tip")), GUILayout.Height(32f)))
            {
                if (active) ToolManager.RestorePreviousPersistentTool();
                else RoadDrawTool.Activate();
            }
            GUI.backgroundColor = Color.white;
        }

        private void DrawConnector()
        {
            Header("builder.section.connector");
            RoadSection section = SelectedSection();
            if (section == null)
            {
                EditorGUILayout.HelpBox(RoadText.T("builder.section.connectorHelp"), MessageType.None);
                return;
            }
            bool startFree = RoadConnectionCreationUtility.TryValidateSource(section, RoadConnectorEnd.Start, out string startReason);
            bool endFree = RoadConnectionCreationUtility.TryValidateSource(section, RoadConnectorEnd.End, out string endReason);
            if (selectedEnd == RoadConnectorEnd.End && !endFree && startFree) selectedEnd = RoadConnectorEnd.Start;
            if (selectedEnd == RoadConnectorEnd.Start && !startFree && endFree) selectedEnd = RoadConnectorEnd.End;
            selectedEnd = (RoadConnectorEnd)GUILayout.Toolbar((int)selectedEnd,
                new[] { RoadText.T("common.start") + (startFree ? string.Empty : " ✕"), RoadText.T("common.end") + (endFree ? string.Empty : " ✕") });
            bool free = selectedEnd == RoadConnectorEnd.Start ? startFree : endFree;
            if (!free)
            {
                EditorGUILayout.HelpBox(selectedEnd == RoadConnectorEnd.Start ? startReason : endReason, MessageType.Info);
                return;
            }
            RoadCreationSettings settings = RoadCreationSettings.Active;
            Grid(new[]
            {
                ("builder.straight", (System.Action)(() => Create(section, RoadConnectionCreationType.Straight))),
                ("builder.curveLeft", () => Create(section, RoadConnectionCreationType.CurveLeft)),
                ("builder.curveRight", () => Create(section, RoadConnectionCreationType.CurveRight)),
                ("builder.elevation", () => Create(section, RoadConnectionCreationType.Straight, vertical: RoadConnectionVerticalPreset.Elevation)),
                ("builder.depression", () => Create(section, RoadConnectionCreationType.Straight, vertical: RoadConnectionVerticalPreset.Depression)),
                ("builder.teeLeft", () => Create(section, RoadConnectionCreationType.TeeLeft)),
                ("builder.teeRight", () => Create(section, RoadConnectionCreationType.TeeRight)),
                ("builder.cross", () => Create(section, RoadConnectionCreationType.Cross)),
                ("builder.bridge", () => Create(section, RoadConnectionCreationType.Bridge)),
                ("builder.brokenBridge", () => Create(section, RoadConnectionCreationType.Bridge, cut: true)),
                ("builder.tunnel", () => Create(section, RoadConnectionCreationType.Tunnel)),
                ("builder.endCap", () => Create(section, RoadConnectionCreationType.EndCap, cap: settings.capKind)),
            });
        }

        private void DrawStandalone()
        {
            Header("builder.section.standalone");
            Grid(new[]
            {
                ("builder.roadHere", (System.Action)(() =>
                {
                    Vector3 point = RoadStandaloneCreationUtility.GetPlacementPoint(out float yaw);
                    Report(RoadStandaloneCreationUtility.TryCreateStraight(EditorSceneManager.GetActiveScene(), point, yaw,
                        RoadCreationSettings.Active.straightLength, RoadTypePresetLibrary.Active, out _, out string message), message);
                })),
                ("builder.teeHere", () => CreateJunctionHere(RoadConnectionCreationType.TeeRight)),
                ("builder.crossHere", () => CreateJunctionHere(RoadConnectionCreationType.Cross)),
            });
            roundaboutAccesses = EditorGUILayout.IntSlider(RoadText.C("builder.roundaboutAccesses"), roundaboutAccesses, 3, 8);
            roundaboutLanes = EditorGUILayout.IntSlider(RoadText.C("builder.roundaboutLanes"), roundaboutLanes, 1, 4);
            roundaboutIsland = EditorGUILayout.Slider(RoadText.C("section.loopRadius"), roundaboutIsland, 3f, 80f);
            if (GUILayout.Button(RoadText.T("builder.roundabout")))
            {
                Vector3 point = RoadStandaloneCreationUtility.GetPlacementPoint(out _);
                Report(RoadRoundaboutCreationUtility.TryCreate(EditorSceneManager.GetActiveScene(), point, roundaboutAccesses,
                    roundaboutLanes, roundaboutIsland, 30f, RoadTypePresetLibrary.Active, out _, out string message), message);
            }
        }

        private void DrawHighway()
        {
            Header("builder.section.highway");
            if (GUILayout.Button(RoadText.T("builder.ramp")))
                RoadRampCreationWindow.Open();
            RoadRamp ramp = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<RoadRamp>() : null;
            using (new EditorGUI.DisabledScope(ramp == null || ramp.branchSection != null))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(RoadText.T("piece.loopLeft")))
                    Report(RoadAdvancedEditingUtility.TryAddLoop(ramp, true, out _, out string message), message);
                if (GUILayout.Button(RoadText.T("piece.loopRight")))
                    Report(RoadAdvancedEditingUtility.TryAddLoop(ramp, false, out _, out string message), message);
            }
            if (ramp == null)
                EditorGUILayout.LabelField(RoadText.T("builder.selectRamp"), EditorStyles.miniLabel);
        }

        private void DrawSectionTools()
        {
            Header("builder.section.features");
            RoadSection section = SelectedSection();
            if (section == null)
            {
                EditorGUILayout.LabelField(RoadText.T("builder.noSelection"), EditorStyles.miniLabel);
                return;
            }
            Grid(new[]
            {
                ("builder.driveway", (System.Action)(() => Report(RoadBuilderActions.TryAddFeature(section, RoadFeatureKind.Driveway, out string m), m))),
                ("builder.damage", () => Report(RoadBuilderActions.TryAddFeature(section, RoadFeatureKind.DamagePatch, out string m), m)),
                ("builder.crosswalk", () => Report(RoadBuilderActions.TryAddFeature(section, RoadFeatureKind.Crosswalk, out string m), m)),
                ("builder.speedLimit", () => Report(RoadBuilderActions.TryAddFeature(section, RoadFeatureKind.SpeedLimit, out string m), m)),
                ("builder.vfx", () => Report(RoadVfxSetupUtility.TryAdd(section, out _, out string m), m)),
                ("builder.split", () => Report(RoadSectionEditingUtility.TrySplit(section, section.PathLength * 0.5f, out _, out string m), m)),
                ("builder.join", () => Report(RoadSectionEditingUtility.TryJoinWithNext(section, out string m), m)),
                ("section.insertT", () => Insert(section, RoadConnectionCreationType.TeeLeft)),
                ("section.insertTRight", () => Insert(section, RoadConnectionCreationType.TeeRight)),
                ("section.insertX", () => Insert(section, RoadConnectionCreationType.Cross)),
                ("section.applyPreset", () => ApplyPreset(section)),
            });
        }

        private void DrawNetwork()
        {
            Header("builder.section.network");
            var scene = EditorSceneManager.GetActiveScene();
            RoadNetwork network = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<RoadNetwork>() : null;
            if (network == null) network = RoadBuilderActions.FindSceneNetwork(scene);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(network == null))
                    if (GUILayout.Button(RoadText.T("builder.rebuild")))
                        Report(RoadNetworkEditor.TryRebuildWithUndo(network, true, out string message), message);
                if (GUILayout.Button(RoadText.T("builder.validate")))
                {
                    issues = RoadBuilderActions.ValidateScene(scene);
                    status = issues.Count == 0 ? RoadText.T("builder.noIssues") : null;
                    statusType = MessageType.Info;
                }
            }
            if (network == null)
                EditorGUILayout.LabelField(RoadText.T("builder.noNetwork"), EditorStyles.miniLabel);
            if (issues != null && issues.Count > 0)
            {
                EditorGUILayout.LabelField(RoadText.T("builder.issues"), EditorStyles.boldLabel);
                foreach (RoadNetworkIssue issue in issues)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(issue.Context != null ? issue.Context.name : "—", EditorStyles.linkLabel, GUILayout.Width(120f)) && issue.Context != null)
                        {
                            Selection.activeObject = issue.Context;
                            EditorGUIUtility.PingObject(issue.Context);
                            SceneView.FrameLastActiveSceneView();
                        }
                        EditorGUILayout.LabelField(issue.Message, EditorStyles.wordWrappedMiniLabel);
                    }
                }
            }

            EditorGUILayout.Space(4f);
            sectorSize = EditorGUILayout.FloatField(RoadText.C("builder.sectorSize"), Mathf.Max(32f, sectorSize));
            bakeFolder = EditorGUILayout.TextField(RoadText.C("builder.bakeFolder"), bakeFolder);
            using (new EditorGUI.DisabledScope(network == null))
                if (GUILayout.Button(RoadText.T("builder.bake")))
                    Bake(network);
            RoadBakeManifest manifest = Selection.activeObject as RoadBakeManifest;
            using (new EditorGUI.DisabledScope(manifest == null))
                if (GUILayout.Button(RoadText.T("builder.includeInBuild")))
                {
                    bool ok = RoadBuilderActions.TryIncludeInBuild(manifest, true, out string message);
                    if (message != null) Report(ok, message);
                }
        }

        private void Bake(RoadNetwork network)
        {
            if (!bakeFolder.StartsWith("Assets", System.StringComparison.Ordinal))
            {
                Report(false, "The output folder must be inside Assets.");
                return;
            }
            if (!AssetDatabase.IsValidFolder(bakeFolder))
            {
                string parent = System.IO.Path.GetDirectoryName(bakeFolder)?.Replace('\\', '/');
                if (string.IsNullOrEmpty(parent) || !AssetDatabase.IsValidFolder(parent))
                {
                    Report(false, "Create the output folder's parent first: " + parent);
                    return;
                }
                AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(bakeFolder));
            }
            bool ok = RoadWorldBakeUtility.TryBake(network, bakeFolder, new RoadBakeSettings { sectorSize = sectorSize },
                out RoadBakeManifest manifest, out string error);
            if (ok)
            {
                Selection.activeObject = manifest;
                EditorGUIUtility.PingObject(manifest);
            }
            Report(ok, ok ? manifest.chunks.Count + " sectors → " + AssetDatabase.GetAssetPath(manifest) : error);
        }

        private void Create(RoadSection section, RoadConnectionCreationType type,
            RoadConnectionVerticalPreset vertical = RoadConnectionVerticalPreset.Level, bool cut = false,
            RoadEndCapKind cap = RoadEndCapKind.CurbBar)
        {
            RoadCreationSettings settings = RoadCreationSettings.Active;
            bool ok = RoadConnectionCreationUtility.TryCreate(section, selectedEnd, type, out _, out string reason,
                settings.bridgeStyle, settings.tunnelStyle, vertical, cut, cap, settings);
            Report(ok, ok ? null : RoadText.T("menu.addFailed", reason));
        }

        private void CreateJunctionHere(RoadConnectionCreationType type)
        {
            Vector3 point = RoadStandaloneCreationUtility.GetPlacementPoint(out float yaw);
            Report(RoadStandaloneCreationUtility.TryCreateJunction(EditorSceneManager.GetActiveScene(), point, yaw, type,
                RoadTypePresetLibrary.Active, RoadCreationSettings.Active, out _, out string message), message);
        }

        private void Insert(RoadSection section, RoadConnectionCreationType type)
        {
            Report(RoadSectionEditingUtility.TryInsertJunction(section, section.PathLength * 0.5f, type,
                RoadCreationSettings.Active, out _, out string message), message);
        }

        private void ApplyPreset(RoadSection section)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.RecordObject(section, "Apply road type");
            RoadTypePresetLibrary.Active.ApplyTo(section);
            if (!section.TryValidateForRebuild(out string error, out _))
            {
                Undo.RevertAllDownToGroup(group);
                Report(false, error);
                return;
            }
            EditorUtility.SetDirty(section);
            RoadAutoRefresh.Request(section);
            if (!RoadAutoRefresh.Enabled)
                Report(RoadSectionEditor.TryRebuildWithUndo(out error, section), error);
        }

        private void Report(bool ok, string message)
        {
            status = message;
            statusType = ok ? MessageType.Info : MessageType.Warning;
            if (!string.IsNullOrEmpty(message))
            {
                if (ok) RoadEditorFeedback.Info(message);
                else RoadEditorFeedback.Warning(message);
            }
            Repaint();
        }

        private static RoadSection SelectedSection() =>
            Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<RoadSection>() : null;

        private static void Header(string key)
        {
            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField(RoadText.T(key), EditorStyles.boldLabel);
        }

        private static void Grid((string key, System.Action action)[] buttons, int columns = 3)
        {
            for (int i = 0; i < buttons.Length; i += columns)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int j = i; j < Mathf.Min(i + columns, buttons.Length); j++)
                        if (GUILayout.Button(RoadText.T(buttons[j].key), GUILayout.Height(24f)))
                        {
                            buttons[j].action();
                            GUIUtility.ExitGUI();
                        }
                }
            }
        }
    }
}
