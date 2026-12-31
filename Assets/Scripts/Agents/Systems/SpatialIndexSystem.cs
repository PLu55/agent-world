using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Sorts agents, food and dangers into grid cells, so that nearby ones can
    // be found without checking all of them. The order inside a cell is not
    // defined: users must not let their results depend on it.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateBefore(typeof(AgentMetabolismSystem))]
    public partial struct SpatialIndexSystem : ISystem
    {
        EntityQuery m_Agents, m_Resources, m_Dangers;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            m_Agents = SystemAPI.QueryBuilder().WithAll<AgentId, LocalTransform>().Build();
            m_Resources = SystemAPI.QueryBuilder().WithAll<Resource, ResourceId, LocalTransform>().Build();
            m_Dangers = SystemAPI.QueryBuilder().WithAll<Danger, DangerId, LocalTransform>().Build();
            state.EntityManager.CreateSingleton(new SpatialIndex
            {
                Cells = new NativeParallelMultiHashMap<int2, SpatialEntry>(1024, Allocator.Persistent)
            });
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            SystemAPI.GetSingletonRW<SpatialIndex>().ValueRW.Cells.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var cells = SystemAPI.GetSingletonRW<SpatialIndex>().ValueRW.Cells;
            cells.Clear();
            int count = m_Agents.CalculateEntityCount() + m_Resources.CalculateEntityCount()
                + m_Dangers.CalculateEntityCount();
            if (cells.Capacity < count)
                cells.Capacity = 2 * count;

            foreach (var (id, transform) in SystemAPI.Query<RefRO<AgentId>, RefRO<LocalTransform>>())
            {
                Add(cells, new SpatialEntry
                {
                    Id = id.ValueRO.Value, Kind = PerceptKind.Agent, Position = transform.ValueRO.Position.xz
                });
            }
            foreach (var (id, resource, transform) in
                SystemAPI.Query<RefRO<ResourceId>, RefRO<Resource>, RefRO<LocalTransform>>())
            {
                if (resource.ValueRO.Kind == ResourceKind.Food && resource.ValueRO.Amount > 0f)
                {
                    Add(cells, new SpatialEntry
                    {
                        Id = id.ValueRO.Value, Kind = PerceptKind.Food, Position = transform.ValueRO.Position.xz,
                        Amount = resource.ValueRO.Amount
                    });
                }
            }
            foreach (var (id, danger, transform) in
                SystemAPI.Query<RefRO<DangerId>, RefRO<Danger>, RefRO<LocalTransform>>())
            {
                Add(cells, new SpatialEntry
                {
                    Id = id.ValueRO.Value, Kind = PerceptKind.Danger, Position = transform.ValueRO.Position.xz,
                    Radius = danger.ValueRO.Radius
                });
            }
        }

        static void Add(NativeParallelMultiHashMap<int2, SpatialEntry> cells, in SpatialEntry entry)
        {
            cells.Add(SpatialIndex.CellOf(entry.Position), entry);
        }
    }
}
