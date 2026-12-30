using Unity.Mathematics;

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
    }
}
