using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    public enum AgentActionKind : byte
    {
        None,       // has not decided anything yet
        Rest,
        Eat,
        Explore,
        Flee
    }

    // What the agent is doing. The agent knows this about itself.
    public struct AgentAction : IComponentData
    {
        public AgentActionKind Kind;
        public uint TargetId;       // the food to eat, or the danger to flee from; 0 if none
        public float2 Waypoint;     // XZ, where to walk now
        public float2 Target;       // XZ, where the action leads
        public int StepsToDecision;
        public float Outlook;       // average bodily imbalance the agent expects from this choice
        public float Eaten;         // food swallowed last step, which the agent tastes
    }

    // What the agent remembers of each part of the world, by map cell: when it
    // last saw it and how much food was there. This goes out of date.
    [InternalBufferCapacity(0)]
    public struct AgentPlaceBelief : IBufferElementData
    {
        public float LastSeen;      // simulation time in seconds
        public float Food;          // items it could expect to eat

        public const float CellSize = 10f;
        public const int CellsPerSide = 40; // covers 400 x 400 units around the origin
        public const float OutdatedTime = 120f;
        public const float FoodPerCell = 0.9f; // items expected in a cell the agent knows nothing about
        const float Never = -1e6f;

        // Fills an empty map: nothing has been seen.
        public static void Initialize(DynamicBuffer<AgentPlaceBelief> places)
        {
            places.Clear();
            for (int i = 0; i < CellsPerSide * CellsPerSide; i++)
                places.Add(new AgentPlaceBelief { LastSeen = Never, Food = FoodPerCell });
        }

        public static int2 CellOf(float2 position) => (int2)math.floor(position / CellSize) + CellsPerSide / 2;
        public static float2 CenterOf(int2 cell) => ((float2)(cell - CellsPerSide / 2) + 0.5f) * CellSize;

        // 0 for a place in view now, towards 1 for one not seen for long.
        public float Uncertainty(float time) => 1f - math.exp(math.min(0f, LastSeen - time) / OutdatedTime);

        // Items expected there now. Memory gives way to what the world model expects.
        public float ExpectedFood(float time, float general) => math.lerp(Food, general, Uncertainty(time));
    }
}
