using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    public enum PerceptKind : byte
    {
        Agent,
        Food,
        Danger
    }

    // The limits of an agent's senses.
    public struct AgentPerception : IComponentData
    {
        public float Range;
        public float CosHalfFieldOfView;
        public int AttentionPerKind; // only the nearest of each kind are perceived; affect moves it between kinds
        public float PositionNoise;  // standard deviation per unit of distance
    }

    // Something the agent perceives this step.
    [InternalBufferCapacity(0)]
    public struct AgentPercept : IBufferElementData
    {
        public uint Id;              // unique within its kind
        public PerceptKind Kind;
        public float2 Position;      // XZ, with noise
        public float Radius;
        public float Amount;         // of food
        public float Variance;       // of the noise in each direction
    }

    // Something the agent believes is in the world, perceived now or earlier.
    [InternalBufferCapacity(0)]
    public struct AgentWorldBelief : IBufferElementData
    {
        public uint Id;
        public PerceptKind Kind;
        public float2 Position;
        public float Radius;
        public float Amount;         // of food, assumed to grow while out of sight
        public float Share;          // part of this food the agent expects to get, learned by eating
        public float Variance;       // uncertainty of the position in each direction
    }

    public struct SpatialEntry
    {
        public uint Id;
        public PerceptKind Kind;
        public float2 Position;
        public float Radius;
        public float Amount;
    }

    // Singleton: everything on the ground, by grid cell. Rebuilt every step.
    public struct SpatialIndex : IComponentData
    {
        public const float CellSize = 5f;

        public NativeParallelMultiHashMap<int2, SpatialEntry> Cells;

        public static int2 CellOf(float2 position) => (int2)math.floor(position / CellSize);
    }
}
