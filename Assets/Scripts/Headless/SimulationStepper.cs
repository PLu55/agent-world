using Unity.Core;
using Unity.Entities;

namespace AgentWorld
{
    // Runs exact numbers of fixed steps, independent of real time. While it
    // exists, the world's own frame updates do not advance the simulation.
    public class SimulationStepper
    {
        readonly World m_World;
        readonly FixedStepSimulationSystemGroup m_Group;
        readonly float m_Timestep;

        public int StepsDone { get; private set; }

        public SimulationStepper(World world)
        {
            m_World = world;
            m_Group = world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            m_Timestep = m_Group.Timestep;
            m_Group.RateManager = null; // one group update = one step
            m_Group.Enabled = false;
        }

        public void Run(int steps)
        {
            m_Group.Enabled = true;
            for (int i = 0; i < steps; i++)
            {
                StepsDone++;
                m_World.PushTime(new TimeData(StepsDone * (double)m_Timestep, m_Timestep));
                m_Group.Update();
                m_World.PopTime();
            }
            m_Group.Enabled = false;
        }
    }
}
