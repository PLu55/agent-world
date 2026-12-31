using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Keeps beliefs about where things are. Predicts and corrects them like
    // body beliefs: uncertainty grows with time and shrinks with each percept.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentPerceptionSystem))]
    public partial struct AgentWorldBeliefSystem : ISystem
    {
        // Variance gained per second. Agents move, the rest stays in place.
        public const float AgentDrift = 1f;
        public const float StaticDrift = 0.001f;

        public const float MaxVariance = 4f; // more uncertain beliefs are forgotten
        public const int CapacityPerKind = 8;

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

            void Execute(ref DynamicBuffer<AgentWorldBelief> beliefs, in DynamicBuffer<AgentPercept> percepts)
            {
                Predict(beliefs, DeltaTime);
                for (int i = 0; i < percepts.Length; i++)
                    Correct(beliefs, percepts[i]);
            }
        }

        // Lets beliefs grow uncertain and forgets those that are too uncertain.
        public static void Predict(DynamicBuffer<AgentWorldBelief> beliefs, float dt)
        {
            for (int i = beliefs.Length - 1; i >= 0; i--)
            {
                var belief = beliefs[i];
                belief.Variance += (belief.Kind == PerceptKind.Agent ? AgentDrift : StaticDrift) * dt;
                if (belief.Variance > MaxVariance)
                    beliefs.RemoveAt(i);
                else
                    beliefs[i] = belief;
            }
        }

        public static void Correct(DynamicBuffer<AgentWorldBelief> beliefs, in AgentPercept percept)
        {
            int sameKind = 0, leastCertain = -1;
            for (int i = 0; i < beliefs.Length; i++)
            {
                var belief = beliefs[i];
                if (belief.Kind != percept.Kind)
                    continue;
                if (belief.Id == percept.Id)
                {
                    float gain = belief.Variance / (belief.Variance + percept.Variance);
                    belief.Position += gain * (percept.Position - belief.Position);
                    belief.Variance *= 1f - gain;
                    belief.Radius = percept.Radius;
                    beliefs[i] = belief;
                    return;
                }
                sameKind++;
                if (leastCertain < 0 || belief.Variance > beliefs[leastCertain].Variance)
                    leastCertain = i;
            }

            var added = new AgentWorldBelief
            {
                Id = percept.Id, Kind = percept.Kind, Position = percept.Position,
                Radius = percept.Radius, Variance = percept.Variance
            };
            if (sameKind < CapacityPerKind)
                beliefs.Add(added);
            else
                beliefs[leastCertain] = added;
        }
    }
}
