using NUnit.Framework;
using Unity.Entities;

namespace AgentWorld.Tests
{
    public class AgentRandomSeedingSystemTests
    {
        const uint Seed = 1234u;

        World m_World;
        EntityManager m_Em;
        SystemHandle m_System;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("AgentRandomSeedingTestWorld");
            m_Em = m_World.EntityManager;
            m_System = m_World.CreateSystem<AgentRandomSeedingSystem>();
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
        }

        Entity CreateAgent(uint id)
        {
            var entity = m_Em.CreateEntity();
            m_Em.AddComponentData(entity, new AgentId { Value = id });
            m_Em.AddComponentData(entity, new AgentRandom());
            return entity;
        }

        void CreateConfig(uint seed)
        {
            m_Em.CreateSingleton(new SimulationConfig { Seed = seed });
        }

        [Test]
        public void Update_SeedsFromConfigSeedAndAgentId()
        {
            CreateConfig(Seed);
            var a = CreateAgent(1u);
            var b = CreateAgent(2u);

            m_System.Update(m_World.Unmanaged);

            Assert.That(m_Em.GetComponentData<AgentRandom>(a).Value.state,
                Is.EqualTo(SimulationRandom.Create(Seed, 1u).state));
            Assert.That(m_Em.GetComponentData<AgentRandom>(b).Value.state,
                Is.EqualTo(SimulationRandom.Create(Seed, 2u).state));
        }

        [Test]
        public void Update_DoesNotReseedAdvancedStream()
        {
            CreateConfig(Seed);
            var agent = CreateAgent(1u);
            m_System.Update(m_World.Unmanaged);

            var rng = m_Em.GetComponentData<AgentRandom>(agent);
            rng.Value.NextUInt();
            m_Em.SetComponentData(agent, rng);
            m_System.Update(m_World.Unmanaged);

            Assert.That(m_Em.GetComponentData<AgentRandom>(agent).Value.state, Is.EqualTo(rng.Value.state));
        }

        [Test]
        public void Update_WithoutConfig_LeavesAgentsUnseeded()
        {
            var agent = CreateAgent(1u);

            m_System.Update(m_World.Unmanaged);

            Assert.That(m_Em.GetComponentData<AgentRandom>(agent).Value.state, Is.EqualTo(0u));
        }
    }
}
