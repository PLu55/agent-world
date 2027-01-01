using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    public class PerceptionTests
    {
        World m_World;
        EntityManager m_Em;

        [SetUp]
        public void SetUp()
        {
            m_World = AgentTestWorld.Create();
            m_Em = m_World.EntityManager;
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
        }

        List<AgentPercept> Percepts(Entity agent)
        {
            var list = new List<AgentPercept>();
            foreach (var percept in m_Em.GetBuffer<AgentPercept>(agent, true))
                list.Add(percept);
            return list;
        }

        List<AgentWorldBelief> Beliefs(Entity agent)
        {
            var list = new List<AgentWorldBelief>();
            foreach (var belief in m_Em.GetBuffer<AgentWorldBelief>(agent, true))
                list.Add(belief);
            return list;
        }

        uint[] SeenIds(Entity agent, PerceptKind kind)
        {
            return Percepts(agent).Where(p => p.Kind == kind).Select(p => p.Id).ToArray();
        }

        [Test]
        public void Agent_PerceivesOnlyWhatIsInRangeAndInView()
        {
            var agent = AgentTestWorld.AddAgent(m_Em, 1u); // faces +X and sees 180 degrees
            AgentTestWorld.AddFood(m_Em, 1u, new float2(9.9f, 0f));
            AgentTestWorld.AddFood(m_Em, 2u, new float2(10.1f, 0f)); // too far away
            AgentTestWorld.AddFood(m_Em, 3u, new float2(-2f, 0f));   // behind
            AgentTestWorld.AddFood(m_Em, 4u, new float2(0.1f, -5f)); // at the edge of view
            AgentTestWorld.AddDanger(m_Em, 1u, new float2(5f, 5f), radius: 2f);
            AgentTestWorld.AddAgent(m_Em, 2u, new float2(3f, 0f));

            AgentTestWorld.Run(m_World, 1);

            Assert.That(SeenIds(agent, PerceptKind.Food), Is.EqualTo(new[] { 4u, 1u }));
            Assert.That(SeenIds(agent, PerceptKind.Danger), Is.EqualTo(new[] { 1u }));
            Assert.That(SeenIds(agent, PerceptKind.Agent), Is.EqualTo(new[] { 2u }), "itself or a missing agent");
            Assert.That(Percepts(agent).Single(p => p.Kind == PerceptKind.Danger).Radius, Is.EqualTo(2f));
        }

        [Test]
        public void Agent_DoesNotPerceiveEatenFood()
        {
            var agent = AgentTestWorld.AddAgent(m_Em, 1u);
            var food = AgentTestWorld.AddFood(m_Em, 1u, new float2(2f, 0f));
            m_Em.SetComponentData(food, new Resource { Kind = ResourceKind.Food, Amount = 0f });

            AgentTestWorld.Run(m_World, 1);

            Assert.That(Percepts(agent), Is.Empty);
        }

        [Test]
        public void Agent_PerceivesTheNearestOfEachKind()
        {
            var agent = AgentTestWorld.AddAgent(m_Em, 1000u);
            for (uint i = 1; i <= 8; i++)
            {
                AgentTestWorld.AddFood(m_Em, i, new float2(9f - i, 0f));
                AgentTestWorld.AddAgent(m_Em, i, new float2(0.5f, 0.1f * i)); // a crowd must not hide food
            }

            AgentTestWorld.Run(m_World, 1);

            Assert.That(SeenIds(agent, PerceptKind.Food), Is.EqualTo(new[] { 8u, 7u, 6u, 5u }));
            Assert.That(SeenIds(agent, PerceptKind.Agent), Is.EqualTo(new[] { 1u, 2u, 3u, 4u }));
        }

        [Test]
        public void Perception_FindsTheSameAsCheckingEverything()
        {
            const float range = 12f;
            var rng = new Random(99u);
            var food = new Dictionary<uint, float2>();
            for (uint id = 1; id <= 400; id++)
            {
                food[id] = rng.NextFloat2(-40f, 40f);
                AgentTestWorld.AddFood(m_Em, id, food[id]);
            }
            var agents = new Dictionary<Entity, float2>(); // by position when they look
            for (uint id = 1; id <= 30; id++)
            {
                float2 position = rng.NextFloat2(-40f, 40f);
                var agent = AgentTestWorld.AddAgent(m_Em, id, position);
                m_Em.SetComponentData(agent, new AgentPerception
                {
                    Range = range, CosHalfFieldOfView = -1f, AttentionPerKind = AgentPerceptionSystem.MaxPerKind
                });
                agents.Add(agent, position);
            }

            AgentTestWorld.Run(m_World, 1);

            foreach (var (agent, position) in agents)
            {
                var expected = food.Where(f => math.distance(f.Value, position) <= range)
                    .OrderBy(f => math.distancesq(f.Value, position)).ThenBy(f => f.Key)
                    .Take(AgentPerceptionSystem.MaxPerKind).Select(f => f.Key).ToArray();
                Assert.That(SeenIds(agent, PerceptKind.Food), Is.EqualTo(expected));
            }
        }

        [Test]
        public void Percepts_DoNotDependOnCreationOrder()
        {
            List<AgentPercept> Perceive(IEnumerable<uint> foodOrder)
            {
                using var world = AgentTestWorld.Create();
                var agent = AgentTestWorld.AddAgent(world.EntityManager, 1u);
                foreach (uint id in foodOrder)
                    AgentTestWorld.AddFood(world.EntityManager, id, new float2(3f, id % 2 == 0 ? 1f : -1f)); // ties
                AgentTestWorld.Run(world, 1);
                var list = new List<AgentPercept>();
                foreach (var percept in world.EntityManager.GetBuffer<AgentPercept>(agent, true))
                    list.Add(percept);
                return list;
            }

            var ids = new uint[] { 1, 2, 3, 4, 5, 6 };
            Assert.That(Perceive(ids.Reverse()), Is.EqualTo(Perceive(ids)));
        }

        [Test]
        public void PositionNoise_GrowsWithDistance()
        {
            AgentTestWorld.Disable<AgentModulationSystem>(m_World); // hunger would sharpen its sight of food
            var agent = AgentTestWorld.AddAgent(m_Em, 1u);
            AgentTestWorld.AddFood(m_Em, 1u, new float2(2f, 0f)); // expected error 0.1
            AgentTestWorld.AddFood(m_Em, 2u, new float2(8f, 0f)); // expected error 0.4
            var truth = new[] { new float2(2f, 0f), new float2(8f, 0f) };
            var squares = new double[2];
            const int steps = 2000;
            for (int step = 0; step < steps; step++)
            {
                AgentTestWorld.Run(m_World, 1, step);
                foreach (var percept in Percepts(agent))
                    squares[percept.Id - 1] += math.lengthsq(percept.Position - truth[percept.Id - 1]);
            }

            Assert.That(math.sqrt(squares[0] / steps / 2), Is.EqualTo(0.1).Within(0.005));
            Assert.That(math.sqrt(squares[1] / steps / 2), Is.EqualTo(0.4).Within(0.02));
        }

        [Test]
        public void WorldBeliefs_BecomeMoreAccurateThanPercepts()
        {
            var agent = AgentTestWorld.AddAgent(m_Em, 1u);
            var truth = new float2(8f, 2f);
            AgentTestWorld.AddFood(m_Em, 1u, truth);

            AgentTestWorld.Run(m_World, 120);

            var belief = Beliefs(agent).Single();
            float perceptSd = math.sqrt(Percepts(agent).Single().Variance);
            Assert.That(math.sqrt(belief.Variance), Is.LessThan(perceptSd / 4f), "confidence");
            Assert.That(math.distance(belief.Position, truth), Is.LessThan(perceptSd / 2f), "accuracy");
        }

        [Test]
        public void WorldBeliefs_OutliveThePerceptAndForgetMovingThingsFirst()
        {
            var agent = AgentTestWorld.AddAgent(m_Em, 1u);
            AgentTestWorld.AddFood(m_Em, 1u, new float2(4f, 0f));
            AgentTestWorld.AddAgent(m_Em, 2u, new float2(4f, 1f));
            int step = AgentTestWorld.Run(m_World, 60);
            float2 remembered = Beliefs(agent).Single(b => b.Kind == PerceptKind.Food).Position;

            // Look away.
            var transform = m_Em.GetComponentData<LocalTransform>(agent);
            transform.Rotation = AgentMovementSystem.Facing(new float2(-1f, 0f));
            m_Em.SetComponentData(agent, transform);

            step = AgentTestWorld.Run(m_World, 60, step);
            Assert.That(Percepts(agent), Is.Empty);
            Assert.That(Beliefs(agent).Count, Is.EqualTo(2), "remembers both after a second");

            AgentTestWorld.Run(m_World, 300, step);
            var left = Beliefs(agent).Single();
            Assert.That(left.Kind, Is.EqualTo(PerceptKind.Food), "forgets the agent, which may have moved");
            Assert.That(left.Position, Is.EqualTo(remembered));
        }

        [Test]
        public void WorldBeliefs_AboutThingsThatVanishInPlainView_AreDropped()
        {
            var agent = AgentTestWorld.AddAgent(m_Em, 1u);
            var seen = AgentTestWorld.AddFood(m_Em, 1u, new float2(4f, 0f));
            AgentTestWorld.AddFood(m_Em, 2u, new float2(4f, 2f));
            int step = AgentTestWorld.Run(m_World, 60);
            var behind = new AgentWorldBelief
            {
                Id = 3u, Kind = PerceptKind.Food, Position = new float2(-4f, 0f), Variance = 0.01f
            };
            m_Em.GetBuffer<AgentWorldBelief>(agent).Add(behind);

            m_Em.DestroyEntity(seen);
            AgentTestWorld.Run(m_World, 1, step);

            Assert.That(Beliefs(agent).Select(b => b.Id), Is.EquivalentTo(new[] { 2u, 3u }),
                "keeps what it still sees and what it can't check");
        }

        [Test]
        public void WorldBeliefs_KeepThingsHiddenBehindTheLimitOfAttention()
        {
            var agent = AgentTestWorld.AddAgent(m_Em, 1u);
            AgentTestWorld.AddFood(m_Em, 9u, new float2(8f, 0f));
            int step = AgentTestWorld.Run(m_World, 60);
            for (uint id = 1; id <= 4; id++)
                AgentTestWorld.AddFood(m_Em, id, new float2(2f, 0.2f * id));

            AgentTestWorld.Run(m_World, 60, step);

            Assert.That(SeenIds(agent, PerceptKind.Food), Has.No.Member(9u));
            Assert.That(Beliefs(agent).Select(b => b.Id), Has.Member(9u));
        }

        [Test]
        public void PlaceBeliefs_KnowWhatWasInViewAndGoOutOfDate()
        {
            var agent = AgentTestWorld.AddAgent(m_Em, 1u); // faces +X
            AgentTestWorld.Run(m_World, 1);
            var places = m_Em.GetBuffer<AgentPlaceBelief>(agent, true);

            float Unknown(float x, float time)
            {
                int2 cell = AgentPlaceBelief.CellOf(new float2(x, 5f));
                return places[cell.y * AgentPlaceBelief.CellsPerSide + cell.x].Uncertainty(time);
            }

            Assert.That(Unknown(5f, AgentTestWorld.Dt), Is.EqualTo(0f).Within(1e-3f), "in view");
            Assert.That(Unknown(-5f, AgentTestWorld.Dt), Is.EqualTo(1f).Within(1e-3f), "behind");
            Assert.That(Unknown(5f, AgentPlaceBelief.OutdatedTime), Is.EqualTo(1f - math.exp(-1f)).Within(1e-3f));
        }

        [Test]
        public void WorldBeliefs_WhenFull_ReplaceTheLeastCertain()
        {
            var agent = AgentTestWorld.AddAgent(m_Em, 1u);
            var beliefs = m_Em.GetBuffer<AgentWorldBelief>(agent);
            for (uint id = 1; id <= AgentWorldBeliefSystem.CapacityPerKind; id++)
                beliefs.Add(new AgentWorldBelief { Id = id, Kind = PerceptKind.Food, Variance = id == 3u ? 2f : 1f });
            beliefs.Add(new AgentWorldBelief { Id = 1u, Kind = PerceptKind.Danger, Variance = 3f });

            AgentWorldBeliefSystem.Correct(
                beliefs, new AgentPercept { Id = 50u, Kind = PerceptKind.Food, Variance = 0.1f });

            var foodIds = Beliefs(agent).Where(b => b.Kind == PerceptKind.Food).Select(b => b.Id).ToArray();
            Assert.That(foodIds, Is.EquivalentTo(new[] { 1u, 2u, 50u, 4u, 5u, 6u, 7u, 8u }));
            Assert.That(Beliefs(agent).Count(b => b.Kind == PerceptKind.Danger), Is.EqualTo(1));
        }
    }
}
