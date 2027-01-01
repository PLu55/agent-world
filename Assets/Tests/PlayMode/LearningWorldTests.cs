using System.Collections;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.TestTools;

namespace AgentWorld.Tests
{
    // Runs every MainWorld test against the scene with learning switched on.
    public class LearningWorldTests : MainWorldTests
    {
        protected override string SceneName => "LearningWorld";

        [UnityTest]
        public IEnumerator EveryAgentLearns()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            using (var stepper = new SimulationStepper(world))
                stepper.Run(400); // longer than an action can last before it is judged
            m_Em.CompleteAllTrackedJobs();

            var learned = new AgentModels { Body = ModelKind.Learned, World = ModelKind.Learned, Habits = ModelKind.Learned };
            using var untrained = new NativeList<float>(Allocator.Temp);
            var scratch = m_Em.CreateEntity(typeof(AgentWeight));
            AgentNetworks.Initialize(m_Em.GetBuffer<AgentWeight>(scratch));
            untrained.AddRange(m_Em.GetBuffer<AgentWeight>(scratch, true).AsNativeArray().Reinterpret<float>());
            m_Em.DestroyEntity(scratch);

            using var agents = m_Agents.ToEntityArray(Allocator.Temp);
            Assert.That(agents.Length, Is.GreaterThan(1000));
            foreach (var agent in agents)
            {
                Assert.That(m_Em.GetComponentData<AgentModels>(agent), Is.EqualTo(learned));
                var weights = m_Em.GetBuffer<AgentWeight>(agent, true);
                bool changed = false;
                for (int i = 0; i < weights.Length; i++)
                    changed |= weights[i].Value != untrained[i];
                Assert.That(changed, "an agent has not learned anything");
            }
            yield break;
        }
    }
}
