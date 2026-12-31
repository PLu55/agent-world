using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace AgentWorld
{
    public class DangerAuthoring : MonoBehaviour
    {
        [Min(0f)] public float Radius = 1.5f;
        [Tooltip("Integrity an agent loses per second while inside.")]
        [Min(0f)] public float HarmRate = 0.1f;

        public class DangerBaker : Baker<DangerAuthoring>
        {
            public override void Bake(DangerAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new Danger
                {
                    Radius = math.max(0f, authoring.Radius),
                    HarmRate = math.max(0f, authoring.HarmRate)
                });
                AddComponent(entity, new DangerId { Value = AuthoringId.Get(authoring.gameObject) });
            }
        }
    }
}
