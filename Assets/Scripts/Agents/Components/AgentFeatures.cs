using Unity.Entities;

namespace AgentWorld
{
    // Singleton: which parts of the mind the agents of a scene have. Without
    // it agents keep their own models, and affect and event memory are on.
    public struct AgentFeatures : IComponentData
    {
        public AgentModels Models;
        public bool AffectModulation; // emotion and mood tune learning, choice, attention and reflexes
        public bool EventMemory;      // strong events are remembered and recalled

        public static AgentFeatures Default => new AgentFeatures { AffectModulation = true, EventMemory = true };
    }
}
