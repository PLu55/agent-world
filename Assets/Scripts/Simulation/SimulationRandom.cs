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
    }
}
