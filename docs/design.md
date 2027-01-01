# Agent World design document

Dec 30, 2026 · PLux

> This is a copy. The original is the [Agent World design document](https://claude.ai/artifact/SpDpf8tdVHM5Svt4vVKPsS) on claude.ai. Edit the original first, then refresh this file.

## Overview

Agent World’s simulation core is in place: a spawned population of 1,000 agents with a hidden body, beliefs about it, emotion and movement, in a world with 1,300 food items and 180 dangers, running on a fixed time step with seeded randomness, covered by 180 EditMode tests and 17 PlayMode tests. The project is an experimental Unity framework for simulating autonomous agents with perception, emotions, memory, learning, decision-making and social interaction. It is a simulation framework, not a conventional game.

The cognitive model follows Anil Seth and Karl Friston’s theory of active interoceptive inference: emotions come from an agent’s predictions and interpretations of its own body. The body, its signals, beliefs about it, emotion, perception, beliefs about the world, action, mood and memory are built. Small neural networks can replace the fixed models of body and world, and learn habits.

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
- `Assets/Scripts/Environment/`: the `AgentWorld.Environment` assembly, holding the world around the agents, such as resources and dangers.
- `Assets/Scripts/Agents/`: the `AgentWorld.Agents` assembly, split into `Authoring/`, `Components/` and `Systems/`.
- `Assets/Scripts/Presentation/`: the `AgentWorld.Presentation` assembly, which smooths how agents are drawn.
- `Assets/Scripts/Headless/`: the `AgentWorld.Headless` assembly, which runs a built player from the command line without rendering, records what goes on in the agents, and intervenes on them.
- `Assets/Tests/EditMode/`: the `AgentWorld.Tests.EditMode` test assembly, built only in the Editor.
- `Assets/Tests/PlayMode/`: the `AgentWorld.Tests.PlayMode` test assembly, which tests the real `MainWorld` and `LearningWorld` scenes.
- `Assets/Scenes/MainWorld.unity`: the main scene, where agents use fixed models, with its sub-scene `Assets/Scenes/MainWorld/AgentSubScene.unity`.
- `Assets/Scenes/LearningWorld.unity`: the same world with learning switched on, with its own sub-scene `Assets/Scenes/LearningWorld/AgentSubScene.unity`.
- `Assets/Settings/`: URP pipeline assets, renderers and volume profiles.
- `Assets/Materials/`: `AgentMaterial`, `EyeMaterial`, `DangerMaterial`, `FoodMaterial` and `Grass1Material`.
- `Assets/Prefabs/`: the `Agent` prefab, used by the spawner and the authored agent, and the food and danger prefabs.
- `AGENTS.md`: project rules for contributors and coding agents, imported by `CLAUDE.md`.
- `docs/design.md`: a Markdown copy of this document, refreshed whenever this document changes.
- `docs/Simulating-emotions-using-neural-networks.md`: the background discussion that the cognitive model follows.
- `tools/emergence/`: Python scripts that run the emergence experiment and analyse its recordings, with their own tests. They need NumPy, which does the matrix arithmetic.

Work happens on feature branches merged into `main` through pull requests. The simulation core landed in [PR #1](https://github.com/PLu55/agent-world/pull/1).

## Architecture

Code is split into five runtime assemblies and two test assemblies with one-way references. Environment references simulation, and agents reference both. Presentation and the headless runner sit on top, and no simulation assembly references them. Tests reference all the others.

**Agent code depends on Simulation and Unity ECS, not on rendering.** Arrows point from an assembly to what it references.

```mermaid
flowchart TD
    EditMode["<b>AgentWorld.Tests.EditMode</b><br/>Editor only: 180 EditMode tests<br/>Calls Step functions, runs test worlds"]
    PlayMode["<b>AgentWorld.Tests.PlayMode</b><br/>17 PlayMode tests in the two real scenes<br/>Loading, spawning, behaviour, exact repeats"]
    Agents["<b>AgentWorld.Agents</b><br/>Components: action, body, beliefs, emotion<br/>AgentId and AgentRandom<br/>Agent and spawner authoring, with bakers<br/>Systems: body, perception, beliefs, action"]
    Environment["<b>AgentWorld.Environment</b><br/>Food and dangers, with authoring<br/>Systems: spawning and food regrowth"]
    Simulation["<b>AgentWorld.Simulation</b><br/>SimulationConfig and its authoring<br/>SimulationRandom: seeded streams"]
    Headless["<b>AgentWorld.Headless</b><br/>Command-line runs without rendering<br/>Exact steps, recording, interventions"]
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

`LearningWorld.unity` is the same world with all learning switched on. It has its own `AgentSubScene.unity`, so changes to the objects in one scene don’t reach the other. Both use the same prefabs. Both are in the build, and `MainWorld` loads first.

Each sub-scene has a `Features` object that holds the scene’s feature switches, which apply to all of its agents:

| Switch | On | Off | `MainWorld` | `LearningWorld` |
| --- | --- | --- | --- | --- |
| `LearnBody` | Learns what each activity does to the body | Fixed model | Off | On |
| `LearnWorld` | Learns where food is | Fixed model | Off | On |
| `LearnHabits` | Forms habits | No habits | Off | On |
| `AffectModulation` | Emotion and mood tune learning, choice, attention and reflexes | Affect is felt but changes nothing | On | On |
| `EventMemory` | Remembers strong events and where they happened | Nothing is remembered, and memories are cleared | On | On |

Ambient light in `MainWorld.unity` uses fixed gradient colours, so it needs no lighting bake. It keeps the shaded sides of agents bright enough to see their eyes.

### Simulation and visualization

The simulation and the drawn picture share one ECS world but use separate data. The simulation writes `LocalTransform` on fixed steps. The presentation layer reads it and writes `LocalToWorld`, which Entities Graphics draws. It never changes simulation state.

- **Before each fixed step:** `MotionSnapshotSystem` stores each agent’s transform in `PreviousTransform`.
- **Every frame:** `MotionSmoothingSystem` draws each agent between its last two steps, according to how much time has passed since the latest one. Motion then looks even at any frame rate.
- **Cost:** agents are drawn up to one fixed step (1/60 s) behind the simulation.
- **Without graphics:** the layer turns itself off under `-nographics`. Runs with and without graphics end with the same checksum.

The layer adds `PreviousTransform` to agents at runtime, so prefabs and authoring don’t need to know about it. Resources don’t move, so they are drawn directly.

Each agent has two shiny black eyes: child spheres of the `Agent` prefab at 75% of its height, on its forward (+Z) side. They are visual only. `MotionSmoothingSystem` also redraws an agent’s direct children, so the eyes stay attached to the smoothed body.

## Data model and systems

An agent is one entity carrying seventeen agent components and five buffers plus its `LocalTransform`; one `SimulationConfig` singleton holds world-wide settings. All components are unmanaged `IComponentData` structs, so systems can run under Burst with no managed allocations.

| Component | Fields | Written by |
| --- | --- | --- |
| `AgentAction` | Kind (rest, eat, explore or flee), target, next waypoint, steps to the next decision, expected imbalance of the choice, food swallowed last step | `AgentActionSystem`, `AgentEatingSystem` |
| `AgentMovement` | `Speed` (units per second), `Direction` (on the ground plane, 0 while standing still) | Baker; `AgentActionSystem` |
| `AgentBody` | `Hunger`, `Energy`, `Integrity` (all 0–1), `EnergyStore` (reserve, not sensed); hidden from the mind | Baker; `AgentMetabolismSystem`, `AgentHarmSystem`, `AgentReflexSystem` |
| `AgentBodySignals` | `Value` (noisy hunger, energy and integrity), `NoiseSd` | Baker; `AgentInteroceptionSystem` |
| `AgentBodyExpectation` | `Value` (set points now), `Baseline` (without any demand), `Weight` (importance) | Baker; `AgentActionSystem` |
| `AgentBodyBelief` | `Mean`, `Precision`, `SignalPrecision` (trust in each signal) | Baker; `AgentBodyBeliefSystem` |
| `AgentInjuryBelief` | `Probability` of an injury going on, `Source` (danger blamed), one integrity estimate per explanation | Baker; `AgentBodyBeliefSystem` |
| `AgentEmotion` | `Valence` (−1 to 1), `Arousal` (0–1), `SmoothedImbalance` | `AgentAffectSystem` |
| `AgentMood` | Slow valence (−1 to 1) and arousal (0–1) | Baker; `AgentAffectSystem` |
| `AgentModulation` | Speed of learning, choice precision, value of information, attention to each kind of thing and strength of reflexes, as set by affect | Baker; `AgentModulationSystem` |
| `AgentCurrentEvent` | The strong feeling going on now, if any: its direction, start, place and peak | `AgentMemorySystem` |
| `AgentEvent` (buffer) | Up to 16 remembered events: place, time, relief and strength | `AgentMemorySystem` |
| `AgentMetabolism` | True rates of hunger, energy decay, walking cost and recovery; hidden from the mind | Baker only |
| `AgentModels` | Fixed or learned, separately for body, world and habits; set each step by `AgentFeaturesSystem` | Baker only |
| `AgentLearner` | Prediction error of the body signals, and the action being judged | `AgentBodyBeliefSystem`, `AgentLearningSystem` |
| `AgentWeight` (buffer) | The weights of the agent’s three networks, about 700 bytes | Baker; `AgentLearningSystem` |
| `AgentPerception` | `Range`, `CosHalfFieldOfView`, `AttentionPerKind`, `PositionNoise` | Baker only |
| `AgentPercept` (buffer) | What the agent perceives this step: id, kind, noisy position, radius, variance | `AgentPerceptionSystem` |
| `AgentWorldBelief` (buffer) | What the agent believes is out there: id, kind, position, radius, variance, and for food the amount and the share it expects to get | `AgentWorldBeliefSystem` |
| `AgentPlaceBelief` (buffer) | For each map cell of 10 × 10 units: when the agent last saw it, and how much food was there | `AgentWorldBeliefSystem` |
| `AgentId` | `Value` (uint), stable across runs | Baker |
| `AgentRandom` | `Value` (Unity.Mathematics `Random`); state 0 means not yet seeded | Baker (unseeded); `AgentRandomSeedingSystem`, `AgentInteroceptionSystem`, `AgentPerceptionSystem` |
| `LocalTransform` | Position, rotation, scale | Baker (dynamic transform); `AgentMovementSystem` |
| `SpatialIndex` (singleton) | Agents, food and dangers by grid cell of 5 × 5 units | `SpatialIndexSystem` |
| `SimulationConfig` (singleton) | `Seed` (uint), the root seed for all random streams | `SimulationConfigAuthoring` baker |
| `AgentFeatures` (singleton) | The scene’s feature switches: learned models, affect modulation and event memory | `AgentFeaturesAuthoring` baker |
| `AgentIntervention` (singleton buffer) | An experiment’s changes: which internal state, the value, and the time it starts | `HeadlessRunner` |

Authoring happens in the sub-scene. `AgentAuthoring` exposes speed, the body at birth, its set points and weights, the signal noise and the limits of perception in the Inspector, and its baker clamps each to its range. `SimulationConfigAuthoring` exposes the seed (currently 1).

### Spawning

An `AgentSpawner` component creates a population from the `Agent` prefab on the first fixed step, then disables itself. `AgentSpawnerAuthoring` sets the prefab, the count (default 1,000), the first id and the spawn area.

- **Ids:** agents are numbered consecutively from the first id. Each spawner needs its own id range.
- **Placement:** each agent gets a random position on the ground plane, derived from the seed and its id. Changing the population size therefore doesn’t move the other agents. Placement uses its own random stream, so the agent’s behaviour stream is untouched.
- **Area:** 380 × 380 units by default. Agents can walk anywhere within 195 units of the centre in X and Z. The ground is 500 × 500 units, so a border around them stays empty.

### Resources

A `Resource` has a kind, an amount, a capacity and a growth rate. Food is the only kind so far. Each resource also has a `ResourceId`, which is separate from agent ids.

A `ResourceSpawner` places resources the same way agents are placed: once, from the seed and each id, using its own random positions. `MainWorld` spawns 1,300 food items of 1 unit each over 380 × 380 units. Each agent eats up to 0.2 units per second, and each item grows back by 0.2 units per second until it is full.

### Dangers

A `Danger` has a radius and a harm rate, and its own `DangerId`. Agents inside the radius lose integrity. `MainWorld` spawns 180 of them, as red discs, over the same area as the food. Each has a radius of 1.5 units and takes 0.1 integrity per second. Dangers don’t move.

### Update order

Resources are updated before agents, in `EnvironmentSystemGroup`: `ResourceSpawnSystem` and its counterpart for dangers create each enabled spawner’s objects once a `SimulationConfig` exists. Eaten food then grows back in the same group. All agent systems live in `AgentSimulationSystemGroup`, which runs inside Unity’s `FixedStepSimulationSystemGroup`. Each fixed step then runs, in order:

1. `AgentSpawnSystem` (runs first in the group): creates the population of each enabled `AgentSpawner` once a `SimulationConfig` exists.
2. `AgentRandomSeedingSystem` (runs after spawning): seeds every unseeded `AgentRandom` from the config seed and the agent’s id. It does nothing until a `SimulationConfig` exists.
3. `AgentFeaturesSystem` (runs after spawning): gives every agent the models chosen in `AgentFeatures`. Without that singleton, agents keep their own.
4. `SpatialIndexSystem`: sorts agents, food and dangers into grid cells, so that nearby ones are found quickly.
5. `AgentMetabolismSystem`: per second, raises hunger by 0.02, lowers energy by 0.01 and heals integrity by 0.01, all clamped to 0–1. Walking costs another 0.01 energy, and standing still restores 0.03. These are the rates of a typical body; each agent can have its own.
6. `AgentHarmSystem`: lowers the integrity of agents inside a danger.
7. `AgentInteroceptionSystem`: turns hunger, energy and integrity into signals with Gaussian noise from the agent’s random stream.
8. `AgentReflexSystem`: releases stored energy while the energy signal is below its set point, faster when arousal is high.
9. `AgentPerceptionSystem`: lists the nearest agents, food and dangers in view, at noisy positions. Attention decides how many of each, and how precisely.
10. `AgentWorldBeliefSystem`: predicts and corrects beliefs about where things are, and remembers how much food each place holds.
11. `AgentBodyBeliefSystem`: predicts the body, corrects the prediction with the signals, and infers whether an injury is going on.
12. `AgentAffectSystem`: computes valence and arousal from the beliefs, and updates mood.
13. `AgentInterventionSystem`: in experiments only, changes one internal state of every agent from a given time on. Without an `AgentIntervention` buffer it doesn’t run.
14. `AgentModulationSystem`: turns emotion and mood into a speed of learning, a choice precision, a value of information, attention and a strength of reflexes. Perception and the reflex use them from the next step.
15. `AgentMemorySystem`: remembers events that felt strongly good or bad, and where they happened.
16. `AgentLearningSystem`: trains the networks of agents that use learned models.
17. `AgentActionSystem`: lets each agent choose what to do every 15 steps, follow its choice in between, and shift its energy set point.
18. `AgentMovementSystem`: moves the agent by speed × time step, keeps it inside the world, and turns its forward (+Z) side to face its direction. Turns are instant: they take one fixed step.
19. `AgentEatingSystem`: moves food into the bodies of agents that eat within reach. Agents at the same item share it equally.

Most rules are static functions, which the tests call directly. Perception, world beliefs and choice run as parallel jobs, and their results don’t depend on the order of the work. Choice, movement and eating run last, so that they use the current step’s beliefs. Steps 7–17 wait for a `SimulationConfig`, because the random streams are unseeded without one.

## Time and determinism

The same seed and the same number of fixed steps give identical results on one machine; a test checks this exactly over 1000 steps in two separate worlds.

### Fixed time step

Agent systems run in `FixedStepSimulationSystemGroup`, whose default step is 1/60 s. When a frame takes longer than one step, the group runs several steps to catch up, so simulated time tracks real time without depending on frame rate. Inside the group, `SystemAPI.Time.DeltaTime` is the fixed step, so systems need no special time handling.

### Seeded random streams

Each agent owns an independent random stream. Its starting state comes from the root seed and the agent’s stable id:

```math
\text{state}_0 = \operatorname{hash}(\text{seed},\ \text{agentId}), \quad \text{with } 0 \text{ replaced by } 1
```

`SimulationRandom.Create(seed, streamId)` computes this with `math.hash` from Unity Mathematics. Because a stream depends only on the seed and the agent’s own id, adding, removing or reordering other agents never changes an agent’s sequence. Each step, an agent draws four numbers for its body signals, one that seeds its perception noise and one for its choice of action. The perception noise also depends on what is perceived, so the processing order doesn’t matter.

### Stable agent ids

The agent baker derives `AgentId` from the authoring object’s `GlobalObjectId`, its identity in the scene file. The id therefore survives rebakes and does not depend on hierarchy order. This only runs in the Editor, where baking happens; agents created at runtime get their ids from their spawner.

### Headless runs

A built player started with `-simSteps` runs exactly that many fixed steps without rendering, prints one result line and quits:

```bash
./agent-world -batchmode -nographics -logFile - -simSteps 1000 -simSeed 42
# [HeadlessRun] seed=42 steps=1000 agents=1001 resources=1300 checksum=a5db4eab790690a8
```

- **Seed:** `-simSeed` replaces the scene’s seed. Without it, the scene’s seed is used.
- **Steps:** steps run as fast as possible and don’t depend on real time. No step runs before the seed is set.
- **Checksum:** covers every agent’s exact position, rotation, movement, body, signals, beliefs, emotion and random state, every resource’s position and amount, and every danger, in id order. Two runs with the same checksum ended in the same state. The value above changes whenever the simulation’s rules or scene change.
- **Exit codes:** 0 for a finished run, 1 for a failure, 2 for bad arguments.

A run can also record the agents and intervene on them:

```bash
./agent-world -batchmode -nographics -logFile - -simSteps 36000 -simSeed 1 -simScene LearningWorld \
  -simRecord run.csv -simRecordEvery 60 -simIntervene signalNoise=10@180
```

- **Scene:** `-simScene` picks a scene of the build. Without it, `MainWorld` runs.
- **Recording:** `-simRecord` writes one row per agent and sample, in id order: the true body, its signals, the beliefs about it, affect, modulation, action, what the agent knows of and its habits. A sample is taken every 60 steps unless `-simRecordEvery` says otherwise. Recording doesn’t change the run.
- **Description:** a `.json` file with the same name holds the seed, scene, interventions and checksum. It is written last, so a recording without one is incomplete.
- **Interventions:** `-simIntervene` takes a state, a value and a start in seconds, and can be given several times. `signalNoise` and `signalTrust` multiply the noise of the body’s signals and the precision the agent gives them. `valence`, `arousal`, `moodValence` and `moodArousal` hold that state at the value. Until the start, the run is exactly the same as one without the intervention.

With the Editor open, `unity command build run --target StandaloneLinux64 --output-path Builds/agent-world --confirm true` builds the player. A build also rewrites some files in `Assets/Settings` and `ProjectSettings`; don’t commit those changes.

## Cognitive model: active interoceptive inference

All eight steps of the loop below are built, and so are beliefs about the world and memory. Modulation covers learning, choice, curiosity, attention and the reflex. An agent never reads its true body state. It senses noisy signals from its body, predicts them, and acts to keep its body near the states it expects. Emotion is what this process looks like from the inside, so no emotion is programmed by name.

The theory comes from [Seth and Friston (2016)](https://doi.org/10.1098/rstb.2016.0007). It is a framework, and the paper itself says direct evidence for it is still lacking. It gives no equations for emotion, so the ones below are this project’s simplification.

### From the paper to the simulation

| Idea in the paper | Use in Agent World |
| --- | --- |
| Body states are hidden causes that must be inferred from signals | Agents sense noisy signals and hold beliefs about their body |
| Predictions serve as the body’s set points | The expected body state is itself a prediction, and can shift ahead of a demand |
| Precise prediction errors drive fast reflexes; turning that precision down lets planned behaviour take over | Two ways to regulate the body: reflexes inside it, and actions such as eating |
| Emotional content depends mainly on beliefs about what causes body signals, not on the prediction errors | Affect is computed from beliefs; errors only update the beliefs |
| Neuromodulation sets precision, which decides what counts as news | Affect acts on the rest of the mind mainly by changing precision |
| Actions either control the body or gather information | Agents weigh both when choosing, and explore the world more than their own body |

The paper doesn’t define valence. That part comes from the background discussion and from Joffily and Coricelli, below.

### The loop

1. **Body:** hunger, energy and later variables change through metabolism, reflexes, actions and harm. This is the true state, hidden from the agent’s mind.
2. **Internal signals:** each body variable produces a noisy signal. The noise comes from the agent’s own random stream, so runs stay repeatable.
3. **Beliefs:** the agent predicts each signal and corrects its belief by the prediction error. Precise signals correct it more. Later, beliefs also cover the cause of a signal, such as hunger or injury.
4. **Expected state:** the agent predicts the state its body should be in. This is its set point, and it can shift before a demand arrives.
5. **Reflexes:** a gap between a signal and the set point triggers fast corrections inside the body, such as releasing stored energy.
6. **Affect:** valence and arousal summarise the agent’s beliefs about its body.
7. **Action:** the agent picks the action it predicts will bring its body closest to the expected state, while also reducing uncertainty about the world.
8. **Modulation:** affect changes precision, and through it attention, learning speed and the balance between reflex and planned action.

The outside world is handled the same way: the agent holds beliefs about food, dangers and other agents, and corrects them from what it senses.

### First version of the equations

For each body variable *i*, the agent holds a belief μ with precision π (its confidence). It predicts the next value from expected metabolism *m* and process noise *q*, then corrects the prediction with the signal *o*:

```math
\hat\mu_i = \mu_i + m_i\,\Delta t, \qquad \hat\pi_i = \left(\pi_i^{-1} + q_i\,\Delta t\right)^{-1}
```

```math
\mu_i \leftarrow \hat\mu_i + \frac{\pi_{o,i}}{\hat\pi_i + \pi_{o,i}}\,(o_i - \hat\mu_i), \qquad \pi_i \leftarrow \hat\pi_i + \pi_{o,i}
```

The believed imbalance *D* measures how far the believed body is from its expected state *b\**, with a weight *w* for how much each variable matters:

```math
D = \tfrac{1}{2}\sum_i w_i\,(\mu_i - b_i^{*})^2
```

- **Valence** is the smoothed negative rate of change of *D*. Things getting better than before feels good, even while the agent is still hungry. This adapts [Joffily and Coricelli (2013)](https://www.ncbi.nlm.nih.gov/pmc/articles/PMC3681730/), who use the whole free energy; leaving out the prediction errors keeps affect based on beliefs.
- **Arousal** follows the imbalance the agent expects 10 seconds ahead if it does nothing, plus its uncertainty about that. It therefore rises before a need becomes large.
- **Reward** for learning is the drop in *D*, as in homeostatic reinforcement learning. Reward therefore comes from the agent’s own body, not from an outside score.
- **Simplification:** the agent keeps what it believes its body is and what it expects its body to be as separate values. In the full theory both belong to one hierarchy of predictions.

### Design rules

- **Keep the body hidden.** Only metabolism, reflexes, actions and the signal system may read or write the true body state. Beliefs, affect and decisions use signals and beliefs only.
- **Don’t program named emotions.** Fear, hope or curiosity are labels for analysing results. No system may branch on them.
- **Affect must do something.** An affective state counts only if changing it changes behaviour, learning or attention.
- **Start simple, then learn.** The first models use the equations above, which can be tested exactly. Neural networks replace them later behind the same components.
- **Claim only function.** The project studies mechanisms that work like emotions. It makes no claim that agents feel anything.

### Built in Milestone 2

Valence compares the believed imbalance *D* with its running average over τ = 5 s. Arousal uses the imbalance expected 10 s ahead:

```math
\text{valence} = \tanh\left(-\frac{D - \bar D}{0.02\,\tau}\right), \qquad \text{arousal} = 1 - e^{-D_{10} / 0.3}
```

```math
D_{10} = \tfrac{1}{2}\sum_i w_i\left((\hat\mu_i - b_i^{*})^2 + \hat\pi_i^{-1}\right)
```

The numbers are first choices, adjusted by looking at single simulated lives:

| Setting | Value |
| --- | --- |
| Set points | Hunger 0 and energy 0.8 with weight 1; integrity 1 with weight 5 |
| Signal noise (standard deviation) | 0.05 per step |
| Process noise *q* | 0.0001 per second |
| Reflex | Releases 0.2 × the energy shortfall per second, from a store of 0.5 |

In the tests, beliefs are about 9 times closer to true hunger than the raw signals are, and about 5 times closer for energy. Energy is harder because the agent doesn’t predict its own reflex.

An unfed agent empties its store after about 50 seconds. A simulated meal makes valence strongly positive while the agent is still hungry, and the effect fades within about 15 seconds.

### Built in Milestone 3

**Perception.** An agent sees up to 10 units ahead in a 200° field of view. It perceives only the 4 nearest agents, 4 nearest food items and 4 nearest dangers, so a crowd can’t hide food. Positions carry an error of 5% of the distance. Nothing blocks the view, and all limits are set per agent.

**World beliefs.** Each thing the agent has seen has a believed position, corrected by precision like the body beliefs. Beliefs about other agents grow uncertain quickly, because agents move, and are forgotten after about 4 seconds out of sight. Food and dangers are remembered far longer. An agent holds at most 8 beliefs of each kind.

**Cause of an injury.** Two explanations compete for the integrity signal: normal healing (*h* = 0) and an injury going on (*h* = 0.1 per second). Each predicts the signal from its own estimate, and the better prediction gains probability:

```math
\hat\mu_c = \mu_c + (0.01 - h_c)\,\Delta t, \qquad P(c \mid o) \propto P(c)\;\mathcal{N}\!\left(o;\ \hat\mu_c,\ \hat\sigma_c^2 + \sigma_o^2\right)
```

The prior *P*(*c*) comes from the world beliefs. An injury is expected to start much sooner when the agent believes it is touching a danger, and that danger is then blamed. The believed integrity is the average over both explanations.

In the tests, an agent notices an injury after about 0.3 s when it sees the danger, and after about 0.7 s from the body alone. In that second case it believes in the injury but not in any particular cause.

### Built in Milestone 4

**Options.** Four times per second, an agent lists what it could do: rest, eat any food it knows of, flee from a danger it is in, or explore in one of 8 directions. If a danger lies on the way to food, it also considers walking around either side.

**Prediction.** For each option it imagines its body over the next 40 seconds, using only its beliefs. It scores option *a* by its expected free energy *G*, where lower is better:

```math
G(a) = \frac{1}{T + T_e}\left(\sum_{t=1}^{T} D_t(a) + T_e\,D_T(a)\right) - \beta\,I(a), \qquad P(a) \propto E(a)\,e^{-\gamma\,G(a)}
```

*D* is the imbalance used for emotion, measured from the unshifted set points. *I* is the expected information: how many map cells the agent would see at the target, each counted by how out of date its knowledge is. *E* favours going on with the current action. This is a simplification of the full theory: it follows one expected course per option and leaves out uncertainty about the body, which is nearly the same for every option.

**Set points that shift.** While an agent walks, its energy set point rises by the energy that walking is expected to take over 10 seconds. The reflex then releases stored energy before it is missed.

**Crowds.** An agent believes in a share of each food item that it can expect to get. The share falls when it sees others there or gets less than expected, and recovers over about 5 minutes. Without this lasting belief, crowds starved around empty items while most food went uneaten.

**Things that are gone.** When something isn’t where it should be in plain view, the agent stops believing in it.

| Setting | Value |
| --- | --- |
| Look-ahead *T*, and how long the final state counts, *Te* | 40 s and 10 s |
| Value of information *β* | 0.004 per map cell |
| Choice precision *γ* | 1,000 |
| Preference for the current action, ln *E* | 3 |
| Eating | 0.2 units per second within 1 unit; 1 unit removes all hunger and stores 0.5 energy |

In a 15-minute run of `MainWorld`, average hunger was about 0.1. About 0.1% of agents were above 0.7 hunger, with no upward trend, and average integrity stayed near 1.

### Built in Milestone 5

**Mood.** Emotion reacts within seconds; mood forms over about 3 minutes. Mood valence *V* follows how well the agent’s own choices promise to keep its body in range, and mood arousal *A* is the average of arousal. Emotional valence would not do as a source, because it follows change and averages to nothing:

```math
\dot V = \frac{1}{180}\left(\tanh\frac{0.02 - \bar D(a)}{0.05} - V\right), \qquad \dot A = \frac{1}{180}\left(\text{arousal} - A\right)
```

Here *D̄(a)* is the average imbalance the agent expects from the action it chose.

**Modulation.** Affect reaches the rest of the mind only through a few values. The first three came with this milestone. Emotion sets the speed of learning *λ*, which has to change quickly. Mood sets the choice precision *γ* and the value of information *β*:

```math
\lambda = e^{\max(0,\,-\text{valence})}, \qquad \gamma = 1000\,e^{2V}, \qquad \beta = 0.004\,e^{-3(A - 0.35)}
```

Things getting worse suggests that beliefs are out of date, so the agent learns faster. A bad mood makes its choices less certain, and lasting demand puts the body before curiosity.

**Memory of places.** Each map cell holds how much food the agent found there. An unseen cell drifts back to the general expectation over about 2 minutes.

**Memory of events.** An event starts when valence becomes strong and ends when it fades. The agent stores where it happened, how much better or worse its body became, and how aroused it was. Arousing events last longer. An agent holds at most 16 events; a new one corrects the memory of the same place, or replaces the faintest. Remembered relief near a place makes walking there more or less attractive.

**Effect.** In the controlled test, only the mood of 40 agents differs: calm agents explore 73% of the time and tense agents 42%. With modulation switched off, the same difference in mood changes nothing. Over four worlds of 50 agents and 10 minutes each:

| Condition | Hunger above 0.7 | Energy below 0.3 |
| --- | --- | --- |
| Modulation and event memory | 1.3% | 1.4% |
| Event memory only | 1.5% | 2.2% |
| Modulation only | 2.0% | 2.2% |
| Neither | 2.7% | 2.9% |

Results vary a lot between worlds, so the order of the two middle rows means little.

**Attention and reflexes.** These were added after Milestone 6, and the tables for Milestones 5 and 6 were measured before that. Attention is precision, and there is a fixed amount of it. Arousal moves it to the kind of thing that bears on the body’s largest gap: food for hunger, dangers for lost integrity. With *n* as the weighted squared gap of each body variable, kind *k* gets:

```math
a_k = \frac{3\,e^{1.5\,\text{arousal}\,r_k}}{\sum_j e^{1.5\,\text{arousal}\,r_j}}, \qquad r_{\text{food}} = \frac{n_{\text{hunger}}}{\sum_i n_i + 0.1}, \quad r_{\text{danger}} = \frac{n_{\text{integrity}}}{\sum_i n_i + 0.1}, \quad r_{\text{agent}} = 0
```

A typical agent can perceive 4 × *a* things of a kind at once (at least 1 and at most 8), and the variance of their positions is divided by *a*. Low energy has nothing to look for, so it leaves attention spread out. Things that lose attention are not taken to be gone.

Arousal also sets the strength *g* of the energy reflex. Under demand the body draws on its store at once; in calm, planned rest takes over:

```math
g = e^{2\,(\text{arousal} - 0.35)}
```

In the controlled test, tired agents with high arousal rest 24% of the time and have 0.15 left in their store after 5 seconds. Calm ones rest 55% and have 0.37 left. With modulation off, arousal changes neither. Across three worlds of 50 agents and 10 minutes each, these two effects made no measurable difference to how well agents keep their bodies in range.

### Built in Milestone 6

**Networks.** Each agent has three small neural networks with one hidden layer of 6 to 8 units. All learn while the agent lives, one gradient step at a time, and emotion sets the speed through the speed of learning *λ*:

```math
\Delta W = -\eta\,\lambda\,\nabla_W\,\tfrac{1}{2}\,\lVert \text{error} \rVert^2
```

| Network | Predicts | Error it learns from |
| --- | --- | --- |
| Body | Change of hunger and energy per second, from activity, hunger and energy shortfall | Body signal minus predicted signal, every step |
| World | Food items in a map cell, from its position | Food found minus food expected, for cells in view and some remembered ones |
| Habits | Value of each kind of action, from the believed body and the closeness of food | Reward plus the value of what follows, minus the value expected |

**Swapping models.** `BodyModel`, `WorldModel` and `HabitModel` answer for either kind of model, so the rest of the mind doesn’t know which is in use. The `Features` object of each scene has a switch for each. In `MainWorld` all are fixed, and agents behave as in Milestone 5. In `LearningWorld` all are learned.

**Reflexes and planning.** The body network first learned that energy comes back by itself, because a reflex releases it from a store. Plans that counted on this rested too little. The network now sees how far energy is below its set point, so it can tell the reflex from the activity, and plans leave the reflex out.

**Habits.** The reward is the fall in believed imbalance *D* during an action, times 10. What follows counts for about 20 seconds. Habit values act as the prior *E* of the choice, beside the preference for going on.

**What a newborn knows.** Nothing about its body. About the world it expects as much food everywhere as the fixed model does.

**Effect.** In the scenario, bodies grow hungry 1.5 times as fast as the fixed model expects, walking costs 3 times as much and rest restores twice as much. Average imbalance of the true bodies over the last 5 of 10 minutes, for 50 agents in two worlds that were not used for tuning:

| Learned models | Average imbalance |
| --- | --- |
| None | 0.044 |
| Habits only | 0.036 |
| World only | 0.029 |
| Body only | 0.010 |
| All three | 0.009 |

With typical bodies, learning lowers it from 0.046 to 0.021. With food only in the north of the world, it falls from 0.42 to 0.37, but agents are hungry as often as before.

A step with 1,000 agents in `MainWorld` takes 1.1 ms with learned models and 0.7 ms with fixed ones.

### Built in Milestone 7

**Question.** Do emotion-like states arise that nobody programmed? Valence, arousal, mood and modulation come from written formulas, so finding them again would prove nothing. They are left out of the search, which uses beliefs about the body, the chance of an injury, the outlook, known food and dangers, and habits.

**Experiment.** Six worlds of 1,001 agents run for 10 minutes in `MainWorld` and in `LearningWorld`, without an intervention and with each of seven. Interventions start at 3 minutes. The analysis describes the states with PCA and sorts them into groups with k-means. Groups are found in three worlds and judged in the other three. All four questions must get a yes, and the limits were set before the full runs:

| Question | Needed | `MainWorld` | `LearningWorld` |
| --- | --- | --- | --- |
| Structure: are there separate groups? | Silhouette above that of data without groups | Yes: 0.31 against 0.25 | Yes: 0.41 against 0.19 |
| Structure: are they the same in other worlds? | Agreement of 0.8 | Yes: 0.85 | Yes: 0.99 |
| Persistence: do they last? | Half of the excess over chance left after 10 s | No: 0.08 | No: 0.09 |
| Function: do they tell what an agent does 10 s later, beyond its body, action and known food? | 0.01 bits | No: 0.001 | No: 0.001 |
| Cause: does changing an internal state change behaviour? | A clear effect on actions | Yes: 7 of 7 | Yes: 7 of 7 |

**Result.** Emotion-like states have not been shown to emerge. The groups are mainly needy and satisfied bodies. They come and go with meals, within about 10 seconds, and say almost nothing that the body doesn’t already say. Only mood lasts, and it was designed to.

**Interventions.** The first row is the average imbalance of the true bodies from 4 to 10 minutes. The others are the matched difference from it, with the 95% confidence interval over the six worlds:

| Condition | `MainWorld` | `LearningWorld` |
| --- | --- | --- |
| No intervention | 0.032 | 0.016 |
| Body signals 10 times as noisy | −0.0092 ± 0.0007 | +0.2635 ± 0.0013 |
| The same, and the agent knows it | −0.0125 ± 0.0006 | +0.0746 ± 0.0051 |
| Arousal held at 0.05 | −0.0009 ± 0.0007 | +0.0069 ± 0.0002 |
| Arousal held at 0.9 | +0.0023 ± 0.0005 | −0.0026 ± 0.0001 |
| Valence held at −0.9 | −0.0020 ± 0.0008 | −0.0022 ± 0.0003 |
| Mood valence held at −0.9 | −0.0101 ± 0.0005 | −0.0002 ± 0.0001 |
| Mood valence held at 0.9 | +0.0003 ± 0.0010 | −0.0043 ± 0.0003 |

Learned models depend on signals the agent can trust. With noisy signals, imbalance in `LearningWorld` rises from 0.016 to 0.28, while agents with fixed models do slightly better than before, as they explore less and eat more. Learning agents that know their signals are noisy keep their bodies closer to the set points than those that don’t, but their beliefs drift further from the truth. The reason has not been tested; a likely one is that the body network learns from errors that are mostly noise.

**What the result doesn’t say.** Cause is a weak test here, because affect was built to change behaviour. The result holds for these agents, whose affect follows fixed equations. A trainable affect network, left for later in Milestone 5, would be the next thing to put through the same experiment.

**Running it again.** The runs take about 20 minutes and 5 GB, and the analysis under a minute. It prints its report and saves it beside the recordings:

```bash
python3 -m venv .venv && .venv/bin/pip install -r tools/emergence/requirements.txt
python3 tools/emergence/run.py Builds/agent-world --parallel 5
.venv/bin/python tools/emergence/analyze.py Recordings/emergence
```

## Testing and tooling

All 180 EditMode tests and 17 PlayMode tests pass in Unity 6000.7.1f1. The EditMode tests live in the `AgentWorld.Tests.EditMode` assembly, which builds only in the Editor and only when tests are included.

| Test fixture | Tests | What it covers |
| --- | --- | --- |
| `AgentMetabolismTests` | 8 | Hunger and energy rates, energy use by action, clamping to 0–1, zero time step |
| `AgentMovementTests` | 13 | Movement by speed × time step, stopping at the edge of the world, facing the direction of movement, standing still |
| `ActionTests` | 19 | Scores of imagined options, choice, eating and regrowth, resting, exploring, leaving and avoiding dangers, crowds splitting up, shifting set point, choice blind to the body except through beliefs, a population that stays in range for 10 minutes in four worlds |
| `AgentSimulationSystemGroupTests` | 3 | 60 steps in a test world, determinism across two worlds over 1000 steps, group placed under the fixed-step group |
| `SimulationRandomTests` | 4 | Same seed and stream repeat, different seeds or streams differ, zero inputs give a valid state |
| `AgentRandomSeedingSystemTests` | 3 | Seeding from seed and id, no reseeding of a used stream, no seeding without a config |
| `AgentSpawnSystemTests` | 7 | Count and unique ids, spawn area, spawning once, waiting for a config, several spawners, repeatable placement that doesn’t depend on population size |
| `HeadlessRunTests` | 27 | Command-line arguments, exact repeats for a seed, no dependence on how steps are split across frames, checksum changes with seed, steps, population, resources, beliefs, affect and memory |
| `ResourceSpawnSystemTests` | 4 | Count and unique ids, spawning once, spawn area, placement that depends on the seed but not on the count, placement independent of agents |
| `MotionSmoothingTests` | 10 | Blend factor and its limits, new agents drawn in place, drawing between the last two steps, eyes attached to the drawn body, simulation unchanged by drawing |
| `InteroceptionTests` | 12 | Signal noise, reflex and its limits, belief prediction and correction, valence and arousal, beliefs tracking the hidden body, beliefs and affect blind to the body except through signals |
| `PerceptionTests` | 12 | Range, field of view and attention, agreement with checking everything, independence of creation order, position noise, world beliefs that sharpen, fade, get replaced and are dropped when a thing is gone, knowledge of places |
| `InjuryTests` | 8 | Harm and healing, blaming a visible danger, inferring an unseen one, no false alarms from noise, faster detection when the danger is seen |
| `DangerSpawnSystemTests` | 1 | Count, unique ids, spawn area, spawning once |
| `AffectiveDynamicsTests` | 11 | Mood that forms slowly and follows circumstances, modulation, mood that changes behaviour only through modulation, faster learning when things get worse, attention that follows the body’s needs, arousal that shifts rest to reflex |
| `MemoryTests` | 9 | Memory of food by place, events stored where they happened, merging, forgetting and replacing them, avoiding bad places and returning to good ones |
| `MemoryUseTests` | 1 | Steps leave no temporary memory behind |
| `LearningTests` | 11 | Learning along the gradient, learning an unusual body and where food is, habits that follow reward and steer choice, speed set by emotion, fixed models that never learn, learned models that beat fixed ones, exact repeats |
| `AgentFeaturesTests` | 6 | Models that reach every agent and follow changes, agents that keep their own without the singleton, affect modulation and event memory on and off |
| `RecordingTests` | 11 | Rows in agent order, recorded values that match the agents, exact repeats, runs unchanged by recording, interventions that leave a run alone until they start and then hold or scale a state |

Tests of systems create their own `World`, add only the systems under test, and set the time step by hand, so they never depend on the Editor’s world or frame rate.

The PlayMode tests live in the `AgentWorld.Tests.PlayMode` assembly. `MainWorldTests` holds 8 tests. `LearningWorldTests` runs the same 8 in `LearningWorld` and adds `EveryAgentLearns`. Each test loads the real scene, waits for the baked agents to stream in, and unloads the scene afterwards.

| PlayMode test | What it checks |
| --- | --- |
| `Scene_LoadsWithoutErrors` | The scene loads and runs for 10 frames with no errors logged |
| `Spawner_CreatesItsPopulationWithUniqueIds` | The scene’s spawner creates every agent in its id range, and no two agents share an id |
| `ResourceSpawner_CreatesFoodWithUniqueIds` | The scene’s spawner creates its food with unique ids and an amount above zero |
| `Agents_AreSeededFromConfig` | Every agent’s random stream started from the config seed and its id |
| `Agents_MoveAndMetabolizeOverFixedSteps` | After at least 5 fixed steps of walking, an agent is within bounds, its hunger is up and its energy, including the store, is down |
| `SeededRun_RepeatsExactly` | Two 1,000-step runs of the scene with the same seed end in exactly the same state, and a run with another seed doesn’t |
| `Agents_AreDrawnMovingEvenly` | Over 30 frames, an agent’s drawn position moves by exactly its speed × frame time, while its simulated position moves in steps |
| `Agents_BelieveInDangersThatExist` | Dangers spawn with unique ids, and every danger an agent believes in is close to a real one |
| `EveryAgentLearns` | In LearningWorld only: after 400 steps, every agent uses learned models and its weights have changed |

The seeding test relies on every agent drawing the same number of random numbers per step, so it must change once behaviour makes that differ.

### Editor workflow

The Unity CLI drives the open Editor through the Pipeline package. A change is checked in this order:

1. Edit C# files on disk.
2. Recompile and wait for the domain reload: `unity command script recompile --wait`.
3. Run the EditMode tests: `unity command test run --mode editor --filter-type assembly --filter AgentWorld.Tests.EditMode --async-tests true --wait`.
4. Run the PlayMode tests: `unity command test run --mode playmode --async-tests`, then read the results with `unity command test status`.
5. Confirm zero console errors: `unity command console status`.
6. When a change affects runtime behaviour, enter Play mode once and read entity state with `unity command script eval`.

The installed Unity CLI is 1.4.0; `unity self-update` installs newer versions.

**Long runs and memory.** Unity releases temporary memory on the main thread only when a frame ends, and a test or script runs all its steps in one frame. Systems therefore keep their working collections between steps, and `MemoryUseTests` fails if a step leaves temporary memory behind. Experiment scripts run in the Editor should be split into short batches and stop themselves if memory grows.

## Known limitations and open questions

Agents now live from what they find in their world; the limits below are known and accepted for now.

### Limitations

- **Simple bodies.** Metabolism uses fixed linear rates, and a body at its limits has no further effect: agents don’t die, slow down or weaken.
- **Agents know some of the rules.** They are given the rates of eating, regrowth, healing and harm. Only metabolism and the density of food can be learned, and agents use fixed models for those unless told otherwise.
- **Agents pass through each other.** Nothing keeps them apart, so groups at food overlap.
- **Affect shapes only part of the mind.** It reaches the other systems only through the modulation values, and its equations are fixed, not learned. Its effects on attention and the reflex have not been shown to help agents.
- **Presentation only smooths motion.** Agents look the same whatever their body state or emotion, and an agent that jumps to a new place would be drawn sliding there for one step.
- **Headless runs need a player build.** The Editor has no headless entry point.
- **Uniform population.** Every spawned agent has the prefab’s speed, body and senses. Agents differ only in where they start and in their random streams.
- **Id collisions are possible.** `AgentId` is a 32-bit hash for authored agents, so one could in rare cases match another agent’s id and share its random stream. Nothing checks that spawner id ranges don’t overlap.
- **Determinism is single-machine.** Results are not verified across machines, operating systems or CPU architectures.
- **Thin PlayMode coverage.** The tests cover scene loading, spawning, seeding, basic behaviour, danger beliefs, learning, exact repeats and drawn positions. None checks the rendered image.

### Open questions

- Will the world stay 2D? Agents start on a ground plane, but full 3D movement isn’t ruled out.
- What target population size should performance work aim for? The spawner’s default is 1,000 agents.
- Is cross-machine determinism a requirement, or only same-machine reproducibility?
- Which body variables should come after hunger, energy and integrity? Fatigue, temperature and social need are candidates.

## Future developments: milestones

Milestones 0 to 6 are done, and Milestone 7 is built but not merged yet. One further milestone is proposed. The milestones follow active interoceptive inference, so the body and emotion come before decisions. The order and scope are a first draft, and no dates are set.

**Seven milestones build from body and emotion to social life.** The order is proposed, and no dates are set.

| Milestone | Status | Scope | Done when |
| --- | --- | --- | --- |
| M0 · Simulation core | Done · PR #1 | Assemblies, fixed time step, seeded random streams, 16 EditMode tests | Merged to main |
| M1 · World, population and headless runs | Done · PRs #3–#6 | Agent spawner, resources in the world, presentation layer, headless runner with a seed argument | A seeded headless run of a spawned population repeats exactly |
| M2 · Body and interoception | Done · PR #10 | Hidden body state, noisy internal signals, body beliefs, and emotion computed from them | Beliefs track the hidden body and emotion follows from them, in repeatable tests |
| M3 · Perception and world beliefs | Done · PR #12 | Agents sense nearby agents, food and dangers, and hold beliefs about them | Perception and world beliefs are tested and deterministic |
| M4 · Action by active inference | Done · PR #14 | Agents eat, rest, explore or flee by predicting the effects on body and world | Agents keep their bodies in range and act before a need becomes urgent |
| M5 · Affective dynamics and memory | Done · PR #17 | Fast emotions and slow moods that tune learning and exploration; memory of places and events | Changing the affective state changes behaviour in a controlled test |
| M6 · Learning | Done · PR #19 | Neural models of body and world, trained by prediction error and homeostatic reward | A learned model beats the fixed model in a set scenario |
| M7 · Emergence experiments | Built, not merged yet | Record internal states, look for emotion-like patterns, and intervene on them | A repeatable experiment shows whether such states emerge |
| M8 · Social interaction | Proposed | Relationships between agents, signals, and social influence on emotion and choices | Relationships change through interactions, covered by tests |

Each milestone ends with tests for its new systems, a determinism check with a fixed seed, and zero console errors.

### M1 · World, population and headless runs

- [x] Agent spawner that assigns each spawned agent a stable `AgentId`
- [x] Resources in the world, such as food, that agents can later perceive and use
- [x] Presentation layer that reads simulation state and smooths motion between fixed steps
- [x] Headless runner that takes a seed and a step count from the command line
- [x] PlayMode test that runs the scene and checks a seeded run repeats exactly
- [x] Decide whether to keep or remove Unity Physics (removed, because nothing used it)

### M2 · Body and interoception

- [x] Body state with an expected value and importance for each variable, hidden from cognition
- [x] Noisy internal signals drawn from each agent’s random stream
- [x] Body beliefs with precision, corrected by prediction errors
- [x] Energy store and a reflex that releases it when the energy signal falls below its set point
- [x] Valence and arousal computed from beliefs instead of authored, and included with the beliefs in the headless checksum

### M3 · Perception and world beliefs

- [x] Spatial index for nearby agents, resources and dangers
- [x] Dangers in the world that can harm the body
- [x] Perception range and limits set per agent at authoring time
- [x] Beliefs about the world, and about what causes a body signal, corrected the same way as body beliefs

### M4 · Action by active inference

- [x] Prediction of how each action changes the body and the world, with set points that shift ahead of a demand
- [x] Choice between eat, rest, explore and flee by expected body state and expected information
- [x] Eating that uses up food, and food that grows back
- [x] Movement driven by the chosen action instead of the placeholder bounce

### M5 · Affective dynamics and memory

- [x] Affect with two time scales: fast emotion and slow mood
- [x] Affect that changes the speed of learning, choice precision and exploration
- [x] Per-agent memory of places and events, stored in dynamic buffers
- [x] Test that changes the affective state directly and measures the effect on behaviour
- [ ] Left for later: affect as a small continuous-time recurrent network that can be trained
- [x] Affect that changes attention and the balance between reflex and action

### M6 · Learning

- [x] Neural models of the body and the world, trained by prediction error
- [x] Action learning from homeostatic reward
- [x] Interface that lets fixed and learned models be swapped
- [x] Scenario for comparing learned and fixed behaviour

### M7 · Emergence experiments

- [x] Recording of internal states and behaviour over a run
- [x] Analysis of those states with PCA and clustering, outside the simulation
- [x] Interventions that change one internal state and compare matched seeded runs, such as making body signals too noisy to trust

### M8 · Social interaction

- [ ] Relationship state between pairs of agents
- [ ] Signals agents send and perceive
- [ ] Beliefs about other agents, and social influence on affect and choices

### Cross-cutting work

- [x] Logging and export of run data for analysis
- [ ] Profiling as the population grows
- [x] Update the Unity CLI to the latest version
