"""Fit checks for the baked Unity wardrobe. Run with python Tools/test_resident_patterns.py."""
from pathlib import Path
import re
import unittest

import numpy as np
import yaml
import majungbul
from resident_patterns import SETS, SLOTS, EXTRAS, BODICE
from textiles import pigment_groups
from textiles import (GRID, INK, OAT, PINE, JET, RIBBON, MOSS, RUST, HIDE, TEAL,
                      BRICK, THREAD, BRASS, GOLD, TAN, PAPER, NAVY, FLAX, SILK, IRON, SLATE)

TOWN = tuple(k+'_'+piece for k in SETS for piece in SLOTS) + EXTRAS
WARDROBE = TOWN + majungbul.NAMES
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


def triangle_areas(xyz):
    a, b, c = xyz.transpose(1, 0, 2)
    return np.linalg.norm(np.cross(b-a, c-a), axis=1)*.5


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
    def test_garments_use_their_own_models_and_both_icon_sizes(self):
        def guid(asset):
            return re.search(r'^guid: (\w+)', Path(str(asset)+'.meta').read_text(), re.M)[1]

        def load(asset):
            return yaml.safe_load(asset.read_text().split('\n', 3)[-1])['MonoBehaviour']

        sheets = {}
        for atlas, names in (('Majung', 2*len(majungbul.NAMES)), ('Tailor', len(TOWN)),
                             ('TailorFemale', len(TOWN))):
            for sheet in ('Inventory', 'Badges'):
                path = ROOT / 'UI/Icons' / f'{atlas}{sheet}.png'
                meta = yaml.safe_load(Path(str(path)+'.meta').read_text())
                sprites = meta['TextureImporter']['spriteSheet']['sprites']
                sheets[atlas, sheet] = {s['name']: (meta['guid'], s['internalID'], s['rect']) for s in sprites}
                self.assertEqual(len(sheets[atlas, sheet]), names)
        settings = [(ROOT / 'Data' / f'{s}Settings.asset').read_text() for s in ('Village', 'RefugeeCamp')]
        models = set()
        for key in WARDROBE:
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
                    vertices, _ = streams(key, sex)
                    channels = {region['surfaces'][0]['maskChannel'] for region in item['dyeRegions']}
                    self.assertEqual(pigment_groups(vertices[:, 6:8]), channels)
                    for grid, sheet in ((True,'Inventory'), (False,'Badges')):
                        sprite = key if sex=='M' else key+'_F'
                        name = 'Majung' if key in majungbul.NAMES else ('TailorFemale' if sex=='F' else 'Tailor')
                        atlas, index, rect = sheets[name, sheet][sprite]
                        prop = 'inventoryIcon' if grid else 'icon'
                        if sex=='F':
                            prop = 'female'+prop[0].upper()+prop[1:]
                        self.assertEqual((item[prop]['guid'], item[prop]['fileID']), (atlas, index))
                        for dim in ('width', 'height'):
                            self.assertEqual(rect[dim], 3*(52*(item[dim] if grid else 1)-6))

    def test_worn_silhouettes_fit_inside_their_sprite_rects(self):
        from PIL import Image
        for atlas in ('Majung', 'Tailor', 'TailorFemale'):
            for sheet in ('Inventory', 'Badges'):
                path = ROOT / 'UI/Icons' / f'{atlas}{sheet}.png'
                meta = yaml.safe_load(Path(str(path)+'.meta').read_text())
                # Sprite rects use the bottom-left origin. Ignore the faint
                # antialiasing fringe, but keep a clear gutter at each edge.
                with Image.open(path) as image:
                    ink = np.asarray(image.getchannel('A'))[::-1] > 56
                occupied = np.zeros_like(ink)
                for sprite in meta['TextureImporter']['spriteSheet']['sprites']:
                    with self.subTest(sheet=path.stem, sprite=sprite['name']):
                        rect = sprite['rect']
                        x, y, w, h = (int(rect[d]) for d in ('x', 'y', 'width', 'height'))
                        area = np.s_[y:y+h, x:x+w]
                        self.assertFalse(occupied[area].any())
                        occupied[area] = True
                        row, col = np.where(ink[area])
                        self.assertTrue(len(row), 'empty sprite')
                        margin = min(row.min(), col.min(), h-1-row.max(), w-1-col.max())
                        self.assertGreaterEqual(margin, 3)
                self.assertFalse(ink[~occupied].any(), path.stem)

    def test_dropped_clothing_sits_on_the_ground(self):
        for key in WARDROBE:
            with self.subTest(item=key):
                data, _ = streams(key, 'M')
                prefab = (ROOT/'Prefabs/Items'/f'{key}.prefab').read_text()
                visual = prefab.split('--- !u!4 &100004')[1]

                def vector(field, axes='xyz'):
                    v = yaml.safe_load(re.search(field+r': (.*)', visual)[1])
                    return np.array([v[k] for k in axes])

                # The displayed model is rotated -90 degrees about X.
                np.testing.assert_allclose(vector('m_LocalRotation', 'xyzw'),
                                           [-.70710678, 0, 0, .70710678])
                landed = data[:, [0, 2, 1]]*[1, 1, -1]*vector('m_LocalScale')+vector('m_LocalPosition')
                self.assertAlmostEqual(landed[:, 1].min(), .012, places=5)
                self.assertAlmostEqual(np.ptp(landed, axis=0).max(), .49, places=5)
                np.testing.assert_allclose((landed.min(0)+landed.max(0))[[0, 2]], 0, atol=4e-6)

    def test_outing_sleeves_are_plain_from_upper_arm_to_wrist(self):
        for sex, fabric in [('F', OAT), ('M', INK)]:
            data, _ = streams('outing_shirt', sex)
            for sign in (-1, 1):
                arm = data[(data[:, 0]*sign > .196) & (data[:, 0]*sign < .433)]
                self.assertGreater(len(arm), 120)
                swatches = np.floor((1-arm[:, 7])*GRID)*GRID+np.floor(arm[:, 6]*GRID)
                self.assertEqual(set(swatches), {fabric})

    def test_all_cuts_have_sound_faces_and_normalized_weights(self):
        for name in WARDROBE:
            for sex in ('F', 'M'):
                with self.subTest(item=name, sex=sex):
                    data, faces = streams(name, sex)
                    self.assertTrue(np.isfinite(data).all())
                    self.assertEqual(len(np.unique(faces)), len(data))
                    # Freestyle merges identical positions across UV seams. Each shared
                    # edge must still run in opposite directions after this weld.
                    _, ids = np.unique(data[:, :3], axis=0, return_inverse=True)
                    welded = ids.ravel()[faces].astype(np.int64)
                    edges = (welded << 16) + np.roll(welded, 1, axis=1)
                    self.assertEqual(len(np.unique(edges)), edges.size)
                    self.assertTrue((data[:, 8:12] >= 0).all())
                    np.testing.assert_allclose(data[:, 8:12].sum(axis=1), 1, atol=1e-6)
                    a, b, c = data[faces, :3].transpose(1, 0, 2)
                    area = np.linalg.norm(np.cross(b-a, c-a), axis=1)
                    self.assertTrue((area > 1e-11).all())

    def sewn_panels(self, name, sex):
        """UV cuts duplicate vertices. Weld only points that will also
        coincide after skinning, including equal weights in different order."""
        from scipy.sparse import coo_matrix
        from scipy.sparse.csgraph import connected_components
        points, faces, bones = read_cut(name, sex)
        data, _ = streams(name, sex)
        swatches = (np.floor((1-data[:, 7])*GRID)*GRID + np.floor(data[:, 6]*GRID)).astype(int)
        seam = np.column_stack([points.round(3)] + [w.round(5) for w in bones.values()])
        _, welded = np.unique(seam, axis=0, return_inverse=True)
        edges = welded[faces]
        graph = coo_matrix((np.ones(edges.size), (edges.ravel(), np.roll(edges, 1, axis=1).ravel())))
        _, groups = connected_components(graph, directed=False)
        return points, swatches, groups[welded]

    def test_outing_buttons_sit_low_on_the_actual_placket(self):
        for sex, heights in [('M', (1051,1101,1150)), ('F', (1054,1100,1145,1186,1222))]:
            points, cloth, _ = self.sewn_panels('outing_shirt', sex)
            _, faces = streams('outing_shirt', sex)
            metal = np.isin(cloth[faces[:,0]], (GOLD, BRASS))
            for z in heights:
                with self.subTest(sex=sex, height=z):
                    # Sample just outside the centre opening of the domed cap.
                    front = depths(points[faces[~metal]], 1.5, z).max()
                    cap = depths(points[faces[metal]], 1.5, z).max()
                    self.assertGreater(cap-front, 2)
                    self.assertLess(cap-front, 7)

    def test_map_case_lip_turns_in_to_meet_the_scroll(self):
        for sex in 'MF':
            with self.subTest(sex=sex):
                points, cloth, _ = self.sewn_panels('ridge_waist', sex)
                _, faces = streams('ridge_waist', sex)
                def section(swatch):
                    tris = faces[cloth[faces[:,0]] == swatch]
                    return np.sort(depths(points[tris], 115, 815))
                back, front = section(PAPER)
                outer_back, inner_back, inner_front, outer_front = section(TAN)
                self.assertLess(outer_back, back)
                self.assertLess(front, outer_front)
                self.assertTrue(0 < inner_back-back < 2)
                self.assertTrue(0 < front-inner_front < 2)

    def test_sleeves_join_the_bodice_and_cuffs_have_turned_edges(self):
        for style in ('outing', 'frost'):
            for sex in ('F', 'M'):
                with self.subTest(style=style, sex=sex):
                    p, cloth, sections = self.sewn_panels(style+'_shirt', sex)
                    body = sections[(np.abs(p[:, 0]) < 60) & (cloth == (INK if style == 'outing' else TEAL)) & (p[:, 1] < 0) & (p[:, 2] < 1150)]
                    trunk = np.bincount(body).argmax()
                    for sign in (-1, 1):
                        self.assertGreater((sign*p[sections == trunk, 0]).max(), 380)
                    p, cloth, sections = self.sewn_panels(style+'_cuffs', sex)
                    for sign in (-1, 1):
                        cuff = np.bincount(sections[sign*p[:, 0] > 0]).argmax()
                        materials = set(cloth[sections == cuff])
                        self.assertIn(OAT, materials)
                        self.assertIn(INK if style == 'outing' else HIDE, materials)

    def test_village_sleeves_and_cuffs_stay_sewn_after_skinning(self):
        for style, material in zip(SETS, BODICE):
            for sex in ('M', 'F'):
                with self.subTest(style=style, sex=sex):
                    p, cloth, sections = self.sewn_panels(style+'_shirt', sex)
                    back = (np.abs(p[:, 0]) < 60) & (cloth == material) & (p[:, 1] < 0) & (p[:, 2] < 1150)
                    trunk = np.bincount(sections[back]).argmax()
                    for sign in (-1, 1):
                        self.assertGreater((sign*p[sections == trunk, 0]).max(), 245)
                    p, _, sections = self.sewn_panels(style+'_cuffs', sex)
                    for sign in (-1, 1):
                        shell = np.bincount(sections[sign*p[:, 0] > 0]).argmax()
                        self.assertGreater(np.ptp(p[sections == shell, 0]), 39)

    def test_watch_collar_and_rolled_binding_clear_all_plates_and_rivets(self):
        from scipy.spatial import cKDTree
        for sex in ('M', 'F'):
            with self.subTest(sex=sex):
                v, faces = streams('watch_shirt', sex)
                tile = np.floor((1-v[:,7])*GRID)*GRID+np.floor(v[:,6]*GRID)
                material = tile[faces[:,0]]
                points = v[:,:3].astype(float)*1000
                cloth = points[faces[material == BRICK]]
                metal = points[faces[np.isin(material, (IRON, SLATE, GOLD, BRASS))]]
                self.assertTrue(len(cloth) and len(metal))
                # Find pairs of triangles with overlapping boxes, including
                # the underside of the binding that a front ray cannot see.
                def boxes(tri):
                    lo, hi = tri.min(axis=1), tri.max(axis=1)
                    return (hi+lo)/2, (hi-lo)/2
                a, da = boxes(cloth)
                b, db = boxes(metal)
                near = cKDTree(b).query_ball_point(a, da.max(axis=1)+db.max(), p=np.inf)
                i = np.repeat(np.arange(len(a)), [len(row) for row in near])
                j = np.concatenate(near).astype(int)
                keep = np.all(np.abs(a[i]-b[j]) <= da[i]+db[j], axis=1)
                x, y = cloth[i[keep]], metal[j[keep]]
                # Separating axes of the two triangles in the bind pose.
                dx, dy = np.roll(x, 1, axis=1)-x, np.roll(y, 1, axis=1)-y
                axes = [np.cross(d[:,0], d[:,1]) for d in (dx, dy)]
                axes += [np.cross(u, w) for u in dx.swapaxes(0,1) for w in dy.swapaxes(0,1)]
                axis = np.stack(axes, axis=2)
                px, py = x @ axis, y @ axis
                apart = (px.max(axis=1) < py.min(axis=1)) | (py.max(axis=1) < px.min(axis=1))
                self.assertEqual(np.count_nonzero(~apart.any(axis=1)), 0)

    def test_berry_placket_reaches_under_collar_without_the_brooch(self):
        for sex in ('M', 'F'):
            with self.subTest(sex=sex):
                v, tri = streams('village_shirt', sex)
                cell = (np.floor((1-v[:,7])*GRID)*GRID+np.floor(v[:,6]*GRID))[tri[:,0]]
                points = v[:,[0,2,1]]*[-1000,1000,1000]
                facing = points[tri[np.isin(cell, (FLAX, OAT))]]
                body = points[tri[cell == SILK]]
                for x in (-6, 6):
                    for z in range(1186, 1242, 3):
                        outer, inner = depths(facing, x, z), depths(body, x, z)
                        self.assertTrue(len(outer) and len(inner))
                        self.assertGreater(outer.max(), inner.max(), (x, z))

    def test_tied_sash_covers_the_side_of_the_apron_and_guard_skirt(self):
        for name, sash, under in (('hearth_waist', FLAX, (INK,)),
                                  ('watch_waist', RUST, (BRICK, BRASS, IRON, SLATE))):
            for sex in ('M', 'F'):
                with self.subTest(item=name, sex=sex):
                    v, tri = streams(name, sex)
                    cell = (np.floor((1-v[:,7])*GRID)*GRID+np.floor(v[:,6]*GRID))[tri[:,0]]
                    # Look along the lateral axis through the low turn of
                    # the sash. Leave the upper leather belt visible.
                    p = v[:,[2,0,1]]*np.array([1000,-1000,1000])
                    outer = p[tri[cell == sash]]
                    inner = p[tri[np.isin(cell, under)]]
                    for y in (-15, -6, 3, 12):
                        for z in (961, 964, 967, 970):
                            top, base = depths(outer, y, z), depths(inner, y, z)
                            self.assertTrue(len(top) and len(base))
                            self.assertGreater(top.max(), base.max(), (y, z))
                            self.assertLess(top.min(), base.min(), (y, z))

    def test_rain_poncho_covers_the_map_case_and_carries_the_hood(self):
        for sex in ('M', 'F'):
            p, fabric, sewn = self.sewn_panels('wayfarer_cape', sex)
            _, faces, weights = read_cut('wayfarer_cape', sex)
            x, y, z = p.T
            centre_back = (y < -100) & (z < 600) & (fabric == TEAL)
            panel = np.bincount(sewn[centre_back]).argmax()
            joined = sewn == panel
            outer = joined & (fabric == TEAL)
            triangles = p[faces[outer[faces[:, 0]]]]
            # The whole front hangs from the shoulders. Even with the
            # pocket and the clasps removed there is no slit at the belt.
            for h in (724, 820, 920, 1020, 1160, 1240):
                for lateral in (-110, -60, 0, 60, 110):
                    self.assertGreater(depths(triangles, lateral, h).max(), 85)
            self.assertTrue(585 < z[outer & (y > 90)].min() < 675)
            self.assertTrue(420 < z[centre_back].min() < 510)
            belt, _, _ = read_cut('ridge_waist', sex)
            for sign, hand in ((1, 'L'), (-1, 'R')):
                with self.subTest(sex=sex, side=hand):
                    bag = belt[(belt[:, 1] > 85) & (belt[:, 0]*sign > 68) & (belt[:, 2] < 978)]
                    self.assertGreater(len(bag), 100)
                    for bx, by, bz in bag[::25]:
                        self.assertGreater(depths(triangles, bx, bz).max(), by+4)
                    # The highest part of the opening rests at the cuff.
                    # In the unbent cutting pose the wrist is 240 mm from
                    # centre, 29 mm behind the axis and 855 mm high.
                    edge = joined & (fabric == OAT) & (sign*x > 225)
                    wrist = np.array([sign*240, -29, 855])
                    distance = np.linalg.norm(p[edge]-wrist, axis=1)
                    self.assertTrue(25 < distance.min() < 52)
                    self.assertTrue(835 < z[edge].max() < 885)
                    self.assertLess((sign*x[edge]).max(), 293)
                    arm = weights['forearm_'+hand]
                    self.assertGreater((arm[edge] > .7).sum(), 12)
                    self.assertTrue((arm[sign*x < 100] == 0).all())
                    # One continuous turned facing from throat to nape.
                    opening = joined & (fabric == OAT) & (z > 1150) & (x*sign > 0)
                    self.assertGreater(y[opening].max(), 70)
                    self.assertTrue(-196 < y[opening].min() < -168)
                    self.assertGreater((sign*x[opening]).max(), 110)
                    self.assertGreater(z[opening].max(), 1340)
                    self.assertTrue((outer & (x*sign < 25) & (x*sign > 0) &
                                     (y < -156) & (z < 1080) & (z > 1000)).any())

    def test_poncho_stays_close_above_and_below_the_map_case(self):
        for sex in ('M', 'F'):
            p, cloth, _ = self.sewn_panels('wayfarer_cape', sex)
            _, faces, _ = read_cut('wayfarer_cape', sex)
            panels = p[faces[cloth[faces[:, 0]] == TEAL]]
            for h in (755, 820, 900, 980, 1020):
                for lateral in (-125, -80, -30, 30, 80, 125):
                    with self.subTest(sex=sex, x=lateral, height=h):
                        section = depths(panels, lateral, h)
                        self.assertGreater(section.max(), 90)
                        self.assertLess(section.min(), -80)
                        self.assertLess(section.max(), 172)
                        self.assertLess(np.ptp(section), 320)

    def test_ember_long_panel_covers_the_arm_from_shoulder_to_cuff(self):
        for sex in ('M', 'F'):
            p, cloth, groups = self.sewn_panels('ember_cape', sex)
            _, faces, weights = read_cut('ember_cape', sex)
            x, y, z = p.T
            back = (cloth == RUST) & (y < -100) & (z < 840)
            body = np.bincount(groups[back]).argmax()
            joined = (groups == body) & (cloth == RUST)
            self.assertTrue((joined & (z > 1250)).any())
            # Sample the sleeve axis from the front and the side. A flap
            # returning through the gap by the sash fails both sightlines.
            panel = p[faces[joined[faces[:, 0]]]]
            side = panel[:, :, [1, 0, 2]]
            for h, axis in ((1100,165), (1050,175), (1000,190),
                            (955,202), (915,216), (895,225)):
                with self.subTest(sex=sex, height=h):
                    self.assertGreater(depths(panel, axis, h).max(), 38)
                    lateral = depths(side, -25, h).max()
                    self.assertTrue(42 < lateral-axis < 80)
            cuff = joined & (z < 965) & (x > 190) & (y > 10)
            self.assertGreater((weights['forearm_L'][cuff] > .8).sum(), 40)
            self.assertFalse((joined & (z < 980) & (y > 0) & (x < 145)).any())
            self.assertFalse((joined & (z < 795) & (y > 0)).any())

    def test_frost_collar_stands_without_rolling_out_at_mid_height(self):
        for sex in ('M', 'F'):
            p, cloth, _ = self.sewn_panels('frost_shirt', sex)
            _, faces, _ = read_cut('frost_shirt', sex)
            cut = p[faces[cloth[faces[:,0]] == TEAL]][:,:,[1,0,2]]
            for y in (-48, -30):
                for side in (-1, 1):
                    radii = [max(side*depths(cut,y,z)) for z in range(1310,1345,5)]
                    self.assertGreater(min(radii), 40)
                    # Allow a shallow bias fold on either side of the stand.
                    line = np.linspace(radii[0],radii[-1],len(radii))
                    self.assertLess(np.max(abs(line-radii)), 3)

    def test_frost_stand_is_visible_across_the_neck_turn(self):
        for sex in ('M', 'F'):
            p, faces, _ = read_cut('frost_shirt', sex)
            data, _ = streams('frost_shirt', sex)
            tile = np.floor((1-data[:,7])*GRID)*GRID+np.floor(data[:,6]*GRID)
            triangles = p[faces]
            strip = triangles[tile[faces[:,0]] == BRICK]
            body = triangles[np.isin(tile[faces[:,0]], [NAVY, TEAL])]
            # Sample the actual asymmetric centre, including its turn
            # under the chin. A line fitted between the two ends misses
            # the inside edge of the women's curved fastening.
            front = strip[(strip[:,:,1] > 0).all(axis=1)]
            a = front.reshape(-1,3)
            b = np.roll(front,-1,axis=1).reshape(-1,3)
            previous = None
            for z in range(1264, 1311):
                with self.subTest(sex=sex, z=z):
                    crossing = (a[:,2] <= z) & (b[:,2] > z)
                    self.assertTrue(crossing.any())
                    start, end = a[crossing], b[crossing]
                    fraction = (z-start[:,2])/(end[:,2]-start[:,2])
                    xs = start[:,0]+(end[:,0]-start[:,0])*fraction
                    width = np.ptp(xs)
                    self.assertGreater(width, 9.)
                    center = (xs.min()+xs.max())*.5
                    if previous is not None:
                        self.assertLess(abs(center-previous), 2.5)
                    previous = center
                    for x in (center-3, center, center+3):
                        stand, cloth = depths(strip, x, z), depths(body, x, z)
                        self.assertTrue(len(stand) and len(cloth), x)
                        separation = stand.max()-cloth.max()
                        self.assertGreater(separation, .1, x)
                        self.assertLess(separation, 14, x)

    def test_fabric_density_across_back_sleeve_and_neck(self):
        # Measure actual texel area, excluding bindings and unrelated dye groups.
        from PIL import Image
        for sex in ('M','F'):
            for k, name in enumerate((*SETS, 'frost', 'outing')):
                with self.subTest(name=name, sex=sex):
                    data, tri = streams(name+'_shirt', sex)
                    tile = np.floor((1-data[:,7])*GRID)*GRID+np.floor(data[:,6]*GRID)
                    atlas = 'MajungWeave' if k >= 7 else 'VillageWeave'
                    with Image.open(ROOT/'Materials/Tailoring'/f'{atlas}.png') as sheet:
                        tex = data[:,6:8]*sheet.size
                    points = data[:,[0,2,1]]*[-100,100,100]
                    reality = triangle_areas(points[tri])
                    pixels = triangle_areas(np.column_stack((tex,np.zeros(len(tex))))[tri])
                    x,y,z = points[tri].mean(axis=1).T
                    x = abs(x)
                    def density(mask, swatch):
                        m = mask & (tile[tri[:,0]] == swatch)
                        self.assertGreater(reality[m].sum(),3)
                        return np.sqrt(pixels[m].sum()/reality[m].sum())
                    cloth = BODICE[k]
                    sleeve = OAT if k==0 or (sex=='F' and k in (6,8)) else cloth
                    samples = [density((x<8)&(y<-4)&(z>103)&(z<118),cloth),
                               density((x>18.8)&(x<24.8)&(z>115),sleeve)]
                    if name=='frost':
                        samples.append(density((y<-4)&(z>129.9), TEAL))
                        samples.append(density((x<8)&(y<-4)&(z>121), NAVY))
                    np.testing.assert_allclose(samples, 12, rtol=.09)
                    self.assertLess(max(samples)/min(samples), 1.12)

    def test_flaring_cloaks_keep_the_same_weave_at_throat_and_hem(self):
        # A single unwrapping of these flared panels used to compress the
        # weave at the nape and stretch it at the bottom of the skirt.
        from PIL import Image
        with Image.open(ROOT/'Materials/Tailoring/VillageWeave.png') as sheet:
            size = sheet.size

        for name, swatch in (('wayfarer_cape', TEAL), ('ember_cape', RUST)):
            for sex in ('M', 'F'):
                data, faces = streams(name, sex)
                tile = np.floor((1-data[:, 7])*GRID)*GRID + np.floor(data[:, 6]*GRID)
                faces = faces[tile[faces[:, 0]] == swatch]
                cm = data[:, [0,2,1]]*[-100,100,100]
                uv = np.column_stack((data[:, 6:8]*size, np.zeros(len(data))))
                cloth, pixels = triangle_areas(cm[faces]), triangle_areas(uv[faces])
                x, y, z = cm[faces].mean(axis=1).T
                regions = {
                    'neck': z > 128,
                    'front': (z < 98) & (y > 5),
                    'back': (z < 98) & (y < -5) & (abs(x) < 10),
                }
                if name == 'wayfarer_cape':
                    regions['crown'] = (z > 105) & (y < -18)
                for part, mask in regions.items():
                    with self.subTest(item=name, sex=sex, part=part):
                        self.assertGreater(cloth[mask].sum(), 5)
                        density = np.sqrt(pixels[mask].sum()/cloth[mask].sum())
                        self.assertAlmostEqual(density, 12, delta=.6)

    def test_textile_repeats_do_not_cross_dye_cells(self):
        for name in WARDROBE:
            for sex in ('M', 'F'):
                with self.subTest(name=name, sex=sex):
                    v, faces = streams(name, sex)
                    uv = v[:,6:8]*GRID
                    cells = np.floor(uv)
                    self.assertTrue(np.all((uv>0) & (uv<GRID)))
                    self.assertTrue(np.all((uv-cells>.045) & (uv-cells<.955)))
                    self.assertTrue(np.all(cells[faces]==cells[faces[:,:1]]))

    def test_winter_coat_fastening_reaches_the_turned_collar(self):
        for sex in ('F', 'M'):
            with self.subTest(sex=sex):
                points, cloth, groups = self.sewn_panels('frost_shirt', sex)
                front = np.bincount(groups[(cloth == BRICK) & (points[:, 2] < 1100)]).argmax()
                collar = (groups == front) & (cloth == OAT)
                self.assertTrue(collar.any())
                self.assertGreater(points[collar, 2].max(), 1300)

    def test_frost_embroidery_clears_the_curved_binding(self):
        from scipy.spatial import cKDTree
        for sex in ('F', 'M'):
            p, cloth, _ = self.sewn_panels('frost_waist', sex)
            trim = cKDTree(p[cloth == BRICK])
            for side in (-1, 1):
                with self.subTest(sex=sex, side=side):
                    stitching = p[(cloth == THREAD) & (p[:, 1] > 40) &
                                  (p[:, 2] < 881) & (side*p[:, 0] > 0)]
                    self.assertTrue(len(stitching))
                    self.assertGreater(trim.query(stitching)[0].min(), 8)

    def test_patchwork_is_part_of_the_hem_on_both_cuts(self):
        for sex in ('F', 'M'):
            p, cloth, sections = self.sewn_panels('outing_waist', sex)
            low = p[:, 2] < (550 if sex == 'F' else 894)
            panel = np.bincount(sections[low & (cloth == INK)]).argmax()
            hem = low & (sections == panel)
            self.assertIn(RIBBON, cloth[hem])
            self.assertIn(JET, cloth[hem])
            self.assertNotIn(PINE, cloth[low])
            if sex == 'F':
                self.assertIn(MOSS, cloth[hem])
                self.assertLess(p[hem, 2].min(), 420)
            else:
                self.assertGreater(p[low, 2].min(), 700)
            for sign in (-1, 1):
                inset = hem & (cloth != INK) & (sign*p[:, 0]>25)
                self.assertTrue((p[inset, 1] > 35).any(), sex)

    def test_lantern_tab_lands_on_both_shoulders(self):
        for sex in ('F', 'M'):
            data, faces = streams('majung_cape', sex)
            p = data[:, [0, 2, 1]] * [-1000, 1000, 1000]
            fabric = (np.floor((1-data[:, 7])*GRID)*GRID + np.floor(data[:, 6]*GRID))
            triangles = p[faces]
            for dx in (-48, 48):
                x = (49 if sex == 'F' else 0) + dx
                z = 1236 if sex == 'F' else 1223
                def front(color):
                    return depths(triangles[fabric[faces[:, 0]] == color], x, z).max()
                clearance = front(HIDE) - front(RUST)
                self.assertGreater(clearance, 0)
                self.assertLess(clearance, 5)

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

    def test_only_the_back_of_the_long_hem_lifts_with_the_calf(self):
        points, _, weights = read_cut('outing_waist', 'F')
        x, y, z = points.T
        for sign, near, far in ((1,'L','R'), (-1,'R','L')):
            calf = weights['Lower_Leg_' + near]
            self.assertFalse(calf[(y > 25) | (z > 625)].any())
            hem = (z < 426) & (y < -110) & (sign*x > 60) & (sign*x < 135)
            self.assertTrue(hem.any())
            self.assertFalse(weights['Lower_Leg_' + far][hem].any())
            self.assertGreater(calf[hem].min(), .30)
            self.assertLess(calf[hem].max(), .55)

    def test_village_hats_turn_in_against_the_temples(self):
        for name in ('moss_beret', 'summer_hat', 'ember_cap'):
            for sex in ('F', 'M'):
                with self.subTest(item=name, sex=sex):
                    points, _, weights = read_cut(name, sex)
                    # Sample the inside turn, not the projecting brim or tassel.
                    x, y, z = points[:64].T
                    r = np.hypot(x, (y+16)/1.095)
                    self.assertTrue(np.all((r >= 84) & (r <= 94)))
                    self.assertTrue(1448 < z.mean() < 1468)
                    self.assertTrue(np.all(weights['Head'] == 1))

    def test_summer_brim_stays_compact_and_crown_clears_tucked_hair(self):
        for sex in ('F', 'M'):
            with self.subTest(sex=sex):
                points, faces, _ = read_cut('summer_hat', sex)
                self.assertLess(np.ptp(points[:, 0]), 300)
                triangles = points[faces][:, :, [0, 2, 1]]
                # Sample the envelope of TailoredGarment.UnderHat. The
                # brim dips towards the nape, but the hair beneath it
                # can reach the same height in every direction.
                for radius in (10, 49, 64, 76, 84, 91):
                    hair = 1544 - 41*(radius/91)**6
                    for a in np.arange(32)*np.pi/16 + .04:
                        x, y = radius*np.sin(a), 1.09*radius*np.cos(a)-16
                        heights = depths(triangles, x, y)
                        self.assertGreater(max(heights, default=0), hair+2)

    def test_mantles_rest_on_both_shoulders_and_lift_independently(self):
        for name in ('moss_cape', 'wayfarer_cape', 'ember_cape'):
            for sex in ('F', 'M'):
                with self.subTest(item=name, sex=sex):
                    points, faces, weights = read_cut(name, sex)
                    x, y, z = points.T
                    # Cast vertically through the upper arm in the draped pose.
                    triangles = points[faces][:, :, [0, 2, 1]]
                    for side, arm in ((1, 'Arm_L'), (-1, 'Arm_R')):
                        top = depths(triangles, side * 150, -25).max()
                        low = 1290 if sex == 'F' or name == 'wayfarer_cape' else 1270
                        self.assertTrue(low <= top <= low+16)
                        sleeve = (side*x > 176) & (z > 1060) & (abs(y) < 86)
                        self.assertGreater(np.count_nonzero(weights[arm][sleeve] > .5), 100)
                        self.assertTrue(np.all(weights[arm][side*x < 90] == 0))

    def test_cap_follows_the_head_and_settles_on_the_back(self):
        for sex in ('F', 'M'):
            points, _, w = read_cut('keeper_cap', sex)
            _, y, z = points.T
            self.assertGreater((z < 1290).sum(), 50)
            self.assertLess(y[z < 1290].max(), -90)
            self.assertTrue(np.allclose(w['Chest'][z < 1290], 1))
            self.assertTrue(np.allclose(w['Head'][z > 1450], 1))

    def test_majung_panels_have_no_free_edges_at_the_sides(self):
        cut = (ROOT/'Data/Characters/Parts/Tailoring/majung_cape.asset').read_text()
        body = yaml.safe_load(cut.split('\n', 3)[-1])['MonoBehaviour']
        for sex, key in (('F', 'femalePanelEnds'), ('M', 'malePanelEnds')):
            data, faces = streams('majung_cape', sex)
            fabric = np.floor((1-data[:, 7])*GRID)*GRID + np.floor(data[:, 6]*GRID)
            wool = faces[fabric[faces[:, 0]] == RUST]
            split, end = body[key]['x'], body[key]['y']
            self.assertTrue(0 < split < end < len(data))
            for start, stop, side in ((0, split, 1), (split, end, -1)):
                panel = wool[(wool[:, 0] >= start) & (wool[:, 0] < stop)]
                self.assertTrue(np.all((panel >= start) & (panel < stop)))
                # A repeated swatch needs UV-only duplicates. Match all
                # position, normal and skin fields exactly within each half,
                # so an edge that opens under pose still fails this test.
                physical = np.column_stack((data[:,:6],data[:,8:]))
                _, first, group = np.unique(physical, axis=0, return_index=True, return_inverse=True)
                panel = first[group.ravel()[panel]]
                edges = np.stack([panel, np.roll(panel, 1, axis=1)], axis=-1).reshape(-1, 2)
                unique, count = np.unique(np.sort(edges, axis=1), axis=0, return_counts=True)
                # A coincident pair of hems could pass the rest-pose check,
                # then pull apart as soon as a hand moves.
                x, y, z = data[unique, :3].mean(axis=1).T
                seam = (side*x > .18) & (abs(z) < .055) & (y > .71) & (y < 1.12)
                self.assertGreater(seam.sum(), 60)
                self.assertTrue(np.all(count[seam] == 2), (sex, side))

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

    def test_majung_back_and_leather_tabs_follow_the_stride(self):
        for sex in ('F', 'M'):
            p, _, bones = read_cut('majung_cape', sex)
            data, _ = streams('majung_cape', sex)
            cloth = np.floor((1-data[:, 7])*GRID)*GRID + np.floor(data[:, 6]*GRID)
            x, y, z = p.T
            # Keep the lining over the back of each knee when the two
            # thighs swing in opposite directions, even on a longer step.
            for sign, suffix in ((1, 'L'), (-1, 'R')):
                with self.subTest(sex=sex, side=suffix):
                    knee = ((cloth == RUST) & (sign*x > 75) & (sign*x < 133) &
                            (y < -125) & (z > 562) & (z < 729))
                    self.assertGreater(knee.sum(), 10)
                    self.assertGreater(bones['Upper_Leg_' + suffix][knee].min(), .85)
            # The lower strap spans the pleat. It must ride on the same
            # panel and have a continuous transition across the spine.
            tab = (cloth == HIDE) & (y < -90) & (z < 960)
            self.assertTrue(tab.any())
            legs = bones['Upper_Leg_L'] + bones['Upper_Leg_R']
            self.assertGreater(legs[tab].min(), .25)
            self.assertTrue(np.any(tab & (abs(x) < 2)))
            middle = tab & (abs(x) < 2)
            np.testing.assert_allclose(bones['Upper_Leg_L'][middle],
                                       bones['Upper_Leg_R'][middle], atol=.025)

    def test_boot_cuffs_and_soles_do_not_bridge_the_legs(self):
        for name in WARDROBE:
            if not name.endswith('_boots'):
                continue
            for sex in ('M', 'F'):
                with self.subTest(item=name, sex=sex):
                    points, faces, bones = read_cut(name, sex)
                    x, _, z = points.T
                    below_knee = z < 392
                    self.assertGreater(abs(x[below_knee]).min(), 10)
                    triangles = x[faces[below_knee[faces].all(axis=1)]]
                    self.assertTrue((triangles.min(axis=1)*triangles.max(axis=1) > 0).all())
                    for sign, side in ((1, 'L'), (-1, 'R')):
                        same_side = sum(bones[joint+side] for joint in
                                        ('Toes_', 'Foot_', 'Lower_Leg_', 'Upper_Leg_'))
                        boot = below_knee & (sign*x > 0)
                        self.assertGreater(same_side[boot].min(), .90)

    def test_closures_are_centred_on_both_cuts(self):
        for item, metal, levels in (('orchard_shirt', GOLD, (1060, 1096, 1132)),
                                    ('wool_shirt', BRASS, (1074, 1126, 1178)),
                                    ('village_shirt', BRASS, (1074, 1126, 1178))):
            for sex in ('M', 'F'):
                p, cloth, _ = self.sewn_panels(item, sex)
                for h in levels:
                    with self.subTest(item=item, sex=sex, height=h):
                        row = (abs(p[:, 2]-h) < 2) & (p[:, 1] > 60) & (cloth == metal)
                        x = p[row, 0]
                        self.assertGreater(len(x), 5)
                        self.assertLess(abs(x.min()+x.max()), 1.0)

    def test_village_basque_sweeps_up_at_the_front(self):
        for sex in ('M', 'F'):
            points, _, _ = read_cut('village_waist', sex)
            x, y, z = points.T
            # Leave the thighs free. A pair of loose tongues in front of
            # either knee would drop well below the rest of the skirt.
            self.assertGreater(z.min(), 680)
            self.assertGreater(z[(abs(x)<20) & (y>0)].min(), z.min()+80)
            self.assertLess(z[y<0].min(), 780)

    def test_travel_cloak_has_one_unbroken_train_and_front_fasteners(self):
        for sex in ('M', 'F'):
            with self.subTest(sex=sex):
                points, cloth, components = self.sewn_panels('travel_cloak', sex)
                x, y, z = points.T
                train = (z < 1050) & (cloth == TEAL)
                self.assertEqual(len(np.unique(components[train])), 1)
                panel = components == components[train][0]
                self.assertGreater(z[panel].max(), 1240)
                self.assertLess(z[panel].min(), 450)
                mesh, faces, weights = read_cut('travel_cloak', sex)
                triangles = mesh[faces]
                # Horizontal scans across the back must never find a slit.
                for h in (535, 740, 915, 1045):
                    band = triangles[(triangles[:, :, 2].min(axis=1) <= h) &
                                     (triangles[:, :, 2].max(axis=1) >= h)]
                    for offset in range(-145, 146, 5):
                        self.assertTrue((depths(band, offset, h) < -70).any(), (offset,h))
                for sign, side in ((1, 'L'), (-1, 'R')):
                    pin = (cloth == BRASS) & (sign*x>15) & (y>40) & (z>1200)
                    self.assertTrue(pin.any())
                    self.assertTrue((weights['Chest'][pin] == 1).all())
                    hem = train & (z<625) & (sign*x>110)
                    self.assertGreater(weights['Upper_Leg_'+side][hem].min(), .75)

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
