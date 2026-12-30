using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Scenes;
using UnityEngine;

namespace AgentWorld
{
    // Runs a built player as a batch simulation when started with -simSteps:
    //   agent-world -batchmode -nographics -logFile - -simSteps 1000 -simSeed 42
    // Prints one result line and quits. Exit codes: 0 done, 1 failed, 2 bad arguments.
    public static class HeadlessRunner
    {
        const float LoadTimeoutSeconds = 60f;
        const int StepsPerFrame = 100; // lets per-frame memory be released on long runs

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartFromCommandLine()
        {
            if (Application.isEditor)
                return;

            HeadlessOptions options;
            try
            {
                if (!HeadlessOptions.TryParse(Environment.GetCommandLineArgs(), out options))
                    return;
            }
            catch (ArgumentException e)
            {
                Print(LogType.Error, e.Message);
                QuitAfterLoading(2);
                return;
            }
            Run(options);
        }

        static async void Run(HeadlessOptions options)
        {
            try
            {
                Application.runInBackground = true;
                var world = World.DefaultGameObjectInjectionWorld;
                // Created before the first frame, so no step runs before the seed is set.
                var stepper = new SimulationStepper(world);
                await WaitForSubScenes(world);

                var em = world.EntityManager;
                using var configs = em.CreateEntityQuery(typeof(SimulationConfig));
                var config = configs.GetSingleton<SimulationConfig>();
                config.Seed = options.Seed ?? config.Seed;
                configs.SetSingleton(config);

                while (stepper.StepsDone < options.Steps)
                {
                    stepper.Run(Math.Min(StepsPerFrame, options.Steps - stepper.StepsDone));
                    await Awaitable.NextFrameAsync();
                }

                ulong checksum = SimulationChecksum.Compute(em, out int agents, out int resources);
                Print(LogType.Log, $"seed={config.Seed} steps={stepper.StepsDone} agents={agents} resources={resources} checksum={checksum:x16}");
                Application.Quit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Application.Quit(1);
            }
        }

        // Quitting while a sub-scene is still streaming in can crash the player.
        static async void QuitAfterLoading(int exitCode)
        {
            try
            {
                await WaitForSubScenes(World.DefaultGameObjectInjectionWorld);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            Application.Quit(exitCode);
        }

        static async Awaitable WaitForSubScenes(World world)
        {
            using var scenes = world.EntityManager.CreateEntityQuery(
                typeof(SceneReference), typeof(RequestSceneLoaded));
            float deadline = Time.realtimeSinceStartup + LoadTimeoutSeconds;
            while (!AllLoaded(world, scenes))
            {
                if (Time.realtimeSinceStartup > deadline)
                    throw new TimeoutException("Timed out waiting for the sub-scenes to load.");
                await Awaitable.NextFrameAsync();
            }
        }

        static bool AllLoaded(World world, EntityQuery scenes)
        {
            using var entities = scenes.ToEntityArray(Allocator.Temp);
            foreach (var scene in entities)
            {
                if (!SceneSystem.IsSceneLoaded(world.Unmanaged, scene))
                    return false;
            }
            return entities.Length > 0;
        }

        static void Print(LogType type, string message)
        {
            Debug.LogFormat(type, LogOption.NoStacktrace, null, "[HeadlessRun] {0}", message);
        }
    }
}
