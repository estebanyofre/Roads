using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TramaRoads.Editor
{
    public readonly struct RoadLoopParameters
    {
        public readonly float Radius,Degrees,TransitionLength;
        public RoadLoopParameters(float radius,float degrees,float transitionLength)
        {Radius=radius;Degrees=degrees;TransitionLength=transitionLength;}
    }

    /// <summary>Artist-facing measurements for the editable clothoid/arc/clothoid loop preset.</summary>
    public static class RoadLoopEditingUtility
    {
        public static bool TryRead(RoadSection section,out RoadLoopParameters parameters)
        {
            parameters=default;
            if(section==null||section.shape!=RoadSectionShape.Composite||section.alignment?.elements==null)return false;
            var elements=section.alignment.elements;
            if(elements.Count!=1&&elements.Count!=3)return false;
            var arc=elements[elements.Count/2];
            if(arc==null||Mathf.Abs(arc.startCurvature)<0.000001f||Mathf.Abs(arc.startCurvature-arc.endCurvature)>0.000001f)return false;
            float transition=0f,k=arc.startCurvature;
            if(elements.Count==3)
            {
                var first=elements[0];var last=elements[2];if(first==null||last==null)return false;
                if(Mathf.Abs(first.startCurvature)>0.000001f||Mathf.Abs(first.endCurvature-k)>0.000001f||
                    Mathf.Abs(last.startCurvature-k)>0.000001f||Mathf.Abs(last.endCurvature)>0.000001f||Mathf.Abs(first.length-last.length)>0.001f)return false;
                transition=first.length;
            }
            float degrees=(arc.length+transition)*k*Mathf.Rad2Deg;
            if(Mathf.Abs(degrees)<1f||Mathf.Abs(degrees)>=360f)return false;
            parameters=new RoadLoopParameters(1f/Mathf.Abs(k),degrees,transition);return true;
        }

        public static bool TryApply(RoadSection section,float radius,float degrees,float transitionLength,out string error)
        {
            error=null;
            if(!TryRead(section,out _)){error="Seleccione un rulo compuesto creado con el preset de rulo.";return false;}
            RoadAlignment proposed;
            try{proposed=RoadAlignment.Loop(radius,degrees,transitionLength);}
            catch(Exception ex){error=ex.Message;return false;}
            var scene=section.gameObject.scene;
            var anchors=new List<RoadRamp>();
            foreach(var ramp in Object.FindObjectsByType<RoadRamp>(FindObjectsInactive.Include))
            {
                if(ramp.gameObject.scene!=scene)continue;
                if(ramp.source==section){error="El rulo contiene otro ramal; edite sus tramos y conexiones antes de cambiar sus medidas.";return false;}
                if(ramp.branchSection==section)anchors.Add(ramp);
            }
            bool constrained=section.ConnectedFrom!=null||anchors.Count>1||
                Object.FindObjectsByType<RoadSection>(FindObjectsInactive.Include).Any(r=>r.gameObject.scene==scene&&r.ConnectedFrom==section)||
                Object.FindObjectsByType<RoadJunction>(FindObjectsInactive.Include).Any(j=>j.gameObject.scene==scene&&j.accesses!=null&&j.accesses.Any(a=>a!=null&&a.section==section))||
                Object.FindObjectsByType<RoadRoundabout>(FindObjectsInactive.Include).Any(j=>j.gameObject.scene==scene&&j.accesses!=null&&j.accesses.Any(a=>a!=null&&a.section==section))||
                Object.FindObjectsByType<RoadEndCap>(FindObjectsInactive.Include).Any(c=>c.gameObject.scene==scene&&c.Section==section)||
                Object.FindObjectsByType<RoadStructureSpan>(FindObjectsInactive.Include).Any(s=>s.gameObject.scene==scene&&s.EffectiveSection==section);
            if(constrained){error="El rulo tiene extremos o estructuras adicionales vinculados. Prepare esas conexiones antes de aplicar nuevas medidas.";return false;}
            Undo.IncrementCurrentGroup();int group=Undo.GetCurrentGroup();Undo.SetCurrentGroupName("Cambiar medidas del rulo");
            try
            {
                Undo.RegisterCompleteObjectUndo(new Object[]{section,section.transform},"Cambiar medidas del rulo");
                section.alignment=proposed;
                if(anchors.Count==1)
                {var ramp=anchors[0];RoadAdvancedEditingUtility.AlignRoadPort(section,ramp.branchEnd,ramp.GetPortConnector(ramp.BranchPortId));}
                if(!RoadNetworkEditor.TryRebuildWithUndo(RoadAdvancedEditingUtility.FindOrCreateNetwork(scene),false,out error))throw new InvalidOperationException(error);
                EditorUtility.SetDirty(section);PrefabUtility.RecordPrefabInstancePropertyModifications(section);return true;
            }
            catch(Exception ex){Undo.RevertAllDownToGroup(group);error=ex.Message;return false;}
            finally{Undo.CollapseUndoOperations(group);}
        }
    }
}
