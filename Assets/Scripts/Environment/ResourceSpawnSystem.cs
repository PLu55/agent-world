using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Spawns each enabled spawner's resources on the first fixed step.
    [BurstCompile]
    [UpdateInGroup(typeof(EnvironmentSystemGroup), OrderFirst = true)]
    public partial struct ResourceSpawnSystem : ISystem
    {
        const uint PlacementSalt = 0x85EBCA6Bu;

        EntityQuery m_Spawners;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            m_Spawners = SystemAPI.QueryBuilder().WithAll<ResourceSpawner>().Build();
            state.RequireForUpdate<SimulationConfig>();
            state.RequireForUpdate(m_Spawners);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (m_Spawners.IsEmpty)
                return;

            uint seed = SystemAPI.GetSingleton<SimulationConfig>().Seed;
            var em = state.EntityManager;
            using var spawners = m_Spawners.ToEntityArray(Allocator.Temp);
            foreach (var entity in spawners)
            {
                var spawner = em.GetComponentData<ResourceSpawner>(entity);
                em.SetComponentEnabled<ResourceSpawner>(entity, false);

                using var resources = em.Instantiate(spawner.Prefab, spawner.Count, Allocator.Temp);
                for (int i = 0; i < resources.Length; i++)
                {
                    uint id = spawner.FirstId + (uint)i;
                    float2 xz = GroundPlacement.Place(spawner.Center, spawner.HalfExtents, seed, id, PlacementSalt);
                    var transform = em.GetComponentData<LocalTransform>(resources[i]);
                    transform.Position = new float3(xz.x, transform.Position.y, xz.y);
                    em.SetComponentData(resources[i], transform);
                    em.SetComponentData(resources[i], new ResourceId { Value = id });
                }
            }
        }
    }
}
