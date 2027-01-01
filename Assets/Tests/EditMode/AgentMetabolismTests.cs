using NUnit.Framework;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    public class AgentMetabolismTests
    {
        [Test]
        public void Step_IncreasesHungerDecreasesEnergyAndHeals()
        {
            var v = AgentMetabolismSystem.Step(new AgentBody { Hunger = 0.5f, Energy = 0.5f, Integrity = 0.5f }, AgentMetabolismSystem.HungerRate, -0.02f, 1f);

            Assert.That(v.Hunger, Is.EqualTo(0.5f + AgentMetabolismSystem.HungerRate).Within(1e-6f));
            Assert.That(v.Energy, Is.EqualTo(0.48f).Within(1e-6f));
            Assert.That(v.Integrity, Is.EqualTo(0.5f + AgentMetabolismSystem.HealRate).Within(1e-6f));
        }

        [TestCase(AgentActionKind.Explore, 1f, 0f, -0.02f)] // decay and walking
        [TestCase(AgentActionKind.Eat, 0f, 0.2f, -0.01f)]   // decay only
        [TestCase(AgentActionKind.Eat, 0f, 0.1f, 0.005f)]   // half the time is left for rest
        [TestCase(AgentActionKind.Eat, 0f, 0f, 0.02f)]      // full, so resting
        [TestCase(AgentActionKind.Rest, 0f, 0f, 0.02f)]     // recovery beats decay
        public void EnergyRate_DependsOnWhatTheAgentDoes(AgentActionKind kind, float direction, float eaten, float expected)
        {
            float rate = AgentMetabolismSystem.EnergyRate(AgentMetabolism.Typical, AgentMetabolismSystem.Activity(new AgentAction { Kind = kind, Eaten = eaten },
                new AgentMovement { Speed = 1f, Direction = new float2(direction, 0f) }, 1f));

            Assert.That(rate, Is.EqualTo(expected).Within(1e-6f));
        }

        [Test]
        public void Step_ClampsToUnitRange()
        {
            var v = AgentMetabolismSystem.Step(new AgentBody { Hunger = 0.999f, Energy = 0.001f }, AgentMetabolismSystem.HungerRate, -0.02f, 10f);

            Assert.That(v.Hunger, Is.EqualTo(1f));
            Assert.That(v.Energy, Is.EqualTo(0f));
        }

        [Test]
        public void Step_ZeroDeltaTime_LeavesVitalsUnchanged()
        {
            var v = AgentMetabolismSystem.Step(new AgentBody { Hunger = 0.3f, Energy = 0.7f }, AgentMetabolismSystem.HungerRate, -0.02f, 0f);

            Assert.That(v.Hunger, Is.EqualTo(0.3f));
            Assert.That(v.Energy, Is.EqualTo(0.7f));
        }
    }
}
