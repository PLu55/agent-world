#!/usr/bin/env python3
"""Records the runs of the emergence experiment with a built player.

Every condition is run with the same seeds. A condition changes one internal
state of all agents at ONSET seconds; until then its runs equal the baseline's.
Finished runs are kept, so the script can be stopped and started again. Delete
the output folder after changing the simulation.

    python3 tools/emergence/run.py Builds/agent-world
"""
import argparse
import os
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ONSET = 180  # seconds
CONDITIONS = {
    "baseline": [],
    # Signals too noisy to trust, without and with the agent knowing it.
    "noise": ["signalNoise=10"],
    "noise-known": ["signalNoise=10", "signalTrust=0.01"],
    "arousal-low": ["arousal=0.05"],
    "arousal-high": ["arousal=0.9"],
    "valence-low": ["valence=-0.9"],
    "mood-low": ["moodValence=-0.9"],
    "mood-high": ["moodValence=0.9"],
}
SCENES = ["MainWorld", "LearningWorld"]
STEPS_PER_SECOND = 60


def record(player, folder, scene, condition, seed, seconds, workers):
    recording = folder / f"{scene}_{condition}_{seed}.csv"
    if recording.with_suffix(".json").exists():
        return f"{recording.stem}: already done"
    command = [
        str(player), "-batchmode", "-nographics", "-job-worker-count", str(workers),
        "-logFile", str(recording.with_suffix(".log")),
        "-simSteps", str(seconds * STEPS_PER_SECOND), "-simSeed", str(seed), "-simScene", scene,
        # The baseline is also used to look for states, which takes finer steps.
        "-simRecord", str(recording), "-simRecordEvery", "60" if condition == "baseline" else "300",
    ]
    for intervention in CONDITIONS[condition]:
        command += ["-simIntervene", f"{intervention}@{ONSET}"]
    start = time.monotonic()
    code = subprocess.run(command, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode
    if code != 0 or not recording.with_suffix(".json").exists():
        raise RuntimeError(f"{recording.stem} failed with exit code {code}; see {recording.with_suffix('.log')}")
    return f"{recording.stem}: {time.monotonic() - start:.0f} s"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("player", type=Path)
    parser.add_argument("--out", type=Path, default=Path("Recordings/emergence"))
    parser.add_argument("--seeds", type=int, nargs="+", default=[1, 2, 3, 4, 5, 6])
    parser.add_argument("--scenes", nargs="+", default=SCENES, choices=SCENES)
    parser.add_argument("--conditions", nargs="+", default=list(CONDITIONS), choices=list(CONDITIONS))
    parser.add_argument("--seconds", type=int, default=600, help="simulated time per run")
    parser.add_argument("--parallel", type=int, default=3, help="runs at the same time")
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)

    workers = max(1, (os.cpu_count() or 4) // args.parallel - 1)
    failed = False
    with ThreadPoolExecutor(args.parallel) as pool:
        jobs = [pool.submit(record, args.player.resolve(), args.out, scene, condition, seed, args.seconds, workers)
                for scene in args.scenes for condition in args.conditions for seed in args.seeds]
        for job in jobs:
            try:
                print(job.result(), flush=True)
            except RuntimeError as error:
                failed = True
                print(error, file=sys.stderr, flush=True)
    return failed


if __name__ == "__main__":
    sys.exit(main())
