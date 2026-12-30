using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Spawns each enabled spawner's population on the first fixed step, before
    // the random streams are seeded.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup), OrderFirst = true)]
    [UpdateBefore(typeof(AgentRandomSeedingSystem))]
    public partial struct AgentSpawnSystem : ISystem
    {
        // Keeps placement separate from the agent's own behaviour stream.
        const uint PlacementSalt = 0x9E3779B9u;

        EntityQuery m_Spawners;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            m_Spawners = SystemAPI.QueryBuilder().WithAll<AgentSpawner>().Build();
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
                var spawner = em.GetComponentData<AgentSpawner>(entity);
                em.SetComponentEnabled<AgentSpawner>(entity, false);

                using var agents = em.Instantiate(spawner.Prefab, spawner.Count, Allocator.Temp);
                for (int i = 0; i < agents.Length; i++)
                {
                    uint id = spawner.FirstId + (uint)i;
                    var transform = em.GetComponentData<LocalTransform>(agents[i]);
                    transform.Position = Place(spawner, seed, id, transform.Position.y);
                    em.SetComponentData(agents[i], transform);
                    em.SetComponentData(agents[i], new AgentId { Value = id });
                }
            }
        }

        // Depends only on the seed and the agent's id, so changing the
        // population size does not move the agents that remain.
        public static float3 Place(in AgentSpawner spawner, uint seed, uint id, float height)
        {
            var rng = SimulationRandom.Create(seed, math.hash(new uint2(id, PlacementSalt)));
            float2 xz = spawner.Center + rng.NextFloat2(-spawner.HalfExtents, spawner.HalfExtents);
            return new float3(xz.x, height, xz.y);
        }
    }
}
