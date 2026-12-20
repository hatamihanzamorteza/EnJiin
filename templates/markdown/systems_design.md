# {{ProjectName}} - Systems design

> Genre: {{Genre}} | Scale: {{Scale}}

## System inventory

<!-- TODO: List the simulation and systems. Full mechanic documents live
     under `mechanics/`. -->

| System | Simulates | Player-facing surface | Update rate |
| --- | --- | --- | --- |
| ... | ... | ... | tick / turn / event |

## Feedback rules

<!-- TODO: For each system, how does the player perceive it working?
     A system without readable feedback is invisible work. -->

| System | Readable signal | Noise risk |
| --- | --- | --- |
| ... | ... | ... |

## Simulation budget

<!-- TODO: What complexity is affordable at target performance
     ({{TargetPerformance}})? Which systems degrade gracefully under
     load? -->

## Determinism and saves

<!-- TODO: Which systems must be deterministic (multiplayer, replays)?
     What is stored in a save and what is re-simulated on load? -->

## Emergence watchlist

<!-- TODO: System interactions likely to surprise. Note intended
     emergent behaviors and intended guardrails. -->
