using System;
using System.IO;
using Unity.Collections;
using Unity.Entities;
using Unity.Scenes;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AgentWorld
{
    // Runs a built player as a batch simulation when started with -simSteps:
    //   agent-world -batchmode -nographics -logFile - -simSteps 1000 -simSeed 42
    // Can also record the agents' inner states and intervene on them; see
    // HeadlessOptions. Prints one result line and quits. Exit codes: 0 done, 1 failed, 2 bad arguments.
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
                if (options.Scene != null && !Application.CanStreamedLevelBeLoaded(options.Scene))
                    throw new ArgumentException($"{HeadlessOptions.SceneArgument}: the build has no scene '{options.Scene}'.");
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
            SimulationRecorder recorder = null;
            try
            {
                Application.runInBackground = true;
                var world = World.DefaultGameObjectInjectionWorld;
                // Created before the first frame, so no step runs before the seed is set.
                var stepper = new SimulationStepper(world);
                await WaitForSubScenes(world);
                if (options.Scene != null && options.Scene != SceneManager.GetActiveScene().name)
                {
                    await SceneManager.LoadSceneAsync(options.Scene);
                    await WaitForSubScenes(world);
                }

                var em = world.EntityManager;
                using var configs = em.CreateEntityQuery(typeof(SimulationConfig));
                var config = configs.GetSingleton<SimulationConfig>();
                config.Seed = options.Seed ?? config.Seed;
                configs.SetSingleton(config);

                if (options.Interventions.Length > 0)
                {
                    var interventions = em.AddBuffer<AgentIntervention>(em.CreateEntity());
                    foreach (var intervention in options.Interventions)
                        interventions.Add(intervention);
                }
                if (options.RecordPath != null)
                {
                    // An old description must not vouch for an unfinished recording.
                    File.Delete(RecordingInfo.PathFor(options.RecordPath));
                    recorder = new SimulationRecorder(em, new StreamWriter(options.RecordPath), options.RecordInterval);
                }

                while (stepper.StepsDone < options.Steps)
                {
                    int steps = Math.Min(StepsPerFrame, options.Steps - stepper.StepsDone);
                    if (recorder != null)
                        steps = Math.Min(steps, recorder.StepsToNextSample(stepper.StepsDone));
                    stepper.Run(steps);
                    recorder?.Update(stepper.StepsDone, stepper.Timestep);
                    await Awaitable.NextFrameAsync();
                }

                ulong checksum = SimulationChecksum.Compute(em, out int agents, out int resources);
                if (recorder != null)
                {
                    recorder.Dispose();
                    recorder = null;
                    File.WriteAllText(RecordingInfo.PathFor(options.RecordPath), JsonUtility.ToJson(new RecordingInfo
                    {
                        scene = SceneManager.GetActiveScene().name, seed = config.Seed, steps = stepper.StepsDone,
                        timestep = stepper.Timestep, interval = options.RecordInterval, agents = agents,
                        interventions = options.InterventionTexts, checksum = checksum.ToString("x16")
                    }, true) + "\n");
                }
                Print(LogType.Log, $"seed={config.Seed} steps={stepper.StepsDone} agents={agents} resources={resources} checksum={checksum:x16}");
                Application.Quit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Application.Quit(1);
            }
            finally
            {
                recorder?.Dispose();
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
