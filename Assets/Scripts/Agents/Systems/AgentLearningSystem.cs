using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Trains the agent's networks: the models of body and world by prediction
    // error, habits by how much closer the believed body came to its set
    // points. Emotion sets the speed. Uses beliefs and signals only.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentModulationSystem))]
    [UpdateAfter(typeof(AgentMemorySystem))]
    [UpdateBefore(typeof(AgentActionSystem))]
    public partial struct AgentLearningSystem : ISystem
    {
        public const float BodyRate = 2f;        // per second, for an error of one in hunger or energy
        public const float WorldRate = 0.03f;    // per look at a map cell
        public const float HabitRate = 0.05f;    // per finished action
        public const int WorldInterval = 15;     // steps between lessons about the world
        public const int Replays = 8;            // remembered cells to try per lesson

        public const float RewardScale = 10f;    // a fall in imbalance by 0.1 is a reward of 1
        public const float RewardTime = 20f;     // seconds ahead that count
        public const float LongestAction = 5f;   // seconds; longer ones are judged in parts

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new LearnJob
            {
                DeltaTime = SystemAPI.Time.DeltaTime, Time = (float)SystemAPI.Time.ElapsedTime
            }.ScheduleParallel();
        }

        [BurstCompile]
        partial struct LearnJob : IJobEntity
        {
            public float DeltaTime, Time;

            void Execute(ref AgentLearner learner, ref DynamicBuffer<AgentWeight> buffer, in AgentModels models,
                in AgentId id, in AgentModulation modulation, in AgentBodyBelief body, in AgentBodyExpectation expected,
                in AgentAction action, in AgentMovement movement, in AgentPerception senses,
                in DynamicBuffer<AgentPlaceBelief> places, in DynamicBuffer<AgentWorldBelief> world, in LocalTransform transform)
            {
                learner.Steps++;
                var weights = buffer.AsNativeArray().Reinterpret<float>();
                float2 position = transform.Position.xz;

                if (models.Body == ModelKind.Learned)
                {
                    // At its limits the body stops changing, which says nothing about its rates.
                    bool2 free = body.Mean.xy > 0.03f & body.Mean.xy < 0.97f;
                    BodyModel.Learn(weights, AgentMetabolismSystem.Activity(action, movement, DeltaTime), body.Mean.x,
                        BodyModel.Shortfall(body, expected), math.select(0f, learner.BodyError, free), BodyRate * modulation.LearningGain * DeltaTime);
                }
                if (models.World == ModelKind.Learned && (learner.Steps + id.Value) % WorldInterval == 0)
                    LearnWorld(weights, places, position, senses.Range, id.Value, learner.Steps, modulation.LearningGain);
                if (models.Habits == ModelKind.Learned)
                {
                    float imbalance = AgentAffectSystem.Imbalance(body.Mean, expected.Baseline, expected.Weight);
                    LearnHabits(weights, ref learner, action.Kind, HabitModel.Situation(body.Mean, position, world),
                        imbalance, Time, modulation.LearningGain);
                }
            }

            // Learns from the cells in view, and from some it remembers. Without the
            // latter it would forget what other places are like.
            void LearnWorld(Unity.Collections.NativeArray<float> weights, in DynamicBuffer<AgentPlaceBelief> places,
                float2 position, float range, uint id, uint step, float gain)
            {
                int2 min = math.max(0, AgentPlaceBelief.CellOf(position - range));
                int2 max = math.min(AgentPlaceBelief.CellsPerSide - 1, AgentPlaceBelief.CellOf(position + range));
                for (int z = min.y; z <= max.y; z++)
                for (int x = min.x; x <= max.x; x++)
                {
                    var place = places[z * AgentPlaceBelief.CellsPerSide + x];
                    if (place.LastSeen == Time)
                        WorldModel.Learn(weights, new int2(x, z), place.Food, WorldRate * gain);
                }

                var rng = SimulationRandom.Create(id, step);
                for (int i = 0; i < Replays; i++)
                {
                    int2 cell = rng.NextInt2(0, AgentPlaceBelief.CellsPerSide);
                    var place = places[cell.y * AgentPlaceBelief.CellsPerSide + cell.x];
                    if (place.LastSeen >= 0f)
                        WorldModel.Learn(weights, cell, place.Food, WorldRate * gain);
                }
            }
        }

        // Judges an action once it is over, by the change in imbalance and by what
        // can be expected from the situation it led to (temporal-difference learning).
        public static void LearnHabits(Unity.Collections.NativeArray<float> weights, ref AgentLearner learner,
            AgentActionKind kind, float4 situation, float imbalance, float time, float gain)
        {
            if (kind == learner.Kind && time - learner.Start < LongestAction)
                return;
            if (learner.Kind != AgentActionKind.None && kind != AgentActionKind.None)
            {
                var habits = new HabitModel { Kind = ModelKind.Learned, Weights = weights };
                float reward = RewardScale * (learner.StartImbalance - imbalance);
                float next = math.exp((learner.Start - time) / RewardTime)
                    * habits.Values(situation)[HabitModel.IndexOf(kind)];
                float error = reward + next - habits.Values(learner.Situation)[HabitModel.IndexOf(learner.Kind)];
                HabitModel.Learn(weights, learner.Situation, learner.Kind, error, HabitRate * gain);
            }
            learner.Kind = kind;
            learner.Situation = situation;
            learner.Start = time;
            learner.StartImbalance = imbalance;
        }
    }
}
