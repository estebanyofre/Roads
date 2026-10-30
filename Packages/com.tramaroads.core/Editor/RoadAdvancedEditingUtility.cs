using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace TramaRoads.Editor
{
    public static class RoadAdvancedEditingUtility
    {
        public static void CommitPiece(RoadNetworkPiece piece,GameObject root,Mesh[] meshes)
        {
            const string action="Reconstruir pieza vial";
            root.name=RoadNetworkPiece.GeneratedName;
            Undo.RegisterCreatedObjectUndo(root,action);foreach(var mesh in meshes)Undo.RegisterCreatedObjectUndo(mesh,action);
            Undo.RegisterCompleteObjectUndo(piece,action);var oldMeshes=piece.GetGeneratedMeshesSnapshot();
            Transform old=piece.transform.Cast<Transform>().FirstOrDefault(t=>t.gameObject!=root&&t.name==RoadNetworkPiece.GeneratedName);piece.ClearGeneratedMeshOwnershipForEditorTransaction();
            if(old!=null)Undo.DestroyObjectImmediate(old.gameObject);foreach(var mesh in oldMeshes)if(mesh!=null)Undo.DestroyObjectImmediate(mesh);
            piece.CommitStaged(root,meshes);EditorUtility.SetDirty(piece);PrefabUtility.RecordPrefabInstancePropertyModifications(piece);
        }
        public static RoadNetwork FindOrCreateNetwork(Scene scene)
        {
            var networks=Object.FindObjectsByType<RoadNetwork>(FindObjectsInactive.Include).Where(n=>n.gameObject.scene==scene).ToArray();
            if(networks.Length>1)throw new InvalidOperationException("Seleccione una escena con una sola red vial.");
            if(networks.Length==1)return networks[0];
            var host=new GameObject("Trama Roads Network");SceneManager.MoveGameObjectToScene(host,scene);Undo.RegisterCreatedObjectUndo(host,"Crear red vial");
            return Undo.AddComponent<RoadNetwork>(host);
        }
        public static bool TryRebuild(RoadNetworkPiece piece,out string error)
        {
            Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();
            try { var network=FindOrCreateNetwork(piece.gameObject.scene);if(!RoadNetworkEditor.TryRebuildWithUndo(network,false,out error)){Undo.RevertAllDownToGroup(group);return false;}return true; }
            catch(Exception ex){Undo.RevertAllDownToGroup(group);error=ex.Message;return false;}
            finally{Undo.CollapseUndoOperations(group);}
        }
        public static bool TryCreateRamp(RoadSection source,float station,RoadRampKind kind,RoadSectionSide side,
            RoadTravelDirection direction,int lanes,out RoadRamp ramp,out string error)
        {
            ramp=null;error=null;if(source==null){error="Seleccione una calle.";return false;}
            Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Insertar ramal");
            try
            {
                var go=new GameObject(kind==RoadRampKind.Exit?"Salida de autopista":"Incorporación a autopista");
                SceneManager.MoveGameObjectToScene(go,source.gameObject.scene);Undo.RegisterCreatedObjectUndo(go,"Insertar ramal");
                ramp=Undo.AddComponent<RoadRamp>(go);ramp.source=source;ramp.station=station;ramp.kind=kind;ramp.side=side;ramp.travelDirection=direction;ramp.laneCount=lanes;
                ramp.asphaltMaterial=source.asphaltMaterial;ramp.markingMaterial=source.whiteMarkingMaterial;ramp.curbMaterial=source.curbMaterial;
                ramp.wetness=source.wetness;ramp.puddleCoverage=source.puddleCoverage;
                var sourceCollision=source.GetComponent<RoadColliderSettings>();
                if(sourceCollision!=null)ramp.physicsMaterial=sourceCollision.physicsMaterial;
                var network=FindOrCreateNetwork(source.gameObject.scene);
                if(!RoadNetworkEditor.TryRebuildWithUndo(network,false,out error))throw new InvalidOperationException(error);
                Selection.activeGameObject=go;return true;
            }
            catch(Exception ex){Undo.RevertAllDownToGroup(group);ramp=null;error=ex.Message;return false;}
            finally{Undo.CollapseUndoOperations(group);}
        }
        public static void AlignRoadPort(RoadSection section,RoadConnectorEnd end,RoadConnector target)
        {
            Undo.RecordObjects(new Object[]{section,section.transform},"Alinear acceso vial");
            Vector3 heading=-target.OutwardDirection;if(end==RoadConnectorEnd.Start)heading=-heading;
            float yaw=Mathf.Atan2(heading.x,heading.z)*Mathf.Rad2Deg;
            // Preserve a composite's end heading while aligning the chosen connector.
            float localYaw=0f;
            if(end==RoadConnectorEnd.End){section.CreatePathSampler().GetHorizontalPathFrame(section.PathLength,out _,out Quaternion r);localYaw=r.eulerAngles.y;}
            section.transform.rotation=Quaternion.Euler(0f,yaw-localYaw,0f);section.referencePlaneNormal=target.Normal;
            Vector3 offset=section.EvaluatePath(end==RoadConnectorEnd.Start?0f:section.PathLength).Position-section.transform.position;
            section.transform.position=target.Position-offset;
        }
        public static bool TryAddLoop(RoadRamp ramp,bool left,out RoadSection loop,out string error)
        {
            loop=null;error=null;Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();
            try
            {
                if(ramp.branchSection!=null)throw new InvalidOperationException("El ramal ya tiene una calle conectada.");
                var go=new GameObject(left?"Rulo izquierdo 270°":"Rulo derecho 270°");SceneManager.MoveGameObjectToScene(go,ramp.gameObject.scene);Undo.RegisterCreatedObjectUndo(go,"Crear rulo");
                loop=Undo.AddComponent<RoadSection>(go);var collision=Undo.AddComponent<RoadColliderSettings>(go);loop.shape=RoadSectionShape.Composite;loop.alignment=RoadAlignment.Loop(45f,left?-270f:270f,20f);
                loop.laneCount=ramp.laneCount;loop.laneWidth=ramp.laneWidth;loop.leftSidewalkWidth=loop.rightSidewalkWidth=0f;loop.centerLine=CenterLineStyle.None;
                loop.asphaltMaterial=ramp.asphaltMaterial!=null?ramp.asphaltMaterial:ramp.source.asphaltMaterial;
                loop.whiteMarkingMaterial=ramp.markingMaterial!=null?ramp.markingMaterial:ramp.source.whiteMarkingMaterial;
                loop.curbMaterial=ramp.curbMaterial!=null?ramp.curbMaterial:ramp.source.curbMaterial;
                loop.wetness=ramp.wetness;loop.puddleCoverage=ramp.puddleCoverage;
                var sourceCollision=ramp.source.GetComponent<RoadColliderSettings>();
                collision.physicsMaterial=ramp.physicsMaterial!=null?ramp.physicsMaterial:sourceCollision!=null?sourceCollision.physicsMaterial:null;
                if(sourceCollision!=null)collision.cookingOptions=sourceCollision.cookingOptions;
                for(int lane=0;lane<loop.laneCount;lane++)loop.crossSection.directions.Add(RoadLaneDirection.IncreasingStation);
                var end=ramp.kind==RoadRampKind.Exit?RoadConnectorEnd.Start:RoadConnectorEnd.End;
                AlignRoadPort(loop,end,ramp.GetPortConnector(ramp.BranchPortId));
                Undo.RecordObject(ramp,"Conectar rulo");ramp.branchSection=loop;ramp.branchEnd=end;
                if(!RoadNetworkEditor.TryRebuildWithUndo(FindOrCreateNetwork(ramp.gameObject.scene),false,out error))throw new InvalidOperationException(error);
                Selection.activeGameObject=go;return true;
            }
            catch(Exception ex){Undo.RevertAllDownToGroup(group);loop=null;error=ex.Message;return false;}
            finally{Undo.CollapseUndoOperations(group);}
        }
        public static bool TryDelete(RoadNetworkPiece piece,out string error)
        {
            Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();var scene=piece.gameObject.scene;
            try
            {
                Undo.RegisterCompleteObjectUndo(piece,"Eliminar pieza vial");
                var owned=piece.GetGeneratedMeshesSnapshot();piece.ClearGeneratedMeshOwnershipForEditorTransaction();
                foreach(var mesh in owned)if(mesh!=null)Undo.DestroyObjectImmediate(mesh);
                Undo.DestroyObjectImmediate(piece.gameObject);
                if(!RoadNetworkEditor.TryRebuildWithUndo(FindOrCreateNetwork(scene),false,out error))throw new InvalidOperationException(error);
                return true;
            }
            catch(Exception ex){Undo.RevertAllDownToGroup(group);error=ex.Message;return false;}
            finally{Undo.CollapseUndoOperations(group);}
        }
    }

    public sealed class RoadRampCreationWindow:EditorWindow
    {
        private RoadSection source;private float station;private RoadRampKind kind;private RoadSectionSide side=RoadSectionSide.Right;
        private RoadTravelDirection direction;private int lanes=1;private string diagnostic;
        [MenuItem("Tools/Trama Roads/Highway/Insert Exit or Entrance Ramp", false, 30)]
        public static void Open()
        {
            var window=GetWindow<RoadRampCreationWindow>(RoadText.T("ramp.window"));
            window.source=Selection.activeGameObject!=null?Selection.activeGameObject.GetComponent<RoadSection>():null;
            window.station=window.source!=null?Mathf.Max(0f,(window.source.PathLength-140f)*0.5f):0f;
        }
        private void OnGUI()
        {
            source=(RoadSection)EditorGUILayout.ObjectField(RoadText.T("ramp.mainRoad"),source,typeof(RoadSection),true);
            if(source!=null)station=EditorGUILayout.Slider(RoadText.T("ramp.station"),station,0f,source.PathLength);
            kind=(RoadRampKind)EditorGUILayout.EnumPopup(RoadText.T("ramp.kind"),kind);side=(RoadSectionSide)EditorGUILayout.EnumPopup(RoadText.T("ramp.side"),side);
            direction=(RoadTravelDirection)EditorGUILayout.EnumPopup(RoadText.T("ramp.direction"),direction);lanes=EditorGUILayout.IntSlider(RoadText.T("ramp.lanes"),lanes,1,2);
            EditorGUILayout.HelpBox(RoadText.T("ramp.help"),MessageType.Info);
            if(GUILayout.Button(RoadText.T("ramp.create")))
                if(!RoadAdvancedEditingUtility.TryCreateRamp(source,station,kind,side,direction,lanes,out _,out diagnostic))Repaint();
                else { diagnostic=null;SceneView.RepaintAll(); }
            if(!string.IsNullOrEmpty(diagnostic))EditorGUILayout.HelpBox(diagnostic,MessageType.Warning);
        }
    }

    [CustomEditor(typeof(RoadNetworkPiece),true)]
    public sealed class RoadNetworkPieceEditor:UnityEditor.Editor
    {
        private string diagnostic;
        public override void OnInspectorGUI()
        {
            var piece=(RoadNetworkPiece)target;RoadAutoRefresh.DrawControls(targets);
            if(DrawDefaultInspector())RoadAutoRefresh.Request(piece);
            if(!piece.TryValidate(out string validation))EditorGUILayout.HelpBox(validation,MessageType.Warning);
            if(GUILayout.Button(RoadText.T("piece.rebuild")))RoadAdvancedEditingUtility.TryRebuild(piece,out diagnostic);
            if(piece is RoadRamp ramp)
            {
                using(new EditorGUI.DisabledScope(ramp.branchSection!=null))
                {
                    if(GUILayout.Button(RoadText.T("piece.loopLeft")))RoadAdvancedEditingUtility.TryAddLoop(ramp,true,out _,out diagnostic);
                    if(GUILayout.Button(RoadText.T("piece.loopRight")))RoadAdvancedEditingUtility.TryAddLoop(ramp,false,out _,out diagnostic);
                }
            }
            if(piece is RoadRoundabout freeAccesses && freeAccesses.accesses.Exists(access=>access!=null&&access.section==null) &&
               GUILayout.Button(RoadText.T("piece.addApproaches")))
                RoadRoundaboutCreationUtility.TryAddMissingApproaches(freeAccesses,30f,out diagnostic);
            if(piece is RoadRoundabout roundabout && GUILayout.Button(RoadText.T("piece.alignAccesses")))
            {
                Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();
                try
                {
                    foreach(var access in roundabout.accesses)if(access.section!=null)
                    {
                        if(access.section.ConnectedFrom!=null)throw new InvalidOperationException("Desconecte la cadena heredada antes de mover este acceso.");
                        RoadAdvancedEditingUtility.AlignRoadPort(access.section,access.end,roundabout.GetPortConnector(roundabout.AccessPortId(access)));
                    }
                    if(!RoadAdvancedEditingUtility.TryRebuild(piece,out diagnostic))Undo.RevertAllDownToGroup(group);
                }
                catch(Exception ex){Undo.RevertAllDownToGroup(group);diagnostic=ex.Message;}
                finally{Undo.CollapseUndoOperations(group);}
            }
            if(GUILayout.Button(RoadText.T("piece.delete")))RoadAdvancedEditingUtility.TryDelete(piece,out diagnostic);
            if(!string.IsNullOrEmpty(diagnostic))EditorGUILayout.HelpBox(diagnostic,MessageType.Warning);
        }
        private void OnSceneGUI()
        {
            var piece=(RoadNetworkPiece)target;
            if(piece is RoadRamp ramp && ramp.source!=null)
            {
                Handles.color=Color.cyan;
                for(int lane=0;lane<ramp.laneCount;lane++)
                {
                    var line=new Vector3[33];
                    for(int i=0;i<line.Length;i++)line[i]=ramp.EvaluateLane(i/32f,lane).Position;
                    Handles.DrawPolyLine(line);
                }
                Vector3 p=ramp.source.EvaluatePath(ramp.station).Position;
                EditorGUI.BeginChangeCheck();Vector3 moved=Handles.Slider(p,ramp.source.EvaluatePath(ramp.station).Tangent);
                if(EditorGUI.EndChangeCheck())
                { Undo.RecordObject(ramp,"Mover estación de ramal");ramp.station=Mathf.Clamp(ramp.station+Vector3.Dot(moved-p,ramp.source.EvaluatePath(ramp.station).Tangent),0f,Mathf.Max(0f,ramp.source.PathLength-ramp.taperLength-ramp.separationLength));RoadAutoRefresh.Request(ramp); }
            }
            if(piece is RoadRoundabout roundabout)
            {
                Handles.color=Color.cyan;Handles.DrawWireDisc(roundabout.transform.position,roundabout.transform.up,roundabout.OuterRadius);
                EditorGUI.BeginChangeCheck();float radius=Handles.RadiusHandle(roundabout.transform.rotation,roundabout.transform.position,roundabout.islandRadius);
                if(EditorGUI.EndChangeCheck()){Undo.RecordObject(roundabout,"Cambiar radio de rotonda");roundabout.islandRadius=Mathf.Max(3f,radius);RoadAutoRefresh.Request(roundabout);}
                for(int i=0;i<roundabout.accesses.Count;i++)
                {
                    var access=roundabout.accesses[i];if(access==null)continue;
                    Vector3 radial=roundabout.transform.TransformDirection(roundabout.LocalRadial(access.angleDegrees));
                    Vector3 at=roundabout.transform.position+radial*(roundabout.OuterRadius+access.length*0.5f)+Vector3.up*0.3f;
                    float size=HandleUtility.GetHandleSize(at)*0.08f;
                    Handles.color=access.section!=null?Color.gray:new Color(1f,0.85f,0.2f);
                    Handles.Label(at+Vector3.up*size*3f,RoadText.T("handle.access",i,access.angleDegrees),EditorStyles.miniBoldLabel);
                    if(access.section!=null){Handles.SphereHandleCap(0,at,Quaternion.identity,size,EventType.Repaint);continue;}
                    EditorGUI.BeginChangeCheck();Vector3 moved=Handles.FreeMoveHandle(at,size*1.4f,Vector3.zero,Handles.SphereHandleCap);
                    if(EditorGUI.EndChangeCheck())
                    {
                        Vector3 local=roundabout.transform.InverseTransformPoint(moved);
                        float angle=Mathf.Repeat(Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,360f);
                        RoadSectionHandles.ApplyChange(roundabout,"Move roundabout access",()=>access.angleDegrees=Mathf.Round(angle));
                    }
                }
            }
        }
        [MenuItem("Tools/Trama Roads/Highway/Create Roundabout", false, 31)]
        public static void CreateRoundabout()
        {
            Vector3 point=RoadStandaloneCreationUtility.GetPlacementPoint(out _);
            if(RoadRoundaboutCreationUtility.TryCreate(UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene(),point,4,2,15f,30f,
                RoadTypePresetLibrary.Active,out _,out string message))RoadEditorFeedback.Info(message);
            else RoadEditorFeedback.Warning(message);
        }

        /// <summary>Roundabout without approach roads, placed at the Scene view pivot.</summary>
        public static void CreateBareRoundabout()
        {
            Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();
            try
            {
                var go=new GameObject("Rotonda de dos carriles");Undo.RegisterCreatedObjectUndo(go,"Crear rotonda");var piece=Undo.AddComponent<RoadRoundabout>(go);
                RoadHighwayMaterials.Apply(piece);
                if(SceneView.lastActiveSceneView!=null)go.transform.position=SceneView.lastActiveSceneView.pivot;
                if(!RoadAdvancedEditingUtility.TryRebuild(piece,out string error))throw new InvalidOperationException(error);
                Selection.activeGameObject=go;
            }
            catch(Exception ex){Undo.RevertAllDownToGroup(group);RoadEditorFeedback.Warning(ex.Message);}
            finally{Undo.CollapseUndoOperations(group);}
        }
    }
}
