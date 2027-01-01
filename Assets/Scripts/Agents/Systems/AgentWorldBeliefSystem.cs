using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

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

        // The agent's own model of food: how fast it grows back, and its size.
        public const float ExpectedGrowth = 0.2f; // units per second
        public const float ExpectedCapacity = 1f;

        // Meals shape the expected share within seconds. Otherwise the agent
        // slowly comes to expect all of the food again.
        public const float ShareLearningTime = 1f;
        public const float ShareRecoveryTime = 300f;
        public const float PlaceLearningTime = 1f; // seconds in view
        const float CrowdRadius = 1.5f * AgentEatingSystem.Reach;
        const float Appetite = 0.05f; // believed hunger below which small meals mean nothing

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
            new BeliefJob
            {
                DeltaTime = SystemAPI.Time.DeltaTime, Time = (float)SystemAPI.Time.ElapsedTime
            }.ScheduleParallel();
        }

        [BurstCompile]
        partial struct BeliefJob : IJobEntity
        {
            public float DeltaTime, Time;

            void Execute(ref DynamicBuffer<AgentWorldBelief> beliefs, ref DynamicBuffer<AgentPlaceBelief> places,
                in DynamicBuffer<AgentPercept> percepts, in AgentPerception senses, in LocalTransform transform,
                in AgentAction action, in AgentBodyBelief body, in AgentModulation modulation,
                in AgentModels models, in DynamicBuffer<AgentWeight> weights)
            {
                Predict(beliefs, DeltaTime);
                for (int i = 0; i < percepts.Length; i++)
                    Correct(beliefs, percepts[i]);

                float2 position = transform.Position.xz;
                LearnShares(beliefs, action, body.Mean.x > Appetite, position, modulation.LearningGain * DeltaTime, DeltaTime);
                float2 forward = math.normalizesafe(transform.Forward().xz);
                RemoveMissing(beliefs, percepts, senses, modulation.Attention, position, forward);
                var model = new WorldModel { Kind = models.World, Weights = weights.AsNativeArray().Reinterpret<float>() };
                See(places, model, beliefs, senses, position, forward, Time, modulation.LearningGain * DeltaTime);
            }
        }

        // Corrects how much of each food item the agent expects to get: by what
        // it really got from the one it is eating, and for the others by the
        // agents it believes are there. Eating reveals crowds too large to see.
        // learningTime is the time step, stretched when the agent learns faster.
        public static void LearnShares(DynamicBuffer<AgentWorldBelief> beliefs, in AgentAction action,
            bool hungry, float2 position, float learningTime, float dt)
        {
            for (int i = 0; i < beliefs.Length; i++)
            {
                var food = beliefs[i];
                if (food.Kind != PerceptKind.Food)
                    continue;
                if (action.Kind == AgentActionKind.Eat && food.Id == action.TargetId
                    && math.distance(food.Position, position) <= 0.5f * AgentEatingSystem.Reach)
                {
                    if (!hungry)
                        continue; // small meals mean nothing
                    float share = math.saturate(action.Eaten / (AgentEatingSystem.EatRate * dt));
                    food.Share = math.lerp(share, food.Share, math.exp(-learningTime / ShareLearningTime));
                }
                else
                {
                    int rivals = 0;
                    for (int k = 0; k < beliefs.Length; k++)
                    {
                        if (beliefs[k].Kind == PerceptKind.Agent
                            && math.distance(beliefs[k].Position, food.Position) < CrowdRadius)
                            rivals++;
                    }
                    food.Share = math.min(food.Share, 1f / (1 + rivals));
                }
                beliefs[i] = food;
            }
        }

        // Forgets things that are not where they should be in plain view.
        // Perception never misses anything there, so one look is enough.
        public static void RemoveMissing(DynamicBuffer<AgentWorldBelief> beliefs,
            in DynamicBuffer<AgentPercept> percepts, in AgentPerception senses, float3 attention,
            float2 position, float2 forward)
        {
            int3 limits = AgentPerceptionSystem.Limits(senses, attention);
            for (int i = beliefs.Length - 1; i >= 0; i--)
            {
                var belief = beliefs[i];
                float2 offset = belief.Position - position;
                float distance = math.length(offset);
                float slack = 3f * math.sqrt(belief.Variance); // how far off the belief may be
                if (distance <= slack || distance + slack >= senses.Range)
                    continue;
                float angle = math.acos(math.clamp(math.dot(offset, forward) / distance, -1f, 1f));
                if (angle + math.asin(slack / distance) >= math.acos(senses.CosHalfFieldOfView))
                    continue;

                // With full attention, things behind the last one go unnoticed.
                bool perceived = false;
                int sameKind = 0;
                float farthest = 0f;
                for (int k = 0; k < percepts.Length; k++)
                {
                    var percept = percepts[k];
                    if (percept.Kind != belief.Kind)
                        continue;
                    perceived |= percept.Id == belief.Id;
                    sameKind++;
                    farthest = math.max(farthest,
                        math.distance(percept.Position, position) - 3f * math.sqrt(percept.Variance));
                }
                bool attended = sameKind < limits[(int)belief.Kind]
                    || distance + slack < farthest;
                if (!perceived && attended)
                    beliefs.RemoveAt(i);
            }
        }

        // Marks the map cells whose centre is in view as seen now, and learns how
        // much food is there for the agent.
        public static void See(DynamicBuffer<AgentPlaceBelief> places, in WorldModel model, in DynamicBuffer<AgentWorldBelief> beliefs,
            in AgentPerception senses, float2 position, float2 forward, float time, float learningTime)
        {
            int2 min = math.max(0, AgentPlaceBelief.CellOf(position - senses.Range));
            int2 max = math.min(AgentPlaceBelief.CellsPerSide - 1, AgentPlaceBelief.CellOf(position + senses.Range));
            for (int z = min.y; z <= max.y; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                float2 offset = AgentPlaceBelief.CenterOf(new int2(x, z)) - position;
                float distance = math.length(offset);
                if (distance > senses.Range || math.dot(offset, forward) < senses.CosHalfFieldOfView * distance)
                    continue;

                float food = 0f;
                for (int i = 0; i < beliefs.Length; i++)
                {
                    if (beliefs[i].Kind == PerceptKind.Food
                        && math.all(AgentPlaceBelief.CellOf(beliefs[i].Position) == new int2(x, z)))
                        food += beliefs[i].Share;
                }
                int cell = z * AgentPlaceBelief.CellsPerSide + x;
                places[cell] = new AgentPlaceBelief
                {
                    LastSeen = time,
                    Food = math.lerp(food, places[cell].ExpectedFood(time, model.FoodIn(new int2(x, z))),
                        math.exp(-learningTime / PlaceLearningTime))
                };
            }
        }

        // Lets beliefs grow uncertain and forgets those that are too uncertain.
        public static void Predict(DynamicBuffer<AgentWorldBelief> beliefs, float dt)
        {
            for (int i = beliefs.Length - 1; i >= 0; i--)
            {
                var belief = beliefs[i];
                belief.Variance += (belief.Kind == PerceptKind.Agent ? AgentDrift : StaticDrift) * dt;
                if (belief.Kind == PerceptKind.Food)
                {
                    belief.Share = math.lerp(1f, belief.Share, math.exp(-dt / ShareRecoveryTime));
                    belief.Amount = math.min(math.max(belief.Amount, ExpectedCapacity), belief.Amount + ExpectedGrowth * dt);
                }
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
                    belief.Amount = percept.Amount;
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
                Radius = percept.Radius, Amount = percept.Amount, Share = 1f, Variance = percept.Variance
            };
            if (sameKind < CapacityPerKind)
                beliefs.Add(added);
            else
                beliefs[leastCertain] = added;
        }
    }
}
