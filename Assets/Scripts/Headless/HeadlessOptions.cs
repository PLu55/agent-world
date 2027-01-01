using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace AgentWorld
{
    // Command line of a headless run:
    //   -simSteps <count> [-simSeed <seed>] [-simScene <name>]
    //   [-simRecord <file.csv> [-simRecordEvery <steps>]]
    //   [-simIntervene <state>=<value>[@<seconds>]]...
    public struct HeadlessOptions
    {
        public const string StepsArgument = "-simSteps";
        public const string SeedArgument = "-simSeed";
        public const string SceneArgument = "-simScene";
        public const string RecordArgument = "-simRecord";
        public const string RecordEveryArgument = "-simRecordEvery";
        public const string InterveneArgument = "-simIntervene";
        public const int DefaultRecordInterval = 60; // steps, one second

        public int Steps;
        public uint? Seed;            // null = keep the scene's seed
        public string Scene;          // null = the first scene of the build
        public string RecordPath;     // null = record nothing
        public int RecordInterval;    // steps between samples
        public AgentIntervention[] Interventions;
        public string[] InterventionTexts; // as given

        // Returns false when the command line does not ask for a headless run.
        // Throws ArgumentException when it asks for one incorrectly.
        public static bool TryParse(string[] args, out HeadlessOptions options)
        {
            options = default;
            string steps = Value(args, StepsArgument);
            if (steps == null)
            {
                foreach (string name in new[] { SeedArgument, SceneArgument, RecordArgument, RecordEveryArgument, InterveneArgument })
                {
                    if (Value(args, name) != null)
                        throw new ArgumentException($"{name} needs {StepsArgument}.");
                }
                return false;
            }
            options.Steps = ParseCount(StepsArgument, steps);

            string seed = Value(args, SeedArgument);
            if (seed != null)
            {
                if (!uint.TryParse(seed, NumberStyles.None, CultureInfo.InvariantCulture, out uint value))
                    throw new ArgumentException($"{SeedArgument} must be a whole number from 0 to {uint.MaxValue}, not '{seed}'.");
                options.Seed = value;
            }

            options.Scene = Value(args, SceneArgument);
            if (options.Scene == "")
                throw new ArgumentException($"{SceneArgument} needs the name of a scene.");

            options.RecordPath = Value(args, RecordArgument);
            if (options.RecordPath != null && Path.GetExtension(options.RecordPath) != ".csv")
                throw new ArgumentException($"{RecordArgument} needs the path of a .csv file, not '{options.RecordPath}'.");
            string interval = Value(args, RecordEveryArgument);
            if (interval != null && options.RecordPath == null)
                throw new ArgumentException($"{RecordEveryArgument} needs {RecordArgument}.");
            options.RecordInterval = interval == null ? DefaultRecordInterval : ParseCount(RecordEveryArgument, interval);

            var interventions = new List<AgentIntervention>();
            var texts = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] != InterveneArgument)
                    continue;
                string text = i + 1 < args.Length ? args[i + 1] : "";
                interventions.Add(ParseIntervention(text));
                texts.Add(text);
            }
            options.Interventions = interventions.ToArray();
            options.InterventionTexts = texts.ToArray();
            return true;
        }

        // <state>=<value>[@<seconds>], such as arousal=0.9@300.
        static AgentIntervention ParseIntervention(string text)
        {
            int equals = text.IndexOf('=');
            int at = text.IndexOf('@');
            string name = equals < 0 ? text : text.Substring(0, equals);
            string value = equals < 0 ? "" : text.Substring(equals + 1, (at > equals ? at : text.Length) - equals - 1);

            var intervention = new AgentIntervention();
            float min, max;
            switch (name)
            {
                case "signalNoise": intervention.Target = InterventionTarget.SignalNoise; min = 0f; max = 1000f; break;
                case "signalTrust": intervention.Target = InterventionTarget.SignalTrust; min = 1e-6f; max = 1000f; break;
                case "valence": intervention.Target = InterventionTarget.Valence; min = -1f; max = 1f; break;
                case "arousal": intervention.Target = InterventionTarget.Arousal; min = 0f; max = 1f; break;
                case "moodValence": intervention.Target = InterventionTarget.MoodValence; min = -1f; max = 1f; break;
                case "moodArousal": intervention.Target = InterventionTarget.MoodArousal; min = 0f; max = 1f; break;
                default:
                    throw new ArgumentException($"{InterveneArgument} needs <state>=<value>[@<seconds>] with a state of "
                        + $"signalNoise, signalTrust, valence, arousal, moodValence or moodArousal, not '{text}'.");
            }
            if (!TryParseFloat(value, out intervention.Value) || !(intervention.Value >= min && intervention.Value <= max))
                throw new ArgumentException($"{InterveneArgument} {name} must be a number from {min} to {max}, not '{value}'.");
            if (at >= 0 && (!TryParseFloat(text.Substring(at + 1), out intervention.Start)
                || !(intervention.Start >= 0f && intervention.Start < float.PositiveInfinity)))
                throw new ArgumentException($"{InterveneArgument} must start at 0 seconds or later, not '{text}'.");
            return intervention;
        }

        static bool TryParseFloat(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        static int ParseCount(string name, string text)
        {
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count == 0)
                throw new ArgumentException($"{name} must be a positive whole number, not '{text}'.");
            return count;
        }

        static string Value(string[] args, string name)
        {
            int index = Array.IndexOf(args, name);
            if (index < 0)
                return null;
            return index + 1 < args.Length ? args[index + 1] : "";
        }
    }
}
