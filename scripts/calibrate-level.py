#!/usr/bin/env python3
"""Fits the weights of ContentLevel (src/TeachingMaterials.Core/Analysis/ContentLevel.cs).

Data: the CEFR-SP corpus (Arase, Uchida, Kajiwara 2022; https://github.com/yukiar/CEFR-SP), English sentences
rated A1-C2 by two English teachers. Only used here, not shipped with the app (its licenses are CC BY-SA 3.0 and
CC BY-NC-SA 4.0).

Sentences of one level are grouped into pseudo-documents of 8-30 sentences (teaching materials are short), the
features of each are computed by tools/LevelCalibration, and a ridge regression maps the features to the level
(A1 = 0 ... C2 = 5). Train: the corpus' train and dev files; test: its test files.

    git clone --depth 1 https://github.com/yukiar/CEFR-SP /tmp/CEFR-SP
    python3 scripts/calibrate-level.py /tmp/CEFR-SP/CEFR-SP
"""
import glob
import os
import random
import re
import subprocess
import sys

import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DOCS_PER_LEVEL = 400


def detokenize(s):
    s = re.sub(r" ([.,!?;:%)])", r"\1", s)
    s = re.sub(r"([($]) ", r"\1", s)
    s = re.sub(r" (n't|'s|'re|'m|'ll|'ve|'d)\b", r"\1", s)
    return s.replace("`` ", '"').replace(" ''", '"')


def load(files):
    by_level = {l: [] for l in range(1, 7)}
    for f in files:
        for line in open(f, encoding="utf-8"):
            parts = line.rstrip("\n").split("\t")
            if len(parts) < 3:
                continue
            a, b = int(parts[1]), int(parts[2])
            if abs(a - b) > 1:
                continue
            level = int(np.floor((a + b) / 2 + 0.5))
            by_level[level].append(detokenize(parts[0]))
    return by_level


def documents(by_level, seed):
    rnd = random.Random(seed)
    docs = []
    for level, sentences in by_level.items():
        if len(sentences) < 8:
            continue
        for _ in range(DOCS_PER_LEVEL):
            n = rnd.randint(8, min(30, len(sentences)))
            docs.append((level, " || ".join(rnd.sample(sentences, n))))
    return docs


def features(docs):
    tool = os.path.join(ROOT, "tools", "LevelCalibration")
    text = "\n".join(f"{l}\t{t}" for l, t in docs) + "\n"
    out = subprocess.run(["dotnet", "run", "--project", tool, "-c", "Release"], input=text, capture_output=True, text=True, check=True).stdout
    rows = [list(map(float, line.split(","))) for line in out.splitlines() if line.strip()]
    data = np.array(rows)
    return data[:, 0] - 1, data[:, 1:]


def predict(score, cuts):
    return np.searchsorted(cuts, score)


def evaluate(name, y, x, w, cuts):
    score = x @ w
    pred = predict(score, cuts)
    exact = np.mean(pred == y)
    near = np.mean(np.abs(pred - y) <= 1)
    print(f"{name}: n={len(y)} exact={exact:.1%} within one level={near:.1%}")
    for level in range(6):
        mask = y == level
        if mask.any():
            print(f"  {'A1 A2 B1 B2 C1 C2'.split()[level]}: mean score {score[mask].mean():.2f}, exact {np.mean(pred[mask] == level):.0%}")


def main():
    corpus = sys.argv[1]
    train = load(glob.glob(os.path.join(corpus, "*", "*_train.txt")) + glob.glob(os.path.join(corpus, "*", "*_dev.txt")))
    test = load(glob.glob(os.path.join(corpus, "*", "*_test.txt")))
    print("sentences per level (train):", {l: len(s) for l, s in train.items()})
    y, x = features(documents(train, 1))
    yt, xt = features(documents(test, 2))
    # Ridge regression (the first column is the constant 1 and is not penalized).
    penalty = np.eye(x.shape[1]) * float(os.environ.get("RIDGE", "0.5"))
    penalty[0, 0] = 0
    w = np.linalg.solve(x.T @ x + penalty, x.T @ y)
    # Cut points between levels: half-way between the mean scores of neighbouring levels in the training data.
    means = [np.mean((x @ w)[y == l]) for l in range(6)]
    cuts = np.array([(means[i] + means[i + 1]) / 2 for i in range(5)])
    evaluate("train", y, x, w, cuts)
    evaluate("test", yt, xt, w, cuts)
    print("internal static readonly double[] Weights = [" + ", ".join(f"{v:.4f}" for v in w) + "];")
    print("internal static readonly double[] Cuts = [" + ", ".join(f"{v:.4f}" for v in cuts) + "];")


if __name__ == "__main__":
    main()
