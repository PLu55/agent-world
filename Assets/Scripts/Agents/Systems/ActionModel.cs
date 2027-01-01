using Unity.Collections;
using Unity.Mathematics;

namespace AgentWorld
{
    // One thing the agent could do, as it imagines it.
    public struct ActionOption
    {
        public AgentActionKind Kind;
        public uint TargetId;
        public float2 Waypoint;    // equals Target unless the way leads around a danger
        public float2 Target;
        public float Wait;         // seconds of rest before setting out
        public float Food;         // units expected at the target on arrival or later
        public float FoodGrowth;   // units per second
        public float SearchTime;   // seconds from arrival until eating can start
        public float Information;  // expected gain in knowledge of the world
        public float Relief;       // what memories of events there lead it to expect
    }

    // What the agent believes when it looks ahead.
    public struct ActionContext
    {
        public float2 Position;
        public float Speed;
        public float3 Body;                // believed hunger, energy and integrity
        public float3 SetPoint, Weight;
        public float UnknownInjury;        // probability of being hurt here by something unseen
        public NativeArray<AgentWorldBelief> World;
        public AgentModulation Modulation;
        public BodyModel BodyModel;
        public float4 Habits;              // learned value of each kind of action
    }

    // Predicts what an action does to the body and scores it by its expected
    // free energy: expected bodily imbalance minus expected information gain
    // and the relief that memories promise.
    // Lower is better. Uses the agent's beliefs only.
    public static class ActionModel
    {
        public const int Horizon = 40;               // seconds, in steps of one
        public const float TailWeight = 10f;         // seconds the final state is assumed to last
        public const float InformationValue = 0.004f; // imbalance worth accepting per map cell learned, in a neutral mood
        public const float EventValue = 0.3f;        // weight of remembered relief
        public const float UnseenDangerRadius = 1.5f;
        const float DangerMargin = 0.3f;

        public static float ExpectedFreeEnergy(in ActionOption option, in ActionContext context)
        {
            float gain = context.Modulation.InformationValue * option.Information + EventValue * option.Relief;
            return ExpectedImbalance(option, context) - gain * (1f - option.Wait / Horizon);
        }

        // Average bodily imbalance over the time ahead.
        public static float ExpectedImbalance(in ActionOption option, in ActionContext context)
        {
            float firstLeg = math.distance(context.Position, option.Waypoint);
            float path = firstLeg + math.distance(option.Waypoint, option.Target);
            float arrival = option.Wait
                + (path <= 0f ? 0f : context.Speed > 0f ? path / context.Speed : float.MaxValue);

            float3 body = context.Body;
            float food = option.Food;
            float sum = 0f, imbalance = 0f;
            var forecast = context.BodyModel.Forecast(body.x);
            for (int second = 0; second < Horizon; second++)
            {
                float walking = math.saturate(math.min(arrival, second + 1f) - math.max(option.Wait, second));
                float eating = math.saturate(second + 1f - arrival - option.SearchTime);

                body.x += forecast.Idle.x + walking * forecast.Walking.x;
                float eaten = math.min(math.min(AgentEatingSystem.EatRate * eating, food), math.max(0f, body.x));
                body.x -= eaten;
                food += option.FoodGrowth - eaten;

                // After walking and eating, it expects to rest.
                float resting = 1f - walking - math.min(1f - walking, eaten / AgentEatingSystem.EatRate);
                body.x += resting * forecast.Resting.x;
                body.y += forecast.Rates(new float2(walking, resting)).y;

                float walked = math.clamp((second + 0.5f - option.Wait) * context.Speed, 0f, path);
                float2 position = walked < firstLeg
                    ? math.lerp(context.Position, option.Waypoint, walked / firstLeg)
                    : path > firstLeg
                        ? math.lerp(option.Waypoint, option.Target, (walked - firstLeg) / (path - firstLeg))
                        : option.Target;
                body.z += AgentMetabolismSystem.HealRate
                    - InjuryInference.ExpectedHarmRate * HarmProbability(position, context);

                // Hunger may grow past the body's limit here. Otherwise a starving
                // agent would lose nothing by putting off its meal.
                body = new float3(math.max(0f, body.x), math.saturate(body.yz));
                imbalance = AgentAffectSystem.Imbalance(body, context.SetPoint, context.Weight);
                sum += imbalance;
            }
            return (sum + TailWeight * imbalance) / (Horizon + TailWeight);
        }

        // How likely the agent is to be hurt at a position.
        public static float HarmProbability(float2 position, in ActionContext context)
        {
            float safe = 1f - context.UnknownInjury
                * math.step(math.distance(position, context.Position), UnseenDangerRadius);
            for (int i = 0; i < context.World.Length; i++)
            {
                var belief = context.World[i];
                if (belief.Kind != PerceptKind.Danger)
                    continue;
                float margin = Margin(belief);
                float inside = belief.Radius + margin - math.distance(position, belief.Position);
                safe *= 1f - math.saturate(inside / margin);
            }
            return 1f - safe;
        }

        // Width of the zone around a danger where the agent is unsure if it is safe.
        public static float Margin(in AgentWorldBelief danger) => DangerMargin + 2f * math.sqrt(danger.Variance);

        // The first believed danger that a straight walk would touch, -1 if none.
        public static int FindObstacle(float2 from, float2 to, NativeArray<AgentWorldBelief> world)
        {
            float2 way = to - from;
            float length = math.length(way);
            if (length <= 0f)
                return -1;
            float2 direction = way / length;
            int first = -1;
            float firstDistance = float.MaxValue;
            for (int i = 0; i < world.Length; i++)
            {
                var belief = world[i];
                if (belief.Kind != PerceptKind.Danger)
                    continue;
                float2 offset = belief.Position - from;
                float along = math.clamp(math.dot(offset, direction), 0f, length);
                if (math.distance(offset, along * direction) < belief.Radius + Margin(belief) && along < firstDistance)
                {
                    first = i;
                    firstDistance = along;
                }
            }
            return first;
        }

        // A point beside a danger, on the left (side 1) or right (side -1) of the way past it.
        public static float2 Beside(in AgentWorldBelief danger, float2 from, float2 to, float side)
        {
            float2 direction = math.normalizesafe(to - from);
            return danger.Position + side * 1.3f * (danger.Radius + Margin(danger)) * new float2(-direction.y, direction.x);
        }
    }
}
