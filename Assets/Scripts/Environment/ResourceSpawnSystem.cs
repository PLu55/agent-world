using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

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

                using var resources = GroundPlacement.Spawn(em, spawner.Prefab, spawner.Count, spawner.FirstId,
                    spawner.Center, spawner.HalfExtents, seed, PlacementSalt);
                for (int i = 0; i < resources.Length; i++)
                    em.SetComponentData(resources[i], new ResourceId { Value = spawner.FirstId + (uint)i });
            }
        }
    }
}
