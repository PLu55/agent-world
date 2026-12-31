using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace AgentWorld
{
    public class ResourceAuthoring : MonoBehaviour
    {
        public ResourceKind Kind = ResourceKind.Food;
        [Min(0f)] public float Amount = 1f;
        [Tooltip("Units per second that grow back, up to the amount above.")]
        [Min(0f)] public float GrowthRate = 0.2f;

        public class ResourceBaker : Baker<ResourceAuthoring>
        {
            public override void Bake(ResourceAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new Resource
                {
                    Kind = authoring.Kind,
                    Amount = math.max(0f, authoring.Amount),
                    Capacity = math.max(0f, authoring.Amount),
                    GrowthRate = math.max(0f, authoring.GrowthRate)
                });
                AddComponent(entity, new ResourceId { Value = AuthoringId.Get(authoring.gameObject) });
            }
        }
    }
}
