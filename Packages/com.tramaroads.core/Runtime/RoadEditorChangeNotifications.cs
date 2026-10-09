using System;
using UnityEngine;

namespace TramaRoads
{
    /// <summary>Validation notification only. The editor queues work on its main thread.</summary>
    public static class RoadEditorChangeNotifications
    {
#if UNITY_EDITOR
        public static Action<UnityEngine.Object> Changed;
#endif
        public static void Notify(UnityEngine.Object target)
        {
#if UNITY_EDITOR
            Changed?.Invoke(target);
#endif
        }
    }
}
