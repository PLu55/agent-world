"""Checks the measures on made-up data with a known answer.

    .venv/bin/python -m unittest discover tools/emergence
"""
import unittest

import numpy as np

import analyze


class AnalyzeTests(unittest.TestCase):
    def setUp(self):
        self.rng = np.random.default_rng(0)

    def blobs(self, n=3000):
        labels = self.rng.integers(3, size=n)
        centers = np.array([[0, 0], [8, 0], [0, 8]])
        return centers[labels] + self.rng.standard_normal((n, 2)), labels

    def test_finds_groups_that_exist(self):
        points, labels = self.blobs()
        found = analyze.nearest(points, analyze.find_groups(points, 3, self.rng))
        self.assertGreater(analyze.agreement(labels, found), 0.98)

    def test_agreement_is_zero_by_chance(self):
        a, b = self.rng.integers(3, size=(2, 5000))
        self.assertLess(abs(analyze.agreement(a, b)), 0.02)

    def test_silhouette_tells_groups_from_none(self):
        def score(points):
            return analyze.silhouette(points, analyze.nearest(points, analyze.find_groups(points, 5, self.rng)))
        # Groups that only show when both variables are seen together.
        centers = 6 * np.array([[0, 2], [1, 4], [2, 1], [3, 3], [4, 0]])
        points = centers[self.rng.integers(5, size=3000)] + self.rng.standard_normal((3000, 2))
        self.assertGreater(score(points), score(analyze.without_groups(points, self.rng)) + 0.1)
        # Skewed and correlated, but without groups.
        skewed = np.exp(self.rng.multivariate_normal([0, 0], [[1, 0.7], [0.7, 1]], size=3000))
        self.assertLess(abs(score(skewed) - score(analyze.without_groups(skewed, self.rng))), 0.1)

    def test_surrogate_keeps_distributions_and_correlation(self):
        points = np.exp(self.rng.multivariate_normal([0, 0], [[1, 0.7], [0.7, 1]], size=5000))
        surrogate = analyze.without_groups(points, self.rng)
        np.testing.assert_allclose(np.sort(surrogate, 0), np.sort(points, 0))
        self.assertAlmostEqual(np.corrcoef(np.log(surrogate).T)[0, 1], 0.7, delta=0.05)

    def test_retention(self):
        lasting = np.repeat(self.rng.integers(3, size=(20, 200)), 50, axis=0)
        self.assertGreater(analyze.retention(lasting, 10), 0.7)
        self.assertLess(abs(analyze.retention(self.rng.integers(3, size=(1000, 200)), 10)), 0.02)

    def test_added_information(self):
        context, hidden = self.rng.integers(4, size=(2, 20000))
        train = np.arange(20000) < 10000
        # Groups that say something new.
        gain, chance = analyze.added_information(context, hidden, (context + hidden) % 4, train, self.rng)
        self.assertGreater(gain, 1.5)
        self.assertLess(chance, 0.01)
        # Groups that only repeat the context.
        noisy = (context + (self.rng.random(20000) < 0.2)) % 4
        gain, _ = analyze.added_information(context, context // 2, noisy, train, self.rng)
        self.assertLess(gain, 0.001)

    def test_interval(self):
        mean, half = analyze.interval([1.0, 2.0, 3.0])
        self.assertAlmostEqual(mean, 2.0)
        self.assertAlmostEqual(half, 4.30 / np.sqrt(3), places=3)


if __name__ == "__main__":
    unittest.main()
