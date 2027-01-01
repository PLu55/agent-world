using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    public class AgentFeaturesTests
    {
        [Test]
        public void Models_ReachEveryAgentAndFollowChanges()
        {
            using var world = AgentTestWorld.Create();
            var em = world.EntityManager;
            var first = AgentTestWorld.AddAgent(em, 1);
            var features = AgentFeatures.Default;
            features.Models = LearningScenario.Learned;
            var singleton = em.CreateSingleton(features);
            int next = AgentTestWorld.Run(world, 1);

            var late = AgentTestWorld.AddAgent(em, 2, new float2(20f, 0f));
            next = AgentTestWorld.Run(world, 1, next);
            Assert.That(em.GetComponentData<AgentModels>(first), Is.EqualTo(LearningScenario.Learned));
            Assert.That(em.GetComponentData<AgentModels>(late), Is.EqualTo(LearningScenario.Learned));

            features.Models.Body = ModelKind.Fixed;
            em.SetComponentData(singleton, features);
            AgentTestWorld.Run(world, 1, next);
            Assert.That(em.GetComponentData<AgentModels>(first), Is.EqualTo(features.Models));
        }

        [Test]
        public void WithoutFeatures_AgentsKeepTheirOwnModels()
        {
            using var world = AgentTestWorld.Create();
            var agent = AgentTestWorld.AddAgent(world.EntityManager, 1);
            world.EntityManager.SetComponentData(agent, LearningScenario.Learned);
            AgentTestWorld.Run(world, 2);
            Assert.That(world.EntityManager.GetComponentData<AgentModels>(agent), Is.EqualTo(LearningScenario.Learned));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AffectModulation_CanBeSwitchedOff(bool on)
        {
            using var world = AgentTestWorld.Create();
            var em = world.EntityManager;
            var agent = AgentTestWorld.AddAgent(em, 1);
            em.SetComponentData(agent, new AgentMood { Valence = -0.8f, Arousal = 0.9f });
            var features = AgentFeatures.Default;
            features.AffectModulation = on;
            em.CreateSingleton(features);
            AgentTestWorld.Run(world, 1);

            Assert.That(em.GetComponentData<AgentModulation>(agent).Equals(AgentModulation.Neutral), Is.EqualTo(!on));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void EventMemory_CanBeSwitchedOff(bool on)
        {
            using var world = AgentTestWorld.Create();
            var em = world.EntityManager;
            var agent = AgentTestWorld.AddAgent(em, 1);
            em.GetBuffer<AgentEvent>(agent).Add(new AgentEvent { Relief = -0.5f, Strength = 1f });
            var features = AgentFeatures.Default;
            features.EventMemory = on;
            em.CreateSingleton(features);
            AgentTestWorld.Run(world, 1);

            Assert.That(em.GetBuffer<AgentEvent>(agent).Length, Is.EqualTo(on ? 1 : 0));
        }
    }
}
