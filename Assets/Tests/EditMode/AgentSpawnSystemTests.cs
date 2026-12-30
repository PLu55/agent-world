using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    public class AgentSpawnSystemTests
    {
        const uint Seed = 1234u;
        const float Height = 1f;
        static readonly float2 Center = new float2(1f, -2f);
        static readonly float2 HalfExtents = new float2(3f, 20f);

        readonly List<World> m_Worlds = new List<World>();

        [TearDown]
        public void TearDown()
        {
            foreach (var world in m_Worlds)
                world.Dispose();
            m_Worlds.Clear();
        }

        World CreateWorld(uint? seed = Seed)
        {
            var world = new World("AgentSpawnTestWorld");
            m_Worlds.Add(world);
            world.CreateSystem<AgentSpawnSystem>();
            if (seed.HasValue)
                world.EntityManager.CreateSingleton(new SimulationConfig { Seed = seed.Value });
            return world;
        }

        static void AddSpawner(World world, int count, uint firstId = 1u)
        {
            var em = world.EntityManager;
            var prefab = em.CreateEntity(typeof(Prefab), typeof(AgentId), typeof(AgentRandom));
            em.AddComponentData(prefab, LocalTransform.FromPosition(0f, Height, 0f));
            var spawner = em.CreateEntity();
            em.AddComponentData(spawner, new AgentSpawner
            {
                Prefab = prefab,
                Count = count,
                FirstId = firstId,
                Center = Center,
                HalfExtents = HalfExtents
            });
        }

        static void Update(World world)
        {
            world.GetExistingSystem<AgentSpawnSystem>().Update(world.Unmanaged);
        }

        static Dictionary<uint, float3> Agents(World world)
        {
            using var query = world.EntityManager.CreateEntityQuery(typeof(AgentId), typeof(LocalTransform));
            using var ids = query.ToComponentDataArray<AgentId>(Allocator.Temp);
            using var transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var agents = new Dictionary<uint, float3>();
            for (int i = 0; i < ids.Length; i++)
                agents.Add(ids[i].Value, transforms[i].Position); // throws on a duplicate id
            return agents;
        }

        Dictionary<uint, float3> Spawn(int count, uint seed = Seed)
        {
            var world = CreateWorld(seed);
            AddSpawner(world, count);
            Update(world);
            return Agents(world);
        }

        [Test]
        public void Update_SpawnsCountAgentsWithConsecutiveIds()
        {
            var world = CreateWorld();
            AddSpawner(world, count: 100, firstId: 50u);

            Update(world);

            var agents = Agents(world);
            Assert.That(agents.Count, Is.EqualTo(100));
            for (uint id = 50u; id < 150u; id++)
                Assert.That(agents.ContainsKey(id), $"missing id {id}");
        }

        [Test]
        public void Update_PlacesAgentsInsideAreaAtPrefabHeight()
        {
            foreach (var position in Spawn(200).Values)
            {
                Assert.That(math.all(math.abs(position.xz - Center) <= HalfExtents), $"{position} is outside");
                Assert.That(position.y, Is.EqualTo(Height));
            }
        }

        [Test]
        public void Update_SpawnsOnlyOnce()
        {
            var world = CreateWorld();
            AddSpawner(world, count: 10);

            Update(world);
            Update(world);

            Assert.That(Agents(world).Count, Is.EqualTo(10));
        }

        [Test]
        public void Update_WithoutConfig_WaitsForConfig()
        {
            var world = CreateWorld(seed: null);
            AddSpawner(world, count: 10);

            Update(world);
            Assert.That(Agents(world), Is.Empty);

            world.EntityManager.CreateSingleton(new SimulationConfig { Seed = Seed });
            Update(world);
            Assert.That(Agents(world).Count, Is.EqualTo(10));
        }

        [Test]
        public void Update_SupportsSeveralSpawners()
        {
            var world = CreateWorld();
            AddSpawner(world, count: 10, firstId: 1u);
            AddSpawner(world, count: 20, firstId: 11u);

            Update(world);

            Assert.That(Agents(world).Count, Is.EqualTo(30));
        }

        [Test]
        public void Placement_RepeatsForSameSeedAndDiffersForAnother()
        {
            var first = Spawn(50);

            Assert.That(Spawn(50), Is.EquivalentTo(first));
            Assert.That(Spawn(50, seed: Seed + 1u), Is.Not.EquivalentTo(first));
        }

        [Test]
        public void Placement_DoesNotDependOnPopulationSize()
        {
            var small = Spawn(10);
            var large = Spawn(100);

            foreach (var agent in small)
                Assert.That(large[agent.Key], Is.EqualTo(agent.Value));
        }
    }
}
