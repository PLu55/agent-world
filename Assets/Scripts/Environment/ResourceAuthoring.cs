using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace AgentWorld
{
    public class ResourceAuthoring : MonoBehaviour
    {
        public ResourceKind Kind = ResourceKind.Food;
        [Min(0f)] public float Amount = 1f;

        public class ResourceBaker : Baker<ResourceAuthoring>
        {
            public override void Bake(ResourceAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new Resource
                {
                    Kind = authoring.Kind,
                    Amount = math.max(0f, authoring.Amount)
                });
                AddComponent(entity, new ResourceId { Value = AuthoringId.Get(authoring.gameObject) });
            }
        }
    }
}
