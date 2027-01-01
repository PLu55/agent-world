using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AgentWorld.Tests
{
    // Integration tests against the real MainWorld scene and its baked agents.
    public class MainWorldTests
    {
        protected virtual string SceneName => "MainWorld";
        const float TimeoutSeconds = 30f;
        const int FixedSteps = 5;

        readonly List<string> m_Errors = new List<string>();
        protected EntityManager m_Em;
        protected EntityQuery m_Agents;
        EntityQuery m_Config;
        SimulationStepper m_Stepper;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            m_Errors.Clear();
            Application.logMessageReceived += CaptureErrors;

            m_Em = World.DefaultGameObjectInjectionWorld.EntityManager;
            m_Agents = m_Em.CreateEntityQuery(
                typeof(AgentId), typeof(AgentRandom), typeof(AgentMovement),
                typeof(AgentBody), typeof(LocalTransform));
            m_Config = m_Em.CreateEntityQuery(typeof(SimulationConfig));

            yield return Load();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.logMessageReceived -= CaptureErrors;

            SetDeciding(true);

            // Unload so that each test starts from freshly loaded agents.
            yield return Unload();
            m_Stepper?.Dispose();
            m_Stepper = null;

            m_Agents.Dispose();
            m_Config.Dispose();
        }

        IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            // The agent subscene streams in after the main scene.
            yield return WaitUntil(() => !m_Agents.IsEmpty && !m_Config.IsEmpty,
                "agents and SimulationConfig to load");
        }

        IEnumerator Unload()
        {
            var scene = SceneManager.GetSceneByName(SceneName);
            if (scene.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("Empty_" + Guid.NewGuid()));
                yield return SceneManager.UnloadSceneAsync(scene);
            }
            yield return WaitUntil(() => m_Agents.IsEmpty && m_Config.IsEmpty,
                "agents and SimulationConfig to unload");
        }

        [UnityTest]
        public IEnumerator Scene_LoadsWithoutErrors()
        {
            for (int i = 0; i < 10; i++)
                yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneName));
            Assert.That(m_Errors, Is.Empty);
        }

        [UnityTest]
        public IEnumerator Spawner_CreatesItsPopulationWithUniqueIds()
        {
            // The spawner disables itself once it has spawned.
            using var spawners = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<AgentSpawner>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .Build(m_Em);
            var spawner = spawners.GetSingleton<AgentSpawner>();
            Assert.That(spawner.Count, Is.GreaterThan(0));
            yield return WaitUntil(() => m_Agents.CalculateEntityCount() >= spawner.Count,
                "the population to spawn");

            var ids = new HashSet<uint>();
            using (var agentIds = m_Agents.ToComponentDataArray<AgentId>(Allocator.Temp))
            {
                foreach (var id in agentIds)
                    Assert.That(ids.Add(id.Value), $"duplicate id {id.Value}");
            }
            for (uint i = 0; i < spawner.Count; i++)
                Assert.That(ids.Contains(spawner.FirstId + i), $"missing id {spawner.FirstId + i}");
        }

        [UnityTest]
        public IEnumerator ResourceSpawner_CreatesFoodWithUniqueIds()
        {
            using var spawners = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<ResourceSpawner>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .Build(m_Em);
            int expected = spawners.GetSingleton<ResourceSpawner>().Count;
            Assert.That(expected, Is.GreaterThan(0));
            using var query = m_Em.CreateEntityQuery(typeof(Resource), typeof(ResourceId));
            yield return WaitUntil(() => query.CalculateEntityCount() >= expected, "the resources to spawn");

            var ids = new HashSet<uint>();
            using var resourceIds = query.ToComponentDataArray<ResourceId>(Allocator.Temp);
            foreach (var id in resourceIds)
                Assert.That(ids.Add(id.Value), $"duplicate id {id.Value}");
            using var resources = query.ToComponentDataArray<Resource>(Allocator.Temp);
            foreach (var resource in resources)
            {
                Assert.That(resource.Kind, Is.EqualTo(ResourceKind.Food));
                Assert.That(resource.Amount, Is.GreaterThan(0f));
            }
        }

        [UnityTest]
        public IEnumerator Agents_AreSeededFromConfig()
        {
            yield return WaitUntil(AllAgentsSeeded, "agents to be seeded");

            uint seed = m_Config.GetSingleton<SimulationConfig>().Seed;
            using var ids = m_Agents.ToComponentDataArray<AgentId>(Allocator.Temp);
            using var rngs = m_Agents.ToComponentDataArray<AgentRandom>(Allocator.Temp);

            // Every agent draws the same amount per step, for its body signals,
            // perception and choices, so all streams are the same number of draws from their
            // seeds. Find that number from the first agent, then check them all.
            const int maxSteps = 100000;
            int steps = 0;
            var stream = SimulationRandom.Create(seed, ids[0].Value);
            while (stream.state != rngs[0].Value.state && steps < maxSteps)
            {
                DrawOneStep(ref stream);
                steps++;
            }
            for (int i = 0; i < ids.Length; i++)
            {
                stream = SimulationRandom.Create(seed, ids[i].Value);
                for (int step = 0; step < steps; step++)
                    DrawOneStep(ref stream);
                Assert.That(rngs[i].Value.state, Is.EqualTo(stream.state), $"agent {ids[i].Value}");
            }
        }

        static void DrawOneStep(ref Unity.Mathematics.Random stream)
        {
            stream.NextFloat4();
            stream.NextUInt();
            stream.NextFloat();
        }

        [UnityTest]
        public IEnumerator Agents_BelieveInDangersThatExist()
        {
            using var dangers = m_Em.CreateEntityQuery(typeof(DangerId), typeof(Danger), typeof(LocalTransform));
            yield return WaitUntil(() => !dangers.IsEmpty, "dangers to spawn");
            for (int i = 0; i < 30; i++)
                yield return null;
            m_Em.CompleteAllTrackedJobs();

            var positions = new Dictionary<uint, float2>();
            using (var ids = dangers.ToComponentDataArray<DangerId>(Allocator.Temp))
            using (var transforms = dangers.ToComponentDataArray<LocalTransform>(Allocator.Temp))
            {
                for (int i = 0; i < ids.Length; i++)
                    positions.Add(ids[i].Value, transforms[i].Position.xz); // throws on a duplicate id
            }

            int believed = 0;
            using var agents = m_Agents.ToEntityArray(Allocator.Temp);
            foreach (var agent in agents)
            {
                foreach (var belief in m_Em.GetBuffer<AgentWorldBelief>(agent, true))
                {
                    if (belief.Kind != PerceptKind.Danger)
                        continue;
                    believed++;
                    Assert.That(math.distance(belief.Position, positions[belief.Id]), Is.LessThan(2.5f));
                }
            }
            Assert.That(believed, Is.GreaterThan(0), "no agent has noticed a danger");
        }

        [UnityTest]
        public IEnumerator Agents_MoveAndMetabolizeOverFixedSteps()
        {
            Entity agent;
            using (var entities = m_Agents.ToEntityArray(Allocator.Temp))
                agent = entities[0];
            var startPosition = m_Em.GetComponentData<LocalTransform>(agent).Position;
            // Agents rest at times, which restores energy, so wait for a walk.
            yield return WaitUntil(
                () => math.distance(m_Em.GetComponentData<LocalTransform>(agent).Position, startPosition) > 1e-4f
                    && math.any(m_Em.GetComponentData<AgentMovement>(agent).Direction != 0f),
                "the agent to walk");
            SetDeciding(false); // keeps it walking
            var startBody = m_Em.GetComponentData<AgentBody>(agent);

            float timestep = World.DefaultGameObjectInjectionWorld
                .GetExistingSystemManaged<FixedStepSimulationSystemGroup>().Timestep;
            // Half a step of slack absorbs floating-point rounding.
            float minHungerGain = AgentMetabolismSystem.HungerRate * timestep * (FixedSteps - 0.5f);
            yield return WaitUntil(
                () => m_Em.GetComponentData<AgentBody>(agent).Hunger - startBody.Hunger >= minHungerGain,
                $"hunger to rise over {FixedSteps} fixed steps");

            var position = m_Em.GetComponentData<LocalTransform>(agent).Position;
            var body = m_Em.GetComponentData<AgentBody>(agent);
            Assert.That(math.cmax(math.abs(position.xz)), Is.LessThanOrEqualTo(AgentMovementSystem.WorldHalfSize));
            // A reflex may move energy out of the store, but metabolism uses it up.
            Assert.That(body.Energy + body.EnergyStore, Is.LessThan(startBody.Energy + startBody.EnergyStore));
        }

        [UnityTest]
        public IEnumerator Agents_AreDrawnMovingEvenly()
        {
            using var smoothed = m_Em.CreateEntityQuery(
                typeof(PreviousTransform), typeof(AgentMovement), typeof(LocalTransform), typeof(LocalToWorld));
            yield return WaitUntil(() => !smoothed.IsEmpty, "agents to get presentation components");
            for (int i = 0; i < 10; i++) // let the first fixed steps pass
                yield return null;

            // Without new decisions, walking agents go straight on.
            SetDeciding(false);
            var agent = Entity.Null;
            using (var entities = smoothed.ToEntityArray(Allocator.Temp))
            {
                foreach (var entity in entities)
                {
                    float2 place = m_Em.GetComponentData<LocalTransform>(entity).Position.xz;
                    if (math.any(m_Em.GetComponentData<AgentMovement>(entity).Direction != 0f)
                        && math.cmax(math.abs(place)) < 80f)
                        agent = entity;
                }
            }
            Assert.That(agent, Is.Not.EqualTo(Entity.Null));

            var movement = m_Em.GetComponentData<AgentMovement>(agent);
            var world = World.DefaultGameObjectInjectionWorld;
            // Test code resumes after the world's clock has advanced but before
            // the agents are redrawn, so what is drawn now belongs to the time
            // read one frame earlier.
            double drawnTime = world.Time.ElapsedTime;
            yield return null;
            double startTime = drawnTime;
            float2 start = m_Em.GetComponentData<LocalToWorld>(agent).Position.xz;
            int unevenSteps = 0;
            for (int frame = 0; frame < 30; frame++)
            {
                drawnTime = world.Time.ElapsedTime;
                yield return null;
                float2 expected = movement.Direction * movement.Speed * (float)(drawnTime - startTime);
                float2 moved = m_Em.GetComponentData<LocalToWorld>(agent).Position.xz - start;
                Assert.That(math.distance(moved, expected), Is.LessThan(2e-4f), $"frame {frame}");

                float2 simulated = m_Em.GetComponentData<LocalTransform>(agent).Position.xz - start;
                if (math.distance(simulated, moved) > 1e-3f)
                    unevenSteps++;
            }
            Assert.That(unevenSteps, Is.GreaterThan(0), "nothing was smoothed");
        }

        [UnityTest]
        public IEnumerator SeededRun_RepeatsExactly()
        {
            const int steps = 1000;
            var seeds = new[] { 42u, 42u, 43u };
            var checksums = new ulong[seeds.Length];
            for (int i = 0; i < seeds.Length; i++)
            {
                // Take over stepping before loading, so no frame advances the agents.
                yield return Unload();
                m_Stepper?.Dispose();
                m_Stepper = new SimulationStepper(World.DefaultGameObjectInjectionWorld);
                yield return Load();

                m_Config.SetSingleton(new SimulationConfig { Seed = seeds[i] });
                m_Stepper.Run(steps);
                checksums[i] = SimulationChecksum.Compute(m_Em, out int agents, out int resources);
                Assert.That(agents, Is.GreaterThan(1), "the population did not spawn");
                Assert.That(resources, Is.GreaterThan(0), "no resources spawned");
                TestContext.WriteLine($"seed={seeds[i]} steps={steps} agents={agents} resources={resources} checksum={checksums[i]:x16}");
            }

            Assert.That(checksums[1], Is.EqualTo(checksums[0]), "same seed");
            Assert.That(checksums[2], Is.Not.EqualTo(checksums[0]), "different seed");
        }

        static void SetDeciding(bool enabled)
        {
            var world = World.DefaultGameObjectInjectionWorld;
            world.Unmanaged.ResolveSystemStateRef(world.GetExistingSystem<AgentActionSystem>()).Enabled = enabled;
        }

        bool AllAgentsSeeded()
        {
            using var rngs = m_Agents.ToComponentDataArray<AgentRandom>(Allocator.Temp);
            foreach (var rng in rngs)
            {
                if (rng.Value.state == 0u)
                    return false;
            }
            return rngs.Length > 0;
        }

        void CaptureErrors(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                m_Errors.Add(message);
        }

        static IEnumerator WaitUntil(Func<bool> condition, string description)
        {
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartup > deadline)
                    Assert.Fail($"Timed out waiting for {description}.");
                yield return null;
            }
        }
    }
}
