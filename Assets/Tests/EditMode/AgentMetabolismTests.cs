using NUnit.Framework;

namespace AgentWorld.Tests
{
    public class AgentMetabolismTests
    {
        [Test]
        public void Step_IncreasesHungerAndDecreasesEnergy()
        {
            var v = AgentMetabolismSystem.Step(new AgentVitals { Hunger = 0.5f, Energy = 0.5f }, 1f);

            Assert.That(v.Hunger, Is.EqualTo(0.5f + AgentMetabolismSystem.HungerRate).Within(1e-6f));
            Assert.That(v.Energy, Is.EqualTo(0.5f - AgentMetabolismSystem.EnergyDecay).Within(1e-6f));
        }

        [Test]
        public void Step_ClampsToUnitRange()
        {
            var v = AgentMetabolismSystem.Step(new AgentVitals { Hunger = 0.999f, Energy = 0.001f }, 10f);

            Assert.That(v.Hunger, Is.EqualTo(1f));
            Assert.That(v.Energy, Is.EqualTo(0f));
        }

        [Test]
        public void Step_ZeroDeltaTime_LeavesVitalsUnchanged()
        {
            var v = AgentMetabolismSystem.Step(new AgentVitals { Hunger = 0.3f, Energy = 0.7f }, 0f);

            Assert.That(v.Hunger, Is.EqualTo(0.3f));
            Assert.That(v.Energy, Is.EqualTo(0.7f));
        }
    }
}
