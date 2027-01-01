#!/usr/bin/env python3
"""Looks for emotion-like states in the runs recorded by run.py.

Groups what goes on in the agents' minds and asks four questions about the
groups. Their thresholds are set below and were chosen before any data was seen:

  structure    Are there separate groups, the same ones in other worlds?
  persistence  Do they outlast the moment?
  function     Do they tell what an agent will do, beyond its body, what it is
               doing and the food it knows of?
  cause        Does changing an internal state change what agents do?

Valence, arousal, mood and modulation are computed by formulas the designer
wrote, so finding those again would prove nothing. They are left out of the
search and only used to describe what it finds.

    .venv/bin/python tools/emergence/analyze.py Recordings/emergence
"""
import argparse
import io
import json
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np

from run import CONDITIONS, ONSET

ACTIONS = ["None", "Rest", "Eat", "Explore", "Flee"]
MIND = ["belief_hunger", "belief_energy", "belief_integrity", "injury_probability", "outlook",
        "known_food", "known_dangers", "habit_rest", "habit_eat", "habit_explore", "habit_flee"]
AFFECT = ["valence", "arousal", "mood_valence", "mood_arousal"]
BODY = ["body_hunger", "body_energy", "body_integrity"]
COLUMNS = ["step", "agent", "action"] + BODY + MIND + AFFECT

WARM_UP = 120             # seconds left out, while agents get used to the world
SETTLE = 60               # seconds left out after an intervention starts
GROUP_COUNTS = range(2, 7)
SAMPLE = 20000            # rows used for grouping
LAG = 10                  # seconds, for persistence and function

MIN_AGREEMENT = 0.8       # adjusted Rand index between groups found in separate worlds
MIN_RETENTION = 0.5       # of the excess over chance that is left after LAG
MIN_GAIN = 0.01           # bits per prediction, and above every shuffle
SET_POINT = np.array([0.0, 0.8, 1.0])
WEIGHT = np.array([1.0, 1.0, 5.0])


class Run:
    """A recording: a dictionary of columns, each with a row per sample and a column per agent."""

    def __init__(self, path):
        self.info = json.loads(path.with_suffix(".json").read_text())
        text = path.read_bytes()
        names = text[:text.index(b"\n")].decode().split(",")
        for number, action in enumerate(ACTIONS):
            text = text.replace(f",{action},".encode(), f",{number},".encode())
        table = np.loadtxt(io.BytesIO(text), delimiter=",", skiprows=1, dtype=np.float32,
                           usecols=[names.index(name) for name in COLUMNS])
        shape = (-1, self.info["agents"])
        self.data = {name: table[:, i].reshape(shape) for i, name in enumerate(COLUMNS)}
        assert (self.data["agent"] == self.data["agent"][0]).all(), "agents are not in the same order in every sample"
        self.time = self.data["step"][:, 0] * self.info["timestep"]

    def mind(self, start):
        return np.stack([self.data[name][self.time >= start] for name in MIND], axis=-1)


def load(path):
    return Run(path)


# Structure

def nearest(points, centers):
    return np.argmin(((points ** 2).sum(-1, keepdims=True) - 2 * points @ centers.T + (centers ** 2).sum(-1)), axis=-1)


def find_groups(points, count, rng, tries=5):
    """k-means with k-means++ starts. Returns the centers of the best try."""
    best, best_spread = None, np.inf
    for _ in range(tries):
        centers = points[rng.integers(len(points))][None]
        while len(centers) < count:
            distance = np.maximum(0, ((points[:, None] - centers) ** 2).sum(-1).min(1))
            centers = np.vstack([centers, points[rng.choice(len(points), p=distance / distance.sum())]])
        for _ in range(100):
            labels = nearest(points, centers)
            moved = np.stack([points[labels == i].mean(0) if (labels == i).any() else centers[i] for i in range(count)])
            if np.allclose(moved, centers, atol=1e-5):
                break
            centers = moved
        spread = ((points - centers[nearest(points, centers)]) ** 2).sum()
        if spread < best_spread:
            best, best_spread = centers, spread
    return best


def agreement(a, b):
    """Adjusted Rand index: 1 for the same grouping, 0 for chance."""
    table = np.zeros((a.max() + 1, b.max() + 1))
    np.add.at(table, (a, b), 1)
    pairs = lambda n: (n * (n - 1) / 2).sum()
    both, in_a, in_b = pairs(table), pairs(table.sum(1)), pairs(table.sum(0))
    expected = in_a * in_b / pairs(np.array([len(a)]))
    return 1.0 if in_a + in_b == 2 * expected else (both - expected) / ((in_a + in_b) / 2 - expected)


def silhouette(points, labels):
    """How much closer points are to their own group than to the next, -1 to 1."""
    distance = np.sqrt(np.maximum(0, (points ** 2).sum(1)[:, None] - 2 * points @ points.T + (points ** 2).sum(1)))
    groups = np.unique(labels)
    if len(groups) < 2:
        return -1.0
    sizes = np.array([(labels == g).sum() for g in groups])
    sums = np.stack([distance[:, labels == g].sum(1) for g in groups], axis=1)
    own = np.searchsorted(groups, labels)
    rows = np.arange(len(points))
    inside = sums[rows, own] / np.maximum(1, sizes[own] - 1)
    means = sums / sizes
    means[rows, own] = np.inf
    outside = means.min(1)
    return float(np.where(sizes[own] > 1, (outside - inside) / np.maximum(inside, outside), 0).mean())


def without_groups(points, rng):
    """Data with the same distribution of each variable and the same rank
    correlations, but no other structure (a Gaussian copula). This is strict:
    clumps within one variable, such as a probability near 0 or 1, are kept, so
    only groups that are combinations of states can do better."""
    ranks = np.argsort(np.argsort(points + 1e-6 * rng.standard_normal(points.shape), axis=0), axis=0)
    normal = np.sort(rng.standard_normal(points.shape), axis=0)
    scores = np.take_along_axis(normal, ranks, axis=0)
    drawn = rng.multivariate_normal(np.zeros(points.shape[1]), np.cov(scores.T), size=len(points))
    return np.take_along_axis(np.sort(points, axis=0), np.argsort(np.argsort(drawn, axis=0), axis=0), axis=0)


# Persistence

def retention(labels, lag):
    """Part of the excess over chance of being in the same group that is left
    after lag samples. labels: samples x agents."""
    share = np.bincount(labels.ravel()) / labels.size
    chance = (share ** 2).sum()
    return float(((labels[lag:] == labels[:-lag]).mean() - chance) / (1 - chance))


# Function

def chances(key, outcome, outcomes, prior):
    """Chance of each outcome per key, by counting. Keys seen little lean on prior."""
    counts = np.zeros((len(prior), outcomes))
    np.add.at(counts, (key, outcome), 1)
    counts += 5 * prior
    return counts / counts.sum(1, keepdims=True)


def added_information(context, labels, outcome, train, rng, shuffles=10):
    """Bits per prediction that the labels add to what the context says about
    the outcome, on the rows outside train. Counted from what the same labels
    give when shuffled among rows with the same context, because splitting the
    counts changes the result by itself. Also the most that a shuffle gives."""
    count, outcomes = labels.max() + 1, outcome.max() + 1
    contexts = context.max() + 1
    overall = np.bincount(outcome[train], minlength=outcomes) + 1.0
    known = chances(context[train], outcome[train], outcomes, np.tile(overall / overall.sum(), (contexts, 1)))

    def gain(extra):
        key = context * count + extra
        better = chances(key[train], outcome[train], outcomes, np.repeat(known, count, axis=0))
        rows = ~train
        return float(np.log2(better[key[rows], outcome[rows]] / known[context[rows], outcome[rows]]).mean())

    shuffled = []
    order = np.lexsort((train, context))
    for _ in range(shuffles):
        mixed = np.empty_like(labels)
        mixed[order] = labels[np.lexsort((rng.random(len(labels)), train, context))]
        shuffled.append(gain(mixed))
    usual = np.mean(shuffled)
    return gain(labels) - usual, max(shuffled) - usual


# Cause

T95 = {1: 12.71, 2: 4.30, 3: 3.18, 4: 2.78, 5: 2.57, 6: 2.45, 7: 2.36, 8: 2.31, 9: 2.26, 10: 2.23, 11: 2.20}


def interval(differences):
    """Mean and half the width of its 95% confidence interval, over seeds."""
    n = len(differences)
    return np.mean(differences), T95.get(n - 1, 2.0) * np.std(differences, ddof=1) / np.sqrt(n)


def behaviour(run, start, end):
    window = (run.time >= start) & (run.time <= end) & (np.round(run.time) % 5 == 0)
    data = {name: values[window] for name, values in run.data.items()}
    body = np.stack([data[name] for name in BODY], axis=-1)
    belief = np.stack([data["belief_" + name[5:]] for name in BODY], axis=-1)
    result = {f"{action} %": 100 * (data["action"] == i).mean() for i, action in enumerate(ACTIONS) if i}
    result["imbalance"] = (0.5 * WEIGHT * (body - SET_POINT) ** 2).sum(-1).mean()
    result["belief error"] = np.abs(belief - body).mean()
    return result


def check_matched(baseline, changed):
    """Until the intervention both runs must be exactly the same."""
    common = np.isin(baseline.time, changed.time) & (baseline.time < ONSET)
    before = changed.time < ONSET
    for name in COLUMNS:
        if not np.array_equal(baseline.data[name][common], changed.data[name][before]):
            raise ValueError(f"{name} differs from the baseline before the intervention")


# The experiment

def explore(runs, rng, out):
    for run in runs:
        if not np.allclose(np.diff(run.time), 1, atol=1e-3):
            sys.exit("baseline runs must be sampled once per second")
    train, test = runs[:len(runs) // 2], runs[len(runs) // 2:]
    pick = lambda group, n: (lambda rows: rows[rng.choice(len(rows), min(n, len(rows)), replace=False)])(
        np.concatenate([run.mind(WARM_UP).reshape(-1, len(MIND)) for run in group]))
    sample = pick(train, SAMPLE)
    used = sample.std(0) > 1e-6  # habits are all 0 for agents that don't have them
    names = [name for name, keep in zip(MIND, used) if keep]
    mean, sd = sample[:, used].mean(0), sample[:, used].std(0)
    scale = lambda points: (points[..., used] - mean) / sd
    a, b, held_out = scale(sample), scale(pick(test, SAMPLE)), scale(pick(test, 3000))

    values, vectors = np.linalg.eigh(np.cov(a.T))
    values, vectors = values[::-1] / values.sum(), vectors[:, ::-1]
    out("\n**Main directions (PCA)**\n\n| Component | Variance | Strongest parts |\n| --- | --- | --- |")
    for i in range(min(4, len(names))):
        parts = sorted(zip(vectors[:, i], names), key=lambda part: -abs(part[0]))[:4]
        sign = np.sign(parts[0][0])
        out(f"| {i + 1} | {100 * values[i]:.0f}% | " + ", ".join(f"{name} {sign * w:+.2f}" for w, name in parts) + " |")

    # The number of groups is chosen on the first half of the worlds only.
    half = len(a) // 2
    inner = a[rng.permutation(len(a))]
    options = []
    surrogates = [without_groups(a, rng) for _ in range(5)]
    for count in GROUP_COUNTS:
        centers = find_groups(inner[:half], count, rng)
        probe = inner[half:half + 3000]
        real = silhouette(probe, nearest(probe, centers))
        null = [silhouette(s[:3000], nearest(s[:3000], find_groups(s, count, rng, tries=2))) for s in surrogates]
        options.append((real - max(null), count))
    count = max(options)[1]

    centers = find_groups(a, count, rng)
    same = agreement(nearest(held_out, centers), nearest(held_out, find_groups(b, count, rng)))
    real = silhouette(held_out, nearest(held_out, centers))
    null = max(silhouette(s[:3000], nearest(s[:3000], find_groups(s, count, rng, tries=2)))
               for s in [without_groups(b, rng) for _ in range(10)])
    structure = real > null and same >= MIN_AGREEMENT

    labels = [nearest(scale(run.mind(WARM_UP)), centers) for run in test]
    at = lambda run, name: run.data[name][run.time >= WARM_UP]
    joined = lambda name: np.concatenate([at(run, name).ravel() for run in test])
    flat = np.concatenate([group.ravel() for group in labels])
    out(f"\n**Groups ({count}), described on worlds not used to find them**\n")
    columns = names + AFFECT
    out("| Group | Share | " + " | ".join(columns) + " | " + " | ".join(ACTIONS[1:]) + " |")
    out("| --- " * (2 + len(columns) + len(ACTIONS) - 1) + "|")
    action = joined("action")
    described = {name: joined(name) for name in columns}
    for g in range(count):
        own = flat == g
        if not own.any():
            continue
        out(f"| {g + 1} | {100 * own.mean():.0f}% | " + " | ".join(f"{described[name][own].mean():.2f}" for name in columns)
            + " | " + " | ".join(f"{100 * (action[own] == i).mean():.0f}%" for i in range(1, len(ACTIONS))) + " |")

    kept = np.mean([retention(group, LAG) for group in labels])
    out("\nStill in the same group, beyond chance: " + ", ".join(
        f"{np.mean([retention(group, lag) for group in labels]):.2f} after {lag} s" for lag in (1, 3, 5, 10, 30)) + ".")

    # What the body, the current action and known food already say.
    context, outcome, group_of, trained = [], [], [], []
    for i, (run, group) in enumerate(zip(test, labels)):
        now = np.minimum(at(run, "known_food"), 2).astype(int)
        for name, edges in zip(BODY, ([0.05, 0.1, 0.2, 0.4], [0.4, 0.6, 0.7, 0.8], [0.5, 0.8, 0.95, 0.99])):
            now = now * 5 + np.digitize(at(run, name), edges)
        now = now * len(ACTIONS) + at(run, "action").astype(int)
        # Every LAG seconds, so that predictions don't overlap.
        context.append(now[:-LAG:LAG].ravel())
        group_of.append(group[:-LAG:LAG].ravel())
        outcome.append(at(run, "action")[LAG::LAG].astype(int).ravel())
        trained.append(np.full(context[-1].size, i < (len(test) + 1) // 2))
    gain, chance = added_information(*map(np.concatenate, (context, group_of, outcome, trained)), rng)

    out("\n| Question | Measured | Needed | Answer |\n| --- | --- | --- | --- |")
    answer = lambda yes: "yes" if yes else "no"
    out(f"| Structure: separate groups | silhouette {real:.3f} | more than {null:.3f}, the best without groups | {answer(real > null)} |")
    out(f"| Structure: same groups in other worlds | agreement {same:.2f} | {MIN_AGREEMENT} | {answer(same >= MIN_AGREEMENT)} |")
    out(f"| Persistence | {kept:.2f} left after {LAG} s | {MIN_RETENTION} | {answer(kept >= MIN_RETENTION)} |")
    useful = gain >= MIN_GAIN and gain > chance
    out(f"| Function | {gain:.4f} bits | {MIN_GAIN}, and more than {chance:.4f} when shuffled | {answer(useful)} |")
    return structure and kept >= MIN_RETENTION and useful, lambda run: nearest(
        scale(run.mind(ONSET + SETTLE)), centers), count


def compare(runs, group_of, count, out):
    """Effect of each intervention on behaviour, as matched differences."""
    baseline = runs["baseline"]
    seeds = sorted(baseline)
    end = min(run.time[-1] for run in baseline.values())
    window = (ONSET + SETTLE, end)
    usual = {seed: behaviour(baseline[seed], *window) for seed in seeds}
    share = lambda run: np.bincount(group_of(run).ravel(), minlength=count) / group_of(run).size
    usual_share = {seed: share(baseline[seed]) for seed in seeds}
    measures = list(usual[seeds[0]])
    groups = [f"group {g + 1} %" for g in range(count)]
    out(f"\n**Interventions**, from {ONSET} s, measured from {window[0]} to {end:.0f} s. Mean difference from the same "
        f"world without the intervention, ± 95% confidence over {len(seeds)} worlds. Bold: the interval leaves out 0.\n")
    out("| Condition | " + " | ".join(measures + groups) + " |\n" + "| --- " * (1 + len(measures) + count) + "|")
    digits = lambda name: 1 if name.endswith("%") else 4
    out("| baseline | " + " | ".join(
        f"{np.mean([usual[seed][m] for seed in seeds]):.{digits(m)}f}" for m in measures) + " | " + " | ".join(
        f"{100 * np.mean([usual_share[seed][g] for seed in seeds]):.1f}" for g in range(count)) + " |")
    changed_something = {}
    for condition in CONDITIONS:
        if condition == "baseline" or condition not in runs:
            continue
        common = [seed for seed in seeds if seed in runs[condition]]
        if len(common) < 2:
            continue
        cells, found = [], False
        results = {seed: behaviour(runs[condition][seed], *window) for seed in common}
        shares = {seed: share(runs[condition][seed]) for seed in common}
        for name in measures + groups:
            if name in measures:
                difference = [results[seed][name] - usual[seed][name] for seed in common]
            else:
                g = groups.index(name)
                difference = [100 * (shares[seed][g] - usual_share[seed][g]) for seed in common]
            mean, half = interval(difference)
            clear = abs(mean) > half
            found |= clear and name in measures[:len(ACTIONS) - 1]
            text = f"{mean:+.{digits(name)}f} ± {half:.{digits(name)}f}"
            cells.append(f"**{text}**" if clear else text)
        changed_something[condition] = found
        out(f"| {condition} | " + " | ".join(cells) + " |")
    return changed_something


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--report", type=Path, help="default: report.md in the folder")
    args = parser.parse_args()

    paths = sorted(path.with_suffix(".csv") for path in args.folder.glob("*.json"))
    if not paths:
        sys.exit(f"no finished recordings in {args.folder}")
    with ProcessPoolExecutor(4) as pool:
        loaded = list(pool.map(load, paths))

    lines = ["# Emergence experiment"]
    out = lines.append
    scenes = {}
    for path, run in zip(paths, loaded):
        scene, condition, seed = path.stem.split("_")
        scenes.setdefault(scene, {}).setdefault(condition, {})[int(seed)] = run
    for scene, runs in sorted(scenes.items(), reverse=True):
        baseline = runs.get("baseline", {})
        if len(baseline) < 4:
            sys.exit(f"{scene} needs baseline runs with at least 4 seeds")
        for condition, changed in runs.items():
            for seed, run in changed.items():
                if condition != "baseline" and seed in baseline:
                    check_matched(baseline[seed], run)
        out(f"\n## {scene}\n\n{len(baseline)} worlds of {next(iter(baseline.values())).info['agents']} agents.")
        rng = np.random.default_rng(1)
        states, group_of, count = explore([baseline[seed] for seed in sorted(baseline)], rng, out)
        effects = compare(runs, group_of, count, out)
        working = [name for name, found in effects.items() if found]
        out(f"\nCause: {len(working)} of {len(effects)} interventions change what agents do"
            + (f" ({', '.join(working)})." if working else "."))
        out(f"\n**Emotion-like states: {'yes' if states and working else 'not shown'}.**")
    text = "\n".join(lines) + "\n"
    (args.report or args.folder / "report.md").write_text(text)
    print(text)


if __name__ == "__main__":
    main()
