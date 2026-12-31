using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Walks agents in the direction their action chose.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentMetabolismSystem))]
    public partial struct AgentMovementSystem : ISystem
    {
        // Agents stay on the ground, inside a square around the origin.
        public const float WorldHalfSize = 195f;

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var (transform, movement) in
                SystemAPI.Query<RefRW<LocalTransform>, RefRO<AgentMovement>>())
            {
                var m = movement.ValueRO;
                if (m.Speed <= 0f || math.all(m.Direction == 0f))
                    continue; // keeps facing the same way
                transform.ValueRW.Position = Step(transform.ValueRO.Position, m, dt);
                transform.ValueRW.Rotation = Facing(m.Direction);
            }
        }

        // Turns the agent's forward (+Z) side towards an XZ unit vector. Uses
        // only square roots and divisions, which are exact on every platform.
        public static quaternion Facing(float2 direction)
        {
            float cos = math.sqrt(math.max(0f, 0.5f * (1f + direction.y))); // of half the turn
            float sin = math.sqrt(math.max(0f, 0.5f * (1f - direction.y)));
            return new quaternion(0f, direction.x < 0f ? -sin : sin, 0f, cos);
        }

        public static float3 Step(float3 position, in AgentMovement movement, float dt)
        {
            position.xz = math.clamp(
                position.xz + movement.Direction * movement.Speed * dt, -WorldHalfSize, WorldHalfSize);
            return position;
        }
    }
}
