using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Lists what each agent perceives: the nearest things of each kind inside
    // its range and field of view, at positions with noise. Nothing blocks the
    // view.
    [BurstCompile]
    [UpdateInGroup(typeof(AgentSimulationSystemGroup))]
    [UpdateAfter(typeof(AgentReflexSystem))]
    public partial struct AgentPerceptionSystem : ISystem
    {
        public const int MaxPerKind = 8;
        const int KindCount = 3;
        const float MinPositionSd = 0.05f; // even things up close are not exact

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<SimulationConfig>(); // random streams are unseeded before
            state.RequireForUpdate<SpatialIndex>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new PerceiveJob { Cells = SystemAPI.GetSingleton<SpatialIndex>().Cells }.ScheduleParallel();
        }

        // How many things of each kind can be perceived at once.
        public static int3 Limits(in AgentPerception senses, float3 attention)
        {
            if (senses.AttentionPerKind <= 0)
                return 0;
            return math.clamp((int3)math.round(senses.AttentionPerKind * attention), 1, MaxPerKind);
        }

        struct Candidate
        {
            public SpatialEntry Entry;
            public float DistanceSq;

            // Ids break ties, so the order in which entries are found never matters.
            public bool IsNearerThan(in Candidate other)
            {
                return DistanceSq < other.DistanceSq
                    || (DistanceSq == other.DistanceSq && Entry.Id < other.Entry.Id);
            }
        }

        [BurstCompile]
        partial struct PerceiveJob : IJobEntity
        {
            [ReadOnly] public NativeParallelMultiHashMap<int2, SpatialEntry> Cells;

            void Execute(ref AgentRandom rng, ref DynamicBuffer<AgentPercept> percepts,
                in AgentPerception senses, in AgentModulation modulation, in AgentId self, in LocalTransform transform)
            {
                percepts.Clear();
                // One draw per step, however much is perceived.
                uint noiseSeed = rng.Value.NextUInt();
                int3 limits = Limits(senses, modulation.Attention);
                if (math.all(limits <= 0))
                    return;

                float2 position = transform.Position.xz;
                float2 forward = math.normalizesafe(transform.Forward().xz);
                float rangeSq = senses.Range * senses.Range;
                var nearest = new NativeArray<Candidate>(KindCount * MaxPerKind, Allocator.Temp);
                int3 counts = 0;

                int2 min = SpatialIndex.CellOf(position - senses.Range);
                int2 max = SpatialIndex.CellOf(position + senses.Range);
                for (int z = min.y; z <= max.y; z++)
                for (int x = min.x; x <= max.x; x++)
                {
                    foreach (var entry in Cells.GetValuesForKey(new int2(x, z)))
                    {
                        if (entry.Kind == PerceptKind.Agent && entry.Id == self.Value)
                            continue;
                        float2 offset = entry.Position - position;
                        float distanceSq = math.lengthsq(offset);
                        if (distanceSq > rangeSq
                            || math.dot(offset, forward) < senses.CosHalfFieldOfView * math.sqrt(distanceSq))
                            continue;

                        int kind = (int)entry.Kind;
                        int count = counts[kind];
                        Insert(nearest.GetSubArray(kind * MaxPerKind, limits[kind]), ref count,
                            new Candidate { Entry = entry, DistanceSq = distanceSq });
                        counts[kind] = count;
                    }
                }

                for (int kind = 0; kind < KindCount; kind++)
                for (int i = 0; i < counts[kind]; i++)
                {
                    var seen = nearest[kind * MaxPerKind + i];
                    // Noise depends on what is perceived, not on when it is processed.
                    var noise = SimulationRandom.Create(noiseSeed, math.hash(new uint2(seen.Entry.Id, (uint)kind)));
                    float sd = math.max(MinPositionSd, senses.PositionNoise * math.sqrt(seen.DistanceSq))
                        / math.sqrt(modulation.Attention[kind]); // attention is precision
                    percepts.Add(new AgentPercept
                    {
                        Id = seen.Entry.Id,
                        Kind = seen.Entry.Kind,
                        Position = seen.Entry.Position + sd * SimulationRandom.NextGaussian4(ref noise).xy,
                        Radius = seen.Entry.Radius,
                        Amount = seen.Entry.Amount,
                        Variance = sd * sd
                    });
                }
            }

            // Keeps the list sorted by distance and drops what does not fit.
            static void Insert(NativeArray<Candidate> list, ref int count, in Candidate candidate)
            {
                int i = count;
                if (count == list.Length)
                {
                    if (!candidate.IsNearerThan(list[count - 1]))
                        return;
                    i--;
                }
                else
                {
                    count++;
                }
                for (; i > 0 && candidate.IsNearerThan(list[i - 1]); i--)
                    list[i] = list[i - 1];
                list[i] = candidate;
            }
        }
    }
}
