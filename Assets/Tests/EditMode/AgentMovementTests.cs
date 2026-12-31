using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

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

        [TestCase(0f, 1f, 1f)]
        [TestCase(0f, -1f, -1f)]
        [TestCase(AgentMovementSystem.MaxX, 1f, -1f)]
        [TestCase(AgentMovementSystem.MinX, -1f, 1f)]
        public void Update_FacesTheDirectionOfMovement(float x, float direction, float expectedForwardX)
        {
            using var world = new World("AgentMovementTestWorld");
            var em = world.EntityManager;
            var agent = em.CreateEntity();
            em.AddComponentData(agent, LocalTransform.FromPosition(x, 1f, 0f));
            em.AddComponentData(agent, new AgentMovement { Speed = 1f, Direction = direction });
            world.SetTime(new TimeData(0.1, 0.1f));

            world.CreateSystem<AgentMovementSystem>().Update(world.Unmanaged);

            float3 forward = em.GetComponentData<LocalTransform>(agent).Forward();
            Assert.That(math.distance(forward, new float3(expectedForwardX, 0f, 0f)), Is.LessThan(1e-5f));
        }
    }
}
