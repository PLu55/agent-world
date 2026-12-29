using NUnit.Framework;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    public class AgentMovementTests
    {
        [Test]
        public void Step_MovesAlongXBySpeedTimesDeltaTime()
        {
            var pos = new float3(0f, 2f, 3f);
            var m = new AgentMovement { Speed = 2f, Direction = 1f };

            AgentMovementSystem.Step(ref pos, ref m, 0.5f);

            Assert.That(pos.x, Is.EqualTo(1f).Within(1e-6f));
            Assert.That(pos.y, Is.EqualTo(2f));
            Assert.That(pos.z, Is.EqualTo(3f));
            Assert.That(m.Direction, Is.EqualTo(1f));
        }

        [Test]
        public void Step_AtMaxBound_ClampsAndReverses()
        {
            var pos = new float3(AgentMovementSystem.MaxX - 0.1f, 0f, 0f);
            var m = new AgentMovement { Speed = 1f, Direction = 1f };

            AgentMovementSystem.Step(ref pos, ref m, 1f);

            Assert.That(pos.x, Is.EqualTo(AgentMovementSystem.MaxX));
            Assert.That(m.Direction, Is.EqualTo(-1f));
        }

        [Test]
        public void Step_AtMinBound_ClampsAndReverses()
        {
            var pos = new float3(AgentMovementSystem.MinX + 0.1f, 0f, 0f);
            var m = new AgentMovement { Speed = 1f, Direction = -1f };

            AgentMovementSystem.Step(ref pos, ref m, 1f);

            Assert.That(pos.x, Is.EqualTo(AgentMovementSystem.MinX));
            Assert.That(m.Direction, Is.EqualTo(1f));
        }
    }
}
