using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // A remembered event: a time when the agent's body suddenly seemed to get
    // better or worse, and where that was.
    [InternalBufferCapacity(0)]
    public struct AgentEvent : IBufferElementData
    {
        public float2 Position;  // XZ
        public float Time;       // simulation time in seconds
        public float Relief;     // fall in believed imbalance; negative if things got worse
        public float Strength;   // arousal at the time, 0..1

        public const int Capacity = 16;
        public const float MemoryTime = 600f; // seconds

        // How vivid the memory still is.
        public float Vividness(float time) => Strength * math.exp(math.min(0f, Time - time) / MemoryTime);
    }

    // The event going on now, if any.
    public struct AgentCurrentEvent : IComponentData
    {
        public float Sign;       // 1 getting better, -1 getting worse, 0 no event
        public float Start;      // believed imbalance before the event
        public float2 Position;  // where the feeling was strongest
        public float Peak;       // strongest valence, without its sign
        public float Arousal;    // highest arousal
    }
}
