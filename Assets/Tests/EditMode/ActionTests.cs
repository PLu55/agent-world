using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    // Prediction, choice and the actions themselves.
    public class ActionTests
    {
        World m_World;
        EntityManager m_Em;

        [SetUp]
        public void SetUp()
        {
            m_World = AgentTestWorld.Create(acting: true);
            m_Em = m_World.EntityManager;
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
        }

        Entity AddWalker(uint id, float hunger = 0f, float energy = 0.8f, float2 position = default)
        {
            var agent = AgentTestWorld.AddAgent(m_Em, id, position);
            m_Em.SetComponentData(agent, new AgentMovement { Speed = 1f });
            SetBody(agent, hunger, energy);
            return agent;
        }

        // Gives the agent a body and lets it know about it.
        void SetBody(Entity agent, float hunger, float energy)
        {
            var body = new AgentBody { Hunger = hunger, Energy = energy, Integrity = 1f, EnergyStore = 0.5f };
            m_Em.SetComponentData(agent, body);
            var belief = m_Em.GetComponentData<AgentBodyBelief>(agent);
            belief.Mean = new float3(hunger, energy, 1f);
            belief.Precision = 1e4f;
            m_Em.SetComponentData(agent, belief);
        }

        AgentBody Body(Entity agent) => m_Em.GetComponentData<AgentBody>(agent);
        AgentAction Action(Entity agent) => m_Em.GetComponentData<AgentAction>(agent);
        float2 Position(Entity agent) => m_Em.GetComponentData<LocalTransform>(agent).Position.xz;

        static ActionContext Context(float hunger, float energy, params AgentWorldBelief[] world)
        {
            return new ActionContext
            {
                Speed = 1f, Body = new float3(hunger, energy, 1f),
                SetPoint = AgentTestWorld.Expected.Baseline, Weight = AgentTestWorld.Expected.Weight,
                World = new NativeArray<AgentWorldBelief>(world, Allocator.Temp),
                Modulation = AgentModulation.Neutral
            };
        }

        static ActionOption Go(AgentActionKind kind, float2 target, float food = 0f, float information = 0f)
        {
            return new ActionOption
            {
                Kind = kind, Waypoint = target, Target = target, Food = food, Information = information
            };
        }

        static readonly AgentWorldBelief DangerAhead = new AgentWorldBelief
        {
            Id = 1u, Kind = PerceptKind.Danger, Position = new float2(4f, 0f), Radius = 1.5f, Variance = 0.0025f
        };

        [Test]
        public void Model_PrefersFoodWhenHungryAndNearerFood()
        {
            var hungry = Context(0.5f, 0.8f);
            float rest = ActionModel.ExpectedFreeEnergy(Go(AgentActionKind.Rest, 0f), hungry);
            float near = ActionModel.ExpectedFreeEnergy(Go(AgentActionKind.Eat, new float2(3f, 0f), 1f), hungry);
            float far = ActionModel.ExpectedFreeEnergy(Go(AgentActionKind.Eat, new float2(9f, 0f), 1f), hungry);
            float empty = ActionModel.ExpectedFreeEnergy(Go(AgentActionKind.Eat, new float2(3f, 0f), 0f), hungry);

            Assert.That(near, Is.LessThan(far));
            Assert.That(far, Is.LessThan(rest));
            Assert.That(empty, Is.GreaterThan(near));
        }

        [Test]
        public void Model_PrefersRestWhenTiredAndInformationWhenContent()
        {
            float Advantage(float energy) =>
                ActionModel.ExpectedFreeEnergy(Go(AgentActionKind.Rest, 0f), Context(0f, energy))
                - ActionModel.ExpectedFreeEnergy(
                    Go(AgentActionKind.Explore, new float2(10f, 0f), information: 2f), Context(0f, energy));

            Assert.That(Advantage(0.8f), Is.GreaterThan(0f), "rested: explore");
            Assert.That(Advantage(0.2f), Is.LessThan(0f), "tired: rest");
        }

        [Test]
        public void Model_ExpectsHarmOnlyOnWaysThroughADanger()
        {
            var context = Context(0f, 0.8f, DangerAhead);
            var food = new float2(8f, 0f);
            float through = ActionModel.ExpectedFreeEnergy(Go(AgentActionKind.Eat, food, 1f), context);
            var around = Go(AgentActionKind.Eat, food, 1f);
            around.Waypoint = ActionModel.Beside(DangerAhead, 0f, food, 1f);

            Assert.That(ActionModel.FindObstacle(0f, food, context.World), Is.EqualTo(0));
            Assert.That(ActionModel.FindObstacle(0f, new float2(0f, 8f), context.World), Is.EqualTo(-1));
            Assert.That(ActionModel.HarmProbability(new float2(4f, 1f), context), Is.EqualTo(1f));
            Assert.That(ActionModel.HarmProbability(around.Waypoint, context), Is.EqualTo(0f));
            Assert.That(ActionModel.ExpectedFreeEnergy(around, context), Is.LessThan(through));
        }

        [Test]
        public void Choice_FavoursBetterOptionsAndTheCurrentAction()
        {
            var context = Context(0.3f, 0.8f);
            var first = Go(AgentActionKind.Eat, new float2(3f, 0f), 1f);
            first.TargetId = 1u;
            var second = first; // equally good
            second.TargetId = 2u;

            int[] Count(AgentAction current)
            {
                var counts = new int[4]; // the last one is a short rest first
                for (int i = 0; i < 1000; i++)
                {
                    var options = new NativeList<ActionOption>(Allocator.Temp);
                    options.Add(first);
                    options.Add(second);
                    options.Add(Go(AgentActionKind.Rest, 0f)); // much worse
                    counts[AgentActionSystem.Choose(ref options, current, context, (i + 0.5f) / 1000f)]++;
                }
                return counts;
            }

            Assert.That(Count(default), Is.EqualTo(new[] { 500, 500, 0, 0 }).Within(1));
            var going = Count(new AgentAction { Kind = AgentActionKind.Eat, TargetId = 2u });
            Assert.That(going[1] / (float)going[0],
                Is.EqualTo(math.exp(AgentActionSystem.Persistence)).Within(1f));
        }

        [Test]
        public void HungryAgent_WalksToFoodAndEatsIt()
        {
            var agent = AddWalker(1u, hunger: 0.5f);
            var food = AgentTestWorld.AddFood(m_Em, 1u, new float2(5f, 2f));

            float lowest = 1f;
            for (int second = 0; second < 10; second++)
            {
                AgentTestWorld.Run(m_World, 60, second * 60);
                lowest = math.min(lowest, Body(agent).Hunger);
            }

            Assert.That(lowest, Is.LessThan(0.15f));
            Assert.That(m_Em.GetComponentData<Resource>(food).Amount, Is.LessThan(0.6f));
        }

        [Test]
        public void Eating_MovesFoodIntoTheBodiesOfAllEatersEqually()
        {
            AgentTestWorld.Disable<AgentActionSystem>(m_World);
            AgentTestWorld.Disable<AgentMetabolismSystem>(m_World);
            AgentTestWorld.Disable<AgentReflexSystem>(m_World);
            var food = AgentTestWorld.AddFood(m_Em, 5u, new float2(0.5f, 0f));
            m_Em.SetComponentData(food, new Resource { Amount = 0.3f, Capacity = 1f });
            var agents = new List<Entity>();
            for (uint id = 1; id <= 3; id++)
                agents.Add(AddWalker(id, hunger: 0.8f));
            var distant = AddWalker(4u, hunger: 0.8f, position: new float2(3f, 0f));
            var resting = AddWalker(5u, hunger: 0.8f);
            foreach (var eater in new[] { agents[0], agents[1], agents[2], distant })
                m_Em.SetComponentData(eater, new AgentAction { Kind = AgentActionKind.Eat, TargetId = 5u });

            AgentTestWorld.Run(m_World, 60); // each would eat 0.2, but there is less

            foreach (var agent in agents)
            {
                Assert.That(Body(agent).Hunger, Is.EqualTo(0.7f).Within(1e-4f));
                Assert.That(Body(agent).EnergyStore, Is.EqualTo(0.55f).Within(1e-4f));
            }
            Assert.That(Body(distant).Hunger, Is.EqualTo(0.8f));
            Assert.That(Body(resting).Hunger, Is.EqualTo(0.8f));
            Assert.That(m_Em.GetComponentData<Resource>(food).Amount, Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void CrowdedFood_IsLeftForOtherFood()
        {
            // More agents than any of them can notice, and food for them farther on.
            for (uint id = 1; id <= 20; id++)
                AddWalker(id, hunger: 0.6f);
            var crowded = AgentTestWorld.AddFood(m_Em, 1u, new float2(1f, 0f));
            m_Em.SetComponentData(crowded, new Resource { Amount = 1f, Capacity = 1f });
            for (uint id = 2; id <= 6; id++)
                AgentTestWorld.AddFood(m_Em, id, new float2(8f, 2f * id - 8f));

            AgentTestWorld.Run(m_World, 60 * 25);

            using var query = m_Em.CreateEntityQuery(typeof(AgentAction));
            using var actions = query.ToComponentDataArray<AgentAction>(Allocator.Temp);
            int waiting = 0;
            foreach (var action in actions)
                waiting += action.Kind == AgentActionKind.Eat && action.TargetId == 1u ? 1 : 0;
            Assert.That(waiting, Is.LessThan(5), "agents still waiting at the empty item");
        }

        [Test]
        public void ClumpBetweenTwoFoodItems_SplitsUpAndEats()
        {
            // Starts at the edge of the zone where the agents count each other as
            // rivals for the first item. They must not turn back and forth there.
            foreach (var (id, place) in new[] { (1u, new float2(1.4f, 0f)), (2u, new float2(-9f, 0f)) })
            {
                m_Em.SetComponentData(AgentTestWorld.AddFood(m_Em, id, place),
                    new Resource { Amount = 1f, Capacity = 1f, GrowthRate = 0.2f });
            }
            var environment = m_World.CreateSystemManaged<EnvironmentSystemGroup>();
            environment.AddSystemToUpdateList(m_World.CreateSystem<ResourceGrowthSystem>());
            for (uint id = 1; id <= 10; id++)
                AddWalker(id, hunger: 1f, energy: 0f);

            for (int step = 0; step < 60 * 120; step++)
            {
                environment.Update();
                AgentTestWorld.Run(m_World, 1, step);
            }

            using var query = m_Em.CreateEntityQuery(typeof(AgentBody));
            using var bodies = query.ToComponentDataArray<AgentBody>(Allocator.Temp);
            float mean = 0f;
            foreach (var body in bodies)
                mean += body.Hunger / bodies.Length;
            TestContext.WriteLine($"mean hunger {mean:F2}");
            Assert.That(mean, Is.LessThan(0.5f));
        }

        [Test]
        public void Eating_StopsWhenFull()
        {
            AgentTestWorld.Disable<AgentActionSystem>(m_World);
            var food = AgentTestWorld.AddFood(m_Em, 1u, 0f);
            var agent = AddWalker(1u, hunger: 0.1f);
            m_Em.SetComponentData(agent, new AgentAction { Kind = AgentActionKind.Eat, TargetId = 1u });

            AgentTestWorld.Run(m_World, 60 * 5);

            // Eats what it was hungry for and what it became hungry for since.
            Assert.That(Body(agent).Hunger, Is.LessThan(0.005f));
            Assert.That(m_Em.GetComponentData<Resource>(food).Amount, Is.EqualTo(0.8f).Within(0.01f));
        }

        [TestCase(0.5f, 0.6f)]
        [TestCase(0.95f, 1f)] // stops at capacity
        public void Food_GrowsBack(float amount, float expected)
        {
            var food = new Resource { Amount = amount, Capacity = 1f, GrowthRate = 0.2f };
            Assert.That(ResourceGrowthSystem.Step(food, 0.5f), Is.EqualTo(expected).Within(1e-6f));
        }

        [Test]
        public void TiredAgent_RestsAndRecovers()
        {
            var agent = AddWalker(1u, energy: 0.2f);
            var body = Body(agent);
            body.EnergyStore = 0f; // no reflex
            m_Em.SetComponentData(agent, body);

            AgentTestWorld.Run(m_World, 60 * 5);

            Assert.That(Action(agent).Kind, Is.EqualTo(AgentActionKind.Rest));
            Assert.That(Body(agent).Energy, Is.EqualTo(0.3f).Within(0.03f));
        }

        [Test]
        public void ContentAgent_ExploresNewPlaces()
        {
            var agent = AddWalker(1u, energy: 0.4f);
            int Seen()
            {
                int seen = 0;
                foreach (var place in m_Em.GetBuffer<AgentPlaceBelief>(agent, true))
                    seen += place.LastSeen >= 0f ? 1 : 0;
                return seen;
            }

            int step = AgentTestWorld.Run(m_World, 1);
            int before = Seen();
            AgentTestWorld.Run(m_World, 60 * 20, step);
            Assert.That(Seen(), Is.GreaterThan(before + 1));
        }

        [Test]
        public void Agent_LeavesADangerItIsIn([Values(true, false)] bool visible)
        {
            var agent = AddWalker(1u, energy: 0.4f);
            var places = m_Em.GetBuffer<AgentPlaceBelief>(agent);
            for (int i = 0; i < places.Length; i++)
                places[i] = new AgentPlaceBelief(); // seen just now, so nothing to explore
            AgentTestWorld.AddDanger(m_Em, 1u, new float2(visible ? 0.3f : -0.3f, 0f));
            bool fled = false;
            for (int step = 0; step < 60 * 5; step++)
            {
                AgentTestWorld.Run(m_World, 1, step);
                fled |= Action(agent).Kind == AgentActionKind.Flee;
            }

            Assert.That(math.distance(Position(agent), new float2(visible ? 0.3f : -0.3f, 0f)), Is.GreaterThan(1.5f));
            Assert.That(Body(agent).Integrity, Is.GreaterThan(0.6f));
            // From a danger it can't see, any way out will do.
            Assert.That(fled || !visible, Is.True);
        }

        [Test]
        public void Agent_WalksAroundADangerOnItsWayToFood()
        {
            for (uint id = 1; id <= 20; id++)
                AddWalker(id, hunger: 0.5f);
            AgentTestWorld.AddDanger(m_Em, 1u, new float2(4f, 0f));
            AgentTestWorld.AddFood(m_Em, 1u, new float2(8f, 0f));

            using var query = m_Em.CreateEntityQuery(typeof(AgentBody));
            var lowest = 1f;
            for (int second = 0; second < 15; second++)
            {
                AgentTestWorld.Run(m_World, 60, second * 60);
                using var bodies = query.ToComponentDataArray<AgentBody>(Allocator.Temp);
                foreach (var body in bodies)
                    lowest = math.min(lowest, body.Integrity);
            }

            TestContext.WriteLine($"lowest integrity {lowest:F3}");
            Assert.That(lowest, Is.GreaterThan(0.95f)); // straight through costs about 0.3
        }

        [Test]
        public void EnergySetPoint_RisesWhileWalkingAndReleasesEnergyEarly()
        {
            var walker = AddWalker(1u);
            var expected = AgentTestWorld.Expected;
            Assert.That(m_Em.GetComponentData<AgentBodyExpectation>(walker).Value.y, Is.EqualTo(0.8f));

            int step = AgentTestWorld.Run(m_World, 60 * 4);
            Assert.That(Action(walker).Kind, Is.EqualTo(AgentActionKind.Explore));
            Assert.That(m_Em.GetComponentData<AgentBodyExpectation>(walker).Value.y, Is.GreaterThan(0.86f));
            Assert.That(m_Em.GetComponentData<AgentBodyExpectation>(walker).Baseline, Is.EqualTo(expected.Baseline));
            Assert.That(Body(walker).EnergyStore, Is.LessThan(0.46f));

            // Without the shift, the reflex would only react to noise and the small loss so far.
            SetBody(walker, 0f, 0.2f);
            AgentTestWorld.Run(m_World, 60 * 3, step);
            Assert.That(Action(walker).Kind, Is.EqualTo(AgentActionKind.Rest));
            Assert.That(m_Em.GetComponentData<AgentBodyExpectation>(walker).Value.y, Is.EqualTo(0.8f).Within(0.03f));
        }

        [Test]
        public void Choice_CannotSeeTheBodyExceptThroughBeliefs()
        {
            AgentAction Act(float trueHunger)
            {
                using var world = AgentTestWorld.Create(acting: true);
                AgentTestWorld.Disable<AgentInteroceptionSystem>(world);
                var em = world.EntityManager;
                var agent = AgentTestWorld.AddAgent(em, 1u);
                em.SetComponentData(agent, new AgentMovement { Speed = 1f });
                em.SetComponentData(agent, new AgentBody { Hunger = trueHunger, Energy = 0.5f, Integrity = 1f });
                AgentTestWorld.AddFood(em, 1u, new float2(8f, 0f));
                AgentTestWorld.Run(world, 60);
                return em.GetComponentData<AgentAction>(agent);
            }

            Assert.That(Act(1f), Is.EqualTo(Act(0f)));
        }

        // The milestone's goal: a population that lives from scattered food
        // among dangers, for ten minutes of simulated time, in four worlds.
        [Test]
        public void Population_KeepsItsBodiesInRange()
        {
            double3 sum = 0.0;
            int samples = 0, hungry = 0, hurt = 0, tired = 0;
            int still = 0;
            var kinds = new int[5];
            foreach (uint seed in new[] { 3u, 11u, 12u, 13u }) // one world alone depends much on luck
            {
                TearDown();
                SetUp();
                var environment = m_World.CreateSystemManaged<EnvironmentSystemGroup>();
                environment.AddSystemToUpdateList(m_World.CreateSystem<ResourceGrowthSystem>());
                var rng = new Unity.Mathematics.Random(seed);
                for (uint id = 1; id <= 890; id++)
                {
                    var food = AgentTestWorld.AddFood(m_Em, id, rng.NextFloat2(-190f, 190f));
                    m_Em.SetComponentData(food, new Resource { Amount = 1f, Capacity = 1f, GrowthRate = 0.2f });
                }
                for (uint id = 1; id <= 180; id++)
                    AgentTestWorld.AddDanger(m_Em, id, rng.NextFloat2(-190f, 190f));
                for (uint id = 1; id <= 50; id++)
                    AddWalker(id, position: rng.NextFloat2(-190f, 190f));

                using var query = m_Em.CreateEntityQuery(typeof(AgentBody), typeof(AgentAction), typeof(AgentMovement));
                for (int step = 0; step < 60 * 600; step++)
                {
                    environment.Update();
                    AgentTestWorld.Run(m_World, 1, step);
                    if (step % 60 != 0)
                        continue;
                    using var bodies = query.ToComponentDataArray<AgentBody>(Allocator.Temp);
                    using var actions = query.ToComponentDataArray<AgentAction>(Allocator.Temp);
                    using var moves = query.ToComponentDataArray<AgentMovement>(Allocator.Temp);
                    for (int i = 0; i < bodies.Length; i++, samples++)
                    {
                        sum += new double3(bodies[i].Hunger, bodies[i].Energy, bodies[i].Integrity);
                        hungry += bodies[i].Hunger > 0.7f ? 1 : 0;
                        tired += bodies[i].Energy < 0.3f ? 1 : 0;
                        hurt += bodies[i].Integrity < 0.5f ? 1 : 0;
                        still += moves[i].Direction.Equals(default) && actions[i].Eaten < 0.001f ? 1 : 0;
                        kinds[(int)actions[i].Kind]++;
                    }
                }
            }

            double3 mean = sum / samples;
            TestContext.WriteLine($"mean hunger {mean.x:F3}, energy {mean.y:F3}, integrity {mean.z:F3}; "
                + $"hungry {100.0 * hungry / samples:F2}%, tired {100.0 * tired / samples:F2}%, hurt {100.0 * hurt / samples:F2}%; "
                + $"resting {100.0 * still / samples:F0}%, rest {100.0 * kinds[1] / samples:F0}%, eat {100.0 * kinds[2] / samples:F0}%, "
                + $"explore {100.0 * kinds[3] / samples:F0}%, flee {100.0 * kinds[4] / samples:F1}%");
            Assert.That(hungry, Is.LessThan(0.02 * samples), "hunger above 0.7");
            Assert.That(tired, Is.LessThan(0.02 * samples), "energy below 0.3");
            Assert.That(hurt, Is.LessThan(0.02 * samples), "integrity below 0.5");
        }
    }
}
