using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld.Tests
{
    // Builds worlds that run every agent system, and agents with typical values.
    static class AgentTestWorld
    {
        public const float Dt = 1f / 60f;
        public const float NoiseSd = 0.05f;

        public static readonly AgentBodyExpectation Expected = new AgentBodyExpectation
        {
            Value = new float3(0f, 0.8f, 1f), Baseline = new float3(0f, 0.8f, 1f), Weight = new float3(1f, 1f, 5f)
        };

        public static AgentSimulationSystemGroup AddAgentSystems(World world)
        {
            var group = world.CreateSystemManaged<AgentSimulationSystemGroup>();
            group.AddSystemToUpdateList(world.CreateSystem<AgentSpawnSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentRandomSeedingSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentFeaturesSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<SpatialIndexSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentMetabolismSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentHarmSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentInteroceptionSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentReflexSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentPerceptionSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentWorldBeliefSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentBodyBeliefSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentAffectSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentInterventionSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentModulationSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentMemorySystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentLearningSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentActionSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentMovementSystem>());
            group.AddSystemToUpdateList(world.CreateSystem<AgentEatingSystem>());
            group.SortSystems();
            return group;
        }

        // Unless they act, agents stay where the test puts them.
        public static World Create(uint seed = 7u, bool acting = false)
        {
            var world = new World("AgentTestWorld");
            AddAgentSystems(world);
            world.EntityManager.CreateSingleton(new SimulationConfig { Seed = seed });
            if (!acting)
                Disable<AgentActionSystem>(world);
            return world;
        }

        public static void Disable<T>(World world) where T : unmanaged, ISystem
        {
            world.Unmanaged.ResolveSystemStateRef(world.GetExistingSystem<T>()).Enabled = false;
        }

        // Runs steps and returns the number of the next one.
        public static int Run(World world, int steps, int firstStep = 0)
        {
            var group = world.GetExistingSystemManaged<AgentSimulationSystemGroup>();
            for (int i = firstStep; i < firstStep + steps; i++)
            {
                world.SetTime(new TimeData((i + 1) * (double)Dt, Dt));
                group.Update();
            }
            world.EntityManager.CompleteAllTrackedJobs();
            return firstStep + steps;
        }

        // A resting agent that faces +X.
        public static Entity AddAgent(EntityManager em, uint id, float2 position = default)
        {
            var agent = em.CreateEntity(typeof(AgentRandom), typeof(AgentEmotion),
                typeof(AgentPercept), typeof(AgentWorldBelief), typeof(AgentPlaceBelief), typeof(AgentAction),
                typeof(AgentCurrentEvent), typeof(AgentEvent),
                typeof(AgentModels), typeof(AgentLearner), typeof(AgentWeight));
            AgentNetworks.Initialize(em.GetBuffer<AgentWeight>(agent));
            AgentPlaceBelief.Initialize(em.GetBuffer<AgentPlaceBelief>(agent));
            em.AddComponentData(agent, new AgentId { Value = id });
            em.AddComponentData(agent, LocalTransform.FromPositionRotation(
                new float3(position.x, 1f, position.y), AgentMovementSystem.Facing(new float2(1f, 0f))));
            em.AddComponentData(agent, new AgentMovement());
            em.AddComponentData(agent, AgentMood.Neutral);
            em.AddComponentData(agent, AgentModulation.Neutral);
            em.AddComponentData(agent, AgentMetabolism.Typical);
            em.AddComponentData(agent, new AgentBody { Energy = 0.8f, Integrity = 1f, EnergyStore = 0.5f });
            em.AddComponentData(agent, new AgentBodySignals { NoiseSd = NoiseSd });
            em.AddComponentData(agent, Expected);
            em.AddComponentData(agent, new AgentBodyBelief
            {
                Mean = Expected.Value, Precision = 25f, SignalPrecision = 1f / (NoiseSd * NoiseSd)
            });
            em.AddComponentData(agent, new AgentInjuryBelief { Mean = 1f, Variance = 0.04f });
            em.AddComponentData(agent, new AgentPerception
            {
                Range = 10f, CosHalfFieldOfView = 0f, AttentionPerKind = 4, PositionNoise = 0.05f
            });
            return agent;
        }

        public static Entity AddFood(EntityManager em, uint id, float2 position)
        {
            var food = em.CreateEntity();
            em.AddComponentData(food, new ResourceId { Value = id });
            em.AddComponentData(food, new Resource { Kind = ResourceKind.Food, Amount = 1f, Capacity = 1f });
            em.AddComponentData(food, LocalTransform.FromPosition(position.x, 0f, position.y));
            return food;
        }

        public static Entity AddDanger(EntityManager em, uint id, float2 position, float radius = 1.5f)
        {
            var danger = em.CreateEntity();
            em.AddComponentData(danger, new DangerId { Value = id });
            em.AddComponentData(danger, new Danger { Radius = radius, HarmRate = 0.1f });
            em.AddComponentData(danger, LocalTransform.FromPosition(position.x, 0f, position.y));
            return danger;
        }
    }
}
