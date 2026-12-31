using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Harms every agent whose centre is within its radius.
    public struct Danger : IComponentData
    {
        public float Radius;
        public float HarmRate;      // integrity lost per second
    }

    public struct DangerId : IComponentData
    {
        public uint Value;          // stable across runs; separate from other ids
    }

    // Creates a set of dangers once. Disabled after it has spawned.
    public struct DangerSpawner : IComponentData, IEnableableComponent
    {
        public Entity Prefab;
        public int Count;
        public uint FirstId;        // dangers get ids FirstId .. FirstId + Count - 1
        public float2 Center;       // XZ centre of the spawn area
        public float2 HalfExtents;  // XZ half size of the spawn area
    }
}
