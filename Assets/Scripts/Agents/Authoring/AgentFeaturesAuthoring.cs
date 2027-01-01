using Unity.Entities;
using UnityEngine;

namespace AgentWorld
{
    // The feature switches of a scene. They apply to all of its agents.
    public class AgentFeaturesAuthoring : MonoBehaviour
    {
        [Header("Learning (off: a fixed model is used)")]
        [Tooltip("Learn what each activity does to the body.")]
        public bool LearnBody = false;
        [Tooltip("Learn where food is, for places without a fresh memory.")]
        public bool LearnWorld = false;
        [Tooltip("Form habits: prefer kinds of action that served the agent well. Off: no habits.")]
        public bool LearnHabits = false;

        [Header("Affect and memory")]
        [Tooltip("Let emotion and mood tune learning, decisiveness, curiosity, attention and reflexes. Off: affect is felt but changes nothing.")]
        public bool AffectModulation = true;
        [Tooltip("Remember strongly good or bad events and let them colour places. Off: nothing is remembered.")]
        public bool EventMemory = true;

        public class AgentFeaturesBaker : Baker<AgentFeaturesAuthoring>
        {
            public override void Bake(AgentFeaturesAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.None), new AgentFeatures
                {
                    Models = new AgentModels
                    {
                        Body = Kind(authoring.LearnBody),
                        World = Kind(authoring.LearnWorld),
                        Habits = Kind(authoring.LearnHabits)
                    },
                    AffectModulation = authoring.AffectModulation,
                    EventMemory = authoring.EventMemory
                });
            }

            static ModelKind Kind(bool learned) => learned ? ModelKind.Learned : ModelKind.Fixed;
        }
    }
}
