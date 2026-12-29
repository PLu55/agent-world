using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    public class AgentSimulationSystemGroupTests
    {
        const float FixedDeltaTime = 1f / 60f;

        World m_World;
        AgentSimulationSystemGroup m_Group;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("AgentSimulationTestWorld");
            m_Group = CreateGroup(m_World);
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
        }

        static AgentSimulationSystemGroup CreateGroup(World world)
        {
            var group = world.CreateSystemManaged<AgentSimulationSystemGroup>();
            group.AddSystemToUpdateList(world.CreateSystem<AgentMetabolismSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentMovementSystem>());
            group.SortSystems();
            return group;
        }

        static Entity CreateAgent(EntityManager em, float speed)
        {
            var entity = em.CreateEntity();
            em.AddComponentData(entity, LocalTransform.Identity);
            em.AddComponentData(entity, new AgentMovement { Speed = speed, Direction = 1f });
            em.AddComponentData(entity, new AgentVitals { Hunger = 0f, Energy = 1f });
            return entity;
        }

        static void Run(World world, AgentSimulationSystemGroup group, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                world.SetTime(new TimeData((i + 1) * (double)FixedDeltaTime, FixedDeltaTime));
                group.Update();
            }
        }

        [Test]
        public void Update_AdvancesMovementAndVitals()
        {
            var em = m_World.EntityManager;
            var agent = CreateAgent(em, speed: 1f);

            Run(m_World, m_Group, steps: 60);

            var pos = em.GetComponentData<LocalTransform>(agent).Position;
            var vitals = em.GetComponentData<AgentVitals>(agent);
            Assert.That(pos.x, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(vitals.Hunger, Is.EqualTo(AgentMetabolismSystem.HungerRate).Within(1e-5f));
            Assert.That(vitals.Energy, Is.EqualTo(1f - AgentMetabolismSystem.EnergyDecay).Within(1e-5f));
        }

        [Test]
        public void Update_IsDeterministicAcrossWorlds()
        {
            const int steps = 1000;
            var agentA = CreateAgent(m_World.EntityManager, speed: 1.7f);
            Run(m_World, m_Group, steps);

            using var worldB = new World("AgentSimulationTestWorldB");
            var agentB = CreateAgent(worldB.EntityManager, speed: 1.7f);
            Run(worldB, CreateGroup(worldB), steps);

            float3 posA = m_World.EntityManager.GetComponentData<LocalTransform>(agentA).Position;
            float3 posB = worldB.EntityManager.GetComponentData<LocalTransform>(agentB).Position;
            var vitalsA = m_World.EntityManager.GetComponentData<AgentVitals>(agentA);
            var vitalsB = worldB.EntityManager.GetComponentData<AgentVitals>(agentB);

            Assert.That(posB, Is.EqualTo(posA));
            Assert.That(vitalsB.Hunger, Is.EqualTo(vitalsA.Hunger));
            Assert.That(vitalsB.Energy, Is.EqualTo(vitalsA.Energy));
        }

        [Test]
        public void Group_RunsInFixedStepSimulation()
        {
            var attr = (UpdateInGroupAttribute)System.Attribute.GetCustomAttribute(
                typeof(AgentSimulationSystemGroup), typeof(UpdateInGroupAttribute));

            Assert.That(attr, Is.Not.Null);
            Assert.That(attr.GroupType, Is.EqualTo(typeof(FixedStepSimulationSystemGroup)));
        }
    }
}
