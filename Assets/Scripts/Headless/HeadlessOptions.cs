using System;
using System.Globalization;

namespace AgentWorld
{
    // Command line of a headless run: -simSteps <count> [-simSeed <seed>].
    public struct HeadlessOptions
    {
        public const string StepsArgument = "-simSteps";
        public const string SeedArgument = "-simSeed";

        public int Steps;
        public uint? Seed;  // null = keep the scene's seed

        // Returns false when the command line does not ask for a headless run.
        // Throws ArgumentException when it asks for one incorrectly.
        public static bool TryParse(string[] args, out HeadlessOptions options)
        {
            options = default;
            string steps = Value(args, StepsArgument);
            string seed = Value(args, SeedArgument);
            if (steps == null && seed == null)
                return false;

            if (steps == null)
                throw new ArgumentException($"{SeedArgument} needs {StepsArgument}.");
            if (!int.TryParse(steps, NumberStyles.None, CultureInfo.InvariantCulture, out options.Steps)
                || options.Steps == 0)
                throw new ArgumentException($"{StepsArgument} must be a positive whole number, not '{steps}'.");

            if (seed != null)
            {
                if (!uint.TryParse(seed, NumberStyles.None, CultureInfo.InvariantCulture, out uint value))
                    throw new ArgumentException($"{SeedArgument} must be a whole number from 0 to {uint.MaxValue}, not '{seed}'.");
                options.Seed = value;
            }
            return true;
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
