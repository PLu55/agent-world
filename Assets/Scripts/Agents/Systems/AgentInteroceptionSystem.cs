using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Turns the hidden body state into noisy signals, one per variable and
    // step. The noise comes from the agent's own random stream.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentMetabolismSystem))]
    public partial struct AgentInteroceptionSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>(); // random streams are unseeded before
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (signals, rng, body) in
                SystemAPI.Query<RefRW<AgentBodySignals>, RefRW<AgentRandom>, RefRO<AgentBody>>())
            {
                signals.ValueRW.Value = Sense(body.ValueRO, signals.ValueRO.NoiseSd, ref rng.ValueRW.Value);
            }
        }

        public static float2 Sense(in AgentBody body, float2 noiseSd, ref Random rng)
        {
            return new float2(body.Hunger, body.Energy) + noiseSd * NextGaussian2(ref rng);
        }

        // Two independent standard normal numbers (Box-Muller transform).
        static float2 NextGaussian2(ref Random rng)
        {
            float2 u = rng.NextFloat2(); // in [0, 1), so 1 - u.x is never 0
            math.sincos(2f * math.PI * u.y, out float sin, out float cos);
            return math.sqrt(-2f * math.log(1f - u.x)) * new float2(cos, sin);
        }
    }
}
