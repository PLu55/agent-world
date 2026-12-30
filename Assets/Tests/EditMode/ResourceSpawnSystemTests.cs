using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    public class ResourceSpawnSystemTests
    {
        const float Height = 0.25f;
        const float Amount = 3f;
        static readonly float2 Center = new float2(5f, -5f);
        static readonly float2 HalfExtents = new float2(10f, 20f);

        // Spawns resources, updating twice to show that they spawn only once.
        static Dictionary<uint, float3> Spawn(int count, uint seed = 1234u, uint firstId = 1u)
        {
            using var world = new World("ResourceSpawnTestWorld");
            var em = world.EntityManager;
            em.CreateSingleton(new SimulationConfig { Seed = seed });
            var prefab = em.CreateEntity(typeof(Prefab), typeof(ResourceId));
            em.AddComponentData(prefab, new Resource { Kind = ResourceKind.Food, Amount = Amount });
            em.AddComponentData(prefab, LocalTransform.FromPosition(0f, Height, 0f));
            em.AddComponentData(em.CreateEntity(), new ResourceSpawner
            {
                Prefab = prefab, Count = count, FirstId = firstId, Center = Center, HalfExtents = HalfExtents
            });
            var system = world.CreateSystem<ResourceSpawnSystem>();
            system.Update(world.Unmanaged);
            system.Update(world.Unmanaged);

            using var query = em.CreateEntityQuery(typeof(ResourceId), typeof(Resource), typeof(LocalTransform));
            using var ids = query.ToComponentDataArray<ResourceId>(Allocator.Temp);
            using var resources = query.ToComponentDataArray<Resource>(Allocator.Temp);
            using var transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var positions = new Dictionary<uint, float3>();
            for (int i = 0; i < ids.Length; i++)
            {
                Assert.That(resources[i].Amount, Is.EqualTo(Amount));
                positions.Add(ids[i].Value, transforms[i].Position); // throws on a duplicate id
            }
            return positions;
        }

        [Test]
        public void Update_SpawnsCountOnceWithConsecutiveIds()
        {
            var resources = Spawn(100, firstId: 50u);

            Assert.That(resources.Count, Is.EqualTo(100));
            for (uint id = 50u; id < 150u; id++)
                Assert.That(resources.ContainsKey(id), $"missing id {id}");
        }

        [Test]
        public void Update_PlacesResourcesInsideAreaAtPrefabHeight()
        {
            foreach (var position in Spawn(200).Values)
            {
                Assert.That(math.all(math.abs(position.xz - Center) <= HalfExtents), $"{position} is outside");
                Assert.That(position.y, Is.EqualTo(Height));
            }
        }

        [Test]
        public void Placement_DependsOnSeedButNotOnCount()
        {
            var small = Spawn(10);
            var large = Spawn(100);

            foreach (var resource in small)
                Assert.That(large[resource.Key], Is.EqualTo(resource.Value));
            Assert.That(Spawn(10, seed: 4321u), Is.Not.EquivalentTo(small));
        }

        [Test]
        public void Placement_IsIndependentOfAgentsWithTheSameId()
        {
            var spawner = new AgentSpawner { Center = Center, HalfExtents = HalfExtents };
            foreach (var resource in Spawn(50))
            {
                float3 agent = AgentSpawnSystem.Place(spawner, 1234u, resource.Key, Height);
                Assert.That(resource.Value, Is.Not.EqualTo(agent));
            }
        }
    }
}
