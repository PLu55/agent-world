using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld
{
    public struct AgentMovement : IComponentData
    {
        public float Speed;       // Unity units per second while walking
        public float2 Direction;  // XZ unit vector, or 0 while standing still
    }

    // The true body state. Hidden from the agent's mind: only metabolism,
    // reflexes, actions and the body's signals may read or write it.
    public struct AgentBody : IComponentData
    {
        public float Hunger;      // 0..1
        public float Energy;      // 0..1
        public float Integrity;   // 0..1, 1 is unharmed
        public float EnergyStore; // reserve that reflexes can release; not sensed
    }

    // In the components below, x is hunger, y is energy and z is integrity.

    // What the body reports about itself this step.
    public struct AgentBodySignals : IComponentData
    {
        public float3 Value;      // body state plus noise, so it can leave 0..1
        public float3 NoiseSd;    // standard deviation of the noise
    }

    // The body state the agent expects to be in, which acts as its set point.
    public struct AgentBodyExpectation : IComponentData
    {
        public float3 Value;      // now; shifts ahead of an expected demand
        public float3 Baseline;   // without any demand
        public float3 Weight;     // how much a deviation matters
    }

    // What the agent believes about its body.
    public struct AgentBodyBelief : IComponentData
    {
        public float3 Mean;
        public float3 Precision;       // confidence: 1 / variance
        public float3 SignalPrecision; // how far the agent trusts each signal
    }

    // What the agent believes about the cause of its integrity signal: normal
    // healing or an injury going on now. Holds one integrity estimate for each
    // explanation (x healing, y injury).
    public struct AgentInjuryBelief : IComponentData
    {
        public float Probability; // of an injury going on
        public uint Source;       // id of the danger held responsible, 0 if none
        public float2 Mean;
        public float2 Variance;
    }

    // Summarizes the agent's beliefs about its body. Never set by hand.
    public struct AgentEmotion : IComponentData
    {
        public float Valence;           // -1..1, body believed to get worse or better
        public float Arousal;           // 0..1, expected bodily demand
        public float SmoothedImbalance; // recent average, for judging change
    }

    // How the last few minutes have been. The agent takes it as what to expect
    // of the time to come.
    public struct AgentMood : IComponentData
    {
        public float Valence;    // -1..1, how well its choices promised to keep the body in range
        public float Arousal;    // 0..1, average arousal

        public static AgentMood Neutral => new AgentMood { Arousal = AgentModulationSystem.CalmArousal };
    }

    // How affect tunes the rest of the mind. The other systems read these
    // values and never emotion or mood itself.
    public struct AgentModulation : IComponentData
    {
        public float LearningGain;     // speed of learning, 1 is normal
        public float ChoicePrecision;  // how strongly better options are preferred
        public float InformationValue; // imbalance worth accepting per map cell learned
        public float3 Attention;       // precision given to each PerceptKind, 1 is normal; the sum stays the same
        public float ReflexGain;       // strength of the body's reflexes, 1 is normal

        public static AgentModulation Neutral => new AgentModulation
        {
            LearningGain = 1f,
            ChoicePrecision = AgentActionSystem.ChoicePrecision,
            InformationValue = ActionModel.InformationValue,
            Attention = 1f,
            ReflexGain = 1f
        };
    }

    public struct AgentId : IComponentData
    {
        public uint Value;       // stable across runs; used as random stream id
    }

    public struct AgentRandom : IComponentData
    {
        public Random Value;     // state 0 = not yet seeded
    }
}
