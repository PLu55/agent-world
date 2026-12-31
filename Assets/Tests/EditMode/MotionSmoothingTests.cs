using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    public class MotionSmoothingTests
    {
        const float Step = 1f / 60f;

        World m_World;
        EntityManager m_Em;
        SystemHandle m_Snapshot, m_Movement, m_Smoothing;
        Entity m_Agent;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("MotionSmoothingTestWorld");
            m_Em = m_World.EntityManager;
            m_Snapshot = m_World.CreateSystem<MotionSnapshotSystem>();
            m_Movement = m_World.CreateSystem<AgentMovementSystem>();
            m_Smoothing = m_World.CreateSystem<MotionSmoothingSystem>();
            m_Agent = m_Em.CreateEntity(typeof(LocalToWorld));
            m_Em.AddComponentData(m_Agent, LocalTransform.FromPosition(0f, 1f, 2f));
            m_Em.AddComponentData(m_Agent, new AgentMovement { Speed = 6f, Direction = new float2(1f, 0f) });
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
        }

        void FixedStep(int step)
        {
            m_World.SetTime(new TimeData(step * (double)Step, Step));
            m_Snapshot.Update(m_World.Unmanaged);
            m_Movement.Update(m_World.Unmanaged);
        }

        float3 Draw(double time)
        {
            m_World.SetTime(new TimeData(time, 0.001f));
            m_Smoothing.Update(m_World.Unmanaged);
            return m_Em.GetComponentData<LocalToWorld>(m_Agent).Position;
        }

        float3 Simulated => m_Em.GetComponentData<LocalTransform>(m_Agent).Position;

        [TestCase(0.0, 0f)]
        [TestCase(0.25, 0.25f)]
        [TestCase(1.0, 1f)]
        [TestCase(-1.0, 0f)]
        [TestCase(5.0, 1f)]
        public void BlendFactor_FollowsDisplayTimeAndIsClamped(double stepsAfter, float expected)
        {
            var step = new LastFixedStep { ElapsedTime = 100.0, DeltaTime = Step };

            float t = MotionSmoothing.BlendFactor(100.0 + stepsAfter * Step, step);

            Assert.That(t, Is.EqualTo(expected).Within(1e-4f));
        }

        [Test]
        public void BlendFactor_BeforeAnyStep_DrawsLatestState()
        {
            Assert.That(MotionSmoothing.BlendFactor(3.0, default), Is.EqualTo(1f));
        }

        [Test]
        public void NewAgent_IsDrawnWhereItIs()
        {
            Assert.That(Draw(0.0), Is.EqualTo(Simulated));
        }

        [Test]
        public void Agent_IsDrawnBetweenItsLastTwoSteps()
        {
            Draw(0.0); // registers the agent
            FixedStep(1);
            FixedStep(2);
            float3 latest = Simulated; // 6 units/s * 2 steps = 0.2

            Assert.That(Draw(2 * (double)Step).x, Is.EqualTo(0.1f).Within(1e-4f));
            Assert.That(Draw(2.5 * Step).x, Is.EqualTo(0.15f).Within(1e-4f));
            Assert.That(Draw(3 * (double)Step).x, Is.EqualTo(0.2f).Within(1e-4f));
            Assert.That(Draw(2.5 * Step).yz, Is.EqualTo(new float2(1f, 2f)));
            Assert.That(Simulated, Is.EqualTo(latest), "drawing must not move the agent");
        }

        [Test]
        public void AttachedPart_FollowsTheDrawnAgent()
        {
            var offset = new float3(0.17f, 0.5f, 0.43f);
            var eye = m_Em.CreateEntity(typeof(LocalToWorld));
            m_Em.AddComponentData(eye, LocalTransform.FromPositionRotationScale(offset, quaternion.identity, 0.2f));
            m_Em.AddComponentData(eye, new Parent { Value = m_Agent });
            Draw(0.0);
            FixedStep(1);
            FixedStep(2);

            float3 body = Draw(2.5 * Step);
            float3 turned = math.rotate(AgentMovementSystem.Facing(new float2(1f, 0f)), offset);

            var drawn = m_Em.GetComponentData<LocalToWorld>(eye);
            Assert.That(math.distance(drawn.Position, body + turned), Is.LessThan(1e-5f));
            Assert.That(math.length(drawn.Value.c0.xyz), Is.EqualTo(0.2f).Within(1e-5f));
        }

        [Test]
        public void Drawing_DoesNotChangeTheSimulation()
        {
            for (int step = 1; step <= 300; step++)
            {
                FixedStep(step);
                Draw((step + 0.3) * Step);
            }
            float3 drawn = Simulated;

            TearDown();
            SetUp();
            for (int step = 1; step <= 300; step++)
                FixedStep(step);

            Assert.That(drawn, Is.EqualTo(Simulated));
        }
    }
}
