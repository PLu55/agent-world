using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    public enum ModelKind : byte
    {
        Fixed,   // given by the designer, never changes
        Learned  // a small neural network, trained by what the agent lives through
    }

    // Which model an agent uses for each part of its mind.
    public struct AgentModels : IComponentData
    {
        public ModelKind Body;   // what each activity does to the body
        public ModelKind World;  // where food is, for places it has no fresh memory of
        public ModelKind Habits; // fixed: no habits. Learned: kinds of action that served it well
    }

    // The rates of the agent's true metabolism, per second. Hidden from its mind.
    public struct AgentMetabolism : IComponentData
    {
        public float HungerRate, EnergyDecay, WalkingCost, RestRecovery;

        public static AgentMetabolism Typical => new AgentMetabolism
        {
            HungerRate = AgentMetabolismSystem.HungerRate,
            EnergyDecay = AgentMetabolismSystem.EnergyDecay,
            WalkingCost = AgentMetabolismSystem.WalkingCost,
            RestRecovery = AgentMetabolismSystem.RestRecovery
        };
    }

    // The weights of the agent's networks, one network after the other.
    [InternalBufferCapacity(0)]
    public struct AgentWeight : IBufferElementData
    {
        public float Value;
    }

    // What learning has to remember from one step to the next.
    public struct AgentLearner : IComponentData
    {
        public float2 BodyError;      // signal minus prediction this step: hunger and energy
        public uint Steps;
        public AgentActionKind Kind;  // what the agent has been doing since Start
        public float4 Situation;      // as it was at Start
        public float Start;           // simulation time in seconds
        public float StartImbalance;
    }
}
