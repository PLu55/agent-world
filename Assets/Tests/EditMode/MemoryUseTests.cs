using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;

namespace AgentWorld.Tests
{
    // Long runs take many steps in one frame, and temporary memory on the main
    // thread is only released when the frame ends. Steps must not leave any.
    public class MemoryUseTests
    {
        // Temporary memory is handed out from one end of a block to the other.
        static unsafe long NextTemporaryAddress() =>
            (long)new NativeArray<byte>(16, Allocator.Temp).GetUnsafePtr();

        [Test]
        public void Steps_LeaveNoTemporaryMemoryBehind()
        {
            using var world = AgentTestWorld.Create(acting: true);
            var em = world.EntityManager;
            var rng = new Random(3u);
            for (uint id = 1; id <= 50; id++)
                AgentTestWorld.AddFood(em, id, rng.NextFloat2(-40f, 40f));
            for (uint id = 1; id <= 50; id++)
            {
                var agent = AgentTestWorld.AddAgent(em, id, rng.NextFloat2(-40f, 40f));
                em.SetComponentData(agent, new AgentMovement { Speed = 1f });
                em.SetComponentData(agent, LearningScenario.Learned);
            }
            int step = AgentTestWorld.Run(world, 60);

            // The median, because a full block makes one step jump to another.
            var used = new long[21];
            for (int i = 0; i < used.Length; i++)
            {
                long before = NextTemporaryAddress();
                step = AgentTestWorld.Run(world, 1, step);
                used[i] = math.abs(NextTemporaryAddress() - before);
            }
            System.Array.Sort(used);
            TestContext.WriteLine($"{used[10]} bytes per step");

            Assert.That(used[10], Is.LessThan(1000));
        }
    }
}
