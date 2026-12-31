using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    public static class GroundPlacement
    {
        // Random XZ position inside an area. Depends only on the seed, the id
        // and the salt, so the number of placed objects does not matter. Each
        // kind of object uses its own salt to get independent positions.
        public static float2 Place(float2 center, float2 halfExtents, uint seed, uint id, uint salt)
        {
            var rng = SimulationRandom.Create(seed, math.hash(new uint2(id, salt)));
            return center + rng.NextFloat2(-halfExtents, halfExtents);
        }

        // Creates count copies of a prefab, each placed from its own id
        // (firstId, firstId + 1, ...). The caller stores the ids.
        public static NativeArray<Entity> Spawn(EntityManager em, Entity prefab, int count, uint firstId,
            float2 center, float2 halfExtents, uint seed, uint salt)
        {
            var entities = em.Instantiate(prefab, count, Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                float2 xz = Place(center, halfExtents, seed, firstId + (uint)i, salt);
                var transform = em.GetComponentData<LocalTransform>(entities[i]);
                transform.Position = new float3(xz.x, transform.Position.y, xz.y);
                em.SetComponentData(entities[i], transform);
            }
            return entities;
        }
    }
}
