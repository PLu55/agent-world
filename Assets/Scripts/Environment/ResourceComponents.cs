using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    public enum ResourceKind : byte
    {
        Food
    }

    public struct Resource : IComponentData
    {
        public ResourceKind Kind;
        public float Amount;        // units left, 0 or more
        public float Capacity;      // units it grows back to
        public float GrowthRate;    // units per second
    }

    public struct ResourceId : IComponentData
    {
        public uint Value;          // stable across runs; separate from agent ids
    }

    // Creates a set of resources once. Disabled after it has spawned.
    public struct ResourceSpawner : IComponentData, IEnableableComponent
    {
        public Entity Prefab;
        public int Count;
        public uint FirstId;        // resources get ids FirstId .. FirstId + Count - 1
        public float2 Center;       // XZ centre of the spawn area
        public float2 HalfExtents;  // XZ half size of the spawn area
    }
}
