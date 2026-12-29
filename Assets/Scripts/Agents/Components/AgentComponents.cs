using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    public struct AgentMovement : IComponentData
    {
        public float Speed;      // Unity units per second
        public float Direction;  // +1 or -1 along X
    }

    public struct AgentVitals : IComponentData
    {
        public float Hunger;     // 0..1
        public float Energy;     // 0..1
    }

    public struct AgentEmotion : IComponentData
    {
        public float Valence;    // -1..1
        public float Arousal;    // 0..1
    }

    public struct AgentId : IComponentData
    {
        public uint Value;       // stable across runs; used as random stream id
    }

    public struct AgentRandom : IComponentData
    {
        public Random Value;     // state 0 = not yet seeded
    }
}
