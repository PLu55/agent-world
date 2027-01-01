using System;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace AgentWorld
{
    // Writes what goes on inside every agent to a CSV file: one row per agent
    // and sample, in id order. Only reads the simulation, so a recorded run
    // ends in the same state as one that is not.
    public sealed class SimulationRecorder : IDisposable
    {
        // body_*: the hidden truth. signal_*: what the body reports. belief_*: what
        // the agent believes. Affect, modulation and action follow. habit_*: the
        // learned value of each kind of action, 0 for agents without habits.
        public const string Header =
            "step,time,agent,x,z,action,target"
            + ",body_hunger,body_energy,body_integrity,body_store"
            + ",signal_hunger,signal_energy,signal_integrity"
            + ",belief_hunger,belief_energy,belief_integrity"
            + ",precision_hunger,precision_energy,precision_integrity"
            + ",setpoint_hunger,setpoint_energy,setpoint_integrity"
            + ",injury_probability,outlook"
            + ",valence,arousal,mood_valence,mood_arousal"
            + ",learning_gain,choice_precision,information_value"
            + ",attention_agents,attention_food,attention_dangers,reflex_gain"
            + ",known_agents,known_food,known_dangers,memories"
            + ",habit_rest,habit_eat,habit_explore,habit_flee";

        readonly EntityManager m_Em;
        readonly EntityQuery m_Agents;
        readonly TextWriter m_Writer;
        readonly StringBuilder m_Row = new StringBuilder(512);

        public int Interval { get; } // steps between samples

        public SimulationRecorder(EntityManager em, TextWriter writer, int interval)
        {
            m_Em = em;
            m_Writer = writer;
            Interval = interval;
            m_Agents = em.CreateEntityQuery(
                ComponentType.ReadOnly<AgentId>(), ComponentType.ReadOnly<LocalTransform>(),
                ComponentType.ReadOnly<AgentAction>(), ComponentType.ReadOnly<AgentBody>(),
                ComponentType.ReadOnly<AgentBodySignals>(), ComponentType.ReadOnly<AgentBodyBelief>(),
                ComponentType.ReadOnly<AgentBodyExpectation>(), ComponentType.ReadOnly<AgentInjuryBelief>(),
                ComponentType.ReadOnly<AgentEmotion>(), ComponentType.ReadOnly<AgentMood>(),
                ComponentType.ReadOnly<AgentModulation>(), ComponentType.ReadOnly<AgentModels>(),
                ComponentType.ReadOnly<AgentWorldBelief>(), ComponentType.ReadOnly<AgentEvent>(),
                ComponentType.ReadOnly<AgentWeight>());
            m_Writer.Write(Header + "\n");
        }

        public int StepsToNextSample(int stepsDone) => Interval - stepsDone % Interval;

        // Call after each batch of steps. Writes a sample when one is due.
        public void Update(int stepsDone, float timestep)
        {
            if (stepsDone % Interval == 0)
                Write(stepsDone, stepsDone * (double)timestep);
        }

        void Write(int step, double time)
        {
            m_Em.CompleteAllTrackedJobs();
            using var entities = m_Agents.ToEntityArray(Allocator.Temp);
            using var ids = m_Agents.ToComponentDataArray<AgentId>(Allocator.Temp);
            using var order = SimulationChecksum.OrderById(ids.Reinterpret<uint>());
            foreach (int i in order)
            {
                WriteAgent(step, time, ids[i].Value, entities[i]);
                m_Writer.Write(m_Row);
            }
        }

        void WriteAgent(int step, double time, uint id, Entity agent)
        {
            var position = m_Em.GetComponentData<LocalTransform>(agent).Position;
            var action = m_Em.GetComponentData<AgentAction>(agent);
            var body = m_Em.GetComponentData<AgentBody>(agent);
            var belief = m_Em.GetComponentData<AgentBodyBelief>(agent);
            var emotion = m_Em.GetComponentData<AgentEmotion>(agent);
            var mood = m_Em.GetComponentData<AgentMood>(agent);
            var modulation = m_Em.GetComponentData<AgentModulation>(agent);
            var world = m_Em.GetBuffer<AgentWorldBelief>(agent, true);
            var habits = new HabitModel
            {
                Kind = m_Em.GetComponentData<AgentModels>(agent).Habits,
                Weights = m_Em.GetBuffer<AgentWeight>(agent, true).AsNativeArray().Reinterpret<float>()
            };
            int3 known = 0; // by PerceptKind
            foreach (var thing in world)
                known[(int)thing.Kind]++;

            m_Row.Clear();
            m_Row.Append(step.ToString(CultureInfo.InvariantCulture));
            m_Row.Append(',').Append(time.ToString("0.###", CultureInfo.InvariantCulture));
            Add(id);
            Add(position.x);
            Add(position.z);
            m_Row.Append(',').Append(action.Kind.ToString());
            Add(action.TargetId);
            Add(new float3(body.Hunger, body.Energy, body.Integrity));
            Add(body.EnergyStore);
            Add(m_Em.GetComponentData<AgentBodySignals>(agent).Value);
            Add(belief.Mean);
            Add(belief.Precision);
            Add(m_Em.GetComponentData<AgentBodyExpectation>(agent).Value);
            Add(m_Em.GetComponentData<AgentInjuryBelief>(agent).Probability);
            Add(action.Outlook);
            Add(emotion.Valence);
            Add(emotion.Arousal);
            Add(mood.Valence);
            Add(mood.Arousal);
            Add(modulation.LearningGain);
            Add(modulation.ChoicePrecision);
            Add(modulation.InformationValue);
            Add(modulation.Attention);
            Add(modulation.ReflexGain);
            for (int i = 0; i < 3; i++)
                Add((uint)known[i]);
            Add((uint)m_Em.GetBuffer<AgentEvent>(agent, true).Length);
            float4 values = habits.Values(HabitModel.Situation(belief.Mean, position.xz, world));
            for (int i = 0; i < 4; i++)
                Add(values[i]);
            m_Row.Append('\n');
        }

        void Add(uint value) => m_Row.Append(',').Append(value.ToString(CultureInfo.InvariantCulture));
        void Add(float value) => m_Row.Append(',').Append(value.ToString("G6", CultureInfo.InvariantCulture));

        void Add(float3 value)
        {
            for (int i = 0; i < 3; i++)
                Add(value[i]);
        }

        public void Dispose()
        {
            m_Agents.Dispose();
            m_Writer.Dispose();
        }
    }

    // Describes a recorded run. Written beside the CSV file once the run is
    // done, so a recording without it is incomplete.
    [Serializable]
    public class RecordingInfo
    {
        public string scene;
        public uint seed;
        public int steps;
        public float timestep;
        public int interval;
        public int agents;
        public string[] interventions;
        public string checksum;

        public static string PathFor(string recording) => Path.ChangeExtension(recording, ".json");
    }
}
