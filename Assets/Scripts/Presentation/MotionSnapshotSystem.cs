using Unity.Burst;
using Unity.Entities;
using Unity.Transforms;

namespace AgentWorld
{
    // Remembers where agents were before each fixed step changes them.
    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(EnvironmentSystemGroup))]
    public partial struct MotionSnapshotSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.EntityManager.CreateSingleton<LastFixedStep>();
            state.RequireForUpdate<PreviousTransform>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.SetSingleton(new LastFixedStep
            {
                ElapsedTime = SystemAPI.Time.ElapsedTime,
                DeltaTime = SystemAPI.Time.DeltaTime
            });
            new SnapshotJob().ScheduleParallel();
        }

        [BurstCompile]
        partial struct SnapshotJob : IJobEntity
        {
            void Execute(ref PreviousTransform previous, in LocalTransform transform)
            {
                previous.Value = transform;
            }
        }
    }
}
