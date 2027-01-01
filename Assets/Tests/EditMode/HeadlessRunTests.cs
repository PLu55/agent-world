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

        [Test]
        public void Options_ReadRecordingAndInterventions()
        {
            var args = new[]
            {
                "-simSteps", "5", "-simScene", "LearningWorld", "-simRecord", "a/run.csv",
                "-simIntervene", "signalNoise=10@300", "-simIntervene", "valence=-0.5"
            };

            Assert.That(HeadlessOptions.TryParse(args, out var options), Is.True);
            Assert.That(options.Scene, Is.EqualTo("LearningWorld"));
            Assert.That(options.RecordPath, Is.EqualTo("a/run.csv"));
            Assert.That(options.RecordInterval, Is.EqualTo(HeadlessOptions.DefaultRecordInterval));
            Assert.That(options.Interventions, Is.EqualTo(new[]
            {
                new AgentIntervention { Target = InterventionTarget.SignalNoise, Value = 10f, Start = 300f },
                new AgentIntervention { Target = InterventionTarget.Valence, Value = -0.5f }
            }));
        }

        [TestCase("-simSteps")]
        [TestCase("-simSteps", "0")]
        [TestCase("-simSteps", "-5")]
        [TestCase("-simSteps", "many")]
        [TestCase("-simSeed", "1")]
        [TestCase("-simSteps", "5", "-simSeed", "-1")]
        [TestCase("-simScene", "LearningWorld")]
        [TestCase("-simSteps", "5", "-simScene")]
        [TestCase("-simSteps", "5", "-simRecord", "run.txt")]
        [TestCase("-simSteps", "5", "-simRecordEvery", "60")]
        [TestCase("-simSteps", "5", "-simRecord", "run.csv", "-simRecordEvery", "0")]
        [TestCase("-simSteps", "5", "-simIntervene")]
        [TestCase("-simSteps", "5", "-simIntervene", "joy=1")]
        [TestCase("-simSteps", "5", "-simIntervene", "arousal")]
        [TestCase("-simSteps", "5", "-simIntervene", "arousal=1.5")]
        [TestCase("-simSteps", "5", "-simIntervene", "arousal=NaN")]
        [TestCase("-simSteps", "5", "-simIntervene", "arousal=0.5@-1")]
        [TestCase("-simSteps", "5", "-simIntervene", "arousal=0.5@")]
        public void Options_RejectBadArguments(params string[] args)
        {
            Assert.Throws<ArgumentException>(() => HeadlessOptions.TryParse(args, out _));
        }

        // Runs a spawned population and returns its checksum.
        static ulong Simulate(uint seed, int[] runs, int count = 50)
        {
            using var world = new World("HeadlessRunTestWorld");
            var agents = AgentTestWorld.AddAgentSystems(world);
            var environment = world.CreateSystemManaged<EnvironmentSystemGroup>();
            environment.AddSystemToUpdateList(world.CreateSystem<ResourceSpawnSystem>());
            environment.AddSystemToUpdateList(world.CreateSystem<DangerSpawnSystem>());
            environment.AddSystemToUpdateList(world.CreateSystem<ResourceGrowthSystem>());
            var fixedStep = world.CreateSystemManaged<FixedStepSimulationSystemGroup>();
            fixedStep.AddSystemToUpdateList(environment);
            fixedStep.AddSystemToUpdateList(agents);
            fixedStep.SortSystems();

            var em = world.EntityManager;
            em.CreateSingleton(new SimulationConfig { Seed = seed });
            var prefab = AgentTestWorld.AddAgent(em, 0u);
            em.SetComponentData(prefab, new AgentMovement { Speed = 1.7f });
            em.AddComponent<Prefab>(prefab);
            var dangerPrefab = AgentTestWorld.AddDanger(em, 0u, 0f);
            em.AddComponent<Prefab>(dangerPrefab);
            em.AddComponentData(em.CreateEntity(), new DangerSpawner
            {
                Prefab = dangerPrefab, Count = 12, FirstId = 1u, HalfExtents = new float2(4f, 90f)
            });
            var foodPrefab = AgentTestWorld.AddFood(em, 0u, 0f);
            em.SetComponentData(foodPrefab, new Resource { Amount = 1f, Capacity = 1f, GrowthRate = 0.2f });
            em.AddComponent<Prefab>(foodPrefab);
            em.AddComponentData(em.CreateEntity(), new ResourceSpawner
            {
                Prefab = foodPrefab, Count = 40, FirstId = 1u, HalfExtents = new float2(10f, 90f)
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
            var agent = AgentTestWorld.AddAgent(em, 1u);
            ulong before = SimulationChecksum.Compute(em, out int count, out _);
            em.SetComponentData(agent, new AgentBodyBelief { Mean = new float3(0f, 0.1f, 1f) });
            ulong belief = SimulationChecksum.Compute(em, out _, out _);
            em.SetComponentData(agent, new AgentEmotion { Valence = 0.1f });
            ulong emotion = SimulationChecksum.Compute(em, out _, out _);
            em.SetComponentData(agent, new AgentAction { Kind = AgentActionKind.Rest });
            ulong action = SimulationChecksum.Compute(em, out _, out _);

            em.GetBuffer<AgentWorldBelief>(agent).Add(new AgentWorldBelief { Id = 1u });
            ulong worldBelief = SimulationChecksum.Compute(em, out _, out _);

            Assert.That(count, Is.EqualTo(1));
            Assert.That(action, Is.Not.EqualTo(emotion));
            Assert.That(worldBelief, Is.Not.EqualTo(action));

            em.SetComponentData(agent, new AgentMood { Valence = 0.1f });
            ulong mood = SimulationChecksum.Compute(em, out _, out _);
            em.GetBuffer<AgentEvent>(agent).Add(new AgentEvent { Relief = 0.1f });
            ulong memory = SimulationChecksum.Compute(em, out _, out _);
            Assert.That(mood, Is.Not.EqualTo(worldBelief));
            Assert.That(memory, Is.Not.EqualTo(mood));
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
