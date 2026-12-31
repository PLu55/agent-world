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
        public void Step_MovesBySpeedTimesDeltaTime()
        {
            var movement = new AgentMovement { Speed = 2f, Direction = new float2(0.6f, -0.8f) };

            float3 position = AgentMovementSystem.Step(new float3(0f, 2f, 3f), movement, 0.5f);

            Assert.That(math.distance(position, new float3(0.6f, 2f, 2.2f)), Is.LessThan(1e-6f));
        }

        [TestCase(1f, 0f)]
        [TestCase(-1f, 0f)]
        [TestCase(0f, 1f)]
        [TestCase(0f, -1f)]
        public void Step_StopsAtTheEdgeOfTheWorld(float x, float z)
        {
            const float edge = AgentMovementSystem.WorldHalfSize;
            var direction = new float2(x, z);
            var start = (edge - 0.1f) * new float3(x, 0f, z);

            float3 position = AgentMovementSystem.Step(
                start, new AgentMovement { Speed = 1f, Direction = direction }, 1f);

            Assert.That(math.distance(position.xz, edge * direction), Is.LessThan(1e-4f));
        }

        static LocalTransform Update(float speed, float2 direction)
        {
            using var world = new World("AgentMovementTestWorld");
            var em = world.EntityManager;
            var agent = em.CreateEntity();
            em.AddComponentData(agent, LocalTransform.FromPosition(0f, 1f, 0f));
            em.AddComponentData(agent, new AgentMovement { Speed = speed, Direction = direction });
            world.SetTime(new TimeData(0.1, 0.1f));
            world.CreateSystem<AgentMovementSystem>().Update(world.Unmanaged);
            return em.GetComponentData<LocalTransform>(agent);
        }

        [TestCase(0f)]
        [TestCase(45f)]
        [TestCase(90f)]
        [TestCase(180f)]
        [TestCase(225f)]
        [TestCase(-90f)]
        public void Update_FacesTheDirectionOfMovement(float degrees)
        {
            math.sincos(math.radians(degrees), out float sin, out float cos);
            var transform = Update(1f, new float2(sin, cos));

            Assert.That(math.distance(transform.Forward(), new float3(sin, 0f, cos)), Is.LessThan(1e-3f));
            Assert.That(math.length(transform.Rotation.value), Is.EqualTo(1f).Within(1e-5f));
        }

        [TestCase(1f, 0f)] // no direction
        [TestCase(0f, 1f)] // no speed
        public void Update_WithoutMovement_ChangesNothing(float speed, float x)
        {
            Assert.That(Update(speed, new float2(x, 0f)), Is.EqualTo(LocalTransform.FromPosition(0f, 1f, 0f)));
        }
    }
}
