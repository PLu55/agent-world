using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    // Harm from dangers, and what agents believe causes it.
    public class InjuryTests
    {
        World m_World;
        EntityManager m_Em;
        Entity m_Agent;

        [SetUp]
        public void SetUp()
        {
            m_World = AgentTestWorld.Create();
            m_Em = m_World.EntityManager;
            m_Agent = AgentTestWorld.AddAgent(m_Em, 1u);
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
        }

        AgentBody Body => m_Em.GetComponentData<AgentBody>(m_Agent);
        AgentInjuryBelief Injury => m_Em.GetComponentData<AgentInjuryBelief>(m_Agent);

        void MoveAgent(float x)
        {
            m_Em.SetComponentData(m_Agent, LocalTransform.FromPositionRotation(
                new float3(x, 1f, 0f), AgentMovementSystem.Facing(new float2(1f, 0f))));
        }

        [TestCase(1.4f, true)]
        [TestCase(1.6f, false)]
        public void Danger_HarmsOnlyAgentsInsideIt(float distance, bool harmed)
        {
            AgentTestWorld.AddDanger(m_Em, 1u, new float2(distance, 0f), radius: 1.5f);

            AgentTestWorld.Run(m_World, 60);

            // One second of harm, partly healed.
            float expected = harmed ? 1f - 0.1f + AgentMetabolismSystem.HealRate : 1f;
            Assert.That(Body.Integrity, Is.EqualTo(expected).Within(1e-3f));
        }

        [Test]
        public void Integrity_HealsAfterwardsAndNeverLeavesItsRange()
        {
            AgentTestWorld.AddDanger(m_Em, 1u, new float2(1f, 0f));
            int step = AgentTestWorld.Run(m_World, 60 * 15);
            Assert.That(Body.Integrity, Is.InRange(0f, 0.001f));

            MoveAgent(-3f);
            AgentTestWorld.Run(m_World, 600, step);
            Assert.That(Body.Integrity, Is.EqualTo(0.1f).Within(2e-3f));
        }

        [Test]
        public void VisibleDanger_IsBlamedForTheInjuryUntilTheAgentLeaves()
        {
            AgentTestWorld.AddDanger(m_Em, 9u, new float2(1f, 0f));
            int step = AgentTestWorld.Run(m_World, 120);
            Assert.That(Injury.Probability, Is.GreaterThan(0.9f));
            Assert.That(Injury.Source, Is.EqualTo(9u));

            MoveAgent(-3f);
            AgentTestWorld.Run(m_World, 180, step);
            Assert.That(Injury.Probability, Is.LessThan(0.1f));
            Assert.That(Injury.Source, Is.EqualTo(0u));
        }

        [Test]
        public void UnseenDanger_IsInferredFromTheBodyAlone()
        {
            AgentTestWorld.AddDanger(m_Em, 9u, new float2(-1f, 0f)); // behind the agent

            int step = AgentTestWorld.Run(m_World, 120);
            int believed = 0;
            const int steps = 300;
            for (int i = 0; i < steps; i++)
            {
                step = AgentTestWorld.Run(m_World, 1, step);
                if (Injury.Probability > 0.5f)
                    believed++;
                Assert.That(Injury.Source, Is.EqualTo(0u), "the cause is unknown");
            }

            Assert.That(m_Em.GetBuffer<AgentWorldBelief>(m_Agent).Length, Is.EqualTo(0));
            TestContext.WriteLine($"injury believed in {believed} of {steps} steps");
            Assert.That(believed, Is.GreaterThan(0.9 * steps));
        }

        [Test]
        public void NoiseAlone_IsNotMistakenForInjury()
        {
            int wrong = 0;
            const int steps = 60 * 60;
            for (int step = 0; step < steps; step++)
            {
                AgentTestWorld.Run(m_World, 1, step);
                if (Injury.Probability > 0.5f)
                    wrong++;
            }

            TestContext.WriteLine($"false alarms {wrong} of {steps} steps");
            Assert.That(wrong, Is.LessThan(steps / 100));
        }

        // Steps until an injury is believed, from the same noisy signals.
        static int DetectionTime(uint nearbyDanger, uint seed)
        {
            var rng = SimulationRandom.Create(seed, 1u);
            var belief = new AgentInjuryBelief { Mean = 1f, Variance = 1e-4f };
            float integrity = 1f;
            for (int step = 1; step <= 1200; step++)
            {
                integrity -= 0.09f * AgentTestWorld.Dt;
                float signal = integrity + AgentTestWorld.NoiseSd * SimulationRandom.NextGaussian4(ref rng).x;
                belief = InjuryInference.Step(belief, signal,
                    AgentTestWorld.NoiseSd * AgentTestWorld.NoiseSd, nearbyDanger, AgentTestWorld.Dt);
                if (belief.Probability > 0.5f)
                    return step;
            }
            return int.MaxValue;
        }

        [Test]
        public void SeeingTheDanger_MakesInjuryBelievedSooner()
        {
            double seen = 0, unseen = 0;
            for (uint seed = 1; seed <= 50; seed++)
            {
                int withDanger = DetectionTime(9u, seed), without = DetectionTime(0u, seed);
                Assert.That(withDanger, Is.LessThanOrEqualTo(without));
                seen += withDanger / 50.0;
                unseen += without / 50.0;
            }

            TestContext.WriteLine($"mean detection {seen / 60:F2} s seen, {unseen / 60:F2} s unseen");
            Assert.That(seen, Is.LessThan(0.75 * unseen));
        }

        [Test]
        public void BelievedIntegrity_FollowsAnInjury()
        {
            AgentTestWorld.AddDanger(m_Em, 1u, new float2(1f, 0f));
            double squares = 0;
            const int steps = 300;
            for (int step = 0; step < steps; step++)
            {
                AgentTestWorld.Run(m_World, 1, step);
                squares += math.pow(m_Em.GetComponentData<AgentBodyBelief>(m_Agent).Mean.z - Body.Integrity, 2f);
            }

            double error = math.sqrt(squares / steps);
            TestContext.WriteLine($"integrity belief error {error:F4}");
            Assert.That(error, Is.LessThan(AgentTestWorld.NoiseSd / 2.0));
        }
    }
}
