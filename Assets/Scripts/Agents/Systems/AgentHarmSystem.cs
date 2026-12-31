using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Lowers the integrity of agents that are inside a danger.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentMetabolismSystem))]
    public partial struct AgentHarmSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<Danger>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var (danger, dangerTransform) in SystemAPI.Query<RefRO<Danger>, RefRO<LocalTransform>>())
            {
                // Dangers are few, so checking each against all agents is cheap
                // and needs no limit on their size.
                float2 center = dangerTransform.ValueRO.Position.xz;
                float radiusSq = danger.ValueRO.Radius * danger.ValueRO.Radius;
                float harm = danger.ValueRO.HarmRate * dt;
                foreach (var (body, transform) in SystemAPI.Query<RefRW<AgentBody>, RefRO<LocalTransform>>())
                {
                    if (math.distancesq(transform.ValueRO.Position.xz, center) <= radiusSq)
                        body.ValueRW.Integrity = math.max(0f, body.ValueRO.Integrity - harm);
                }
            }
        }
    }
}
