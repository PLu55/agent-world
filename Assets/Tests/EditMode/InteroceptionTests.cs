using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    // Body signals, reflex, beliefs and affect: each rule alone, then together.
    public class InteroceptionTests
    {
        const float Dt = AgentTestWorld.Dt;
        const float NoiseSd = AgentTestWorld.NoiseSd;

        static readonly AgentBodyExpectation Expected = AgentTestWorld.Expected;

        static AgentBodyBelief Belief(float3 mean, float precision = 1e4f)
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
            var body = new AgentBody { Hunger = 0.3f, Energy = 0.6f, Integrity = 0.9f };
            var noise = new float3(0.05f, 0.1f, 0.05f);
            var rng = SimulationRandom.Create(1u, 1u);
            double3 sum = 0.0, squares = 0.0;
            double3 products = 0.0;
            for (int i = 0; i < count; i++)
            {
                double3 error = AgentInteroceptionSystem.Sense(body, noise, ref rng) - new float3(0.3f, 0.6f, 0.9f);
                sum += error;
                squares += error * error;
                products += error * error.yzx;
            }

            double3 mean = sum / count, sd = math.sqrt(squares / count);
            Assert.That(math.abs(mean.x), Is.LessThan(0.002));
            Assert.That(math.abs(mean.y), Is.LessThan(0.004));
            Assert.That(sd.x, Is.EqualTo(0.05).Within(0.0015));
            Assert.That(sd.y, Is.EqualTo(0.1).Within(0.003));
            Assert.That(sd.z, Is.EqualTo(0.05).Within(0.0015));
            Assert.That(math.cmax(math.abs(products / count / (sd * sd.yzx))), Is.LessThan(0.03), "correlated noise");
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
            var belief = AgentBodyBeliefSystem.Predict(Belief(0.5f, precision: 100f), BodyForecast.Typical.Idle, 2f);

            Assert.That(belief.Mean.x, Is.EqualTo(0.54f).Within(1e-6f));
            Assert.That(belief.Mean.y, Is.EqualTo(0.48f).Within(1e-6f));
            Assert.That(belief.Precision.x, Is.EqualTo(1f / (0.01f + 2e-4f)).Within(1e-3f));
        }

        [Test]
        public void Correct_WeighsPredictionErrorByPrecision()
        {
            var belief = new AgentBodyBelief
            {
                Mean = 0.5f, Precision = 100f, SignalPrecision = new float3(300f, 100f, 100f)
            };

            belief = AgentBodyBeliefSystem.Correct(belief, 0.9f);

            Assert.That(belief.Mean.x, Is.EqualTo(0.8f).Within(1e-6f)); // three quarters of the error
            Assert.That(belief.Mean.y, Is.EqualTo(0.7f).Within(1e-6f)); // half of it
            Assert.That(belief.Precision, Is.EqualTo(new float3(400f, 200f, 200f)));
        }

        // Moves hunger at a steady rate from a starting point and returns the last emotion.
        static AgentEmotion Feel(float hunger, float rate, float seconds = 20f)
        {
            var emotion = new AgentEmotion
            {
                SmoothedImbalance = AgentAffectSystem.Imbalance(new float3(hunger, 0.8f, 1f), Expected)
            };
            for (float t = 0f; t < seconds; t += Dt)
            {
                hunger += rate * Dt;
                emotion = AgentAffectSystem.Step(emotion, Belief(new float3(hunger, 0.8f, 1f)), Expected,
                    BodyForecast.Typical.Idle, Dt);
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
                default, Belief(new float3(hunger, 0.8f, 1f), precision), expected,
                BodyForecast.Typical.Idle, Dt).Arousal;

            Assert.That(Arousal(0.5f, 1e4f), Is.GreaterThan(Arousal(0.1f, 1e4f)));
            Assert.That(Arousal(0.1f, 20f), Is.GreaterThan(Arousal(0.1f, 1e4f)));
            Assert.That(Arousal(1f, 1e4f), Is.InRange(0f, 1f));
        }

        // A world with agents that start out wrong about their body.
        static World CreateWorld(int agents)
        {
            var world = AgentTestWorld.Create();
            for (uint id = 1u; id <= agents; id++)
            {
                var agent = AgentTestWorld.AddAgent(world.EntityManager, id);
                world.EntityManager.SetComponentData(agent, new AgentBody
                {
                    Hunger = 0.4f, Energy = 0.6f, Integrity = 0.7f, EnergyStore = 0.5f
                });
            }
            return world;
        }

        [Test]
        public void Beliefs_TrackTheHiddenBodyBetterThanTheSignals()
        {
            using var world = CreateWorld(agents: 50);
            using var query = world.EntityManager.CreateEntityQuery(
                typeof(AgentBody), typeof(AgentBodySignals), typeof(AgentBodyBelief));
            AgentTestWorld.Run(world, 300); // time to correct the wrong belief from birth

            double3 beliefSquares = 0.0, signalSquares = 0.0;
            int samples = 0;
            for (int second = 0; second < 20; second++)
            {
                AgentTestWorld.Run(world, 60, 300 + second * 60);
                using var bodies = query.ToComponentDataArray<AgentBody>(Unity.Collections.Allocator.Temp);
                using var signals = query.ToComponentDataArray<AgentBodySignals>(Unity.Collections.Allocator.Temp);
                using var beliefs = query.ToComponentDataArray<AgentBodyBelief>(Unity.Collections.Allocator.Temp);
                for (int i = 0; i < bodies.Length; i++, samples++)
                {
                    var truth = new float3(bodies[i].Hunger, bodies[i].Energy, bodies[i].Integrity);
                    beliefSquares += math.pow(beliefs[i].Mean - truth, 2f);
                    signalSquares += math.pow(signals[i].Value - truth, 2f);
                }
            }

            double3 beliefError = math.sqrt(beliefSquares / samples);
            double3 signalError = math.sqrt(signalSquares / samples);
            TestContext.WriteLine($"belief error {beliefError}, signal error {signalError}");
            Assert.That(beliefError.x, Is.LessThan(signalError.x / 3.0), "hunger");
            Assert.That(beliefError.y, Is.LessThan(signalError.y / 2.0), "energy");
            Assert.That(beliefError.z, Is.LessThan(signalError.z / 3.0), "integrity");
        }

        [Test]
        public void BeliefsAndAffect_CannotSeeTheBodyExceptThroughSignals()
        {
            using var world = CreateWorld(agents: 1);
            using var changed = CreateWorld(agents: 1);
            AgentTestWorld.Disable<AgentInteroceptionSystem>(world);
            AgentTestWorld.Disable<AgentInteroceptionSystem>(changed);
            using (var query = changed.EntityManager.CreateEntityQuery(typeof(AgentBody)))
                query.SetSingleton(new AgentBody { Hunger = 1f });

            AgentTestWorld.Run(world, 60);
            AgentTestWorld.Run(changed, 60);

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
