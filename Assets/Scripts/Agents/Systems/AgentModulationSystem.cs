using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Lets affect tune learning and choice. Emotion acts on learning, which has
    // to be quick, and mood on choice. Without this system agents keep their
    // neutral settings and affect has no effect.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentAffectSystem))]
    [UpdateBefore(typeof(AgentActionSystem))]
    public partial struct AgentModulationSystem : ISystem
    {
        public const float LearningSensitivity = 1f;
        public const float PrecisionSensitivity = 2f;
        public const float InformationSensitivity = 3f;
        public const float CalmArousal = 0.35f; // a mood that leaves curiosity as it is

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            bool on = !SystemAPI.TryGetSingleton<AgentFeatures>(out var features) || features.AffectModulation;
            foreach (var (modulation, emotion, mood) in
                SystemAPI.Query<RefRW<AgentModulation>, RefRO<AgentEmotion>, RefRO<AgentMood>>())
            {
                modulation.ValueRW = on ? Modulate(emotion.ValueRO, mood.ValueRO) : AgentModulation.Neutral;
            }
        }

        public static AgentModulation Modulate(in AgentEmotion emotion, in AgentMood mood)
        {
            var modulation = AgentModulation.Neutral;
            // Things getting worse suggests that beliefs are out of date. Relief does
            // not slow learning down: an agent would then miss that its food runs out.
            modulation.LearningGain *= math.exp(LearningSensitivity * math.max(0f, -emotion.Valence));
            // Mood is the agent's confidence that its choices turn out well.
            modulation.ChoicePrecision *= math.exp(PrecisionSensitivity * mood.Valence);
            // Lasting demand puts the body before curiosity.
            modulation.InformationValue *= math.exp(-InformationSensitivity * (mood.Arousal - CalmArousal));
            return modulation;
        }
    }
}
