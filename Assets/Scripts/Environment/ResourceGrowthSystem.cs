using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Lets eaten resources grow back to their capacity.
    [BurstCompile]
    [UpdateInGroup(typeof(EnvironmentSystemGroup))]
    public partial struct ResourceGrowthSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var resource in SystemAPI.Query<RefRW<Resource>>())
            {
                if (resource.ValueRO.Amount < resource.ValueRO.Capacity)
                    resource.ValueRW.Amount = Step(resource.ValueRO, dt);
            }
        }

        public static float Step(in Resource resource, float dt)
        {
            return math.min(resource.Capacity, resource.Amount + resource.GrowthRate * dt);
        }
    }
}
