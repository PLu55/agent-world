using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Predicts the body's state and corrects the prediction with its signals,
    // each according to its precision (a Kalman filter per variable).
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentReflexSystem))]
    public partial struct AgentBodyBeliefSystem : ISystem
    {
        // How much variance a belief gains per second without a signal. Covers
        // what the agent does not predict, such as its own reflexes.
        public const float ProcessNoise = 1e-4f;

        // The agent's own model of its metabolism, per second.
        public static float2 ExpectedMetabolism =>
            new float2(AgentMetabolismSystem.HungerRate, -AgentMetabolismSystem.EnergyDecay);

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var (belief, signals) in
                SystemAPI.Query<RefRW<AgentBodyBelief>, RefRO<AgentBodySignals>>())
            {
                belief.ValueRW = Correct(Predict(belief.ValueRO, dt), signals.ValueRO.Value);
            }
        }

        public static AgentBodyBelief Predict(AgentBodyBelief belief, float dt)
        {
            belief.Mean += ExpectedMetabolism * dt;
            belief.Precision = 1f / (1f / belief.Precision + ProcessNoise * dt);
            return belief;
        }

        public static AgentBodyBelief Correct(AgentBodyBelief belief, float2 signal)
        {
            float2 precision = belief.Precision + belief.SignalPrecision;
            belief.Mean += belief.SignalPrecision / precision * (signal - belief.Mean);
            belief.Precision = precision;
            return belief;
        }
    }
}
