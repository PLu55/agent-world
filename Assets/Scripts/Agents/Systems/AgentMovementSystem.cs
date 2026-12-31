using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentMetabolismSystem))]
    public partial struct AgentMovementSystem : ISystem
    {
        public const float MinX = -4f;
        public const float MaxX = 4f;

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;

            foreach (var (transform, movement) in
                SystemAPI.Query<RefRW<LocalTransform>, RefRW<AgentMovement>>())
            {
                float3 pos = transform.ValueRO.Position;
                var m = movement.ValueRO;
                Step(ref pos, ref m, dt);
                transform.ValueRW.Position = pos;
                transform.ValueRW.Rotation = Facing(m.Direction);
                movement.ValueRW = m;
            }
        }

        // Turns the agent's forward (+Z) side towards its direction along X.
        // Written out rather than computed, so it is exact on every platform.
        public static quaternion Facing(float direction)
        {
            const float halfSqrt2 = 0.70710678f; // sin and cos of 45 degrees, half the turn
            return new quaternion(0f, direction < 0f ? -halfSqrt2 : halfSqrt2, 0f, halfSqrt2);
        }

        // Moves along X and reverses direction at the bounds.
        public static void Step(ref float3 pos, ref AgentMovement m, float dt)
        {
            pos.x += m.Direction * m.Speed * dt;

            if (pos.x >= MaxX)
            {
                pos.x = MaxX;
                m.Direction = -1f;
            }
            else if (pos.x <= MinX)
            {
                pos.x = MinX;
                m.Direction = 1f;
            }
        }
    }
}
