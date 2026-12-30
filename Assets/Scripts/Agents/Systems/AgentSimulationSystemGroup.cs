using Unity.Entities;

namespace AgentWorld
{
    // Runs agent simulation on the fixed timestep so results do not depend
    // on the rendering frame rate.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(EnvironmentSystemGroup))]
    public partial class AgentSimulationSystemGroup : ComponentSystemGroup
    {
    }
}
