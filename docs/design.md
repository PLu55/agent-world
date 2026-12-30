# Agent World design document

Dec 30, 2026 · PLux

> This is a copy. The original is the [Agent World design document](https://claude.ai/artifact/SpDpf8tdVHM5Svt4vVKPsS) on claude.ai. Edit the original first, then refresh this file.

## Overview

Agent World’s simulation core is in place: a spawned population of 1,000 agents with vitals, emotion state and movement, in a world with 200 food items, running on a fixed time step with seeded randomness, covered by 49 EditMode tests and 7 PlayMode tests. The project is an experimental Unity framework for simulating autonomous agents with perception, emotions, memory, learning, decision-making and social interaction. It is a simulation framework, not a conventional game.

Design goals, taken from the project’s `AGENTS.md`:

- Keep simulation separate from visualization, and allow runs with no visualization at all.
- Use data-oriented design: Unity Entities (ECS), Jobs and Burst.
- Make runs reproducible: simulation time independent of rendering time, and seeded stochastic processes.
- Make update order explicit through declared system dependencies.
- Keep cognitive models modular and replaceable.
- Avoid managed allocations in simulation loops.

## Technology and project setup

The project runs on Unity 6000.7.1f1 with the Universal Render Pipeline (URP) and the Entities 6.7 line. Versions below are as resolved in `Packages/packages-lock.json`.

| Package | Version | Used for |
| --- | --- | --- |
| Entities (`com.unity.entities`) | 6.7.0 | ECS world, components, systems, baking |
| Entities Graphics | 6.7.0 | Rendering baked entities |
| Collections | 6.7.0 | Native containers (pulled in by Entities) |
| Burst | 2.0.0 | Compiling systems to native code |
| Universal Render Pipeline | 17.7.0 | Rendering (PC and Mobile pipeline assets) |
| Input System | 6.7.0 | Installed with the project template |
| Test Framework | 1.9.0 | EditMode and PlayMode tests |
| Pipeline (`com.unity.pipeline`) | 1.2.0 | Driving the Editor from the Unity CLI |

Unity Mathematics is used throughout, through the Entities packages.

### Repository layout

- `Assets/Scripts/Simulation/`: the `AgentWorld.Simulation` assembly, holding simulation-wide config and random numbers.
- `Assets/Scripts/Environment/`: the `AgentWorld.Environment` assembly, holding the world around the agents, such as resources.
- `Assets/Scripts/Agents/`: the `AgentWorld.Agents` assembly, split into `Authoring/`, `Components/` and `Systems/`.
- `Assets/Scripts/Presentation/`: the `AgentWorld.Presentation` assembly, which smooths how agents are drawn.
- `Assets/Scripts/Headless/`: the `AgentWorld.Headless` assembly, which runs a built player from the command line without rendering.
- `Assets/Tests/EditMode/`: the `AgentWorld.Tests.EditMode` test assembly, built only in the Editor.
- `Assets/Tests/PlayMode/`: the `AgentWorld.Tests.PlayMode` test assembly, which tests the real `MainWorld` scene.
- `Assets/Scenes/MainWorld.unity`: the only build scene, with its sub-scene `Assets/Scenes/MainWorld/AgentSubScene.unity`.
- `Assets/Settings/`: URP pipeline assets, renderers and volume profiles.
- `Assets/Materials/`: `AgentMaterial`, `FoodMaterial` and `Grass1Material`.
- `Assets/Prefabs/`: the `Agent` prefab, used by the spawner and the authored agent, and the food prefab.
- `AGENTS.md`: project rules for contributors and coding agents, imported by `CLAUDE.md`.
- `docs/design.md`: a Markdown copy of this document, refreshed whenever this document changes.

Work happens on feature branches merged into `main` through pull requests. The simulation core landed in [PR #1](https://github.com/PLu55/agent-world/pull/1).

## Architecture

Code is split into five runtime assemblies and two test assemblies with one-way references. Environment references simulation, and agents reference both. Presentation and the headless runner sit on top, and no simulation assembly references them. Tests reference all the others.

**Agent code depends on Simulation and Unity ECS, not on rendering.** Arrows point from an assembly to what it references.

```mermaid
flowchart TD
    EditMode["<b>AgentWorld.Tests.EditMode</b><br/>Editor only: 49 EditMode tests<br/>Calls Step functions, runs test worlds"]
    PlayMode["<b>AgentWorld.Tests.PlayMode</b><br/>7 PlayMode tests in the real MainWorld<br/>Loading, spawning, behaviour, exact repeats"]
    Agents["<b>AgentWorld.Agents</b><br/>Components: movement, vitals, emotion<br/>AgentId and AgentRandom<br/>Agent and spawner authoring, with bakers<br/>Systems: spawning, seeding, metabolism, movement"]
    Environment["<b>AgentWorld.Environment</b><br/>Resources such as food, with authoring<br/>Systems: resource spawning"]
    Simulation["<b>AgentWorld.Simulation</b><br/>SimulationConfig and its authoring<br/>SimulationRandom: seeded streams"]
    Headless["<b>AgentWorld.Headless</b><br/>Command-line runs without rendering<br/>Exact step counts, result checksum"]
    Presentation["<b>AgentWorld.Presentation</b><br/>Smooths drawn motion between steps<br/>Reads the simulation, never changes it"]
    ECS["<b>Unity ECS packages</b><br/>Entities and Entities.Hybrid<br/>Transforms, Mathematics<br/>Burst, Collections"]
    EditMode --> Agents
    EditMode --> Simulation
    EditMode --> Headless
    EditMode --> Environment
    EditMode --> Presentation
    PlayMode --> Headless
    PlayMode --> Presentation
    PlayMode --> Environment
    PlayMode --> Agents
    PlayMode --> Simulation
    Headless --> Agents
    Headless --> Environment
    Headless --> Simulation
    Presentation --> Agents
    Presentation --> Environment
    Agents --> Environment
    Agents --> Simulation
    Environment --> Simulation
    Environment --> ECS
    Agents --> ECS
    Simulation --> ECS
```

**From scene to simulation.** The presentation layer turns simulated positions into smooth drawn ones for Entities Graphics.

```mermaid
flowchart LR
    Main["<b>MainWorld.unity</b><br/>Camera, lights,<br/>ground, SubScene"] --> Sub["<b>AgentSubScene</b><br/>Agent, spawners,<br/>SimulationConfig"]
    Sub --> Bakers["<b>Bakers</b><br/>Authoring to<br/>ECS components"]
    Bakers --> World["<b>Default World</b><br/>Agent group runs<br/>each fixed step"]
```

`AgentWorld.Simulation` holds what every subsystem shares, and `AgentWorld.Agents` holds agent data and behaviour. The environment assembly holds what agents can find in the world. All three depend only on each other and Unity’s ECS packages, so they can run in a world with no rendering.

### Scenes and baking

`MainWorld.unity` holds the camera, lights, ground and a `SubScene` component that points at `AgentSubScene.unity`. Objects in the sub-scene carry authoring components. Unity bakes them into entities in the Editor, and the baked data loads into the Default World at runtime.

### Simulation and visualization

The simulation and the drawn picture share one ECS world but use separate data. The simulation writes `LocalTransform` on fixed steps. The presentation layer reads it and writes `LocalToWorld`, which Entities Graphics draws. It never changes simulation state.

- **Before each fixed step:** `MotionSnapshotSystem` stores each agent’s transform in `PreviousTransform`.
- **Every frame:** `MotionSmoothingSystem` draws each agent between its last two steps, according to how much time has passed since the latest one. Motion then looks even at any frame rate.
- **Cost:** agents are drawn up to one fixed step (1/60 s) behind the simulation.
- **Without graphics:** the layer turns itself off under `-nographics`. Runs with and without graphics end with the same checksum.

The layer adds `PreviousTransform` to agents at runtime, so prefabs and authoring don’t need to know about it. Resources don’t move, so they are drawn directly.

## Data model and systems

An agent is one entity carrying five agent components plus its `LocalTransform`; one `SimulationConfig` singleton holds world-wide settings. All components are unmanaged `IComponentData` structs, so systems can run under Burst with no managed allocations.

| Component | Fields | Written by |
| --- | --- | --- |
| `AgentMovement` | `Speed` (units per second), `Direction` (+1 or −1 along X) | Baker; `AgentMovementSystem` |
| `AgentVitals` | `Hunger` (0–1), `Energy` (0–1) | Baker; `AgentMetabolismSystem` |
| `AgentEmotion` | `Valence` (−1 to 1), `Arousal` (0–1) | Baker only; no system updates it yet |
| `AgentId` | `Value` (uint), stable across runs | Baker |
| `AgentRandom` | `Value` (Unity.Mathematics `Random`); state 0 means not yet seeded | Baker (unseeded); `AgentRandomSeedingSystem` |
| `LocalTransform` | Position, rotation, scale | Baker (dynamic transform); `AgentMovementSystem` |
| `SimulationConfig` (singleton) | `Seed` (uint), the root seed for all random streams | `SimulationConfigAuthoring` baker |

Authoring happens in the sub-scene. `AgentAuthoring` exposes speed, hunger, energy, valence and arousal in the Inspector, and its baker clamps each to its range. `SimulationConfigAuthoring` exposes the seed (currently 1).

### Spawning

An `AgentSpawner` component creates a population from the `Agent` prefab on the first fixed step, then disables itself. `AgentSpawnerAuthoring` sets the prefab, the count (default 1,000), the first id and the spawn area.

- **Ids:** agents are numbered consecutively from the first id. Each spawner needs its own id range.
- **Placement:** each agent gets a random position on the ground plane, derived from the seed and its id. Changing the population size therefore doesn’t move the other agents. Placement uses its own random stream, so the agent’s behaviour stream is untouched.
- **Area:** 8 × 180 units by default, because the placeholder movement keeps agents between x = −4 and x = 4.

### Resources

A `Resource` has a kind and an amount. Food is the only kind so far. Each resource also has a `ResourceId`, which is separate from agent ids.

A `ResourceSpawner` places resources the same way agents are placed: once, from the seed and each id, using its own random positions. `MainWorld` spawns 200 food items of 1 unit each over 180 × 180 units. Amounts don’t change yet, because nothing eats or regrows food.

### Update order

Resources are updated before agents, in `EnvironmentSystemGroup`: `ResourceSpawnSystem` creates each enabled spawner’s resources once a `SimulationConfig` exists. All agent systems live in `AgentSimulationSystemGroup`, which runs inside Unity’s `FixedStepSimulationSystemGroup`. Each fixed step then runs, in order:

1. `AgentSpawnSystem` (runs first in the group): creates the population of each enabled `AgentSpawner` once a `SimulationConfig` exists.
2. `AgentRandomSeedingSystem` (runs after spawning): seeds every unseeded `AgentRandom` from the config seed and the agent’s id. It does nothing until a `SimulationConfig` exists.
3. `AgentMetabolismSystem`: raises hunger by 0.02 per second and lowers energy by 0.01 per second, both clamped to 0–1.
4. `AgentMovementSystem` (declared after metabolism): moves the agent along X by speed × time step, and reverses direction at x = −4 and x = 4.

Each system’s per-step rule is a static `Step` function, which the tests call directly. Metabolism runs before movement so that later movement rules can read the current step’s vitals.

## Time and determinism

The same seed and the same number of fixed steps give identical results on one machine; a test checks this exactly over 1000 steps in two separate worlds.

### Fixed time step

Agent systems run in `FixedStepSimulationSystemGroup`, whose default step is 1/60 s. When a frame takes longer than one step, the group runs several steps to catch up, so simulated time tracks real time without depending on frame rate. Inside the group, `SystemAPI.Time.DeltaTime` is the fixed step, so systems need no special time handling.

### Seeded random streams

Each agent owns an independent random stream. Its starting state comes from the root seed and the agent’s stable id:

```math
\text{state}_0 = \operatorname{hash}(\text{seed},\ \text{agentId}), \quad \text{with } 0 \text{ replaced by } 1
```

`SimulationRandom.Create(seed, streamId)` computes this with `math.hash` from Unity Mathematics. Because a stream depends only on the seed and the agent’s own id, adding, removing or reordering other agents never changes an agent’s sequence. Nothing consumes the streams yet.

### Stable agent ids

The agent baker derives `AgentId` from the authoring object’s `GlobalObjectId`, its identity in the scene file. The id therefore survives rebakes and does not depend on hierarchy order. This only runs in the Editor, where baking happens; agents created at runtime get their ids from their spawner.

### Headless runs

A built player started with `-simSteps` runs exactly that many fixed steps without rendering, prints one result line and quits:

```bash
./agent-world -batchmode -nographics -logFile - -simSteps 1000 -simSeed 42
# [HeadlessRun] seed=42 steps=1000 agents=1001 resources=200 checksum=83882328ae8004d2
```

- **Seed:** `-simSeed` replaces the scene’s seed. Without it, the scene’s seed is used.
- **Steps:** steps run as fast as possible and don’t depend on real time. No step runs before the seed is set.
- **Checksum:** covers every agent’s exact position, movement, vitals, emotion and random state, and every resource’s position and amount, in id order. Two runs with the same checksum ended in the same state. The value above changes whenever the simulation’s rules or scene change.
- **Exit codes:** 0 for a finished run, 1 for a failure, 2 for bad arguments.

With the Editor open, `unity command build run --target StandaloneLinux64 --output-path Builds/agent-world --confirm true` builds the player. A build also rewrites some files in `Assets/Settings` and `ProjectSettings`; don’t commit those changes.

## Testing and tooling

All 49 EditMode tests and 7 PlayMode tests pass in Unity 6000.7.1f1. The EditMode tests live in the `AgentWorld.Tests.EditMode` assembly, which builds only in the Editor and only when tests are included.

| Test fixture | Tests | What it covers |
| --- | --- | --- |
| `AgentMetabolismTests` | 3 | Hunger and energy rates, clamping to 0–1, zero time step |
| `AgentMovementTests` | 3 | Movement by speed × time step, reversal at both bounds |
| `AgentSimulationSystemGroupTests` | 3 | 60 steps in a test world, determinism across two worlds over 1000 steps, group placed under the fixed-step group |
| `SimulationRandomTests` | 4 | Same seed and stream repeat, different seeds or streams differ, zero inputs give a valid state |
| `AgentRandomSeedingSystemTests` | 3 | Seeding from seed and id, no reseeding of a used stream, no seeding without a config |
| `AgentSpawnSystemTests` | 7 | Count and unique ids, spawn area, spawning once, waiting for a config, several spawners, repeatable placement that doesn’t depend on population size |
| `HeadlessRunTests` | 13 | Command-line arguments, exact repeats for a seed, no dependence on how steps are split across frames, checksum changes with seed, steps, population and resources |
| `ResourceSpawnSystemTests` | 4 | Count and unique ids, spawning once, spawn area, placement that depends on the seed but not on the count, placement independent of agents |
| `MotionSmoothingTests` | 9 | Blend factor and its limits, new agents drawn in place, drawing between the last two steps, simulation unchanged by drawing |

Tests of systems create their own `World`, add only the systems under test, and set the time step by hand, so they never depend on the Editor’s world or frame rate.

The PlayMode tests live in the `AgentWorld.Tests.PlayMode` assembly, in one fixture, `MainWorldTests`. Each test loads the real `MainWorld` scene, waits for the baked agents to stream in, and unloads the scene afterwards.

| PlayMode test | What it checks |
| --- | --- |
| `MainWorld_LoadsWithoutErrors` | The scene loads and runs for 10 frames with no errors logged |
| `Spawner_CreatesItsPopulationWithUniqueIds` | The scene’s spawner creates every agent in its id range, and no two agents share an id |
| `ResourceSpawner_CreatesFoodWithUniqueIds` | The scene’s spawner creates its food with unique ids and an amount above zero |
| `Agents_AreSeededFromConfig` | Every agent’s random state matches the one derived from the config seed and its id |
| `Agents_MoveAndMetabolizeOverFixedSteps` | After at least 5 fixed steps, an agent has moved within bounds, its hunger is up and its energy is down |
| `SeededRun_RepeatsExactly` | Two 1,000-step runs of the scene with the same seed end in exactly the same state, and a run with another seed doesn’t |
| `Agents_AreDrawnMovingEvenly` | Over 30 frames, an agent’s drawn position moves by exactly its speed × frame time, while its simulated position moves in steps |

The seeding test assumes no system has drawn from the random streams, so it must change once a behaviour uses them.

### Editor workflow

The Unity CLI drives the open Editor through the Pipeline package. A change is checked in this order:

1. Edit C# files on disk.
2. Recompile and wait for the domain reload: `unity command script recompile --wait`.
3. Run the EditMode tests: `unity command test run --mode editor --filter-type assembly --filter AgentWorld.Tests.EditMode --async-tests true --wait`.
4. Run the PlayMode tests: `unity command test run --mode playmode --async-tests`, then read the results with `unity command test status`.
5. Confirm zero console errors: `unity command console status`.
6. When a change affects runtime behaviour, enter Play mode once and read entity state with `unity command script eval`.

The installed Unity CLI is 1.4.0; `unity self-update` installs newer versions.

## Known limitations and open questions

The current agent behaviour is a placeholder that proves the pipeline end to end; the limits below are known and accepted for now.

### Limitations

- **Placeholder behaviour.** Movement is a one-dimensional bounce between x = −4 and x = 4, and metabolism uses fixed linear rates.
- **Emotion is static.** `AgentEmotion` is baked but no system reads or updates it.
- **Random streams are unused.** Seeding works, but no behaviour draws from the streams yet.
- **Presentation only smooths motion.** Agents look the same whatever their vitals or emotion, and an agent that jumps to a new place would be drawn sliding there for one step.
- **Headless runs need a player build.** The Editor has no headless entry point, and a run reports only a checksum, not the agents’ data.
- **Uniform population.** Every spawned agent has the prefab’s speed, vitals and starting direction. Agents share a narrow strip and can overlap.
- **Resources are passive.** No agent perceives or eats food yet, and most of it lies outside the strip agents can reach.
- **Id collisions are possible.** `AgentId` is a 32-bit hash for authored agents, so one could in rare cases match another agent’s id and share its random stream. Nothing checks that spawner id ranges don’t overlap.
- **Determinism is single-machine.** Results are not verified across machines, operating systems or CPU architectures.
- **Thin PlayMode coverage.** Seven tests cover scene loading, spawning, seeding, basic behaviour, exact repeats and drawn positions. None checks the rendered image.

### Open questions

- Will the world stay 2D? Agents start on a ground plane, but full 3D movement isn’t ruled out.
- What target population size should performance work aim for? The spawner’s default is 1,000 agents.
- Is cross-machine determinism a requirement, or only same-machine reproducibility?

## Future developments: milestones

Milestones 0 and 1 are done; five further milestones are proposed, each adding one cognitive capability on top of the last. The order and scope are a first draft, and no dates are set.

**Five proposed milestones build on the finished simulation core and world.** The order is proposed, and no dates are set.

| Milestone | Status | Scope | Done when |
| --- | --- | --- | --- |
| M0 · Simulation core | Done · PR #1 | Assemblies, fixed time step, seeded random streams, 16 EditMode tests | Merged to main |
| M1 · World, population and headless runs | Done · PRs #3–#6 | Agent spawner, resources in the world, presentation layer, headless runner with a seed argument | A seeded headless run of a spawned population repeats exactly |
| M2 · Perception | Next | Agents sense nearby agents and resources through a spatial index | Perception results are tested and deterministic |
| M3 · Decision-making | Proposed | Needs-based choice of actions such as eat, rest and explore, using vitals and random streams | Agents keep their vitals in range with no scripted paths |
| M4 · Emotion and memory | Proposed | Appraisal updates valence and arousal; agents remember places and events | Tests show emotion and memory changing choices |
| M5 · Social interaction | Proposed | Relationships between agents, signals, and social influence on emotion and choices | Relationships change through interactions, covered by tests |
| M6 · Learning | Proposed | Agents learn the value of actions from outcomes, as a replaceable model | A learned policy beats the fixed policy in a set scenario |

Each milestone ends with tests for its new systems, a determinism check with a fixed seed, and zero console errors.

### M1 · World, population and headless runs

- [x] Agent spawner that assigns each spawned agent a stable `AgentId`
- [x] Resources in the world, such as food, that agents can later perceive and use
- [x] Presentation layer that reads simulation state and smooths motion between fixed steps
- [x] Headless runner that takes a seed and a step count from the command line
- [x] PlayMode test that runs the scene and checks a seeded run repeats exactly
- [x] Decide whether to keep or remove Unity Physics (removed, because nothing used it)

### M2 · Perception

- [ ] Spatial index for nearby agents and resources
- [ ] Perception components that hold what each agent currently senses
- [ ] Perception range and limits set per agent at authoring time

### M3 · Decision-making

- [ ] Needs derived from vitals, such as hunger and energy
- [ ] Action selection between eat, rest and explore, drawing on each agent’s random stream
- [ ] Movement driven by the chosen action instead of the placeholder bounce

### M4 · Emotion and memory

- [ ] Appraisal system that updates valence and arousal from events
- [ ] Per-agent memory of places and events, stored in dynamic buffers
- [ ] Emotion and memory as inputs to decision-making

### M5 · Social interaction

- [ ] Relationship state between pairs of agents
- [ ] Signals agents send and perceive
- [ ] Social influence on emotion and choices

### M6 · Learning

- [ ] Learning model that updates action values from outcomes
- [ ] Interface that lets learning and fixed policies be swapped
- [ ] Scenario for comparing learned and fixed behaviour

### Cross-cutting work

- [ ] Logging and export of run data for analysis
- [ ] Profiling as the population grows
- [x] Update the Unity CLI to the latest version
