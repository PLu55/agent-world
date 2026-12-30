using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // 64-bit FNV-1a checksum of every agent's exact state. Agents are visited
    // in id order, so entity storage order does not matter.
    public static class AgentChecksum
    {
        public static ulong Compute(EntityManager em, out int agentCount)
        {
            using var query = em.CreateEntityQuery(
                ComponentType.ReadOnly<AgentId>(), ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<AgentMovement>(), ComponentType.ReadOnly<AgentVitals>(),
                ComponentType.ReadOnly<AgentEmotion>(), ComponentType.ReadOnly<AgentRandom>());
            using var ids = query.ToComponentDataArray<AgentId>(Allocator.Temp);
            using var transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using var movements = query.ToComponentDataArray<AgentMovement>(Allocator.Temp);
            using var vitals = query.ToComponentDataArray<AgentVitals>(Allocator.Temp);
            using var emotions = query.ToComponentDataArray<AgentEmotion>(Allocator.Temp);
            using var randoms = query.ToComponentDataArray<AgentRandom>(Allocator.Temp);

            agentCount = ids.Length;
            // Id in the high half, array index in the low half.
            var keys = new NativeArray<ulong>(ids.Length, Allocator.Temp);
            for (int i = 0; i < ids.Length; i++)
                keys[i] = ((ulong)ids[i].Value << 32) | (uint)i;
            keys.Sort();

            ulong hash = 14695981039346656037UL;
            foreach (ulong key in keys)
            {
                int i = (int)(key & 0xFFFFFFFFUL);
                Add(ref hash, ids[i].Value);
                Add(ref hash, math.asuint(new float4(transforms[i].Position, transforms[i].Scale)));
                Add(ref hash, math.asuint(transforms[i].Rotation.value));
                Add(ref hash, math.asuint(new float4(
                    movements[i].Speed, movements[i].Direction, vitals[i].Hunger, vitals[i].Energy)));
                Add(ref hash, math.asuint(emotions[i].Valence));
                Add(ref hash, math.asuint(emotions[i].Arousal));
                Add(ref hash, randoms[i].Value.state);
            }
            return hash;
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
