using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace AgentWorld
{
    public class AgentSpawnerAuthoring : MonoBehaviour
    {
        public AgentAuthoring Prefab;
        [Min(0)] public int Count = 1000;
        [Tooltip("Id of the first agent. Give each spawner a range that does not overlap another's.")]
        [Min(1)] public uint FirstId = 1;
        [Tooltip("Half size of the spawn area on the ground plane (X, Z). Keep it inside the movement bounds.")]
        public Vector2 HalfExtents = new Vector2(AgentMovementSystem.MaxX, 90f);

        public class AgentSpawnerBaker : Baker<AgentSpawnerAuthoring>
        {
            public override void Bake(AgentSpawnerAuthoring authoring)
            {
                if (authoring.Prefab == null)
                {
                    Debug.LogWarning("AgentSpawnerAuthoring has no prefab and will not spawn agents.", authoring);
                    return;
                }

                var entity = GetEntity(TransformUsageFlags.None);
                float3 center = GetComponent<Transform>().position;
                AddComponent(entity, new AgentSpawner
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
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(transform.position,
                new Vector3(2f * HalfExtents.x, 0f, 2f * HalfExtents.y));
        }
    }
}
