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
        public const float HealRate = 0.01f;    // integrity per second

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var body in SystemAPI.Query<RefRW<AgentBody>>())
            {
                body.ValueRW = Step(body.ValueRO, dt);
            }
        }

        public static AgentBody Step(AgentBody body, float dt)
        {
            body.Hunger = math.saturate(body.Hunger + HungerRate * dt);
            body.Energy = math.saturate(body.Energy - EnergyDecay * dt);
            body.Integrity = math.saturate(body.Integrity + HealRate * dt);
            return body;
        }
    }
}
