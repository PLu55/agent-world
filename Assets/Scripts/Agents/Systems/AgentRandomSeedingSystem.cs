using Unity.Burst;
using Unity.Entities;

namespace AgentWorld
{
    // Seeds each agent's random stream from the simulation seed and its id.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup), OrderFirst = true)]
    public partial struct AgentRandomSeedingSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            uint seed = SystemAPI.GetSingleton<SimulationConfig>().Seed;
            foreach (var (id, rng) in SystemAPI.Query<RefRO<AgentId>, RefRW<AgentRandom>>())
            {
                if (rng.ValueRO.Value.state == 0u)
                    rng.ValueRW.Value = SimulationRandom.Create(seed, id.ValueRO.Value);
            }
        }
    }
}
