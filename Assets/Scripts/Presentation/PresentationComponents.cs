using Unity.Entities;
using Unity.Transforms;

namespace AgentWorld
{
    // An agent's transform before the latest fixed step. Added at runtime by
    // the presentation layer; the simulation does not know about it.
    public struct PreviousTransform : IComponentData
    {
        public LocalTransform Value;
    }

    // Singleton: simulated time reached by the latest fixed step.
    public struct LastFixedStep : IComponentData
    {
        public double ElapsedTime;
        public float DeltaTime;
    }
}
