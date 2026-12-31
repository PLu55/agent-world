using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // Releases stored energy when the energy signal is below its set point.
    // Works inside the body on the raw signal, without the agent's beliefs.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentInteroceptionSystem))]
    public partial struct AgentReflexSystem : ISystem
    {
        public const float ReleaseGain = 0.2f; // energy per second, per unit of shortfall

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var (body, signals, expected) in
                SystemAPI.Query<RefRW<AgentBody>, RefRO<AgentBodySignals>, RefRO<AgentBodyExpectation>>())
            {
                body.ValueRW = Step(body.ValueRO, signals.ValueRO.Value.y, expected.ValueRO.Value.y, dt);
            }
        }

        public static AgentBody Step(AgentBody body, float energySignal, float setPoint, float dt)
        {
            float shortfall = math.max(0f, setPoint - energySignal);
            float release = math.min(ReleaseGain * shortfall * dt, math.min(body.EnergyStore, 1f - body.Energy));
            body.Energy += release;
            body.EnergyStore -= release;
            return body;
        }
    }
}
