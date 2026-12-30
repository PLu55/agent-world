using Unity.Mathematics;
using UnityEngine;

namespace AgentWorld
{
    public static class AuthoringId
    {
        // Derived from the object's file identity, so it survives rebakes
        // and is independent of hierarchy order. Baking runs in the Editor only.
        public static uint Get(GameObject gameObject)
        {
#if UNITY_EDITOR
            var gid = UnityEditor.GlobalObjectId.GetGlobalObjectIdSlow(gameObject);
            return math.hash(new uint4(
                (uint)gid.targetObjectId, (uint)(gid.targetObjectId >> 32),
                (uint)gid.targetPrefabId, (uint)(gid.targetPrefabId >> 32)));
#else
            return 0u;
#endif
        }
    }
}
