using Unity.Entities;

namespace AgentWorld
{
    // Updates the world around the agents on the fixed timestep, before the
    // agents themselves.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    public partial class EnvironmentSystemGroup : ComponentSystemGroup
    {
    }
}
