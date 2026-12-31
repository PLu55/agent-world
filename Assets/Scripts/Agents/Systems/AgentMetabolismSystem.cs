using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    public partial struct AgentMetabolismSystem : ISystem
    {
        public const float HungerRate = 0.02f;   // per second
        public const float EnergyDecay = 0.01f;  // per second
        public const float WalkingCost = 0.01f;  // further energy per second
        public const float RestRecovery = 0.03f; // energy per second, before decay
        public const float HealRate = 0.01f;     // integrity per second

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var (body, action, movement) in
                SystemAPI.Query<RefRW<AgentBody>, RefRO<AgentAction>, RefRO<AgentMovement>>())
            {
                body.ValueRW = Step(body.ValueRO, EnergyRate(action.ValueRO, movement.ValueRO, dt), dt);
            }
        }

        // Change in energy per second, given what the agent is doing.
        public static float EnergyRate(in AgentAction action, in AgentMovement movement, float dt)
        {
            bool walking = movement.Speed > 0f && math.any(movement.Direction != 0f);
            if (walking)
                return -EnergyDecay - WalkingCost;
            if (action.Kind == AgentActionKind.None)
                return -EnergyDecay;
            // Standing still is rest, except for the part of the time spent eating.
            float eating = dt > 0f ? math.saturate(action.Eaten / (AgentEatingSystem.EatRate * dt)) : 0f;
            return -EnergyDecay + (1f - eating) * RestRecovery;
        }

        public static AgentBody Step(AgentBody body, float energyRate, float dt)
        {
            body.Hunger = math.saturate(body.Hunger + HungerRate * dt);
            body.Energy = math.saturate(body.Energy + energyRate * dt);
            body.Integrity = math.saturate(body.Integrity + HealRate * dt);
            return body;
        }
    }
}
