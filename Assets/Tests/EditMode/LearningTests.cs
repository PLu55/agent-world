using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    // The agent's neural networks and what they learn.
    public class LearningTests
    {
        NativeArray<float> m_Weights;

        [SetUp]
        public void SetUp()
        {
            using var world = new World("WeightsWorld");
            var buffer = world.EntityManager.AddBuffer<AgentWeight>(world.EntityManager.CreateEntity());
            AgentNetworks.Initialize(buffer);
            m_Weights = new NativeArray<float>(buffer.AsNativeArray().Reinterpret<float>(), Allocator.Persistent);
        }

        [TearDown]
        public void TearDown()
        {
            m_Weights.Dispose();
        }

        // One learning step must follow the slope of the squared error.
        [Test]
        public void Network_LearnsAlongTheGradient()
        {
            var network = new TinyNetwork(3, 2, 4, 2);
            using var weights = new NativeArray<float>(network.End, Allocator.Persistent);
            var rng = new Random(5u);
            for (int i = 0; i < weights.Length; i++)
            {
                var all = weights;
                all[i] = rng.NextFloat(-1f, 1f);
            }
            var input = new FixedList64Bytes<float> { 0.4f, -0.7f };
            var wanted = new float4(0.5f, -0.2f, 0f, 0f);
            float Loss(NativeArray<float> w) => 0.5f * math.lengthsq((wanted - network.Predict(w, input)).xy);

            using var learned = new NativeArray<float>(weights, Allocator.Persistent);
            network.Learn(learned, input, wanted - network.Predict(weights, input), 1f);
            for (int i = 0; i < weights.Length; i++)
            {
                using var higher = new NativeArray<float>(weights, Allocator.Persistent);
                using var lower = new NativeArray<float>(weights, Allocator.Persistent);
                var h = higher;
                var l = lower;
                h[i] += 0.01f;
                l[i] -= 0.01f;
                float slope = (Loss(higher) - Loss(lower)) / 0.02f;
                Assert.That(learned[i] - weights[i], Is.EqualTo(-slope).Within(1e-3f), $"weight {i}");
            }
        }

        // Unfed agents that do nothing. They sense only noisy signals.
        [Test]
        public void BodyModel_LearnsAnUnusualBodyFromItsSignals()
        {
            using var world = AgentTestWorld.Create();
            var em = world.EntityManager;
            for (uint id = 1; id <= 20; id++)
            {
                var agent = AgentTestWorld.AddAgent(em, id);
                em.SetComponentData(agent, LearningScenario.UnusualBody);
                em.SetComponentData(agent, LearningScenario.Learned);
            }
            AgentTestWorld.Run(world, 60 * 25);

            using var query = em.CreateEntityQuery(typeof(AgentWeight), typeof(AgentBodyBelief));
            using var agents = query.ToEntityArray(Allocator.Temp);
            float rate = 0f;
            foreach (var agent in agents)
            {
                var weights = em.GetBuffer<AgentWeight>(agent, true).AsNativeArray().Reinterpret<float>();
                var model = new BodyModel { Kind = ModelKind.Learned, Weights = weights };
                rate += model.Rates(0f, em.GetComponentData<AgentBodyBelief>(agent).Mean.x, 0.1f).x / agents.Length;
            }
            TestContext.WriteLine($"believed hunger rate {rate:F4}, true 0.03, fixed model 0.02");
            Assert.That(rate, Is.EqualTo(0.03f).Within(0.004f));
        }

        // Food only in the north. The model has seen every third column of cells.
        [Test]
        public void WorldModel_ExpectsFoodInUnseenPlacesLikeThoseItHasSeen()
        {
            for (int round = 0; round < 200; round++)
            for (int z = 2; z < 38; z += 3)
            for (int x = 2; x < 38; x += 3)
                WorldModel.Learn(m_Weights, new int2(x, z), z >= 20 ? 2f : 0f, AgentLearningSystem.WorldRate);

            var model = new WorldModel { Kind = ModelKind.Learned, Weights = m_Weights };
            Assert.That(model.FoodIn(new int2(13, 31)), Is.EqualTo(2f).Within(0.5f));
            Assert.That(model.FoodIn(new int2(13, 9)), Is.EqualTo(0f).Within(0.5f));
        }

        [TestCase(0.3f, ExpectedResult = 1, TestName = "Habit_GrowsWhenAnActionBringsTheBodyIntoRange")]
        [TestCase(-0.3f, ExpectedResult = -1, TestName = "Habit_FadesWhenAnActionTakesTheBodyOutOfRange")]
        public int Habit_FollowsReward(float fall)
        {
            var learner = new AgentLearner();
            float4 hungry = new float4(0.6f, 0.7f, 1f, 0.8f), after = new float4(0.1f, 0.7f, 1f, 0.8f);
            for (int i = 0; i < 20; i++)
            {
                AgentLearningSystem.LearnHabits(m_Weights, ref learner, AgentActionKind.Eat, hungry, 0.4f, 100f * i, 1f);
                AgentLearningSystem.LearnHabits(m_Weights, ref learner, AgentActionKind.Rest, after, 0.4f - fall, 100f * i + 3f, 1f);
            }
            var habits = new HabitModel { Kind = ModelKind.Learned, Weights = m_Weights };
            return (int)math.sign(habits.Values(hungry)[HabitModel.IndexOf(AgentActionKind.Eat)]);
        }

        [Test]
        public void Habit_MakesAnActionMoreLikely()
        {
            int Rests(float habit)
            {
                int rests = 0;
                for (int i = 0; i < 100; i++)
                {
                    var options = new NativeList<ActionOption>(Allocator.Temp);
                    options.Add(new ActionOption { Kind = AgentActionKind.Rest });
                    options.Add(new ActionOption { Kind = AgentActionKind.Explore });
                    var context = new ActionContext
                    {
                        Speed = 1f, Body = new float3(0f, 0.8f, 1f), SetPoint = new float3(0f, 0.8f, 1f),
                        Modulation = AgentModulation.Neutral, Habits = new float4(habit, 0f, 0f, 0f),
                        World = new NativeArray<AgentWorldBelief>(0, Allocator.Temp)
                    };
                    int chosen = AgentActionSystem.Choose(ref options, default, context, i / 100f);
                    rests += options[chosen].Kind == AgentActionKind.Rest ? 1 : 0; // now, or before exploring
                }
                return rests;
            }

            Assert.That(Rests(1f), Is.GreaterThan(Rests(0f) + 20));
        }

        float2 IdleRateAfterLearning(AgentModels models, float learningGain)
        {
            using var world = AgentTestWorld.Create();
            AgentTestWorld.Disable<AgentModulationSystem>(world);
            var em = world.EntityManager;
            var agent = AgentTestWorld.AddAgent(em, 1u);
            em.SetComponentData(agent, models);
            var modulation = AgentModulation.Neutral;
            modulation.LearningGain = learningGain;
            em.SetComponentData(agent, modulation);
            AgentTestWorld.Run(world, 60 * 5);
            var weights = em.GetBuffer<AgentWeight>(agent, true).AsNativeArray().Reinterpret<float>();
            return new BodyModel { Kind = ModelKind.Learned, Weights = weights }.Rates(0f, 0.1f, 0f);
        }

        [Test]
        public void Emotion_SetsTheSpeedOfLearning()
        {
            Assert.That(IdleRateAfterLearning(LearningScenario.Learned, 3f).x,
                Is.GreaterThan(1.3f * IdleRateAfterLearning(LearningScenario.Learned, 1f).x));
        }

        [Test]
        public void FixedModels_NeverLearn()
        {
            Assert.That(IdleRateAfterLearning(default, 1f), Is.EqualTo(float2.zero));
        }

        // The milestone's goal. Only the models differ between the two populations.
        [TestCase(12u)]
        [TestCase(13u)]
        public void LearnedModels_BeatFixedOnesInUnusualBodies(uint seed)
        {
            double given = LearningScenario.Run(default, seed, 300, out _);
            double learned = LearningScenario.Run(LearningScenario.Learned, seed, 300, out _);
            TestContext.WriteLine($"average imbalance: fixed {given:F4}, learned {learned:F4}");
            Assert.That(learned, Is.LessThan(0.6 * given));
        }

        [Test]
        public void Learning_RepeatsExactlyForTheSameSeed()
        {
            LearningScenario.Run(LearningScenario.Learned, 3u, 15, out ulong first);
            LearningScenario.Run(LearningScenario.Learned, 3u, 15, out ulong second);
            LearningScenario.Run(default, 3u, 15, out ulong given);
            Assert.That(second, Is.EqualTo(first));
            Assert.That(given, Is.Not.EqualTo(first));
        }
    }
}
