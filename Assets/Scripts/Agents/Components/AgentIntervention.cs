using Unity.Entities;

namespace AgentWorld
{
    public enum InterventionTarget : byte
    {
        SignalNoise,  // multiplies the noise of the body's signals
        SignalTrust,  // multiplies the precision the agent gives those signals
        Valence,      // the rest hold a state at a value
        Arousal,
        MoodValence,
        MoodArousal
    }

    // An experimenter's change to one internal state of every agent, from a
    // given time on. A singleton buffer; without it nothing is changed.
    [InternalBufferCapacity(0)]
    public struct AgentIntervention : IBufferElementData
    {
        public InterventionTarget Target;
        public float Value;
        public float Start;   // simulation time in seconds
        public bool Applied;  // for the factors, which are applied once
    }
}
