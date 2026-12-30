# agent-world

## Project purpose

An experimental agent-based simulation of autonomous
agents with perception, emotions, memory, learning,
decision-making and social interactions.

The project is a simulation framework rather than
a conventional game.

## Technology

- Unity 6 LTS
- Universal Render Pipeline
- C#
- Unity Entities / ECS
- Unity Jobs and Burst
- Unity Mathematics
- Unity Test Framework

## Architecture

- Separate simulation from visualization.
- Prefer data-oriented design for simulation systems.
- Use explicit system dependencies and update ordering.
- Keep simulation time independent of rendering time.
- Support seeded, reproducible stochastic processes.
- Support running simulations without visualization.
- Keep cognitive models modular and replaceable.
- Avoid unnecessary managed allocations in simulation loops.

## Unity conventions

- Preserve asset GUIDs and .meta files.
- Move and rename assets through Unity when possible.
- Use assembly definitions for major subsystems.
- Prefer stable Unity APIs.
- Do not modify generated project files.
- Do not introduce new dependencies without justification.

## Testing

- Write tests for simulation algorithms.
- Test deterministic behavior with fixed random seeds.
- Use EditMode tests for computational models.
- Use PlayMode tests for integration.
- Check Unity compilation after code changes.

## Git

- Keep changes small and focused.
- Do not commit generated files.
- Do not commit secrets or credentials.
- Do not commit or push without user approval.
- Do not use destructive Git commands without approval.

## AI workflow

- Read relevant architecture documentation before coding.
- Explain significant architectural decisions.
- Use Unity CLI to inspect Editor state when necessary.
- Verify compilation and tests after modifications.
- Report unresolved errors and assumptions.
- Keep the Agent World design document up to date: update it
  whenever a change affects what it describes.
  https://claude.ai/artifact/SpDpf8tdVHM5Svt4vVKPsS
  Edit the original first, then make the same change in the
  copy at docs/design.md.
