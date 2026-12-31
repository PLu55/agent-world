using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    public struct AgentMovement : IComponentData
    {
        public float Speed;      // Unity units per second
        public float Direction;  // +1 or -1 along X
    }

    // The true body state. Hidden from the agent's mind: only metabolism,
    // reflexes, actions and the body's signals may read or write it.
    public struct AgentBody : IComponentData
    {
        public float Hunger;      // 0..1
        public float Energy;      // 0..1
        public float EnergyStore; // reserve that reflexes can release; not sensed
    }

    // In the components below, x is hunger and y is energy.

    // What the body reports about itself this step.
    public struct AgentBodySignals : IComponentData
    {
        public float2 Value;      // body state plus noise, so it can leave 0..1
        public float2 NoiseSd;    // standard deviation of the noise
    }

    // The body state the agent expects to be in, which acts as its set point.
    public struct AgentBodyExpectation : IComponentData
    {
        public float2 Value;
        public float2 Weight;     // how much a deviation matters
    }

    // What the agent believes about its body.
    public struct AgentBodyBelief : IComponentData
    {
        public float2 Mean;
        public float2 Precision;       // confidence: 1 / variance
        public float2 SignalPrecision; // how far the agent trusts each signal
    }

    // Summarizes the agent's beliefs about its body. Never set by hand.
    public struct AgentEmotion : IComponentData
    {
        public float Valence;           // -1..1, body believed to get worse or better
        public float Arousal;           // 0..1, expected bodily demand
        public float SmoothedImbalance; // recent average, for judging change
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
