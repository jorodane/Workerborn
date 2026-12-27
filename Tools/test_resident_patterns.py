"""Fit checks for the baked Unity wardrobe. Run with python Tools/test_resident_patterns.py."""
from pathlib import Path
import unittest

import numpy as np

ROOT = Path(__file__).resolve().parents[1] / 'Assets/Workerborn'


def read_cut(name, sex):
    part = (ROOT / 'Data/Characters/Parts/Tailoring' / f'{name}.asset').read_text()
    text = (ROOT / 'Models/Tailoring' / f'{name}_{sex}.asset').read_text()
    bones = part.split('  cutBones:\n')[1].splitlines()
    names = [line.strip()[2:] for line in bones]

    def stream(key, dtype, columns):
        raw = bytes.fromhex(text.split(key + ': ')[1].splitlines()[0])
        return np.frombuffer(raw, dtype=dtype).reshape(-1, columns)

    data = stream('_typelessdata', '<f4', 16)
    faces = stream('m_IndexBuffer', '<u2', 3)
    # Invert the bake into right / forward / up in millimetres.
    points = data[:, [0, 2, 1]] * [-1000, 1000, 1000]
    weights = np.zeros((len(points), len(names)))
    np.add.at(weights, (np.arange(len(points))[:, None], data[:, 12:].astype(int)), data[:, 8:12])
    return points, faces, dict(zip(names, weights.T))


def depths(triangles, x, z):
    """Intersect the line through a thigh with the actual triangular faces."""
    a = triangles[:, 0]
    b = triangles[:, 1] - a
    c = triangles[:, 2] - a
    dx, dz = x - a[:, 0], z - a[:, 2]
    det = b[:, 0] * c[:, 2] - b[:, 2] * c[:, 0]
    with np.errstate(divide='ignore', invalid='ignore'):
        u = (dx * c[:, 2] - dz * c[:, 0]) / det
        v = (dz * b[:, 0] - dx * b[:, 2]) / det
        inside = (u >= 0) & (v >= 0) & (u + v <= 1)
        return (a[:, 1] + b[:, 1] * u + c[:, 1] * v)[inside]


class TailoringFit(unittest.TestCase):
    def test_explorer_panels_clear_trousers_without_ballooning(self):
        for sex in ('F', 'M'):
            leg, leg_faces, _ = read_cut('ridge_boots', sex)
            coat, coat_faces, _ = read_cut('ridge_waist', sex)
            for x in (-84, 84):
                for z in (754, 768, 780, 799, 816):
                    with self.subTest(sex=sex, x=x, z=z):
                        inner = depths(leg[leg_faces], x, z)
                        outer = depths(coat[coat_faces], x, z)
                        # Closest cloth panel on either side of the thigh.
                        for direction in (1, -1):
                            cloth = direction * outer
                            gap = cloth[cloth > 0].min() - (inner * direction).max()
                            self.assertGreater(gap, 0)
                            self.assertLess(gap, 30)

    def test_hem_follows_the_near_thigh_and_belt_stays_at_the_hips(self):
        for sex in ('F', 'M'):
            points, _, weights = read_cut('ridge_waist', sex)
            x, _, z = points.T
            belt = z > 990
            self.assertTrue(belt.any())
            self.assertTrue(np.allclose(weights['Hips'][belt], 1))
            for sign, suffix in ((1, 'L'), (-1, 'R')):
                with self.subTest(sex=sex, side=suffix):
                    hem = (z < 760) & (sign * x > 0)
                    self.assertTrue(hem.any())
                    self.assertGreater(weights['Upper_Leg_' + suffix][hem].min(), .95)

    def test_long_cloak_falls_close_and_moves_on_both_sides(self):
        for sex in ('F', 'M'):
            points, _, weights = read_cut('wayfarer_cape', sex)
            x, y, z = points.T
            train = (y < 0) & (z < 770)
            self.assertLess(abs(y[train]).max(), 215)
            for sign, suffix in ((1, 'L'), (-1, 'R')):
                side = train & (sign * x > 90)
                self.assertGreater(weights['Upper_Leg_' + suffix][side].min(), .75)


if __name__ == '__main__':
    unittest.main()
