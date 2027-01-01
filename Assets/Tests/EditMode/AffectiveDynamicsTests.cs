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
            Assert.That(AgentModulationSystem.Modulate(
                new AgentEmotion { Arousal = AgentModulationSystem.CalmArousal }, AgentMood.Neutral,
                AgentTestWorld.Expected.Value, AgentTestWorld.Expected),
                Is.EqualTo(AgentModulation.Neutral));
        }

        [Test]
        public void Modulation_TunesLearningByEmotionAndChoiceByMood()
        {
            AgentModulation Modulate(float emotion, float valence, float arousal) => AgentModulationSystem.Modulate(
                new AgentEmotion { Valence = emotion }, new AgentMood { Valence = valence, Arousal = arousal },
                AgentTestWorld.Expected.Value, AgentTestWorld.Expected);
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

        // By PerceptKind: agents, food, dangers.
        static float3 Attention(float arousal, float3 body) => AgentModulationSystem.Modulate(
            new AgentEmotion { Arousal = arousal }, AgentMood.Neutral, body, AgentTestWorld.Expected).Attention;

        [Test]
        public void Arousal_MovesAttentionToWhatTheBodyNeeds()
        {
            var hungry = new float3(0.7f, 0.8f, 1f);
            var hurt = new float3(0f, 0.8f, 0.5f);
            var tired = new float3(0f, 0.3f, 1f);

            Assert.That(Attention(0.9f, hungry).y, Is.GreaterThan(1.5f));
            Assert.That(Attention(0.9f, hungry).z, Is.LessThan(0.7f));
            Assert.That(Attention(0.9f, hurt).z, Is.GreaterThan(1.5f));
            Assert.That(Attention(0.9f, hungry).y, Is.GreaterThan(Attention(0.4f, hungry).y));
            Assert.That(Attention(0f, hungry), Is.EqualTo(new float3(1f)), "without arousal");
            Assert.That(math.cmax(math.abs(Attention(0.9f, tired) - 1f)), Is.LessThan(1e-5f), "nothing to look for");
            Assert.That(math.csum(Attention(0.9f, hungry)), Is.EqualTo(3f).Within(1e-5f), "attention is limited");
        }

        // Two hungry agents, one aroused and one not, in the same crowded place.
        [Test]
        public void ArousedHungryAgent_SeesMoreFoodMoreSharplyAndLessOfTheRest()
        {
            (int food, int dangers, float variance) Look(float arousal)
            {
                using var world = AgentTestWorld.Create();
                AgentTestWorld.Disable<AgentAffectSystem>(world);
                var em = world.EntityManager;
                var agent = AgentTestWorld.AddAgent(em, 1u); // faces +X
                em.SetComponentData(agent, new AgentBody { Hunger = 0.7f, Energy = 0.8f, Integrity = 1f });
                var belief = em.GetComponentData<AgentBodyBelief>(agent);
                belief.Mean.x = 0.7f;
                em.SetComponentData(agent, belief);
                em.SetComponentData(agent, new AgentEmotion { Arousal = arousal });
                for (uint id = 1; id <= 8; id++)
                {
                    AgentTestWorld.AddFood(em, id, new float2(5f, id - 4.5f));
                    AgentTestWorld.AddDanger(em, id, new float2(8f, id - 4.5f), 0.1f);
                }
                AgentTestWorld.Run(world, 2); // the second look uses the modulation from the first step

                int food = 0, dangers = 0;
                float variance = 0f;
                foreach (var percept in em.GetBuffer<AgentPercept>(agent, true))
                {
                    food += percept.Kind == PerceptKind.Food ? 1 : 0;
                    dangers += percept.Kind == PerceptKind.Danger ? 1 : 0;
                    if (percept.Kind == PerceptKind.Food)
                        variance = math.max(variance, percept.Variance);
                }
                return (food, dangers, variance);
            }

            var calm = Look(0f);
            var aroused = Look(0.9f);
            Assert.That(calm.food, Is.EqualTo(4));
            Assert.That(calm.dangers, Is.EqualTo(4));
            Assert.That(aroused.food, Is.GreaterThan(6));
            Assert.That(aroused.dangers, Is.InRange(1, 3));
            Assert.That(aroused.variance, Is.LessThan(0.8f * calm.variance));
        }

        // Things that lost attention are not taken to be gone.
        [Test]
        public void NarrowedAttention_DoesNotEraseBeliefs()
        {
            using var world = AgentTestWorld.Create();
            AgentTestWorld.Disable<AgentModulationSystem>(world);
            var em = world.EntityManager;
            var agent = AgentTestWorld.AddAgent(em, 1u);
            for (uint id = 1; id <= 4; id++)
                AgentTestWorld.AddDanger(em, id, new float2(1f + 1.5f * id, 0f), 0.1f);
            int next = AgentTestWorld.Run(world, 60);
            var narrowed = AgentModulation.Neutral;
            narrowed.Attention = new float3(0.5f, 2.25f, 0.25f);
            em.SetComponentData(agent, narrowed);
            AgentTestWorld.Run(world, 60, next);

            Assert.That(em.GetBuffer<AgentPercept>(agent, true).Length, Is.EqualTo(1));
            Assert.That(em.GetBuffer<AgentWorldBelief>(agent, true).Length, Is.EqualTo(4));
        }

        // Tired agents whose arousal is held fixed, for 5 seconds.
        static (float store, float resting) RunTired(float arousal, bool modulated)
        {
            using var world = AgentTestWorld.Create(acting: true);
            AgentTestWorld.Disable<AgentAffectSystem>(world);
            if (!modulated)
                AgentTestWorld.Disable<AgentModulationSystem>(world);
            var em = world.EntityManager;
            for (uint id = 1; id <= 40; id++)
            {
                var agent = AgentTestWorld.AddAgent(em, id, new float2(8f * id - 160f, 0f));
                em.SetComponentData(agent, new AgentMovement { Speed = 1f });
                em.SetComponentData(agent, new AgentBody { Energy = 0.5f, Integrity = 1f, EnergyStore = 0.5f });
                em.SetComponentData(agent, new AgentEmotion { Arousal = arousal });
            }
            using var query = em.CreateEntityQuery(typeof(AgentBody), typeof(AgentAction));
            float store = 0f, resting = 0f;
            for (int second = 0; second < 5; second++)
            {
                AgentTestWorld.Run(world, 60, second * 60);
                using var actions = query.ToComponentDataArray<AgentAction>(Allocator.Temp);
                foreach (var action in actions)
                    resting += action.Kind == AgentActionKind.Rest ? 1f / (5 * actions.Length) : 0f;
            }
            using var bodies = query.ToComponentDataArray<AgentBody>(Allocator.Temp);
            foreach (var body in bodies)
                store += body.EnergyStore / bodies.Length;
            return (store, resting);
        }

        // Aroused agents draw on their reserves; calm ones recover by resting.
        [Test]
        public void Arousal_ShiftsTheBalanceFromPlannedRestToReflex()
        {
            var calm = RunTired(0.1f, modulated: true);
            var aroused = RunTired(0.9f, modulated: true);
            TestContext.WriteLine($"calm: store {calm.store:F2}, resting {100f * calm.resting:F0}%; "
                + $"aroused: store {aroused.store:F2}, resting {100f * aroused.resting:F0}%");

            Assert.That(aroused.store, Is.LessThan(calm.store - 0.05f));
            Assert.That(aroused.resting, Is.LessThan(0.8f * calm.resting));
            Assert.That(RunTired(0.9f, modulated: false), Is.EqualTo(RunTired(0.1f, modulated: false)));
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
