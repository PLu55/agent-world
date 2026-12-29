using Unity.Entities;

namespace AgentWorld
{
    // Singleton holding world-wide simulation settings.
    public struct SimulationConfig : IComponentData
    {
        public uint Seed;   // root seed for all random streams
    }
}
