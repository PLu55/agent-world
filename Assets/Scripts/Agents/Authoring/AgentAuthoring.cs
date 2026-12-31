using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace AgentWorld
{
    public class AgentAuthoring : MonoBehaviour
    {
        [Min(0f)] public float Speed = 1f;

        [Header("Body at birth")]
        [Range(0f, 1f)] public float Hunger = 0f;
        [Range(0f, 1f)] public float Energy = 0.8f;
        [Min(0f)] public float EnergyStore = 0.5f;

        [Header("Expected body state")]
        [Range(0f, 1f)] public float ExpectedHunger = 0f;
        [Range(0f, 1f)] public float ExpectedEnergy = 0.8f;
        [Min(0f)] public float HungerWeight = 1f;
        [Min(0f)] public float EnergyWeight = 1f;

        [Header("Body signals (standard deviation of the noise)")]
        [Min(MinNoise)] public float HungerNoise = 0.05f;
        [Min(MinNoise)] public float EnergyNoise = 0.05f;

        // Keeps signal precision finite.
        const float MinNoise = 0.001f;

        // Agents are born believing their body is as expected, but unsure of it.
        const float BirthBeliefSd = 0.2f;

        public class AgentBaker : Baker<AgentAuthoring>
        {
            public override void Bake(AgentAuthoring authoring)
            {
                var entity = GetEntity(TransformUsageFlags.Dynamic);

                AddComponent(entity, new AgentMovement
                {
                    Speed = math.max(0f, authoring.Speed),
                    Direction = 1f
                });
                AddComponent(entity, new AgentBody
                {
                    Hunger = math.saturate(authoring.Hunger),
                    Energy = math.saturate(authoring.Energy),
                    EnergyStore = math.max(0f, authoring.EnergyStore)
                });

                var expected = math.saturate(new float2(authoring.ExpectedHunger, authoring.ExpectedEnergy));
                AddComponent(entity, new AgentBodyExpectation
                {
                    Value = expected,
                    Weight = math.max(0f, new float2(authoring.HungerWeight, authoring.EnergyWeight))
                });

                var noise = math.max(MinNoise, new float2(authoring.HungerNoise, authoring.EnergyNoise));
                AddComponent(entity, new AgentBodySignals { NoiseSd = noise });
                AddComponent(entity, new AgentBodyBelief
                {
                    Mean = expected,
                    Precision = 1f / (BirthBeliefSd * BirthBeliefSd),
                    SignalPrecision = 1f / (noise * noise)
                });
                AddComponent(entity, new AgentEmotion());
                AddComponent(entity, new AgentId { Value = AuthoringId.Get(authoring.gameObject) });
                AddComponent(entity, new AgentRandom()); // seeded at runtime
            }
        }
    }
}
