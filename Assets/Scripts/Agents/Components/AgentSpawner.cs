using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Creates a population of agents once. Disabled after it has spawned.
    public struct AgentSpawner : IComponentData, IEnableableComponent
    {
        public Entity Prefab;
        public int Count;
        public uint FirstId;        // agents get ids FirstId .. FirstId + Count - 1
        public float2 Center;       // XZ centre of the spawn area
        public float2 HalfExtents;  // XZ half size of the spawn area
    }
}
