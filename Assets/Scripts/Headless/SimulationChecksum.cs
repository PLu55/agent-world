using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // 64-bit FNV-1a checksum of the exact state of every agent, resource
    // and danger.
    // Each is visited in id order, so entity storage order does not matter.
    public static class SimulationChecksum
    {
        public static ulong Compute(EntityManager em, out int agentCount, out int resourceCount)
        {
            ulong hash = 14695981039346656037UL;
            agentCount = AddAgents(ref hash, em);
            resourceCount = AddResources(ref hash, em);
            AddDangers(ref hash, em);
            return hash;
        }

        static int AddAgents(ref ulong hash, EntityManager em)
        {
            using var query = em.CreateEntityQuery(
                ComponentType.ReadOnly<AgentId>(), ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<AgentMovement>(), ComponentType.ReadOnly<AgentBody>(),
                ComponentType.ReadOnly<AgentBodySignals>(), ComponentType.ReadOnly<AgentBodyBelief>(),
                ComponentType.ReadOnly<AgentInjuryBelief>(), ComponentType.ReadOnly<AgentWorldBelief>(),
                ComponentType.ReadOnly<AgentEmotion>(), ComponentType.ReadOnly<AgentRandom>(),
                ComponentType.ReadOnly<AgentAction>(), ComponentType.ReadOnly<AgentBodyExpectation>(),
                ComponentType.ReadOnly<AgentPlaceBelief>(), ComponentType.ReadOnly<AgentMood>(),
                ComponentType.ReadOnly<AgentModulation>(), ComponentType.ReadOnly<AgentCurrentEvent>(),
                ComponentType.ReadOnly<AgentEvent>(), ComponentType.ReadOnly<AgentModels>(),
                ComponentType.ReadOnly<AgentMetabolism>(), ComponentType.ReadOnly<AgentLearner>(),
                ComponentType.ReadOnly<AgentWeight>());
            using var ids = query.ToComponentDataArray<AgentId>(Allocator.Temp);
            using var transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using var movements = query.ToComponentDataArray<AgentMovement>(Allocator.Temp);
            using var bodies = query.ToComponentDataArray<AgentBody>(Allocator.Temp);
            using var signals = query.ToComponentDataArray<AgentBodySignals>(Allocator.Temp);
            using var beliefs = query.ToComponentDataArray<AgentBodyBelief>(Allocator.Temp);
            using var injuries = query.ToComponentDataArray<AgentInjuryBelief>(Allocator.Temp);
            using var entities = query.ToEntityArray(Allocator.Temp);
            using var emotions = query.ToComponentDataArray<AgentEmotion>(Allocator.Temp);
            using var actions = query.ToComponentDataArray<AgentAction>(Allocator.Temp);
            using var expectations = query.ToComponentDataArray<AgentBodyExpectation>(Allocator.Temp);
            using var moods = query.ToComponentDataArray<AgentMood>(Allocator.Temp);
            using var modulations = query.ToComponentDataArray<AgentModulation>(Allocator.Temp);
            using var current = query.ToComponentDataArray<AgentCurrentEvent>(Allocator.Temp);
            using var models = query.ToComponentDataArray<AgentModels>(Allocator.Temp);
            using var metabolisms = query.ToComponentDataArray<AgentMetabolism>(Allocator.Temp);
            using var learners = query.ToComponentDataArray<AgentLearner>(Allocator.Temp);
            using var randoms = query.ToComponentDataArray<AgentRandom>(Allocator.Temp);

            foreach (int i in OrderById(ids.Reinterpret<uint>()))
            {
                Add(ref hash, ids[i].Value);
                Add(ref hash, transforms[i]);
                Add(ref hash, math.asuint(new float4(
                    movements[i].Direction, bodies[i].Hunger, bodies[i].Energy)));
                Add(ref hash, math.asuint(new float4(expectations[i].Value, movements[i].Speed)));
                Add(ref hash, math.asuint(new float4(actions[i].Waypoint, actions[i].Target)));
                Add(ref hash, (uint)actions[i].Kind);
                Add(ref hash, actions[i].TargetId);
                Add(ref hash, (uint)actions[i].StepsToDecision);
                Add(ref hash, math.asuint(actions[i].Eaten));
                Add(ref hash, math.asuint(actions[i].Outlook));
                Add(ref hash, math.asuint(new float4(signals[i].Value, bodies[i].EnergyStore)));
                Add(ref hash, math.asuint(new float4(beliefs[i].Mean, bodies[i].Integrity)));
                Add(ref hash, math.asuint(new float4(beliefs[i].Precision, injuries[i].Probability)));
                Add(ref hash, math.asuint(beliefs[i].SignalPrecision.xyzz));
                Add(ref hash, math.asuint(new float4(injuries[i].Mean, injuries[i].Variance)));
                Add(ref hash, injuries[i].Source);
                foreach (var belief in em.GetBuffer<AgentWorldBelief>(entities[i], true))
                {
                    Add(ref hash, belief.Id);
                    Add(ref hash, (uint)belief.Kind);
                    Add(ref hash, math.asuint(new float4(belief.Position, belief.Radius, belief.Variance)));
                    Add(ref hash, math.asuint(belief.Amount));
                    Add(ref hash, math.asuint(belief.Share));
                }
                foreach (var place in em.GetBuffer<AgentPlaceBelief>(entities[i], true))
                {
                    Add(ref hash, math.asuint(place.LastSeen));
                    Add(ref hash, math.asuint(place.Food));
                }
                foreach (var memory in em.GetBuffer<AgentEvent>(entities[i], true))
                {
                    Add(ref hash, math.asuint(new float4(memory.Position, memory.Time, memory.Relief)));
                    Add(ref hash, math.asuint(memory.Strength));
                }
                Add(ref hash, math.asuint(new float4(current[i].Position, current[i].Sign, current[i].Start)));
                Add(ref hash, math.asuint(new float4(current[i].Peak, current[i].Arousal, moods[i].Valence, moods[i].Arousal)));
                Add(ref hash, math.asuint(new float3(modulations[i].LearningGain, modulations[i].ChoicePrecision,
                    modulations[i].InformationValue).xyzz));
                Add(ref hash, math.asuint(new float4(modulations[i].Attention, modulations[i].ReflexGain)));
                Add(ref hash, math.asuint(new float4(metabolisms[i].HungerRate, metabolisms[i].EnergyDecay,
                    metabolisms[i].WalkingCost, metabolisms[i].RestRecovery)));
                Add(ref hash, new uint4((uint)models[i].Body, (uint)models[i].World, (uint)models[i].Habits, learners[i].Steps));
                Add(ref hash, math.asuint(new float4(learners[i].BodyError, learners[i].Start, learners[i].StartImbalance)));
                Add(ref hash, math.asuint(learners[i].Situation));
                Add(ref hash, (uint)learners[i].Kind);
                foreach (var weight in em.GetBuffer<AgentWeight>(entities[i], true))
                    Add(ref hash, math.asuint(weight.Value));
                Add(ref hash, math.asuint(emotions[i].Valence));
                Add(ref hash, math.asuint(emotions[i].Arousal));
                Add(ref hash, math.asuint(emotions[i].SmoothedImbalance));
                Add(ref hash, randoms[i].Value.state);
            }
            return ids.Length;
        }

        static int AddResources(ref ulong hash, EntityManager em)
        {
            using var query = em.CreateEntityQuery(
                ComponentType.ReadOnly<ResourceId>(), ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<Resource>());
            using var ids = query.ToComponentDataArray<ResourceId>(Allocator.Temp);
            using var transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using var resources = query.ToComponentDataArray<Resource>(Allocator.Temp);

            foreach (int i in OrderById(ids.Reinterpret<uint>()))
            {
                Add(ref hash, ids[i].Value);
                Add(ref hash, transforms[i]);
                Add(ref hash, (uint)resources[i].Kind);
                Add(ref hash, math.asuint(new float3(
                    resources[i].Amount, resources[i].Capacity, resources[i].GrowthRate).xyzz));
            }
            return ids.Length;
        }

        static void AddDangers(ref ulong hash, EntityManager em)
        {
            using var query = em.CreateEntityQuery(
                ComponentType.ReadOnly<DangerId>(), ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<Danger>());
            using var ids = query.ToComponentDataArray<DangerId>(Allocator.Temp);
            using var transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using var dangers = query.ToComponentDataArray<Danger>(Allocator.Temp);

            foreach (int i in OrderById(ids.Reinterpret<uint>()))
            {
                Add(ref hash, ids[i].Value);
                Add(ref hash, transforms[i]);
                Add(ref hash, math.asuint(dangers[i].Radius));
                Add(ref hash, math.asuint(dangers[i].HarmRate));
            }
        }

        internal static NativeArray<int> OrderById(NativeArray<uint> ids)
        {
            // Id in the high half, array index in the low half.
            using var keys = new NativeList<ulong>(ids.Length, Allocator.Temp);
            for (int i = 0; i < ids.Length; i++)
                keys.Add(((ulong)ids[i] << 32) | (uint)i);
            keys.Sort();

            var order = new NativeArray<int>(ids.Length, Allocator.Temp);
            for (int i = 0; i < order.Length; i++)
                order[i] = (int)(keys[i] & 0xFFFFFFFFUL);
            return order;
        }

        static void Add(ref ulong hash, in LocalTransform transform)
        {
            Add(ref hash, math.asuint(new float4(transform.Position, transform.Scale)));
            Add(ref hash, math.asuint(transform.Rotation.value));
        }

        static void Add(ref ulong hash, uint4 value)
        {
            for (int i = 0; i < 4; i++)
                Add(ref hash, value[i]);
        }

        static void Add(ref ulong hash, uint value)
        {
            for (int shift = 0; shift < 32; shift += 8)
                hash = unchecked((hash ^ ((value >> shift) & 0xFFu)) * 1099511628211UL);
        }
    }
}
