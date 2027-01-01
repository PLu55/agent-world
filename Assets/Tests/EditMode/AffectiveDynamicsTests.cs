using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    // Mood, and what emotion and mood do to learning and choice.
    public class AffectiveDynamicsTests
    {
        const float Dt = AgentTestWorld.Dt;

        static AgentMood Live(AgentMood mood, float outlook, float seconds)
        {
            var action = new AgentAction { Kind = AgentActionKind.Explore, Outlook = outlook };
            var emotion = new AgentEmotion { Arousal = 0.8f };
            for (float t = 0f; t < seconds; t += Dt)
                mood = AgentAffectSystem.Step(mood, emotion, action, Dt);
            return mood;
        }

        [Test]
        public void Mood_FormsSlowlyAndLastsAfterTheCauseIsGone()
        {
            var bad = Live(AgentMood.Neutral, 0.5f, 10f);
            Assert.That(bad.Valence, Is.InRange(-0.1f, -0.01f), "after a bad moment");

            bad = Live(AgentMood.Neutral, 0.5f, 600f);
            Assert.That(bad.Valence, Is.LessThan(-0.9f), "after a bad time");
            Assert.That(bad.Arousal, Is.GreaterThan(0.75f));

            Assert.That(Live(bad, 0f, 30f).Valence, Is.LessThan(-0.5f), "soon after it got better");
            Assert.That(Live(bad, 0f, 600f).Valence, Is.GreaterThan(0.2f), "long after");
        }

        [Test]
        public void Mood_BeforeTheFirstChoice_StaysNeutral()
        {
            var mood = AgentAffectSystem.Step(AgentMood.Neutral, new AgentEmotion(), new AgentAction { Outlook = 1f }, 10f);
            Assert.That(mood.Valence, Is.EqualTo(0f));
        }

        // Without food an agent's own choices stop promising anything.
        [Test]
        public void Mood_FollowsTheAgentsCircumstances()
        {
            float Mood(bool fed)
            {
                using var world = AgentTestWorld.Create(acting: true);
                var em = world.EntityManager;
                var agent = AgentTestWorld.AddAgent(em, 1u);
                em.SetComponentData(agent, new AgentMovement { Speed = 1f });
                var rng = new Unity.Mathematics.Random(3u);
                for (uint id = 1; fed && id <= 150; id++) // about as dense as in the main scene
                    AgentTestWorld.AddFood(em, id, rng.NextFloat2(-65f, 65f));
                AgentTestWorld.Run(world, 60 * 120);
                return em.GetComponentData<AgentMood>(agent).Valence;
            }

            Assert.That(Mood(fed: true), Is.GreaterThan(Mood(fed: false) + 0.1f));
        }

        [Test]
        public void Modulation_IsNeutralInANeutralState()
        {
            Assert.That(AgentModulationSystem.Modulate(new AgentEmotion(), AgentMood.Neutral),
                Is.EqualTo(AgentModulation.Neutral));
        }

        [Test]
        public void Modulation_TunesLearningByEmotionAndChoiceByMood()
        {
            AgentModulation Modulate(float emotion, float valence, float arousal) => AgentModulationSystem.Modulate(
                new AgentEmotion { Valence = emotion }, new AgentMood { Valence = valence, Arousal = arousal });
            const float calm = AgentModulationSystem.CalmArousal;
            var neutral = AgentModulation.Neutral;

            Assert.That(Modulate(-0.8f, 0f, calm).LearningGain, Is.GreaterThan(1.5f), "getting worse");
            Assert.That(Modulate(0.8f, 0f, calm).LearningGain, Is.EqualTo(1f), "getting better");
            Assert.That(Modulate(0f, -0.5f, calm).ChoicePrecision, Is.LessThan(neutral.ChoicePrecision));
            Assert.That(Modulate(0f, 0.5f, calm).ChoicePrecision, Is.GreaterThan(neutral.ChoicePrecision));
            Assert.That(Modulate(0f, 0f, 0.8f).InformationValue, Is.LessThan(neutral.InformationValue));
        }

        struct Behaviour : IEquatable<Behaviour>
        {
            public float Exploring;  // share of the time
            public int CellsSeen;
            public float3 Positions; // of all agents together

            public bool Equals(Behaviour other) => Exploring == other.Exploring
                && CellsSeen == other.CellsSeen && Positions.Equals(other.Positions);
        }

        // A minute in the lives of 40 agents whose affect is held fixed. Bodies,
        // food and random numbers are the same every time.
        static Behaviour RunWithMood(AgentMood mood, bool modulated)
        {
            using var world = AgentTestWorld.Create(acting: true);
            AgentTestWorld.Disable<AgentAffectSystem>(world); // nothing else writes affect
            if (!modulated)
                AgentTestWorld.Disable<AgentModulationSystem>(world);
            var em = world.EntityManager;
            var rng = new Unity.Mathematics.Random(5u);
            for (uint id = 1; id <= 40; id++)
                AgentTestWorld.AddFood(em, id, rng.NextFloat2(-40f, 40f));
            for (uint id = 1; id <= 40; id++)
            {
                var agent = AgentTestWorld.AddAgent(em, id, rng.NextFloat2(-40f, 40f));
                em.SetComponentData(agent, new AgentMovement { Speed = 1f });
                em.SetComponentData(agent, mood);
            }

            using var query = em.CreateEntityQuery(typeof(AgentAction), typeof(LocalTransform), typeof(AgentPlaceBelief));
            var result = new Behaviour();
            for (int second = 0; second < 60; second++)
            {
                AgentTestWorld.Run(world, 60, second * 60);
                using var actions = query.ToComponentDataArray<AgentAction>(Allocator.Temp);
                foreach (var action in actions)
                    result.Exploring += action.Kind == AgentActionKind.Explore ? 1f / (60 * actions.Length) : 0f;
            }
            using var agents = query.ToEntityArray(Allocator.Temp);
            foreach (var agent in agents)
            {
                result.Positions += em.GetComponentData<LocalTransform>(agent).Position;
                foreach (var place in em.GetBuffer<AgentPlaceBelief>(agent, true))
                    result.CellsSeen += place.LastSeen >= 0f ? 1 : 0;
            }
            return result;
        }

        // The milestone's goal: only the affective state differs, and behaviour
        // follows. With modulation cut, the same difference does nothing.
        [Test]
        public void ChangingMood_ChangesBehaviourOnlyThroughModulation()
        {
            var calmMood = new AgentMood { Valence = 0.3f, Arousal = 0.2f };
            var tenseMood = new AgentMood { Valence = -0.6f, Arousal = 0.9f };
            var calm = RunWithMood(calmMood, modulated: true);
            var tense = RunWithMood(tenseMood, modulated: true);
            TestContext.WriteLine($"calm: exploring {100f * calm.Exploring:F0}%, {calm.CellsSeen} cells seen; "
                + $"tense: exploring {100f * tense.Exploring:F0}%, {tense.CellsSeen} cells seen");

            Assert.That(tense.Exploring, Is.LessThan(0.8f * calm.Exploring));
            Assert.That(tense.CellsSeen, Is.LessThan(calm.CellsSeen));
            Assert.That(RunWithMood(calmMood, modulated: true), Is.EqualTo(calm), "repeats exactly");
            Assert.That(RunWithMood(tenseMood, modulated: false), Is.EqualTo(RunWithMood(calmMood, modulated: false)));
        }

        // An agent in front of an empty place that it expects to hold food.
        [Test]
        public void ThingsGettingWorse_SpeedUpLearning()
        {
            float BelievedFood(float valence)
            {
                using var world = AgentTestWorld.Create();
                AgentTestWorld.Disable<AgentAffectSystem>(world);
                var agent = AgentTestWorld.AddAgent(world.EntityManager, 1u); // faces +X
                world.EntityManager.SetComponentData(agent, new AgentEmotion { Valence = valence });
                AgentTestWorld.Run(world, 30);
                int2 cell = AgentPlaceBelief.CellOf(new float2(5f, 5f));
                return world.EntityManager.GetBuffer<AgentPlaceBelief>(agent)[
                    cell.y * AgentPlaceBelief.CellsPerSide + cell.x].Food;
            }

            Assert.That(BelievedFood(0f), Is.LessThan(AgentPlaceBelief.FoodPerCell));
            Assert.That(BelievedFood(-0.9f), Is.LessThan(0.8f * BelievedFood(0f)));
            Assert.That(BelievedFood(0.9f), Is.EqualTo(BelievedFood(0f)));
        }
    }
}
