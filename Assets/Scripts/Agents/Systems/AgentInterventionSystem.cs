using Unity.Burst;
using Unity.Entities;

namespace AgentWorld
{
    // Carries out an experiment's interventions. Runs after affect has been
    // computed and before anything uses it, so a held state replaces the
    // agent's own. A held emotion does not reach mood, which is a state of its own.
    // Draws no random numbers, so a run matches its control until the start.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentAffectSystem))]
    [UpdateBefore(typeof(AgentModulationSystem))]
    public partial struct AgentInterventionSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
            state.RequireForUpdate<AgentIntervention>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float time = (float)SystemAPI.Time.ElapsedTime;
            var interventions = SystemAPI.GetSingletonBuffer<AgentIntervention>();
            for (int i = 0; i < interventions.Length; i++)
            {
                var intervention = interventions[i];
                if (time < intervention.Start || intervention.Applied)
                    continue;
                float value = intervention.Value;
                switch (intervention.Target)
                {
                    case InterventionTarget.SignalNoise:
                        foreach (var signals in SystemAPI.Query<RefRW<AgentBodySignals>>())
                            signals.ValueRW.NoiseSd *= value;
                        intervention.Applied = true;
                        break;
                    case InterventionTarget.SignalTrust:
                        foreach (var belief in SystemAPI.Query<RefRW<AgentBodyBelief>>())
                            belief.ValueRW.SignalPrecision *= value;
                        intervention.Applied = true;
                        break;
                    case InterventionTarget.Valence:
                        foreach (var emotion in SystemAPI.Query<RefRW<AgentEmotion>>())
                            emotion.ValueRW.Valence = value;
                        break;
                    case InterventionTarget.Arousal:
                        foreach (var emotion in SystemAPI.Query<RefRW<AgentEmotion>>())
                            emotion.ValueRW.Arousal = value;
                        break;
                    case InterventionTarget.MoodValence:
                        foreach (var mood in SystemAPI.Query<RefRW<AgentMood>>())
                            mood.ValueRW.Valence = value;
                        break;
                    case InterventionTarget.MoodArousal:
                        foreach (var mood in SystemAPI.Query<RefRW<AgentMood>>())
                            mood.ValueRW.Arousal = value;
                        break;
                }
                interventions[i] = intervention;
            }
        }
    }
}
