using Unity.Burst;
using Unity.Entities;

namespace AgentWorld
{
    // Gives every agent the models chosen for the scene. Runs each step, so
    // newly spawned agents get them and a change takes effect at once.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup), OrderFirst = true)]
    [UpdateAfter(typeof(AgentSpawnSystem))]
    public partial struct AgentFeaturesSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<AgentFeatures>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var models = SystemAPI.GetSingleton<AgentFeatures>().Models;
            foreach (var agent in SystemAPI.Query<RefRW<AgentModels>>())
                agent.ValueRW = models;
        }
    }
}
