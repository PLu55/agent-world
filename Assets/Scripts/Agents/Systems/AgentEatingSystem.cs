using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Moves food from resources into the agents that eat them. Agents that eat
    // from the same item share it equally, so their order never matters. An
    // agent that is full stops swallowing.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentMovementSystem))]
    public partial struct AgentEatingSystem : ISystem
    {
        public const float EatRate = 0.2f;       // units per second; one unit removes all hunger
        public const float Reach = 1f;           // from an agent's centre
        public const float StorePerUnit = 0.5f;  // stored energy gained per unit of food
        public const float MaxStore = 1f;

        struct Meal
        {
            public float2 Position;
            public float Amount;
            public int Eaters;
        }

        // Food by id. Kept between steps: temporary memory would pile up until the
        // end of the frame, and a long run takes many steps in one frame.
        NativeHashMap<uint, Meal> m_Meals;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            m_Meals = new NativeHashMap<uint, Meal>(256, Allocator.Persistent);
        }

        [BurstCompile]
        public void OnDestroy(ref SystemState state)
        {
            m_Meals.Dispose();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float mouthful = EatRate * SystemAPI.Time.DeltaTime;
            var meals = m_Meals;
            meals.Clear();
            foreach (var (id, resource, transform) in
                SystemAPI.Query<RefRO<ResourceId>, RefRO<Resource>, RefRO<LocalTransform>>())
            {
                if (resource.ValueRO.Kind == ResourceKind.Food)
                {
                    meals[id.ValueRO.Value] = new Meal
                    {
                        Position = transform.ValueRO.Position.xz, Amount = resource.ValueRO.Amount
                    };
                }
            }

            foreach (var (action, body, transform) in
                SystemAPI.Query<RefRO<AgentAction>, RefRO<AgentBody>, RefRO<LocalTransform>>())
            {
                if (CanEat(action.ValueRO, body.ValueRO, transform.ValueRO, mouthful, meals, out var meal))
                {
                    meal.Eaters++;
                    meals[action.ValueRO.TargetId] = meal;
                }
            }

            foreach (var (action, body, transform) in
                SystemAPI.Query<RefRW<AgentAction>, RefRW<AgentBody>, RefRO<LocalTransform>>())
            {
                float eaten = CanEat(action.ValueRO, body.ValueRO, transform.ValueRO, mouthful, meals, out var meal)
                    ? Share(meal.Amount, meal.Eaters, mouthful) : 0f;
                action.ValueRW.Eaten = eaten;
                if (eaten > 0f)
                {
                    body.ValueRW.Hunger = math.max(0f, body.ValueRO.Hunger - eaten);
                    body.ValueRW.EnergyStore = math.max(body.ValueRO.EnergyStore,
                        math.min(MaxStore, body.ValueRO.EnergyStore + StorePerUnit * eaten));
                }
            }

            foreach (var (id, resource) in SystemAPI.Query<RefRO<ResourceId>, RefRW<Resource>>())
            {
                if (meals.TryGetValue(id.ValueRO.Value, out var meal) && meal.Eaters > 0
                    && resource.ValueRO.Kind == ResourceKind.Food)
                {
                    resource.ValueRW.Amount = math.max(0f,
                        meal.Amount - meal.Eaters * Share(meal.Amount, meal.Eaters, mouthful));
                }
            }
        }

        static bool CanEat(in AgentAction action, in AgentBody body, in LocalTransform transform,
            float mouthful, in NativeHashMap<uint, Meal> meals, out Meal meal)
        {
            meal = default;
            return action.Kind == AgentActionKind.Eat
                && body.Hunger >= mouthful
                && meals.TryGetValue(action.TargetId, out meal)
                && math.distancesq(meal.Position, transform.Position.xz) <= Reach * Reach;
        }

        // What each of several agents gets from one item.
        public static float Share(float amount, int eaters, float mouthful) => math.min(mouthful, amount / eaters);
    }
}
