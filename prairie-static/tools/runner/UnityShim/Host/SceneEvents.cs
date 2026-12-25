using System;
using UnityEngine;

namespace PrairieStatic.Runner
{
    /// <summary>Notices of structural changes, for layers built beside the core such as the canvas system. Raised on the main thread, after the change unless named otherwise.</summary>
    internal static class SceneEvents
    {
        public static Action<Transform> ParentChanging, ParentChanged, ChildrenChanged;
        /// <summary>activeInHierarchy changed for this object. Its children are reported separately.</summary>
        public static Action<GameObject> ActiveChanged;
        public static Action<Component> ComponentAdded, ComponentDestroyed;
    }
}
