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

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new BeliefJob { DeltaTime = SystemAPI.Time.DeltaTime }.ScheduleParallel();
        }

        [BurstCompile]
        partial struct BeliefJob : IJobEntity
        {
            public float DeltaTime;

            void Execute(ref AgentBodyBelief beliefRef, ref AgentInjuryBelief injury, ref AgentLearner learner,
                in AgentBodySignals signals, in AgentBodyExpectation expected, in AgentModels models, in DynamicBuffer<AgentWeight> weights,
                in DynamicBuffer<AgentWorldBelief> world, in AgentAction action, in AgentMovement movement,
                in LocalTransform transform)
            {
                // The agent knows what it is doing and tastes what it eats, so it
                // predicts the effect of both on its body.
                var model = new BodyModel { Kind = models.Body, Weights = weights.AsNativeArray().Reinterpret<float>() };
                float2 rates = model.Rates(AgentMetabolismSystem.Activity(action, movement, DeltaTime),
                    beliefRef.Mean.x, BodyModel.Shortfall(beliefRef, expected));
                var predicted = Predict(beliefRef, rates, DeltaTime);
                predicted.Mean.x -= action.Eaten;
                learner.BodyError = signals.Value.xy - predicted.Mean.xy;
                var belief = Correct(predicted, signals.Value);

                uint danger = InjuryInference.FindDanger(world.AsNativeArray(), transform.Position.xz);
                injury = InjuryInference.Step(injury, signals.Value.z, 1f / belief.SignalPrecision.z, danger, DeltaTime);
                InjuryInference.Combine(injury, out belief.Mean.z, out float variance);
                belief.Precision.z = 1f / variance;
                beliefRef = belief;
            }
        }

        // rates: expected change of hunger and energy per second
        public static AgentBodyBelief Predict(AgentBodyBelief belief, float2 rates, float dt)
        {
            belief.Mean += new float3(rates, AgentMetabolismSystem.HealRate) * dt;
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
