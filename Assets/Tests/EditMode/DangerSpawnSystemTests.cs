using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    public class DangerSpawnSystemTests
    {
        [Test]
        public void Update_SpawnsDangersOnceInsideTheAreaWithUniqueIds()
        {
            var center = new float2(5f, -5f);
            var halfExtents = new float2(4f, 20f);
            using var world = new World("DangerSpawnTestWorld");
            var em = world.EntityManager;
            em.CreateSingleton(new SimulationConfig { Seed = 3u });
            var prefab = em.CreateEntity(typeof(Prefab), typeof(DangerId), typeof(Danger));
            em.AddComponentData(prefab, LocalTransform.FromPosition(0f, 0.05f, 0f));
            em.AddComponentData(em.CreateEntity(), new DangerSpawner
            {
                Prefab = prefab, Count = 40, FirstId = 10u, Center = center, HalfExtents = halfExtents
            });
            var system = world.CreateSystem<DangerSpawnSystem>();
            system.Update(world.Unmanaged);
            system.Update(world.Unmanaged);

            using var query = em.CreateEntityQuery(typeof(DangerId), typeof(LocalTransform));
            using var ids = query.ToComponentDataArray<DangerId>(Allocator.Temp);
            using var transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            var values = new System.Collections.Generic.HashSet<uint>();
            for (int i = 0; i < ids.Length; i++)
            {
                Assert.That(values.Add(ids[i].Value));
                Assert.That(ids[i].Value, Is.InRange(10u, 49u));
                Assert.That(math.all(math.abs(transforms[i].Position.xz - center) <= halfExtents));
            }
            Assert.That(values.Count, Is.EqualTo(40));
        }
    }
}
