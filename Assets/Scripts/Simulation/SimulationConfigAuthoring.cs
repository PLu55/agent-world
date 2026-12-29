using Unity.Entities;
using UnityEngine;

namespace AgentWorld
{
    public class SimulationConfigAuthoring : MonoBehaviour
    {
        public uint Seed = 1;

        public class SimulationConfigBaker : Baker<SimulationConfigAuthoring>
        {
            public override void Bake(SimulationConfigAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new SimulationConfig { Seed = authoring.Seed });
            }
        }
    }
}
