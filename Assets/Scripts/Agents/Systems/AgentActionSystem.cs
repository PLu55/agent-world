using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Chooses what each agent does. A few times per second an agent imagines
    // its options, scores each by its expected free energy, and picks one at
    // random with better ones far more likely. In between it follows its choice.
    // Must not read the body itself, its signals or anything else in the world.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentBodyBeliefSystem))]
    [UpdateBefore(typeof(AgentMovementSystem))]
    public partial struct AgentActionSystem : ISystem
    {
        public const int DecisionInterval = 15;     // steps
        public const float ChoicePrecision = 1000f; // how strongly better options are preferred, in a neutral mood
        public const float HabitStrength = 2f;      // log prior in favour of a habit with a value of 1
        public const float Persistence = 3f;        // log prior in favour of going on with the current action

        public const int Headings = 8;
        public const float ExploreDistance = 10f;
        const float ShortRest = 5f;                 // seconds
        const float SearchTime = 5f;                // seconds to reach food found there
        const float FleeDistance = 1f;              // beyond the edge of a danger
        const float ArrivalDistance = 0.3f;

        // The set point for energy rises by the extra energy that walking is
        // expected to take during this time.
        public const float DemandHorizon = 10f;     // seconds
        const float SetPointTime = 2f;              // seconds the shift takes

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new ActionJob
            {
                DeltaTime = SystemAPI.Time.DeltaTime, Time = (float)SystemAPI.Time.ElapsedTime
            }.ScheduleParallel();
        }

        [BurstCompile]
        partial struct ActionJob : IJobEntity
        {
            public float DeltaTime, Time;

            void Execute(ref AgentAction action, ref AgentMovement movement, ref AgentBodyExpectation expected,
                ref AgentRandom rng, in AgentBodyBelief body, in AgentInjuryBelief injury, in AgentPerception senses,
                in DynamicBuffer<AgentWorldBelief> world, in DynamicBuffer<AgentPlaceBelief> places,
                in DynamicBuffer<AgentEvent> events, in DynamicBuffer<AgentWeight> buffer, in AgentModels models,
                in AgentModulation modulation, in AgentId id, in LocalTransform transform)
            {
                float2 position = transform.Position.xz;
                var weights = buffer.AsNativeArray().Reinterpret<float>();
                var bodyModel = new BodyModel { Kind = models.Body, Weights = weights };
                float draw = rng.Value.NextFloat(); // every step, so that all streams advance equally
                if (action.Kind == AgentActionKind.None && action.StepsToDecision == 0)
                    action.StepsToDecision = 1 + (int)(id.Value % DecisionInterval); // spreads out the work
                if (--action.StepsToDecision <= 0)
                {
                    var context = new ActionContext
                    {
                        Position = position,
                        Speed = movement.Speed,
                        Body = body.Mean,
                        SetPoint = expected.Baseline,
                        Weight = expected.Weight,
                        UnknownInjury = injury.Source == 0u && injury.Probability > 0.5f ? injury.Probability : 0f,
                        World = world.AsNativeArray(),
                        Modulation = modulation,
                        BodyModel = bodyModel,
                        Habits = models.Habits == ModelKind.Learned
                            ? new HabitModel { Kind = models.Habits, Weights = weights }.Values(
                                HabitModel.Situation(body.Mean, position, world))
                            : 0f
                    };
                    var options = new NativeList<ActionOption>(64, Allocator.Temp);
                    ListOptions(ref options, action, context, places, new WorldModel { Kind = models.World, Weights = weights }, events, senses.Range, id.Value,
                        math.normalizesafe(transform.Forward().xz), Time);
                    var chosen = options[Choose(ref options, action, context, draw)];
                    Follow(ref action, chosen);
                    action.Outlook = ActionModel.ExpectedImbalance(chosen, context);
                    action.StepsToDecision = DecisionInterval;
                }

                float2 way = action.Waypoint - position;
                bool walk = action.Kind > AgentActionKind.Rest && math.lengthsq(way) > ArrivalDistance * ArrivalDistance;
                movement.Direction = walk ? math.normalize(way) : 0f;

                float demand = walk && movement.Speed > 0f
                    ? math.max(0f, -bodyModel.Forecast(body.Mean.x).Walking.y) * DemandHorizon : 0f;
                float setPoint = math.min(1f, expected.Baseline.y + demand);
                expected.Value.y = math.lerp(setPoint, expected.Value.y, math.exp(-DeltaTime / SetPointTime));
            }
        }

        static void Follow(ref AgentAction action, in ActionOption option)
        {
            action.Kind = option.Kind;
            action.TargetId = option.TargetId;
            action.Waypoint = option.Waypoint;
            action.Target = option.Target;
        }

        public static void ListOptions(ref NativeList<ActionOption> options, in AgentAction current,
            in ActionContext context, in DynamicBuffer<AgentPlaceBelief> places, in WorldModel model,
            in DynamicBuffer<AgentEvent> events, float range, uint id, float2 forward, float time)
        {
            float2 position = context.Position;
            options.Add(new ActionOption { Kind = AgentActionKind.Rest, Waypoint = position, Target = position });

            for (int i = 0; i < context.World.Length; i++)
            {
                var belief = context.World[i];
                if (belief.Kind == PerceptKind.Food)
                    AddMeal(ref options, belief, context);
                else if (belief.Kind == PerceptKind.Danger)
                {
                    float2 away = position - belief.Position;
                    float edge = belief.Radius + ActionModel.Margin(belief);
                    if (math.length(away) >= edge)
                        continue;
                    float2 target = belief.Position + (edge + FleeDistance) * math.normalizesafe(away, -forward);
                    AddWalk(ref options, AgentActionKind.Flee, belief.Id, target, places, model, events, range, time);
                }
            }
            if (context.UnknownInjury > 0f)
            {
                AddWalk(ref options, AgentActionKind.Flee, 0u,
                    position + (ActionModel.UnseenDangerRadius + FleeDistance) * forward, places, model, events, range, time);
            }

            // Go on to the place it was exploring, or set out in a new direction.
            if (current.Kind == AgentActionKind.Explore
                && math.distance(position, current.Target) > ArrivalDistance)
                AddWalk(ref options, AgentActionKind.Explore, 0u, current.Target, places, model, events, range, time);
            float turn = 2f * math.PI * SimulationRandom.Create(id, 0u).NextFloat(); // differs between agents
            for (int i = 0; i < Headings; i++)
            {
                math.sincos(turn + i * (2f * math.PI / Headings), out float sin, out float cos);
                AddWalk(ref options, AgentActionKind.Explore, 0u,
                    position + ExploreDistance * new float2(sin, cos), places, model, events, range, time);
            }
        }

        // Straight to the food, or past either side of a danger in the way.
        static void AddMeal(ref NativeList<ActionOption> options, in AgentWorldBelief food, in ActionContext context)
        {
            var option = new ActionOption
            {
                Kind = AgentActionKind.Eat, TargetId = food.Id, Waypoint = food.Position, Target = food.Position,
                Food = food.Share * food.Amount, FoodGrowth = food.Share * AgentWorldBeliefSystem.ExpectedGrowth
            };
            options.Add(option);

            int obstacle = ActionModel.FindObstacle(context.Position, food.Position, context.World);
            if (obstacle < 0)
                return;
            for (int side = -1; side <= 1; side += 2)
            {
                option.Waypoint = ActionModel.Beside(context.World[obstacle], context.Position, food.Position, side);
                options.Add(option);
            }
        }

        // Walking somewhere other than to known food. The less the agent knows
        // about the place, the more it learns. Memories say what to expect there.
        static void AddWalk(ref NativeList<ActionOption> options, AgentActionKind kind, uint targetId, float2 target,
            in DynamicBuffer<AgentPlaceBelief> places, in WorldModel model, in DynamicBuffer<AgentEvent> events,
            float range, float time)
        {
            target = math.clamp(target, -AgentMovementSystem.WorldHalfSize, AgentMovementSystem.WorldHalfSize);
            Survey(places, model, target, range, time, out float unknown, out float items);
            float finding = 1f - math.exp(-items); // probability
            options.Add(new ActionOption
            {
                Kind = kind, TargetId = targetId, Waypoint = target, Target = target,
                Food = finding * AgentWorldBeliefSystem.ExpectedCapacity,
                FoodGrowth = finding * AgentWorldBeliefSystem.ExpectedGrowth,
                SearchTime = SearchTime, Information = unknown,
                Relief = AgentMemorySystem.Recall(events, target, time)
            });
        }

        // Looks at the map cells around a point: how many there are, each counted by
        // how little is known about it, and how many food items to expect there.
        public static void Survey(in DynamicBuffer<AgentPlaceBelief> places, in WorldModel model, float2 center,
            float range, float time, out float unknown, out float food)
        {
            int2 min = math.max(0, AgentPlaceBelief.CellOf(center - range));
            int2 max = math.min(AgentPlaceBelief.CellsPerSide - 1, AgentPlaceBelief.CellOf(center + range));
            unknown = food = 0f;
            for (int z = min.y; z <= max.y; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                if (math.distancesq(AgentPlaceBelief.CenterOf(new int2(x, z)), center) > range * range)
                    continue;
                var place = places[z * AgentPlaceBelief.CellsPerSide + x];
                unknown += place.Uncertainty(time);
                food += place.ExpectedFood(time, model.FoodIn(new int2(x, z)));
            }
        }

        // Softmax over the options. draw is a uniform random number in [0, 1).
        // Adds one more option: a short rest before the best of the others.
        public static int Choose(ref NativeList<ActionOption> options, in AgentAction current,
            in ActionContext context, float draw)
        {
            var weights = new NativeList<float>(options.Length + 1, Allocator.Temp);
            int bestWalk = -1;
            for (int i = 0; i < options.Length; i++)
            {
                weights.Add(LogWeight(options[i], current, context));
                if (options[i].Kind != AgentActionKind.Rest && (bestWalk < 0 || weights[i] > weights[bestWalk]))
                    bestWalk = i;
            }
            if (bestWalk >= 0)
            {
                var later = options[bestWalk];
                later.Kind = AgentActionKind.Rest;
                later.TargetId = 0u;
                later.Wait = ShortRest;
                options.Add(later);
                weights.Add(LogWeight(later, current, context));
            }

            float best = float.MinValue;
            for (int i = 0; i < weights.Length; i++)
                best = math.max(best, weights[i]);
            float sum = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = math.exp(weights[i] - best);
                sum += weights[i];
            }
            float rest = draw * sum;
            int last = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] <= 0f)
                    continue;
                last = i;
                rest -= weights[i];
                if (rest < 0f)
                    break;
            }
            return last;
        }

        static float LogWeight(in ActionOption option, in AgentAction current, in ActionContext context)
        {
            return -context.Modulation.ChoicePrecision * ActionModel.ExpectedFreeEnergy(option, context)
                + HabitStrength * context.Habits[HabitModel.IndexOf(option.Kind)]
                + (Continues(option, current) ? Persistence : 0f);
        }

        static bool Continues(in ActionOption option, in AgentAction current)
        {
            if (option.Kind != current.Kind)
                return false;
            return option.Kind == AgentActionKind.Explore
                ? math.all(option.Target == current.Target)
                : option.TargetId == current.TargetId;
        }
    }
}
