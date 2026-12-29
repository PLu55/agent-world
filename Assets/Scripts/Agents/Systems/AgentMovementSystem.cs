using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial struct AgentMovementSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            const float minX = -4f;
            const float maxX = 4f;

            foreach (var (transform, movement) in
                SystemAPI.Query<RefRW<LocalTransform>, RefRW<AgentMovement>>())
            {
                float3 pos = transform.ValueRO.Position;
                var m = movement.ValueRO;
                pos.x += m.Direction * m.Speed * dt;

                if (pos.x >= maxX)
                {
                    pos.x = maxX;
                    m.Direction = -1f;
                }
                else if (pos.x <= minX)
                {
                    pos.x = minX;
                    m.Direction = 1f;
                }

                transform.ValueRW.Position = pos;
                movement.ValueRW = m;
            }
        }
    }
}