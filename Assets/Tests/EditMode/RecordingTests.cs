using System.Globalization;
using System.IO;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    public class RecordingTests
    {
        const int Interval = 30;

        static World CreatePopulation(params AgentIntervention[] interventions)
        {
            var world = AgentTestWorld.Create(acting: true);
            var em = world.EntityManager;
            var rng = new Random(3u);
            for (uint id = 1; id <= 20; id++)
                AgentTestWorld.AddFood(em, id, rng.NextFloat2(-30f, 30f));
            for (uint id = 1; id <= 5; id++)
                AgentTestWorld.AddDanger(em, id, rng.NextFloat2(-30f, 30f));
            for (uint id = 10; id >= 1; id--) // recorded in id order all the same
            {
                var agent = AgentTestWorld.AddAgent(em, id, rng.NextFloat2(-30f, 30f));
                em.SetComponentData(agent, new AgentMovement { Speed = 1f });
                em.SetComponentData(agent, LearningScenario.Learned);
            }
            if (interventions.Length > 0)
            {
                var buffer = em.AddBuffer<AgentIntervention>(em.CreateEntity());
                foreach (var intervention in interventions)
                    buffer.Add(intervention);
            }
            return world;
        }

        static string[] Record(World world, int steps, out ulong checksum)
        {
            var text = new StringWriter();
            using (var recorder = new SimulationRecorder(world.EntityManager, text, Interval))
            {
                for (int step = 0; step < steps;)
                {
                    step = AgentTestWorld.Run(world, recorder.StepsToNextSample(step), step);
                    recorder.Update(step, AgentTestWorld.Dt);
                }
            }
            checksum = SimulationChecksum.Compute(world.EntityManager, out _, out _);
            return text.ToString().TrimEnd('\n').Split('\n');
        }

        static float Number(string[] rows, int row, string column)
        {
            int index = System.Array.IndexOf(rows[0].Split(','), column);
            Assert.That(index, Is.GreaterThanOrEqualTo(0), column);
            return float.Parse(rows[row].Split(',')[index], CultureInfo.InvariantCulture);
        }

        [Test]
        public void Recording_HasARowPerAgentAndSampleInIdOrder()
        {
            using var world = CreatePopulation();
            var rows = Record(world, 4 * Interval, out _);

            Assert.That(rows.Length, Is.EqualTo(1 + 4 * 10));
            for (int i = 1; i < rows.Length; i++)
            {
                Assert.That(rows[i].Split(',').Length, Is.EqualTo(rows[0].Split(',').Length));
                Assert.That(Number(rows, i, "agent"), Is.EqualTo(1 + (i - 1) % 10));
                Assert.That(Number(rows, i, "step"), Is.EqualTo(Interval * (1 + (i - 1) / 10)));
            }
        }

        [Test]
        public void Recording_HoldsTheAgentsStates()
        {
            using var world = CreatePopulation();
            var rows = Record(world, Interval, out _);

            var em = world.EntityManager;
            using var query = em.CreateEntityQuery(typeof(AgentId));
            using var agents = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (var agent in agents)
            {
                int row = (int)em.GetComponentData<AgentId>(agent).Value;
                var body = em.GetComponentData<AgentBody>(agent);
                var belief = em.GetComponentData<AgentBodyBelief>(agent);
                var modulation = em.GetComponentData<AgentModulation>(agent);
                Assert.That(Number(rows, row, "body_hunger"), Is.EqualTo(body.Hunger).Within(1e-5f));
                Assert.That(Number(rows, row, "body_store"), Is.EqualTo(body.EnergyStore).Within(1e-5f));
                Assert.That(Number(rows, row, "belief_integrity"), Is.EqualTo(belief.Mean.z).Within(1e-5f));
                Assert.That(Number(rows, row, "valence"), Is.EqualTo(em.GetComponentData<AgentEmotion>(agent).Valence).Within(1e-5f));
                Assert.That(Number(rows, row, "mood_arousal"), Is.EqualTo(em.GetComponentData<AgentMood>(agent).Arousal).Within(1e-5f));
                Assert.That(Number(rows, row, "attention_dangers"), Is.EqualTo(modulation.Attention.z).Within(1e-5f));
                Assert.That(Number(rows, row, "reflex_gain"), Is.EqualTo(modulation.ReflexGain).Within(1e-5f));
                Assert.That(rows[row].Split(',')[5], Is.EqualTo(em.GetComponentData<AgentAction>(agent).Kind.ToString()));
            }
        }

        [Test]
        public void Recording_RepeatsExactlyAndDoesNotChangeTheRun()
        {
            using var first = CreatePopulation();
            using var second = CreatePopulation();
            using var unrecorded = CreatePopulation();
            var rows = Record(first, 300, out ulong checksum);
            Assert.That(Record(second, 300, out _), Is.EqualTo(rows));

            AgentTestWorld.Run(unrecorded, 300);
            Assert.That(SimulationChecksum.Compute(unrecorded.EntityManager, out _, out _), Is.EqualTo(checksum));
        }

        [TestCase(InterventionTarget.SignalNoise, 10f)]
        [TestCase(InterventionTarget.SignalTrust, 0.01f)]
        [TestCase(InterventionTarget.Valence, -0.9f)]
        [TestCase(InterventionTarget.Arousal, 0.9f)]
        [TestCase(InterventionTarget.MoodValence, -0.9f)]
        [TestCase(InterventionTarget.MoodArousal, 0.9f)]
        public void Intervention_LeavesTheRunAloneUntilItStarts(InterventionTarget target, float value)
        {
            using var control = CreatePopulation();
            using var changed = CreatePopulation(new AgentIntervention
            {
                Target = target, Value = value, Start = 2.25f // step 135
            });
            var expected = Record(control, 240, out ulong before);
            var rows = Record(changed, 240, out ulong after);

            int matching = 1 + 4 * 10; // samples up to step 120
            Assert.That(rows[..matching], Is.EqualTo(expected[..matching]));
            Assert.That(rows[matching..], Is.Not.EqualTo(expected[matching..]));
            Assert.That(after, Is.Not.EqualTo(before));
        }

        [Test]
        public void Intervention_HoldsAStateAndReachesModulation()
        {
            using var world = CreatePopulation(
                new AgentIntervention { Target = InterventionTarget.Valence, Value = -1f },
                new AgentIntervention { Target = InterventionTarget.Arousal, Value = 0.9f });
            var rows = Record(world, 60, out _);

            for (int i = 1; i < rows.Length; i++)
            {
                Assert.That(Number(rows, i, "valence"), Is.EqualTo(-1f));
                Assert.That(Number(rows, i, "arousal"), Is.EqualTo(0.9f));
                Assert.That(Number(rows, i, "learning_gain"), Is.EqualTo(math.E).Within(1e-4f));
                Assert.That(Number(rows, i, "reflex_gain"), Is.EqualTo(math.exp(1.1f)).Within(1e-4f));
            }
        }

        [Test]
        public void Intervention_ScalesNoiseAndTrustOnce()
        {
            using var world = CreatePopulation(
                new AgentIntervention { Target = InterventionTarget.SignalNoise, Value = 4f },
                new AgentIntervention { Target = InterventionTarget.SignalTrust, Value = 0.25f });
            AgentTestWorld.Run(world, 10);

            var em = world.EntityManager;
            using var query = em.CreateEntityQuery(typeof(AgentBodySignals), typeof(AgentBodyBelief));
            using var agents = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (var agent in agents)
            {
                Assert.That(em.GetComponentData<AgentBodySignals>(agent).NoiseSd.x,
                    Is.EqualTo(4f * AgentTestWorld.NoiseSd).Within(1e-6f));
                Assert.That(em.GetComponentData<AgentBodyBelief>(agent).SignalPrecision.x,
                    Is.EqualTo(0.25f / (AgentTestWorld.NoiseSd * AgentTestWorld.NoiseSd)).Within(1e-3f));
            }
        }
    }
}
