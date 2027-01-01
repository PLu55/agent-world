using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Computes valence and arousal from what the agent believes about its
    // body, and mood from both. Must not read the body itself or its signals.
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

        public const float MoodTime = 180f;      // seconds over which mood forms
        public const float UsualOutlook = 0.02f; // expected imbalance that leaves mood neutral
        public const float OutlookScale = 0.05f; // difference from it that feels strong

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var (emotion, mood, belief, expected, action, models, weights) in
                SystemAPI.Query<RefRW<AgentEmotion>, RefRW<AgentMood>, RefRO<AgentBodyBelief>,
                    RefRO<AgentBodyExpectation>, RefRO<AgentAction>, RefRO<AgentModels>, DynamicBuffer<AgentWeight>>())
            {
                var model = new BodyModel
                {
                    Kind = models.ValueRO.Body, Weights = weights.AsNativeArray().Reinterpret<float>()
                };
                emotion.ValueRW = Step(emotion.ValueRO, belief.ValueRO, expected.ValueRO,
                    model.Rates(0f, belief.ValueRO.Mean.x, 0f), dt);
                mood.ValueRW = Step(mood.ValueRO, emotion.ValueRO, action.ValueRO, dt);
            }
        }

        public static AgentMood Step(AgentMood mood, in AgentEmotion emotion, in AgentAction action, float dt)
        {
            float keep = math.exp(-dt / MoodTime);
            if (action.Kind != AgentActionKind.None)
                mood.Valence = math.lerp(Outlook(action), mood.Valence, keep);
            mood.Arousal = math.lerp(emotion.Arousal, mood.Arousal, keep);
            return mood;
        }

        // How good the future looks under the agent's own choice, -1..1. Emotional
        // valence would not do here: it follows change, so it averages to nothing.
        public static float Outlook(in AgentAction action) =>
            math.tanh((UsualOutlook - action.Outlook) / OutlookScale);

        // idleRates: expected change of hunger and energy per second while doing nothing
        public static AgentEmotion Step(AgentEmotion emotion, in AgentBodyBelief belief,
            in AgentBodyExpectation expected, float2 idleRates, float dt)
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
            var ahead = AgentBodyBeliefSystem.Predict(belief, idleRates, ArousalHorizon);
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
