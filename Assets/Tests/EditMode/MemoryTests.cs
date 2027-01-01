using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    // Memory of places and events.
    public class MemoryTests
    {
        World m_World;
        EntityManager m_Em;
        Entity m_Agent;

        [SetUp]
        public void SetUp()
        {
            m_World = AgentTestWorld.Create();
            m_Em = m_World.EntityManager;
            m_Agent = AgentTestWorld.AddAgent(m_Em, 1u); // faces +X
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
        }

        DynamicBuffer<AgentEvent> Events => m_Em.GetBuffer<AgentEvent>(m_Agent);

        static AgentEvent Event(float x, float relief, float strength = 1f, float time = 0f)
        {
            return new AgentEvent { Position = new float2(x, 0f), Relief = relief, Strength = strength, Time = time };
        }

        AgentPlaceBelief Place(float2 position)
        {
            int2 cell = AgentPlaceBelief.CellOf(position);
            return m_Em.GetBuffer<AgentPlaceBelief>(m_Agent, true)[cell.y * AgentPlaceBelief.CellsPerSide + cell.x];
        }

        [Test]
        public void Places_AreRememberedByTheFoodSeenThereUntilOutOfDate()
        {
            AgentTestWorld.AddFood(m_Em, 1u, new float2(4f, 3f));
            AgentTestWorld.AddFood(m_Em, 2u, new float2(5f, 5f));
            AgentTestWorld.AddFood(m_Em, 3u, new float2(6f, 4f));
            AgentTestWorld.Run(m_World, 60 * 10);

            var rich = Place(new float2(5f, 5f));
            var empty = Place(new float2(5f, -5f));
            Assert.That(rich.ExpectedFood(10f, AgentPlaceBelief.FoodPerCell), Is.EqualTo(3f).Within(0.1f));
            Assert.That(empty.ExpectedFood(10f, AgentPlaceBelief.FoodPerCell), Is.EqualTo(0f).Within(0.1f));
            Assert.That(Place(new float2(-5f, 5f)).ExpectedFood(10f, AgentPlaceBelief.FoodPerCell), Is.EqualTo(AgentPlaceBelief.FoodPerCell), "never seen");

            float later = 10f + 10f * AgentPlaceBelief.OutdatedTime;
            Assert.That(rich.ExpectedFood(later, AgentPlaceBelief.FoodPerCell), Is.EqualTo(AgentPlaceBelief.FoodPerCell).Within(0.01f));
            Assert.That(empty.ExpectedFood(later, AgentPlaceBelief.FoodPerCell), Is.EqualTo(AgentPlaceBelief.FoodPerCell).Within(0.01f));
        }

        [Test]
        public void AnInjury_IsRememberedWhereItHappened()
        {
            AgentTestWorld.AddDanger(m_Em, 1u, new float2(0f, 0f));
            int step = AgentTestWorld.Run(m_World, 60 * 4);
            // Out of the danger. The feeling fades and the event ends.
            m_Em.SetComponentData(m_Agent, Unity.Transforms.LocalTransform.FromPosition(20f, 1f, 0f));
            AgentTestWorld.Run(m_World, 60 * 15, step);

            Assert.That(Events.Length, Is.GreaterThan(0));
            Assert.That(Events[0].Relief, Is.LessThan(-0.1f));
            Assert.That(math.length(Events[0].Position), Is.LessThan(1f));
            Assert.That(AgentMemorySystem.Recall(Events, 0f, 19f), Is.LessThan(-0.05f), "at the place");
            Assert.That(AgentMemorySystem.Recall(Events, new float2(-30f, 0f), 19f), Is.EqualTo(0f).Within(1e-3f), "far away");
        }

        [Test]
        public void AQuietLife_LeavesNoEvents()
        {
            AgentTestWorld.Run(m_World, 60 * 10);
            Assert.That(Events.Length, Is.EqualTo(0));
        }

        [Test]
        public void Event_LastsWhileTheFeelingIsStrongAndMeasuresTheRelief()
        {
            var current = new AgentCurrentEvent();
            bool Step(float valence, float imbalance, float x, out AgentEvent ended) => AgentMemorySystem.Step(ref current,
                new AgentEmotion { Valence = valence, Arousal = 0.6f, SmoothedImbalance = 0.3f }, imbalance,
                new float2(x, 0f), 1f, out ended);

            Assert.That(Step(0.4f, 0.3f, 0f, out _), Is.False);
            Assert.That(current.Sign, Is.EqualTo(0f), "too weak to notice");
            Step(0.6f, 0.2f, 1f, out _);
            Step(0.9f, 0.1f, 2f, out _);
            Assert.That(Step(0.3f, 0.1f, 3f, out _), Is.False, "still going on");
            Assert.That(Step(0.2f, 0.1f, 4f, out var ended), Is.True);

            Assert.That(ended.Relief, Is.EqualTo(0.2f).Within(1e-6f));
            Assert.That(ended.Position.x, Is.EqualTo(2f), "where it was strongest");
            Assert.That(ended.Strength, Is.EqualTo(0.6f));
        }

        [Test]
        public void Events_AtOnePlaceBecomeOneMemoryThatLearns()
        {
            AgentMemorySystem.Remember(Events, Event(0f, 0.2f), 1f);
            AgentMemorySystem.Remember(Events, Event(1f, -0.2f), 1f);
            Assert.That(Events.Length, Is.EqualTo(1));
            Assert.That(Events[0].Relief, Is.EqualTo(0f).Within(1e-6f));

            AgentMemorySystem.Remember(Events, Event(1f, -0.2f), 2f);
            Assert.That(Events[0].Relief, Is.EqualTo(-0.15f).Within(1e-6f), "faster learning");
        }

        [Test]
        public void Events_WhenMemoryIsFull_ReplaceTheFaintest()
        {
            for (int i = 0; i < AgentEvent.Capacity; i++)
                AgentMemorySystem.Remember(Events, Event(10f * i, 0.1f, strength: i == 5 ? 0.2f : 0.9f), 1f);
            AgentMemorySystem.Remember(Events, Event(-10f, 0.1f, strength: 0.5f), 1f);

            Assert.That(Events.Length, Is.EqualTo(AgentEvent.Capacity));
            Assert.That(Events[5].Position.x, Is.EqualTo(-10f));
        }

        [Test]
        public void ArousingEvents_AreRememberedLonger()
        {
            float later = AgentEvent.MemoryTime;
            Assert.That(Event(0f, 1f, 0.9f).Vividness(later), Is.GreaterThan(Event(0f, 1f, 0.3f).Vividness(0f)));
            Assert.That(Event(0f, 1f, 0.9f).Vividness(later), Is.LessThan(Event(0f, 1f, 0.9f).Vividness(0f)));
        }

        // Which way a content agent sets out to explore, with a memory on the left.
        [TestCase(-0.5f, ExpectedResult = -1, TestName = "Agent_AvoidsAPlaceWithABadMemory")]
        [TestCase(0.5f, ExpectedResult = 1, TestName = "Agent_ReturnsToAPlaceWithAGoodMemory")]
        public int Agent_ExploresByItsMemories(float relief)
        {
            const float distance = AgentActionSystem.ExploreDistance;
            int towards = 0, away = 0;
            for (uint id = 2; id < 102; id++)
            {
                var agent = AgentTestWorld.AddAgent(m_Em, id);
                var places = m_Em.GetBuffer<AgentPlaceBelief>(agent, true);
                var events = m_Em.GetBuffer<AgentEvent>(agent);
                events.Add(Event(-distance, relief));
                var context = new ActionContext
                {
                    Speed = 1f, Body = new float3(0f, 0.8f, 1f), SetPoint = AgentTestWorld.Expected.Baseline,
                    Weight = AgentTestWorld.Expected.Weight, Modulation = AgentModulation.Neutral,
                    World = new NativeArray<AgentWorldBelief>(0, Allocator.Temp)
                };
                var options = new NativeList<ActionOption>(Allocator.Temp);
                AgentActionSystem.ListOptions(ref options, default, context, places, default, events, 10f, id, new float2(1f, 0f), 0f);
                var chosen = options[AgentActionSystem.Choose(ref options, default, context, id / 102f)];
                if (chosen.Kind != AgentActionKind.Explore)
                    continue;
                if (math.distance(chosen.Target, new float2(-distance, 0f)) < 0.5f * distance)
                    towards++;
                else if (math.distance(chosen.Target, new float2(distance, 0f)) < 0.5f * distance)
                    away++;
            }
            TestContext.WriteLine($"towards {towards}, away {away}");
            return towards > 2 * away ? 1 : away > 2 * towards ? -1 : 0;
        }
    }
}
