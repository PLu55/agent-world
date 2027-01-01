using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    // What the agent expects its body to do, per second: x hunger, y energy.
    public struct BodyForecast
    {
        public float2 Idle;
        public float2 Walking, Resting; // added to Idle while doing so

        public static BodyForecast Typical => new BodyForecast
        {
            Idle = new float2(AgentMetabolismSystem.HungerRate, -AgentMetabolismSystem.EnergyDecay),
            Walking = new float2(0f, -AgentMetabolismSystem.WalkingCost),
            Resting = new float2(0f, AgentMetabolismSystem.RestRecovery)
        };

        // activity: part of the time spent walking (x) and resting (y)
        public float2 Rates(float2 activity) => activity.y * Resting + Idle + activity.x * Walking;
    }

    // The agent's model of its body. The rest of the mind asks this and never
    // needs to know which kind of model answers.
    public struct BodyModel
    {
        public static readonly TinyNetwork Network = new TinyNetwork(0, 4, 6, 2);
        const float Scale = 0.05f; // rate per second that the network gives as 1

        public ModelKind Kind;
        [ReadOnly] public NativeArray<float> Weights;

        // shortfall: how far energy is below its set point. Reflexes answer to it,
        // so the learned model can tell their effect from that of the activity.
        public float2 Rates(float2 activity, float hunger, float shortfall)
        {
            return Kind == ModelKind.Learned
                ? Scale * Network.Predict(Weights, Input(activity, hunger, shortfall)).xy
                : BodyForecast.Typical.Rates(activity);
        }

        // The rates of every activity, for planning. Leaves out the reflexes: they
        // only lend energy from a store that the agent can't sense.
        public BodyForecast Forecast(float hunger)
        {
            if (Kind == ModelKind.Fixed)
                return BodyForecast.Typical;
            float2 idle = Rates(0f, hunger, 0f);
            return new BodyForecast
            {
                Idle = idle,
                Walking = Rates(new float2(1f, 0f), hunger, 0f) - idle,
                Resting = Rates(new float2(0f, 1f), hunger, 0f) - idle
            };
        }

        public static float Shortfall(in AgentBodyBelief belief, in AgentBodyExpectation expected) =>
            math.max(0f, expected.Value.y - belief.Mean.y);

        // error: how much the signals of hunger and energy exceeded the prediction
        public static void Learn(NativeArray<float> weights, float2 activity, float hunger, float shortfall,
            float2 error, float rate)
        {
            Network.Learn(weights, Input(activity, hunger, shortfall), new float4(error, 0f, 0f), rate);
        }

        static FixedList64Bytes<float> Input(float2 activity, float hunger, float shortfall)
        {
            return new FixedList64Bytes<float> { activity.x, activity.y, hunger, 4f * shortfall };
        }
    }

    // The agent's model of the world: how many food items to expect in a map cell.
    public struct WorldModel
    {
        public static readonly TinyNetwork Network = new TinyNetwork(BodyModel.Network.End, 6, 8, 1);

        public ModelKind Kind;
        [ReadOnly] public NativeArray<float> Weights;

        public float FoodIn(int2 cell)
        {
            return Kind == ModelKind.Learned
                ? math.max(0f, Network.Predict(Weights, Input(cell)).x)
                : AgentPlaceBelief.FoodPerCell;
        }

        public static void Learn(NativeArray<float> weights, int2 cell, float food, float rate)
        {
            var input = Input(cell);
            Network.Learn(weights, input, new float4(food - Network.Predict(weights, input).x, 0f, 0f, 0f), rate);
        }

        static FixedList64Bytes<float> Input(int2 cell)
        {
            float2 place = AgentPlaceBelief.CenterOf(cell) / (0.5f * AgentPlaceBelief.CellsPerSide * AgentPlaceBelief.CellSize);
            math.sincos(math.PI * place, out float2 sin, out float2 cos);
            return new FixedList64Bytes<float> { place.x, place.y, sin.x, sin.y, cos.x, cos.y };
        }
    }

    // How well each kind of action has served the agent in situations like
    // this one. Order of the values: rest, eat, explore, flee.
    public struct HabitModel
    {
        public static readonly TinyNetwork Network = new TinyNetwork(WorldModel.Network.End, 4, 6, 4);

        public ModelKind Kind;
        [ReadOnly] public NativeArray<float> Weights;

        public float4 Values(float4 situation)
        {
            return Kind == ModelKind.Learned ? Network.Predict(Weights, Input(situation)) : 0f;
        }

        public static void Learn(NativeArray<float> weights, float4 situation, AgentActionKind kind, float error, float rate)
        {
            float4 errors = 0f;
            errors[IndexOf(kind)] = error;
            Network.Learn(weights, Input(situation), errors, rate);
        }

        public static int IndexOf(AgentActionKind kind) => (int)kind - 1;

        // The believed body, and how close the nearest known food is.
        public static float4 Situation(float3 body, float2 position, in DynamicBuffer<AgentWorldBelief> world)
        {
            float closeness = 0f;
            for (int i = 0; i < world.Length; i++)
            {
                if (world[i].Kind == PerceptKind.Food)
                    closeness = math.max(closeness, math.exp(-math.distance(world[i].Position, position) / 10f));
            }
            return new float4(body, closeness);
        }

        static FixedList64Bytes<float> Input(float4 situation)
        {
            return new FixedList64Bytes<float> { situation.x, situation.y, situation.z, situation.w };
        }
    }

    public static class AgentNetworks
    {
        const uint BirthSeed = 1u;

        // Gives a newborn agent its weights. It knows nothing about its body, and
        // expects as much food everywhere as the fixed model does.
        public static void Initialize(DynamicBuffer<AgentWeight> buffer)
        {
            buffer.ResizeUninitialized(HabitModel.Network.End);
            var weights = buffer.AsNativeArray().Reinterpret<float>();
            var rng = new Random(BirthSeed);
            BodyModel.Network.Initialize(weights, ref rng, 0f);
            WorldModel.Network.Initialize(weights, ref rng, AgentPlaceBelief.FoodPerCell);
            HabitModel.Network.Initialize(weights, ref rng, 0f);
        }
    }
}
