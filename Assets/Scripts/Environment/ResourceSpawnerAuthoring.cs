using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace AgentWorld
{
    public class ResourceSpawnerAuthoring : MonoBehaviour
    {
        public ResourceAuthoring Prefab;
        [Min(0)] public int Count = 1300;
        [Tooltip("Id of the first resource. Give each spawner a range that does not overlap another's.")]
        [Min(1)] public uint FirstId = 1;
        [Tooltip("Half size of the spawn area on the ground plane (X, Z).")]
        public Vector2 HalfExtents = new Vector2(190f, 190f);

        public class ResourceSpawnerBaker : Baker<ResourceSpawnerAuthoring>
        {
            public override void Bake(ResourceSpawnerAuthoring authoring)
            {
                if (authoring.Prefab == null)
                {
                    Debug.LogWarning("ResourceSpawnerAuthoring has no prefab and will not spawn resources.", authoring);
                    return;
                }

                var entity = GetEntity(TransformUsageFlags.None);
                float3 center = GetComponent<Transform>().position;
                AddComponent(entity, new ResourceSpawner
                {
                    Prefab = GetEntity(authoring.Prefab, TransformUsageFlags.Dynamic),
                    Count = math.max(0, authoring.Count),
                    FirstId = authoring.FirstId,
                    Center = center.xz,
                    HalfExtents = math.abs(authoring.HalfExtents)
                });
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(transform.position,
                new Vector3(2f * HalfExtents.x, 0f, 2f * HalfExtents.y));
        }
    }
}
