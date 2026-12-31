using System;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    public class HeadlessRunTests
    {
        [Test]
        public void Options_WithoutArguments_DoNotStartARun()
        {
            Assert.That(HeadlessOptions.TryParse(new[] { "player", "-batchmode" }, out _), Is.False);
        }

        [Test]
        public void Options_ReadStepsAndSeed()
        {
            var args = new[] { "player", "-simSteps", "1000", "-batchmode", "-simSeed", "4294967295" };

            Assert.That(HeadlessOptions.TryParse(args, out var options), Is.True);
            Assert.That(options.Steps, Is.EqualTo(1000));
            Assert.That(options.Seed, Is.EqualTo(uint.MaxValue));
        }

        [Test]
        public void Options_WithoutSeed_KeepSceneSeed()
        {
            Assert.That(HeadlessOptions.TryParse(new[] { "-simSteps", "5" }, out var options), Is.True);
            Assert.That(options.Seed, Is.Null);
        }

        [TestCase("-simSteps")]
        [TestCase("-simSteps", "0")]
        [TestCase("-simSteps", "-5")]
        [TestCase("-simSteps", "many")]
        [TestCase("-simSeed", "1")]
        [TestCase("-simSteps", "5", "-simSeed", "-1")]
        public void Options_RejectBadArguments(params string[] args)
        {
            Assert.Throws<ArgumentException>(() => HeadlessOptions.TryParse(args, out _));
        }

        // Runs a spawned population and returns its checksum.
        static ulong Simulate(uint seed, int[] runs, int count = 50)
        {
            using var world = new World("HeadlessRunTestWorld");
            var agents = world.CreateSystemManaged<AgentSimulationSystemGroup>();
            agents.AddSystemToUpdateList(world.CreateSystem<AgentSpawnSystem>());
            agents.AddSystemToUpdateList(world.CreateSystem<AgentRandomSeedingSystem>());
            agents.AddSystemToUpdateList(world.CreateSystem<AgentMetabolismSystem>());
            agents.AddSystemToUpdateList(world.CreateSystem<AgentInteroceptionSystem>());
            agents.AddSystemToUpdateList(world.CreateSystem<AgentReflexSystem>());
            agents.AddSystemToUpdateList(world.CreateSystem<AgentBodyBeliefSystem>());
            agents.AddSystemToUpdateList(world.CreateSystem<AgentAffectSystem>());
            agents.AddSystemToUpdateList(world.CreateSystem<AgentMovementSystem>());
            var environment = world.CreateSystemManaged<EnvironmentSystemGroup>();
            environment.AddSystemToUpdateList(world.CreateSystem<ResourceSpawnSystem>());
            var fixedStep = world.CreateSystemManaged<FixedStepSimulationSystemGroup>();
            fixedStep.AddSystemToUpdateList(environment);
            fixedStep.AddSystemToUpdateList(agents);
            fixedStep.SortSystems();

            var em = world.EntityManager;
            em.CreateSingleton(new SimulationConfig { Seed = seed });
            var prefab = em.CreateEntity(typeof(Prefab), typeof(AgentId), typeof(AgentRandom), typeof(AgentEmotion));
            em.AddComponentData(prefab, LocalTransform.Identity);
            em.AddComponentData(prefab, new AgentMovement { Speed = 1.7f, Direction = 1f });
            em.AddComponentData(prefab, new AgentBody { Energy = 0.8f, EnergyStore = 0.5f });
            em.AddComponentData(prefab, new AgentBodySignals { NoiseSd = 0.05f });
            em.AddComponentData(prefab, new AgentBodyExpectation { Value = new float2(0f, 0.8f), Weight = 1f });
            em.AddComponentData(prefab, new AgentBodyBelief
            {
                Mean = new float2(0f, 0.8f), Precision = 25f, SignalPrecision = 400f
            });
            em.AddComponentData(em.CreateEntity(), new AgentSpawner
            {
                Prefab = prefab, Count = count, FirstId = 1u, HalfExtents = new float2(4f, 90f)
            });

            var stepper = new SimulationStepper(world);
            int total = 0;
            foreach (int steps in runs)
            {
                stepper.Run(steps);
                fixedStep.Update(); // a frame update must not advance the simulation
                total += steps;
            }
            Assert.That(stepper.StepsDone, Is.EqualTo(total));

            ulong checksum = SimulationChecksum.Compute(em, out int agentCount, out _);
            Assert.That(agentCount, Is.EqualTo(count));
            return checksum;
        }

        [Test]
        public void Run_RepeatsExactlyForSameSeed()
        {
            Assert.That(Simulate(42u, new[] { 1000 }), Is.EqualTo(Simulate(42u, new[] { 1000 })));
        }

        [Test]
        public void Run_DoesNotDependOnHowStepsAreSplitAcrossFrames()
        {
            Assert.That(Simulate(42u, new[] { 1, 99, 150 }), Is.EqualTo(Simulate(42u, new[] { 250 })));
        }

        [Test]
        public void Checksum_CoversResources()
        {
            using var world = new World("ChecksumTestWorld");
            var em = world.EntityManager;
            ulong empty = SimulationChecksum.Compute(em, out _, out _);

            var food = em.CreateEntity(typeof(Resource), typeof(ResourceId), typeof(LocalTransform));
            ulong before = SimulationChecksum.Compute(em, out _, out int count);
            em.SetComponentData(food, new Resource { Kind = ResourceKind.Food, Amount = 0.5f });
            ulong after = SimulationChecksum.Compute(em, out _, out _);

            Assert.That(count, Is.EqualTo(1));
            Assert.That(before, Is.Not.EqualTo(empty));
            Assert.That(after, Is.Not.EqualTo(before));
        }

        [Test]
        public void Checksum_CoversBeliefsAndEmotion()
        {
            using var world = new World("ChecksumTestWorld");
            var em = world.EntityManager;
            var agent = em.CreateEntity(typeof(AgentId), typeof(LocalTransform), typeof(AgentMovement),
                typeof(AgentBody), typeof(AgentBodySignals), typeof(AgentBodyBelief), typeof(AgentEmotion),
                typeof(AgentRandom));
            ulong before = SimulationChecksum.Compute(em, out int count, out _);
            em.SetComponentData(agent, new AgentBodyBelief { Mean = new float2(0f, 0.1f) });
            ulong belief = SimulationChecksum.Compute(em, out _, out _);
            em.SetComponentData(agent, new AgentEmotion { Valence = 0.1f });
            ulong emotion = SimulationChecksum.Compute(em, out _, out _);

            Assert.That(count, Is.EqualTo(1));
            Assert.That(belief, Is.Not.EqualTo(before));
            Assert.That(emotion, Is.Not.EqualTo(belief));
        }

        [Test]
        public void Checksum_ChangesWithSeedStepsAndPopulation()
        {
            ulong reference = Simulate(42u, new[] { 100 });

            Assert.That(Simulate(43u, new[] { 100 }), Is.Not.EqualTo(reference));
            Assert.That(Simulate(42u, new[] { 101 }), Is.Not.EqualTo(reference));
            Assert.That(Simulate(42u, new[] { 100 }, count: 51), Is.Not.EqualTo(reference));
        }
    }
}
