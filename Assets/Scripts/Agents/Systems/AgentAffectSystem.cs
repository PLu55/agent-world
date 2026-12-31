using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Computes valence and arousal from what the agent believes about its
    // body. Must not read the body itself or its signals.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentBodyBeliefSystem))]
    [UpdateBefore(typeof(AgentActionSystem))]
    public partial struct AgentAffectSystem : ISystem
    {
        public const float ValenceTime = 5f;     // seconds over which change is judged
        public const float ValenceScale = 0.02f; // change in imbalance per second that feels strong
        public const float ArousalHorizon = 10f; // seconds the agent looks ahead
        public const float ArousalScale = 0.3f;  // expected imbalance that is strongly arousing

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var (emotion, belief, expected) in
                SystemAPI.Query<RefRW<AgentEmotion>, RefRO<AgentBodyBelief>, RefRO<AgentBodyExpectation>>())
            {
                emotion.ValueRW = Step(emotion.ValueRO, belief.ValueRO, expected.ValueRO, dt);
            }
        }

        public static AgentEmotion Step(
            AgentEmotion emotion, in AgentBodyBelief belief, in AgentBodyExpectation expected, float dt)
        {
            // Moving the average towards the present and dividing the remaining
            // gap by its time constant gives the smoothed rate of change.
            float imbalance = Imbalance(belief.Mean, expected);
            emotion.SmoothedImbalance = math.lerp(
                imbalance, emotion.SmoothedImbalance, math.exp(-dt / ValenceTime));
            float change = (imbalance - emotion.SmoothedImbalance) / ValenceTime;
            emotion.Valence = math.tanh(-change / ValenceScale);

            // Expected imbalance ahead, if the agent does nothing. Uncertainty
            // about the body adds to it.
            var ahead = AgentBodyBeliefSystem.Predict(belief, ArousalHorizon);
            float demand = Imbalance(ahead.Mean, expected) + 0.5f * math.csum(expected.Weight / ahead.Precision);
            emotion.Arousal = 1f - math.exp(-demand / ArousalScale);
            return emotion;
        }

        public static float Imbalance(float3 body, float3 setPoint, float3 weight)
        {
            float3 gap = body - setPoint;
            return 0.5f * math.csum(weight * gap * gap);
        }

        // How far a body state is from the expected one.
        public static float Imbalance(float3 body, in AgentBodyExpectation expected)
        {
            return Imbalance(body, expected.Value, expected.Weight);
        }
    }
}
