using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace AgentWorld
{
    public class AgentAuthoring : MonoBehaviour
    {
        [Min(0f)] public float Speed = 1f;
        [Range(0f, 1f)] public float Hunger = 0f;
        [Range(0f, 1f)] public float Energy = 1f;
        [Range(-1f, 1f)] public float Valence = 0f;
        [Range(0f, 1f)] public float Arousal = 0.25f;

        public class AgentBaker : Baker<AgentAuthoring>
        {
            public override void Bake(AgentAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);

                AddComponent(entity, new AgentMovement
                {
                    Speed = math.max(0f, authoring.Speed),
                    Direction = 1f
                });
                AddComponent(entity, new AgentVitals
                {
                    Hunger = math.saturate(authoring.Hunger),
                    Energy = math.saturate(authoring.Energy)
                });
                AddComponent(entity, new AgentEmotion
                {
                    Valence = math.clamp(authoring.Valence, -1f, 1f),
                    Arousal = math.saturate(authoring.Arousal)
                });
                AddComponent(entity, new AgentId { Value = StableId(authoring) });
                AddComponent(entity, new AgentRandom()); // seeded at runtime
            }

            // Derived from the object's file identity, so it survives rebakes
            // and is independent of hierarchy order.
            static uint StableId(AgentAuthoring authoring)
            {
#if UNITY_EDITOR
                var gid = UnityEditor.GlobalObjectId.GetGlobalObjectIdSlow(authoring.gameObject);
                return math.hash(new uint4(
                    (uint)gid.targetObjectId, (uint)(gid.targetObjectId >> 32),
                    (uint)gid.targetPrefabId, (uint)(gid.targetPrefabId >> 32)));
#else
                return 0u;
#endif
            }
        }
    }
}
