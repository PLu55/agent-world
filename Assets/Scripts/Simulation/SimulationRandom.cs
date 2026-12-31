using Unity.Mathematics;

namespace AgentWorld
{
    public static class SimulationRandom
    {
        // Independent random stream derived from the root seed and a stable
        // stream id, so results do not depend on entity creation order.
        public static Random Create(uint seed, uint streamId)
        {
            uint state = math.hash(new uint2(seed, streamId));
            return new Random(state == 0u ? 1u : state);
        }

        // Four independent standard normal numbers (Box-Muller transform).
        public static float4 NextGaussian4(ref Random rng)
        {
            float4 u = rng.NextFloat4(); // in [0, 1), so 1 - u is never 0
            math.sincos(2f * math.PI * u.zw, out float2 sin, out float2 cos);
            float2 radius = math.sqrt(-2f * math.log(1f - u.xy));
            return new float4(radius * cos, radius * sin);
        }
    }
}
