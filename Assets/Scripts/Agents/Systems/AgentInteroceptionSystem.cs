using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Turns the hidden body state into noisy signals, one per variable and
    // step. The noise comes from the agent's own random stream.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentHarmSystem))]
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

        public static float3 Sense(in AgentBody body, float3 noiseSd, ref Random rng)
        {
            float4 noise = SimulationRandom.NextGaussian4(ref rng); // one spare
            return new float3(body.Hunger, body.Energy, body.Integrity) + noiseSd * noise.xyz;
        }
    }
}
