using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial struct AgentMetabolismSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var vitals in SystemAPI.Query<RefRW<AgentVitals>>())
            {
                var v = vitals.ValueRO;
                v.Hunger = math.saturate(v.Hunger + 0.02f * dt);
                v.Energy = math.saturate(v.Energy - 0.01f * dt);
                vitals.ValueRW = v;
            }
        }
    }
}
