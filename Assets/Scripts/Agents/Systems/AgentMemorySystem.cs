using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Remembers events that felt strongly good or bad. An event starts when
    // valence becomes strong and ends when it fades or changes sign. Uses the
    // agent's beliefs and affect only.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentModulationSystem))]
    [UpdateBefore(typeof(AgentActionSystem))]
    public partial struct AgentMemorySystem : ISystem
    {
        public const float StartValence = 0.5f;
        public const float EndValence = 0.25f;
        const float PeakMargin = 0.02f;
        public const float SamePlace = 3f;   // events closer than this are remembered as one
        public const float RecallRange = 5f; // how far around it an event colours a place

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float time = (float)SystemAPI.Time.ElapsedTime;
            bool on = !SystemAPI.TryGetSingleton<AgentFeatures>(out var features) || features.EventMemory;
            foreach (var (current, events, emotion, modulation, belief, expected, transform) in
                SystemAPI.Query<RefRW<AgentCurrentEvent>, DynamicBuffer<AgentEvent>, RefRO<AgentEmotion>,
                    RefRO<AgentModulation>, RefRO<AgentBodyBelief>, RefRO<AgentBodyExpectation>, RefRO<LocalTransform>>())
            {
                if (!on)
                {
                    current.ValueRW = default;
                    events.Clear();
                    continue;
                }
                float imbalance = AgentAffectSystem.Imbalance(belief.ValueRO.Mean, expected.ValueRO);
                if (Step(ref current.ValueRW, emotion.ValueRO, imbalance, transform.ValueRO.Position.xz, time, out var ended))
                    Remember(events, ended, modulation.ValueRO.LearningGain);
            }
        }

        // Follows the current event. True when one has just ended.
        public static bool Step(ref AgentCurrentEvent current, in AgentEmotion emotion, float imbalance,
            float2 position, float time, out AgentEvent ended)
        {
            ended = default;
            bool hasEnded = current.Sign != 0f && emotion.Valence * current.Sign < EndValence;
            if (hasEnded)
            {
                ended = new AgentEvent
                {
                    Position = current.Position, Time = time,
                    Relief = current.Start - imbalance, Strength = current.Arousal
                };
                current = default;
            }

            float strength = math.abs(emotion.Valence);
            if (current.Sign == 0f && strength >= StartValence)
            {
                current.Sign = math.sign(emotion.Valence);
                current.Start = emotion.SmoothedImbalance; // as it was before the change
            }
            if (current.Sign != 0f)
            {
                // Valence levels off when it is extreme. The margin keeps the place
                // where it first got there, not where the agent went next.
                if (strength > current.Peak + PeakMargin)
                {
                    current.Peak = strength;
                    current.Position = position;
                }
                current.Arousal = math.max(current.Arousal, emotion.Arousal);
            }
            return hasEnded;
        }

        // Stores an event. One at a remembered place corrects that memory.
        // Otherwise it takes free room or the place of the faintest memory.
        public static void Remember(DynamicBuffer<AgentEvent> events, in AgentEvent added, float learningGain)
        {
            int faintest = 0;
            for (int i = 0; i < events.Length; i++)
            {
                var known = events[i];
                if (math.distance(known.Position, added.Position) < SamePlace)
                {
                    float before = known.Vividness(added.Time);
                    known.Relief = math.lerp(added.Relief, known.Relief, math.exp2(-learningGain));
                    known.Position = math.lerp(known.Position, added.Position, 0.5f);
                    known.Strength = math.max(before, added.Strength);
                    known.Time = added.Time;
                    events[i] = known;
                    return;
                }
                if (known.Vividness(added.Time) < events[faintest].Vividness(added.Time))
                    faintest = i;
            }
            if (events.Length < AgentEvent.Capacity)
                events.Add(added);
            else
                events[faintest] = added;
        }

        // The relief that memories lead the agent to expect at a place.
        public static float Recall(in DynamicBuffer<AgentEvent> events, float2 place, float time)
        {
            float relief = 0f;
            for (int i = 0; i < events.Length; i++)
            {
                float distance = math.distancesq(events[i].Position, place);
                relief += events[i].Vividness(time) * events[i].Relief
                    * math.exp(-0.5f * distance / (RecallRange * RecallRange));
            }
            return relief;
        }
    }
}
