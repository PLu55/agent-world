using Unity.Burst;
using Unity.Collections;
using Unity.Entities;

namespace AgentWorld
{
    // Spawns each enabled spawner's dangers on the first fixed step.
    [BurstCompile]
    [UpdateInGroup(typeof(EnvironmentSystemGroup), OrderFirst = true)]
    public partial struct DangerSpawnSystem : ISystem
    {
        const uint PlacementSalt = 0xC2B2AE35u;

        EntityQuery m_Spawners;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            m_Spawners = SystemAPI.QueryBuilder().WithAll<DangerSpawner>().Build();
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
                var spawner = em.GetComponentData<DangerSpawner>(entity);
                em.SetComponentEnabled<DangerSpawner>(entity, false);

                using var dangers = GroundPlacement.Spawn(em, spawner.Prefab, spawner.Count, spawner.FirstId,
                    spawner.Center, spawner.HalfExtents, seed, PlacementSalt);
                for (int i = 0; i < dangers.Length; i++)
                    em.SetComponentData(dangers[i], new DangerId { Value = spawner.FirstId + (uint)i });
            }
        }
    }
}
