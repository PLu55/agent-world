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
        [Range(0f, 1f)] public float Integrity = 1f;
        [Min(0f)] public float EnergyStore = 0.5f;

        [Header("Expected body state")]
        [Range(0f, 1f)] public float ExpectedHunger = 0f;
        [Range(0f, 1f)] public float ExpectedEnergy = 0.8f;
        [Range(0f, 1f)] public float ExpectedIntegrity = 1f;
        [Min(0f)] public float HungerWeight = 1f;
        [Min(0f)] public float EnergyWeight = 1f;
        [Min(0f)] public float IntegrityWeight = 5f;

        [Header("Body signals (standard deviation of the noise)")]
        [Min(MinNoise)] public float HungerNoise = 0.05f;
        [Min(MinNoise)] public float EnergyNoise = 0.05f;
        [Min(MinNoise)] public float IntegrityNoise = 0.05f;

        [Header("Perception")]
        [Min(0f)] public float PerceptionRange = 10f;
        [Tooltip("Width of the field of view in degrees, centred on the forward direction.")]
        [Range(0f, 360f)] public float FieldOfView = 200f;
        [Tooltip("How many agents, food items and dangers can be perceived at once, counted separately.")]
        [Range(0, AgentPerceptionSystem.MaxPerKind)] public int AttentionPerKind = 4;
        [Tooltip("Standard deviation of the position error, per unit of distance.")]
        [Min(0f)] public float PositionNoise = 0.05f;

        [Header("True metabolism, per second")]
        [Min(0f)] public float HungerRate = AgentMetabolismSystem.HungerRate;
        [Min(0f)] public float EnergyDecay = AgentMetabolismSystem.EnergyDecay;
        [Min(0f)] public float WalkingCost = AgentMetabolismSystem.WalkingCost;
        [Min(0f)] public float RestRecovery = AgentMetabolismSystem.RestRecovery;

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
                    Direction = 0f
                });
                AddComponent(entity, new AgentAction());
                AddComponent(entity, new AgentBody
                {
                    Hunger = math.saturate(authoring.Hunger),
                    Energy = math.saturate(authoring.Energy),
                    Integrity = math.saturate(authoring.Integrity),
                    EnergyStore = math.max(0f, authoring.EnergyStore)
                });

                var expected = math.saturate(new float3(
                    authoring.ExpectedHunger, authoring.ExpectedEnergy, authoring.ExpectedIntegrity));
                AddComponent(entity, new AgentBodyExpectation
                {
                    Value = expected,
                    Baseline = expected,
                    Weight = math.max(0f, new float3(
                        authoring.HungerWeight, authoring.EnergyWeight, authoring.IntegrityWeight))
                });

                var noise = math.max(MinNoise, new float3(
                    authoring.HungerNoise, authoring.EnergyNoise, authoring.IntegrityNoise));
                AddComponent(entity, new AgentBodySignals { NoiseSd = noise });
                AddComponent(entity, new AgentBodyBelief
                {
                    Mean = expected,
                    Precision = 1f / (BirthBeliefSd * BirthBeliefSd),
                    SignalPrecision = 1f / (noise * noise)
                });
                AddComponent(entity, new AgentInjuryBelief
                {
                    Mean = expected.z,
                    Variance = BirthBeliefSd * BirthBeliefSd
                });
                AddComponent(entity, new AgentEmotion());
                AddComponent(entity, AgentMood.Neutral);
                AddComponent(entity, AgentModulation.Neutral);
                AddComponent(entity, new AgentCurrentEvent());
                AddBuffer<AgentEvent>(entity);
                AddComponent(entity, new AgentMetabolism
                {
                    HungerRate = math.max(0f, authoring.HungerRate), EnergyDecay = math.max(0f, authoring.EnergyDecay),
                    WalkingCost = math.max(0f, authoring.WalkingCost), RestRecovery = math.max(0f, authoring.RestRecovery)
                });
                AddComponent(entity, new AgentModels()); // chosen per scene by AgentFeatures
                AddComponent(entity, new AgentLearner());
                AgentNetworks.Initialize(AddBuffer<AgentWeight>(entity));

                AddComponent(entity, new AgentPerception
                {
                    Range = math.max(0f, authoring.PerceptionRange),
                    CosHalfFieldOfView = math.cos(math.radians(0.5f * authoring.FieldOfView)),
                    AttentionPerKind = math.clamp(authoring.AttentionPerKind, 0, AgentPerceptionSystem.MaxPerKind),
                    PositionNoise = math.max(0f, authoring.PositionNoise)
                });
                AddBuffer<AgentPercept>(entity);
                AddBuffer<AgentWorldBelief>(entity);
                AgentPlaceBelief.Initialize(AddBuffer<AgentPlaceBelief>(entity));
                AddComponent(entity, new AgentId { Value = AuthoringId.Get(authoring.gameObject) });
                AddComponent(entity, new AgentRandom()); // seeded at runtime
            }
        }
    }
}
