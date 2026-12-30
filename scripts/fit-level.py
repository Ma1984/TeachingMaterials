#!/usr/bin/env python3
"""Fits level::CURRENT (crates/tm-core/src/level.rs) on whole texts with a known CEFR level and reports its accuracy.

Data (used here only, not shipped): cefr_leveled_texts.csv from https://github.com/AMontgomerie/CEFR-English-Level-Predictor.
The model is a ridge regression on the 11 features of level.rs, trained on the full texts and on their first 160 words
(worksheets are short). The accuracy is from 10-fold cross-validation: a text is never scored by a model that saw it.

    cargo build --release
    python3 scripts/fit-level.py cefr_leveled_texts.csv
"""
import csv
import json
import subprocess
import sys

import numpy as np
from sklearn.model_selection import KFold

LEVELS = ["A1", "A2", "B1", "B2", "C1", "C2"]
RIDGE = 5.0


def vectors(texts):
    lines = "\n".join(json.dumps({"text": t}) for t in texts) + "\n"
    out = subprocess.run(["target/release/tm-eval"], input=lines, capture_output=True, text=True, check=True).stdout
    rows = [json.loads(line)["vector"] for line in out.splitlines()]
    known = np.array([r is not None for r in rows])
    return np.array([(r or [0] * 12)[1:] for r in rows]), known


def fit(x, y):
    mean, deviation = x.mean(0), x.std(0)
    z = (x - mean) / deviation
    w = np.linalg.solve(z.T @ z + RIDGE * np.eye(z.shape[1]), z.T @ (y - y.mean())) / deviation
    return np.r_[y.mean() - w @ mean, w]


def score(w, x):
    return w[0] + x @ w[1:]


def cut_points(s, y):
    """The cut between two levels that puts most texts of both on the right side."""
    cuts = []
    for i in range(5):
        low, high = s[y == i], s[y == i + 1]
        cuts.append(max(np.linspace(np.median(low), np.median(high), 60), key=lambda c: np.mean(low < c) + np.mean(high >= c)))
    return np.maximum.accumulate(cuts)


def train(sets, y, rows):
    """Weights from all rows; cuts from scores of texts left out of the fit."""

    def stack(part):
        picked = [(x[part[k[part]]], y[part[k[part]]]) for x, k in sets]
        return np.vstack([p[0] for p in picked]), np.concatenate([p[1] for p in picked])

    scores, truth = [], []
    for a, b in KFold(5, shuffle=True, random_state=2).split(rows):
        w = fit(*stack(rows[a]))
        x, t = stack(rows[b])
        scores.append(score(w, x))
        truth.append(t)
    return fit(*stack(rows)), cut_points(np.concatenate(scores), np.concatenate(truth))


def main():
    csv.field_size_limit(10**9)
    data = {r["text"].strip(): LEVELS.index(r["label"]) for r in csv.DictReader(open(sys.argv[1], encoding="utf-8-sig"))}
    texts, y = list(data), np.array(list(data.values()))
    cut = lambda n: [" ".join(t.split(" ")[:n]) for t in texts]
    sets = [vectors(texts), vectors(cut(160))]
    short = vectors(cut(80))
    rows = np.arange(len(texts))
    for name, (x, known) in [("full text", sets[0]), ("160 words", sets[1]), ("80 words", short)]:
        predicted = np.full(len(texts), -1)
        for tr, te in KFold(10, shuffle=True, random_state=1).split(rows):
            w, cuts = train(sets, y, tr)
            predicted[te] = np.searchsorted(cuts, score(w, x[te]), side="right")
        off = np.abs(predicted - y)[known]
        print(f"{name}: n={known.sum()} exact {np.mean(off == 0):.1%} within one level {np.mean(off <= 1):.1%}")
    w, cuts = train(sets, y, rows)
    print("weights: &[" + ", ".join(f"{v:.4f}" for v in w) + "],")
    print("cuts: [" + ", ".join(f"{v:.4f}" for v in cuts) + "],")


if __name__ == "__main__":
    main()
