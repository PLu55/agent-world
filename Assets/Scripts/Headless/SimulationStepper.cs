using System;
using Unity.Core;
using Unity.Entities;

namespace AgentWorld
{
    // Runs exact numbers of fixed steps, independent of real time. Until it is
    // disposed, the world's own frame updates do not advance the simulation.
    public sealed class SimulationStepper : IDisposable
    {
        readonly World m_World;
        readonly FixedStepSimulationSystemGroup m_Group;
        readonly IRateManager m_RateManager;

        public int StepsDone { get; private set; }
        public float Timestep { get; } // seconds

        public SimulationStepper(World world)
        {
            m_World = world;
            m_Group = world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            Timestep = m_Group.Timestep;
            m_RateManager = m_Group.RateManager;
            m_Group.RateManager = null; // one group update = one step
            m_Group.Enabled = false;
        }

        public void Run(int steps)
        {
            m_Group.Enabled = true;
            for (int i = 0; i < steps; i++)
            {
                StepsDone++;
                m_World.PushTime(new TimeData(StepsDone * (double)Timestep, Timestep));
                m_Group.Update();
                m_World.PopTime();
            }
            m_Group.Enabled = false;
        }

        // Hands the simulation back to the world's frame updates.
        public void Dispose()
        {
            m_Group.RateManager = m_RateManager;
            m_Group.Enabled = true;
        }
    }
}
