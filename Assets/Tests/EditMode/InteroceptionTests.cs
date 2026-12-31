using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    // Body signals, reflex, beliefs and affect: each rule alone, then together.
    public class InteroceptionTests
    {
        const float Dt = 1f / 60f;
        const float NoiseSd = 0.05f;

        static readonly AgentBodyExpectation Expected = new AgentBodyExpectation
        {
            Value = new float2(0f, 0.8f), Weight = 1f
        };

        static AgentBodyBelief Belief(float2 mean, float precision = 1e4f)
        {
            return new AgentBodyBelief
            {
                Mean = mean, Precision = precision, SignalPrecision = 1f / (NoiseSd * NoiseSd)
            };
        }

        [Test]
        public void Sense_AddsNoiseOfTheGivenSizeAroundTheBodyState()
        {
            const int count = 20000;
            var body = new AgentBody { Hunger = 0.3f, Energy = 0.6f };
            var noise = new float2(0.05f, 0.1f);
            var rng = SimulationRandom.Create(1u, 1u);
            double2 sum = 0.0, squares = 0.0;
            double product = 0.0;
            for (int i = 0; i < count; i++)
            {
                double2 error = AgentInteroceptionSystem.Sense(body, noise, ref rng) - new float2(0.3f, 0.6f);
                sum += error;
                squares += error * error;
                product += error.x * error.y;
            }

            double2 mean = sum / count, sd = math.sqrt(squares / count);
            Assert.That(math.abs(mean.x), Is.LessThan(0.002));
            Assert.That(math.abs(mean.y), Is.LessThan(0.004));
            Assert.That(sd.x, Is.EqualTo(0.05).Within(0.0015));
            Assert.That(sd.y, Is.EqualTo(0.1).Within(0.003));
            Assert.That(product / count / (sd.x * sd.y), Is.EqualTo(0.0).Within(0.03), "correlated noise");
        }

        [TestCase(0.8f)]
        [TestCase(0.9f)]
        public void Reflex_AtOrAboveSetPoint_DoesNothing(float signal)
        {
            var body = AgentReflexSystem.Step(new AgentBody { Energy = 0.5f, EnergyStore = 0.5f }, signal, 0.8f, 1f);

            Assert.That(body.Energy, Is.EqualTo(0.5f));
            Assert.That(body.EnergyStore, Is.EqualTo(0.5f));
        }

        [TestCase(0.5f, 0.5f, 0.06f)]  // gain 0.2 x shortfall 0.3
        [TestCase(0.5f, 0.01f, 0.01f)] // limited by the store
        [TestCase(0.98f, 0.5f, 0.02f)] // limited by full energy
        public void Reflex_BelowSetPoint_MovesEnergyOutOfTheStore(float energy, float store, float released)
        {
            var body = AgentReflexSystem.Step(new AgentBody { Energy = energy, EnergyStore = store }, 0.5f, 0.8f, 1f);

            Assert.That(body.Energy, Is.EqualTo(energy + released).Within(1e-6f));
            Assert.That(body.EnergyStore, Is.EqualTo(store - released).Within(1e-6f));
        }

        [Test]
        public void Predict_FollowsMetabolismAndLosesConfidence()
        {
            var belief = AgentBodyBeliefSystem.Predict(Belief(0.5f, precision: 100f), 2f);

            Assert.That(belief.Mean.x, Is.EqualTo(0.54f).Within(1e-6f));
            Assert.That(belief.Mean.y, Is.EqualTo(0.48f).Within(1e-6f));
            Assert.That(belief.Precision.x, Is.EqualTo(1f / (0.01f + 2e-4f)).Within(1e-3f));
        }

        [Test]
        public void Correct_WeighsPredictionErrorByPrecision()
        {
            var belief = new AgentBodyBelief
            {
                Mean = 0.5f, Precision = 100f, SignalPrecision = new float2(300f, 100f)
            };

            belief = AgentBodyBeliefSystem.Correct(belief, 0.9f);

            Assert.That(belief.Mean.x, Is.EqualTo(0.8f).Within(1e-6f)); // three quarters of the error
            Assert.That(belief.Mean.y, Is.EqualTo(0.7f).Within(1e-6f)); // half of it
            Assert.That(belief.Precision, Is.EqualTo(new float2(400f, 200f)));
        }

        // Moves hunger at a steady rate from a starting point and returns the last emotion.
        static AgentEmotion Feel(float hunger, float rate, float seconds = 20f)
        {
            var emotion = new AgentEmotion
            {
                SmoothedImbalance = AgentAffectSystem.Imbalance(new float2(hunger, 0.8f), Expected)
            };
            for (float t = 0f; t < seconds; t += Dt)
            {
                hunger += rate * Dt;
                emotion = AgentAffectSystem.Step(emotion, Belief(new float2(hunger, 0.8f)), Expected, Dt);
            }
            return emotion;
        }

        [Test]
        public void Valence_FollowsChangeNotTheStateItself()
        {
            Assert.That(Feel(0.9f, -0.01f).Valence, Is.GreaterThan(0.1f), "hungry but improving");
            Assert.That(Feel(0.2f, 0.02f).Valence, Is.LessThan(-0.1f), "less hungry but worsening");
            Assert.That(Feel(0.9f, 0f).Valence, Is.EqualTo(0f).Within(1e-3f), "hungry and unchanged");
        }

        [Test]
        public void Arousal_RisesWithDemandAndUncertainty()
        {
            var expected = Expected;
            float Arousal(float hunger, float precision) => AgentAffectSystem.Step(
                default, Belief(new float2(hunger, 0.8f), precision), expected, Dt).Arousal;

            Assert.That(Arousal(0.5f, 1e4f), Is.GreaterThan(Arousal(0.1f, 1e4f)));
            Assert.That(Arousal(0.1f, 20f), Is.GreaterThan(Arousal(0.1f, 1e4f)));
            Assert.That(Arousal(1f, 1e4f), Is.InRange(0f, 1f));
        }

        // A world with agents that start out wrong about their body.
        static World CreateWorld(int agents, bool withSignals = true)
        {
            var world = new World("InteroceptionTestWorld");
            var group = world.CreateSystemManaged<AgentSimulationSystemGroup>();
            group.AddSystemToUpdateList(world.CreateSystem<AgentRandomSeedingSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentMetabolismSystem>());
            var interoception = world.CreateSystem<AgentInteroceptionSystem>();
            world.Unmanaged.ResolveSystemStateRef(interoception).Enabled = withSignals;
            group.AddSystemToUpdateList(interoception);
            group.AddSystemToUpdateList(world.CreateSystem<AgentReflexSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentBodyBeliefSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentAffectSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentMovementSystem>());
            group.SortSystems();

            var em = world.EntityManager;
            em.CreateSingleton(new SimulationConfig { Seed = 7u });
            for (uint id = 1u; id <= agents; id++)
            {
                var agent = em.CreateEntity(typeof(AgentRandom), typeof(AgentEmotion));
                em.AddComponentData(agent, new AgentId { Value = id });
                em.AddComponentData(agent, new AgentBody { Hunger = 0.4f, Energy = 0.6f, EnergyStore = 0.5f });
                em.AddComponentData(agent, new AgentBodySignals { NoiseSd = NoiseSd });
                em.AddComponentData(agent, Expected);
                em.AddComponentData(agent, Belief(Expected.Value, precision: 25f));
            }
            return world;
        }

        static void Run(World world, int firstStep, int steps)
        {
            var group = world.GetExistingSystemManaged<AgentSimulationSystemGroup>();
            for (int i = firstStep; i < firstStep + steps; i++)
            {
                world.SetTime(new TimeData((i + 1) * (double)Dt, Dt));
                group.Update();
            }
        }

        [Test]
        public void Beliefs_TrackTheHiddenBodyBetterThanTheSignals()
        {
            using var world = CreateWorld(agents: 50);
            using var query = world.EntityManager.CreateEntityQuery(
                typeof(AgentBody), typeof(AgentBodySignals), typeof(AgentBodyBelief));
            Run(world, 0, 300); // time to correct the wrong belief from birth

            double2 beliefSquares = 0.0, signalSquares = 0.0;
            int samples = 0;
            for (int second = 0; second < 20; second++)
            {
                Run(world, 300 + second * 60, 60);
                using var bodies = query.ToComponentDataArray<AgentBody>(Unity.Collections.Allocator.Temp);
                using var signals = query.ToComponentDataArray<AgentBodySignals>(Unity.Collections.Allocator.Temp);
                using var beliefs = query.ToComponentDataArray<AgentBodyBelief>(Unity.Collections.Allocator.Temp);
                for (int i = 0; i < bodies.Length; i++, samples++)
                {
                    var truth = new float2(bodies[i].Hunger, bodies[i].Energy);
                    beliefSquares += math.pow(beliefs[i].Mean - truth, 2f);
                    signalSquares += math.pow(signals[i].Value - truth, 2f);
                }
            }

            double2 beliefError = math.sqrt(beliefSquares / samples);
            double2 signalError = math.sqrt(signalSquares / samples);
            TestContext.WriteLine($"belief error {beliefError}, signal error {signalError}");
            Assert.That(beliefError.x, Is.LessThan(signalError.x / 3.0), "hunger");
            Assert.That(beliefError.y, Is.LessThan(signalError.y / 2.0), "energy");
        }

        [Test]
        public void BeliefsAndAffect_CannotSeeTheBodyExceptThroughSignals()
        {
            using var world = CreateWorld(agents: 1, withSignals: false);
            using var changed = CreateWorld(agents: 1, withSignals: false);
            using (var query = changed.EntityManager.CreateEntityQuery(typeof(AgentBody)))
                query.SetSingleton(new AgentBody { Hunger = 1f });

            Run(world, 0, 60);
            Run(changed, 0, 60);

            Assert.That(Get<AgentBody>(changed).Hunger, Is.Not.EqualTo(Get<AgentBody>(world).Hunger));
            Assert.That(Get<AgentBodyBelief>(changed), Is.EqualTo(Get<AgentBodyBelief>(world)));
            Assert.That(Get<AgentEmotion>(changed), Is.EqualTo(Get<AgentEmotion>(world)));
        }

        static T Get<T>(World world) where T : unmanaged, IComponentData
        {
            using var query = world.EntityManager.CreateEntityQuery(typeof(T));
            return query.GetSingleton<T>();
        }
    }
}
