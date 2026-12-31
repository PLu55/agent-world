using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Predicts the body's state and corrects the prediction with its signals,
    // each according to its precision (a Kalman filter per variable). Integrity
    // also depends on what the agent believes is happening to it.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentWorldBeliefSystem))]
    public partial struct AgentBodyBeliefSystem : ISystem
    {
        // How much variance a belief gains per second without a signal. Covers
        // what the agent does not predict, such as its own reflexes.
        public const float ProcessNoise = 1e-4f;

        // The agent's own model of its metabolism, per second, while idle.
        public static float3 ExpectedMetabolism => new float3(
            AgentMetabolismSystem.HungerRate, -AgentMetabolismSystem.EnergyDecay, AgentMetabolismSystem.HealRate);

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var (beliefRef, injuryRef, signals, transform, world, action, movement) in
                SystemAPI.Query<RefRW<AgentBodyBelief>, RefRW<AgentInjuryBelief>, RefRO<AgentBodySignals>,
                    RefRO<LocalTransform>, DynamicBuffer<AgentWorldBelief>, RefRO<AgentAction>, RefRO<AgentMovement>>())
            {
                // The agent knows what it is doing and tastes what it eats, so it
                // predicts the effect of both on its body.
                var predicted = Predict(beliefRef.ValueRO, dt);
                predicted.Mean.x -= action.ValueRO.Eaten;
                predicted.Mean.y += (AgentMetabolismSystem.EnergyRate(action.ValueRO, movement.ValueRO, dt)
                    + AgentMetabolismSystem.EnergyDecay) * dt;
                var belief = Correct(predicted, signals.ValueRO.Value);

                uint danger = InjuryInference.FindDanger(world.AsNativeArray(), transform.ValueRO.Position.xz);
                var injury = InjuryInference.Step(injuryRef.ValueRO, signals.ValueRO.Value.z,
                    1f / belief.SignalPrecision.z, danger, dt);
                InjuryInference.Combine(injury, out belief.Mean.z, out float variance);
                belief.Precision.z = 1f / variance;

                beliefRef.ValueRW = belief;
                injuryRef.ValueRW = injury;
            }
        }

        public static AgentBodyBelief Predict(AgentBodyBelief belief, float dt)
        {
            belief.Mean += ExpectedMetabolism * dt;
            belief.Precision = 1f / (1f / belief.Precision + ProcessNoise * dt);
            return belief;
        }

        public static AgentBodyBelief Correct(AgentBodyBelief belief, float3 signal)
        {
            float3 precision = belief.Precision + belief.SignalPrecision;
            belief.Mean += belief.SignalPrecision / precision * (signal - belief.Mean);
            belief.Precision = precision;
            return belief;
        }
    }
}
