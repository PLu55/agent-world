using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    // A population whose bodies differ from what the fixed body model expects:
    // they grow hungry faster, tire more from walking and recover faster. For
    // comparing agents with fixed and with learned models.
    static class LearningScenario
    {
        public static readonly AgentMetabolism UnusualBody = new AgentMetabolism
        {
            HungerRate = 0.03f, EnergyDecay = 0.01f, WalkingCost = 0.03f, RestRecovery = 0.06f
        };

        public static readonly AgentModels Learned = new AgentModels
        {
            Body = ModelKind.Learned, World = ModelKind.Learned, Habits = ModelKind.Learned
        };

        // Average imbalance of the true bodies over the run. Lower is better.
        public static double Run(AgentModels models, uint seed, int seconds, out ulong checksum)
        {
            using var world = AgentTestWorld.Create(acting: true);
            var em = world.EntityManager;
            var environment = world.CreateSystemManaged<EnvironmentSystemGroup>();
            environment.AddSystemToUpdateList(world.CreateSystem<ResourceGrowthSystem>());
            var rng = new Random(seed);
            for (uint id = 1; id <= 890; id++)
            {
                var food = AgentTestWorld.AddFood(em, id, rng.NextFloat2(-190f, 190f));
                em.SetComponentData(food, new Resource { Amount = 1f, Capacity = 1f, GrowthRate = 0.2f });
            }
            for (uint id = 1; id <= 180; id++)
                AgentTestWorld.AddDanger(em, id, rng.NextFloat2(-190f, 190f));
            for (uint id = 1; id <= 50; id++)
            {
                var agent = AgentTestWorld.AddAgent(em, id, rng.NextFloat2(-190f, 190f));
                em.SetComponentData(agent, new AgentMovement { Speed = 1f });
                em.SetComponentData(agent, UnusualBody);
                em.SetComponentData(agent, models);
            }

            using var query = em.CreateEntityQuery(typeof(AgentBody));
            double sum = 0.0;
            int samples = 0;
            for (int step = 0; step < 60 * seconds; step++)
            {
                environment.Update();
                AgentTestWorld.Run(world, 1, step);
                if (step % 60 != 0)
                    continue;
                using var bodies = query.ToComponentDataArray<AgentBody>(Allocator.Temp);
                foreach (var body in bodies)
                {
                    sum += AgentAffectSystem.Imbalance(new float3(body.Hunger, body.Energy, body.Integrity),
                        AgentTestWorld.Expected.Baseline, AgentTestWorld.Expected.Weight);
                    samples++;
                }
            }
            checksum = SimulationChecksum.Compute(em, out _, out _);
            return sum / samples;
        }
    }
}
