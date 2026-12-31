using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Draws agents between their last two fixed steps, so motion looks even at
    // any frame rate. Writes only LocalToWorld, which rendering reads; the
    // simulation's LocalTransform is never changed.
    [BurstCompile]
    [UpdateInGroup(typeof(TransformSystemGroup))]
    [UpdateAfter(typeof(LocalToWorldSystem))]
    public partial struct MotionSmoothingSystem : ISystem
    {
        EntityQuery m_NewAgents;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            m_NewAgents = SystemAPI.QueryBuilder()
                .WithAll<AgentMovement, LocalTransform, LocalToWorld>()
                .WithNone<PreviousTransform, Parent, PostTransformMatrix>()
                .Build();
            state.RequireForUpdate<LastFixedStep>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (!m_NewAgents.IsEmpty)
            {
                // New agents start at rest where the simulation put them.
                using var transforms = m_NewAgents.ToComponentDataArray<LocalTransform>(Allocator.Temp);
                state.EntityManager.AddComponentData(m_NewAgents, transforms.Reinterpret<PreviousTransform>());
            }

            new BlendJob
            {
                T = MotionSmoothing.BlendFactor(
                    SystemAPI.Time.ElapsedTime, SystemAPI.GetSingleton<LastFixedStep>())
            }.ScheduleParallel();

            new AttachedPartJob
            {
                Smoothed = SystemAPI.GetComponentLookup<PreviousTransform>(true),
                Drawn = SystemAPI.GetComponentLookup<LocalToWorld>(true)
            }.ScheduleParallel();
        }

        [BurstCompile]
        partial struct BlendJob : IJobEntity
        {
            public float T;

            void Execute(ref LocalToWorld drawn, in LocalTransform latest, in PreviousTransform previous)
            {
                drawn.Value = MotionSmoothing.Blend(previous.Value, latest, T).ToMatrix();
            }
        }

        // Keeps an agent's direct children, such as its eyes, attached to the
        // smoothed body. Deeper descendants are not handled.
        [BurstCompile]
        [WithNone(typeof(PostTransformMatrix))]
        partial struct AttachedPartJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<PreviousTransform> Smoothed;

            // Safe: only agents are read, and only their children are written.
            [ReadOnly, NativeDisableContainerSafetyRestriction]
            public ComponentLookup<LocalToWorld> Drawn;

            void Execute(ref LocalToWorld drawn, in LocalTransform local, in Parent parent)
            {
                if (Smoothed.HasComponent(parent.Value))
                    drawn.Value = math.mul(Drawn[parent.Value].Value, local.ToMatrix());
            }
        }
    }
}
