"""Fit checks for the baked Unity wardrobe. Run with python Tools/test_resident_patterns.py."""
from pathlib import Path
import re
import unittest

import numpy as np
import yaml
import majungbul
from textiles import GRID, INK, OAT, PINE

ROOT = Path(__file__).resolve().parents[1] / 'Assets/Workerborn'


def streams(name, sex):
    text = (ROOT / 'Models/Tailoring' / f'{name}_{sex}.asset').read_text()

    def stream(key, dtype, columns):
        raw = bytes.fromhex(text.split(key + ': ')[1].splitlines()[0])
        return np.frombuffer(raw, dtype=dtype).reshape(-1, columns)

    return stream('_typelessdata', '<f4', 16), stream('m_IndexBuffer', '<u2', 3)


def read_cut(name, sex):
    part = (ROOT / 'Data/Characters/Parts/Tailoring' / f'{name}.asset').read_text()
    bones = part.split('  cutBones:\n')[1].splitlines()
    names = [line.strip()[2:] for line in bones]
    data, faces = streams(name, sex)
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
    def test_hill_shop_assets_use_their_own_models_and_both_icon_sizes(self):
        def guid(asset):
            return re.search(r'^guid: (\w+)', Path(str(asset)+'.meta').read_text(), re.M)[1]

        def load(asset):
            return yaml.safe_load(asset.read_text().split('\n', 3)[-1])['MonoBehaviour']

        sheets = {}
        for sheet in ('Inventory', 'Badges'):
            path = ROOT / 'UI/Icons' / f'Majung{sheet}.png'
            meta = yaml.safe_load(Path(str(path)+'.meta').read_text())
            sprites = meta['TextureImporter']['spriteSheet']['sprites']
            sheets[sheet] = {s['name']: (meta['guid'], s['internalID'], s['rect']) for s in sprites}
            self.assertEqual(len(sheets[sheet]), 2*len(majungbul.NAMES))
        settings = [(ROOT / 'Data' / f'{s}Settings.asset').read_text() for s in ('Village', 'RefugeeCamp')]
        models = set()
        for key in majungbul.NAMES:
            item_path = ROOT / 'Data/Items' / f'{key}.asset'
            item = load(item_path)
            part_path = ROOT / 'Data/Characters/Parts/Tailoring' / f'{key}.asset'
            cut = load(part_path)
            drop = ROOT / 'Prefabs/Items' / f'{key}.prefab'
            with self.subTest(key=key):
                for table in settings:
                    self.assertEqual(table.count(guid(item_path)), 1)
                self.assertEqual(item['equipmentPart']['guid'], guid(part_path))
                self.assertEqual(item['groundPrefab']['guid'], guid(drop))
                self.assertIn(cut['maleCut']['guid'], drop.read_text())
                self.assertIn(guid(item_path), drop.read_text())
                for sex, field in (('M','maleCut'), ('F','femaleCut')):
                    uid = guid(ROOT / 'Models/Tailoring' / f'{key}_{sex}.asset')
                    self.assertEqual(uid, cut[field]['guid'])
                    self.assertNotIn(uid, models)
                    models.add(uid)
                    for grid, sheet in ((True,'Inventory'), (False,'Badges')):
                        sprite = key if sex=='M' else key+'_F'
                        atlas, index, rect = sheets[sheet][sprite]
                        prop = 'inventoryIcon' if grid else 'icon'
                        if sex=='F':
                            prop = 'female'+prop[0].upper()+prop[1:]
                        self.assertEqual((item[prop]['guid'], item[prop]['fileID']), (atlas, index))
                        for dim in ('width', 'height'):
                            self.assertEqual(rect[dim], 3*(52*(item[dim] if grid else 1)-6))

    def test_outing_sleeves_are_plain_from_upper_arm_to_wrist(self):
        for sex, fabric in [('F', OAT), ('M', INK)]:
            data, _ = streams('outing_shirt', sex)
            for sign in (-1, 1):
                arm = data[(data[:, 0]*sign > .196) & (data[:, 0]*sign < .433)]
                self.assertGreater(len(arm), 120)
                swatches = np.floor((1-arm[:, 7])*GRID)*GRID+np.floor(arm[:, 6]*GRID)
                self.assertEqual(set(swatches), {fabric})

    def test_woven_hem_follows_the_skirt_and_leaves_the_jacket_back_plain(self):
        for sex in ('F', 'M'):
            data, _ = streams('outing_waist', sex)
            hem = data[data[:, 1] < .9]
            swatches = np.floor((1-hem[:, 7])*GRID)*GRID+np.floor(hem[:, 6]*GRID)
            if sex == 'F':
                self.assertGreater((swatches == PINE).sum(), 1000)
                self.assertLess(hem[:, 1].min(), .42)
            else:
                self.assertNotIn(PINE, swatches)
                self.assertGreater(hem[:, 1].min(), .7)

    def test_skirt_layers_follow_the_same_leg_below_the_sash(self):
        points, _, weights = read_cut('outing_waist', 'F')
        x, y, z = points.T
        self.assertTrue(np.allclose(weights['Hips'][z > 950], 1))
        for sign, suffix in ((1, 'L'), (-1, 'R')):
            # Both layers cross the centre line. Binding whole panels to
            # opposite legs can pull the plain inner layer through the trim.
            side = (y > 50) & (sign*x > 64) & (z < 781)
            self.assertTrue(side.any())
            self.assertGreater(weights['Upper_Leg_' + suffix][side].min(), .70)

    def test_cap_follows_the_head_and_settles_on_the_back(self):
        for sex in ('F', 'M'):
            points, _, w = read_cut('keeper_cap', sex)
            _, y, z = points.T
            self.assertGreater((z < 1290).sum(), 50)
            self.assertLess(y[z < 1290].max(), -90)
            self.assertTrue(np.allclose(w['Chest'][z < 1290], 1))
            self.assertTrue(np.allclose(w['Head'][z > 1450], 1))

    def test_cloak_vents_meet_at_rest_and_have_separate_front_and_rear_edges(self):
        for sex in ('F', 'M'):
            points, _, _ = read_cut('majung_cape', sex)
            x, y, z = points.T
            for sign in (-1, 1):
                edge = (x*sign > 200) & (np.abs(y) < .02) & (z > 750) & (z < 1060)
                front, rear = points[edge & (y > 0)], points[edge & (y < 0)]
                self.assertGreater(len(front), 10)
                np.testing.assert_allclose(front, rear, atol=.02)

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
