using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    public partial struct AgentMetabolismSystem : ISystem
    {
        public const float HungerRate = 0.02f;  // per second
        public const float EnergyDecay = 0.01f; // per second

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var vitals in SystemAPI.Query<RefRW<AgentVitals>>())
            {
                vitals.ValueRW = Step(vitals.ValueRO, dt);
            }
        }

        public static AgentVitals Step(AgentVitals v, float dt)
        {
            v.Hunger = math.saturate(v.Hunger + HungerRate * dt);
            v.Energy = math.saturate(v.Energy - EnergyDecay * dt);
            return v;
        }
    }
}
