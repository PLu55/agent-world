using NUnit.Framework;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    public class SimulationRandomTests
    {
        static uint[] Sample(Random rng, int count)
        {
            var values = new uint[count];
            for (int i = 0; i < count; i++)
                values[i] = rng.NextUInt();
            return values;
        }

        [Test]
        public void Create_SameSeedAndStream_ProducesSameSequence()
        {
            var a = Sample(SimulationRandom.Create(42u, 7u), 100);
            var b = Sample(SimulationRandom.Create(42u, 7u), 100);

            Assert.That(b, Is.EqualTo(a));
        }

        [Test]
        public void Create_DifferentSeeds_ProduceDifferentSequences()
        {
            var a = Sample(SimulationRandom.Create(1u, 7u), 8);
            var b = Sample(SimulationRandom.Create(2u, 7u), 8);

            Assert.That(b, Is.Not.EqualTo(a));
        }

        [Test]
        public void Create_DifferentStreams_ProduceDifferentSequences()
        {
            var a = Sample(SimulationRandom.Create(42u, 1u), 8);
            var b = Sample(SimulationRandom.Create(42u, 2u), 8);

            Assert.That(b, Is.Not.EqualTo(a));
        }

        [Test]
        public void Create_ZeroInputs_ProducesValidState()
        {
            var rng = SimulationRandom.Create(0u, 0u);

            Assert.That(rng.state, Is.Not.EqualTo(0u));
        }
    }
}
