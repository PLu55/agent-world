using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Lets affect tune the rest of the mind. Emotion acts on learning, attention
    // and reflexes, which have to be quick, and mood on choice. Without this
    // system agents keep their neutral settings and affect has no effect.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentAffectSystem))]
    [UpdateBefore(typeof(AgentActionSystem))]
    public partial struct AgentModulationSystem : ISystem
    {
        public const float LearningSensitivity = 1f;
        public const float PrecisionSensitivity = 2f;
        public const float InformationSensitivity = 3f;
        public const float AttentionSensitivity = 1.5f;
        public const float SmallNeed = 0.1f; // squared gap, such as 0.3 in hunger
        public const float ReflexSensitivity = 2f;
        public const float CalmArousal = 0.35f; // leaves curiosity and reflexes as they are

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            bool on = !SystemAPI.TryGetSingleton<AgentFeatures>(out var features) || features.AffectModulation;
            foreach (var (modulation, emotion, mood, body, expected) in
                SystemAPI.Query<RefRW<AgentModulation>, RefRO<AgentEmotion>, RefRO<AgentMood>,
                    RefRO<AgentBodyBelief>, RefRO<AgentBodyExpectation>>())
            {
                modulation.ValueRW = on
                    ? Modulate(emotion.ValueRO, mood.ValueRO, body.ValueRO.Mean, expected.ValueRO)
                    : AgentModulation.Neutral;
            }
        }

        public static AgentModulation Modulate(in AgentEmotion emotion, in AgentMood mood,
            float3 body, in AgentBodyExpectation expected)
        {
            var modulation = AgentModulation.Neutral;
            // Things getting worse suggests that beliefs are out of date. Relief does
            // not slow learning down: an agent would then miss that its food runs out.
            modulation.LearningGain *= math.exp(LearningSensitivity * math.max(0f, -emotion.Valence));
            // Mood is the agent's confidence that its choices turn out well.
            modulation.ChoicePrecision *= math.exp(PrecisionSensitivity * mood.Valence);
            // Lasting demand puts the body before curiosity.
            modulation.InformationValue *= math.exp(-InformationSensitivity * (mood.Arousal - CalmArousal));
            modulation.Attention = Attention(emotion.Arousal, body, expected);
            // Under demand fast reflexes get precedence; in calm, planned action does.
            modulation.ReflexGain *= math.exp(ReflexSensitivity * (emotion.Arousal - CalmArousal));
            return modulation;
        }

        // Arousal moves attention to what bears on the body's most pressing gap:
        // food for hunger, dangers for lost integrity. Low energy has no cause
        // or cure to look for, so it leaves attention spread out.
        static float3 Attention(float arousal, float3 body, in AgentBodyExpectation expected)
        {
            float3 gap = body - expected.Value;
            float3 need = expected.Weight * gap * gap;
            // By PerceptKind: agents, food, dangers. Small gaps are not worth narrowing for.
            var relevance = new float3(0f, need.x, need.z) / (math.csum(need) + SmallNeed);
            float3 share = math.exp(AttentionSensitivity * arousal * relevance);
            return 3f * share / math.csum(share);
        }
    }
}
