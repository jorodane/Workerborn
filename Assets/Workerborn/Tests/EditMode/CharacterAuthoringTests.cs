using System.Linq;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
#if !UNITY_SERVER
using MagicaCloth2;
#endif

namespace Workerborn.Tests
{
    public sealed class CharacterAuthoringTests
    {
#if !UNITY_SERVER
        [TestCase(0)]
        [TestCase(1)]
        public void SoleSensorsFollowTheWornLegMeshEvenWhenFeetCross(int body)
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/RefugeeCampSettings.asset");
            var look = new CharacterLook { body = body, face = 1, hair = 1 };
            var model = CharacterAssembler.Build(definition, null, look);
            try
            {
                var driver = CharacterDeformation.Attach(model.transform, definition, look);
                var rig = model.GetComponentInChildren<Animator>();
                var foot = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
                var shoes = new Dictionary<EquipmentSlot, string> { [EquipmentSlot.Feet] = "traveler_boots" };
                for (int pass = 0; pass < 2; ++pass)
                {
                    P09Wardrobe.Apply(model.transform, look, shoes, settings, equipmentOnly: true);
                    driver.RefreshWardrobe();
                    if (pass == 0)
                        Assert.That(P09Wardrobe.RenderersFor(model.transform, look, EquipmentSlot.Feet, body == 1 ? 3 : 2).Any(), Is.True);
                    Assert.That(driver.TrySampleSole(true, out var l, out var lt), Is.True);
                    Assert.That(driver.TrySampleSole(false, out var r, out var rt), Is.True);
                    Assert.That(Vector3.Distance(l, lt), Is.GreaterThan(.08f));
                    Assert.That(Vector3.Distance(r, rt), Is.GreaterThan(.08f));
                    Assert.That(Vector3.Distance(l, r), Is.GreaterThan(.06f));
                    var offset = 1.4f * (r - l) + Vector3.up * .08f;
                    foot.position += offset;
                    Assert.That(driver.TrySampleSole(true, out var shifted, out _), Is.True);
                    Assert.That(driver.TrySampleSole(false, out var planted, out _), Is.True);
                    // The heel is also weighted to the shin. Only the moved foot
                    // should cross the midpoint, without dragging the other sole.
                    Assert.That(Vector3.Distance(shifted, r), Is.LessThan(Vector3.Distance(shifted, l)));
                    Assert.That(Vector3.Distance(planted, r), Is.LessThan(.001f));
                    foot.position -= offset;
                    shoes.Clear();
                }
            }
            finally { Object.DestroyImmediate(model); }
        }
#endif

        [TestCase("VillageSettings")]
        [TestCase("RefugeeCampSettings")]
        public void AllEquippableItemsHaveVisuals(string asset)
        {
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>($"Assets/Workerborn/Data/{asset}.asset");
            foreach (var item in settings.Items)
            {
                var slot = new SerializedObject(item).FindProperty("equipmentSlot");
                if (slot.intValue != 0)
                    Assert.That(item.HasEquipmentVisual, Is.True, item.Id);
            }
        }

        [Test]
        public void BothCutsUseEveryAdvertisedDyeRegionAndKeepTheirOwnLabels()
        {
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/VillageSettings.asset");
            var mask = Resources.Load<Texture2D>("ItemDyes/WeaveRegions");
            var baseMap = Resources.Load<Texture2D>("ItemDyes/VillageWeave");
            Assert.That(mask.isReadable && baseMap.isReadable, Is.True);
            Assert.That((mask.width, mask.height), Is.EqualTo((baseMap.width, baseMap.height)));
            var pixels = mask.GetPixels32();
            foreach (var spec in TownWardrobe.Pieces)
            {
                var item = settings.FindItem(spec.Id);
                var channels = new HashSet<int>();
                foreach (bool grid in new[] { false, true })
                {
                    var male = item.IconFor(false, grid);
                    var female = item.IconFor(true, grid);
                    Assert.That(male.name, Is.EqualTo(spec.Id));
                    Assert.That(female.name, Is.EqualTo(spec.Id + "_F"));
                    Assert.That(male.rect.size, Is.EqualTo(female.rect.size));
                    Assert.That(male.rect.width, Is.EqualTo(3 * (52 * (grid ? spec.Width : 1) - 6)));
                    Assert.That(male.rect.height, Is.EqualTo(3 * (52 * (grid ? spec.Height : 1) - 6)));
                }
                string resource = TownWardrobe.MajungbulExclusive(spec.Id) ? "ItemDyes/MajungWeave" : "ItemDyes/VillageWeave";
                var albedo = Resources.Load<Texture2D>(resource);
                Assert.That(albedo != null && albedo.isReadable, Is.True, spec.Id);
                Assert.That((albedo.width, albedo.height), Is.EqualTo((mask.width, mask.height)), spec.Id);
                foreach (var region in item.DyeRegions)
                {
                    var rule = spec.DyeRegions.Single(r => r.id == region.region.id);
                    Assert.That((rule.label, rule.material), Is.EqualTo((region.region.label, region.region.material)), spec.Id);
                    var surface = region.surfaces.Single();
                    Assert.That(surface.source, Is.SameAs(item.EquipmentPart.Materials[0].GetTexture("_MainTex")), spec.Id);
                    Assert.That(surface.maskResource, Is.EqualTo("ItemDyes/WeaveRegions"));
                    Assert.That(surface.readableAlbedoResource, Is.EqualTo(resource));
                    Assert.That(channels.Add((int)surface.maskChannel), Is.True);
                }
                Assert.That(channels.Count, Is.EqualTo(spec.DyeRegions.Count));
                foreach (bool male in new[] { true, false })
                {
                    var mesh = item.EquipmentPart.Pattern(male);
                    var used = new HashSet<int>();
                    foreach (var uv in mesh.uv)
                    {
                        Color32 c = pixels[(int)(uv.y * mask.height) * mask.width + (int)(uv.x * mask.width)];
                        if (c.r + c.g + c.b + c.a > 255) Assert.Fail("Overlapping dyes on " + mesh.name);
                        if (c.r > 0) used.Add(0);
                        if (c.g > 0) used.Add(1);
                        if (c.b > 0) used.Add(2);
                        if (c.a > 0) used.Add(3);
                    }
                    Assert.That(used, Is.EquivalentTo(channels), mesh.name);
                }
            }
        }

        [TestCase(0, 10)]
        [TestCase(1, 5)]
        public void FieldBrowGuardKeepsTheScalpAndRestoresHairAfterChangingHats(int body, int style)
        {
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/VillageSettings.asset");
            var look = new CharacterLook { body = body, face = 1, hair = style };
            var model = CharacterAssembler.Build(settings.Player, null, look);
            var gear = new Dictionary<EquipmentSlot, string>();
            void Apply() => P09Wardrobe.Apply(model.transform, look, gear, settings, equipmentOnly: true);
            try
            {
                Apply();
                var hair = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == $"Hair_{style:00}");
                var original = hair.sharedMesh;
                gear[EquipmentSlot.Head] = "field_cap";
                Apply();
                var fitted = hair.sharedMesh;
                Assert.That(fitted, Is.Not.SameAs(original));
                Assert.That(hair.gameObject.activeInHierarchy, Is.True);
                var scalp = look.Male ? "SkinHead_Male" : "SkinHead_Female";
                Assert.That(model.GetComponentsInChildren<Transform>().Any(t => t.name == scalp), Is.True);
                Assert.That(P09Wardrobe.RenderersFor(model.transform, look, EquipmentSlot.Head, 4).Count(), Is.EqualTo(1));
                gear[EquipmentSlot.Head] = "moss_beret";
                Apply();
                Assert.That(hair.sharedMesh, Is.Not.SameAs(fitted));
                gear[EquipmentSlot.Head] = "field_cap";
                Apply();
                Assert.That(hair.sharedMesh, Is.SameAs(fitted));
                gear.Clear();
                Apply();
                Assert.That(hair.sharedMesh, Is.SameAs(original));
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void TravelCloakKeepsShouldersFixedAndTailsInOrder(int side)
        {
            var pin = new Vector3(side * .088f, 1.25f, -.091f);
            Assert.AreEqual(pin, P09MorphMesh.TravelCloak(pin));
            var back = P09MorphMesh.TravelCloak(new Vector3(0f, .83f, -.25f));
            Assert.That(back.x, Is.Zero);
            Assert.That(back.z, Is.EqualTo(-.176f).Within(.001f));

            Vector3 Hem(float x) => P09MorphMesh.TravelCloak(new Vector3(side * x, .43f, -.194f));
            var corner = Hem(.318f);
            Assert.That(corner.y, Is.EqualTo(.43f));
            Assert.That(side * corner.x, Is.InRange(.21f, .24f));
            float slit = side * (Hem(.151f).x - Hem(.080f).x);
            Assert.That(slit, Is.InRange(.01f, .03f));
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void CloakElbowPressureAndForearmTurnsAreIndependent(int side)
        {
            Vector3 P(float x, float y, float z) => new Vector3(side * x, y, z);
            var elbow = P(.173f, 1.051f, -.029f);
            var wrist = P(.24f, .863f, .025f);
            foreach (bool wrapped in new[] { false, true })
            {
                CloakContact Pose(Vector3 e, Vector3 w) => CloakContact.ForArm(side, e, w, wrapped);
                Assert.That(Pose(elbow, wrist), Is.EqualTo(default(CloakContact)));
                var push = P(.079f, .045f, 0);
                var lateral = Pose(elbow + push, wrist + push);
                Assert.That(lateral.Side, Is.GreaterThan(.7f));
                Assert.That(lateral.Back + lateral.Sweep + lateral.Turn, Is.Zero);
                var back = Pose(P(.173f, 1.073f, -.119f), P(.24f, .891f, -.049f));
                Assert.That(back.Back, Is.GreaterThan(.9f));
                Assert.That(back.Side + back.Sweep + back.Turn, Is.Zero);

                // Same wrist as the lateral push, different elbow. This
                // forearm points outwards and catches the free edge.
                var outward = Pose(elbow, wrist + push);
                Assert.That(outward.Sweep, Is.GreaterThan(.5f));
                Assert.That(outward.Side, Is.Zero);
                var turn = Pose(elbow, P(.24f, .94f, -.18f));
                Assert.That(turn.Turn, Is.GreaterThan(.9f));
                Assert.That(Pose(elbow, P(-.36f, 1f, 0)).Sweep, Is.Zero);
                var front = Pose(elbow, P(.24f, .94f, .142f));
                Assert.That(front.Sweep > .5f, Is.EqualTo(wrapped));
            }
            var level = CloakContact.ForArm(side, P(.309f, 1.242f, -.029f), P(.516f, 1.242f, -.029f), true);
            Assert.That(level.Sweep, Is.EqualTo(1f).Within(.0001f));
            Assert.That(level.Side, Is.Zero);
        }

        [Test]
        public void CloakFallsIndependentlyUntilSupportedAgain()
        {
            var raised = new CloakContact { Side = 1, Sweep = 1, Turn = 1 };
            var motion = new CloakContact.Motion();
            Assert.That(motion.Step(raised, 0), Is.EqualTo(raised));
            var free = motion.Step(default, .1f);
            Assert.That(free.Sweep, Is.InRange(.1f, .99f));
            Assert.That(free.Side, Is.LessThan(free.Turn));
            Assert.That(free.Turn, Is.LessThan(free.Sweep));
            foreach (int fps in new[] { 30, 60, 120 })
            {
                var other = new CloakContact.Motion();
                var actual = other.Step(raised, 0);
                for (int i = 0; i < fps / 10; i++) actual = other.Step(default, 1f / fps);
                Assert.That(actual.Sweep, Is.EqualTo(free.Sweep).Within(.0001f));
                Assert.That(actual.Turn, Is.EqualTo(free.Turn).Within(.0001f));
                Assert.That(actual.Side, Is.EqualTo(free.Side).Within(.0001f));
            }
            var caught = new CloakContact { Sweep = .7f };
            Assert.That(motion.Step(caught, .2f), Is.EqualTo(caught));
            Assert.That(motion.Step(default, .5f), Is.EqualTo(default(CloakContact)));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void LayeredAccessoriesFitTheHairAndDyeOnlyTheirOwnMesh(int body)
        {
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/VillageSettings.asset");
            var look = new CharacterLook { body = body, face = 1, hair = 10 };
            var model = CharacterAssembler.Build(settings.Player, null, look);
            var gear = new Dictionary<EquipmentSlot, string> { [EquipmentSlot.Body] = "linen_shirt" };
            void Apply() => P09Wardrobe.Apply(model.transform, look, gear, settings, equipmentOnly: true);
            Renderer Worn(EquipmentSlot slot) => TailoredGarment.RenderersFor(model.transform,
                settings.FindItem(gear[slot]).EquipmentPart, slot, look.Male).Single();
            using var dyes = new ItemDyeVisuals();
            try
            {
                Apply();
                var hair = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == "Hair_10");
                var original = hair.sharedMesh;
                var shirt = Worn(EquipmentSlot.Body);
                var originalFabric = shirt.sharedMaterial;
                Mesh shortCap = null;
                foreach (var spec in TownWardrobe.Pieces.Where(s => s.EquipmentSlot is EquipmentSlot.Head or EquipmentSlot.Outerwear))
                {
                    var item = settings.FindItem(spec.Id);
                    var part = item.EquipmentPart;
                    Assert.That(part.Pattern(true).vertices.SequenceEqual(part.Pattern(false).vertices), Is.False, spec.Id);
                    gear[item.EquipmentSlot] = spec.Id;
                    Apply();
                    var skin = (SkinnedMeshRenderer)Worn(item.EquipmentSlot);
                    Assert.That(skin.bones.Select(b => b.name), Is.EqualTo(part.CutBones), spec.Id);
                    Assert.That(skin.sharedMesh.boneWeights.Length, Is.EqualTo(skin.sharedMesh.vertexCount));
                    Assert.That(hair.sharedMesh, Is.Not.SameAs(original));
                    if (item.EquipmentSlot == EquipmentSlot.Outerwear)
                    {
                        Assert.That(skin.GetComponent<CloakDrape>(), Is.Not.Null, spec.Id);
                        foreach (var side in new[] { "L", "R" })
                        foreach (var fold in new[] { "Press", "Trail", "Turn", "Sweep" })
                        {
                            int index = skin.sharedMesh.GetBlendShapeIndex($"WB.{fold}.{side}");
                            Assert.That(index, Is.GreaterThanOrEqualTo(0), spec.Id);
                        }
                    }
                    if (spec.Id is "moss_cape" or "wayfarer_cape" or "ember_cape")
                    {
                        var blouse = (SkinnedMeshRenderer)shirt;
                        int fold = blouse.sharedMesh.GetBlendShapeIndex("WB.UnderMantle");
                        Assert.That(fold, Is.GreaterThanOrEqualTo(0));
                        Assert.That(blouse.GetBlendShapeWeight(fold), Is.EqualTo(100f));
                        foreach (var arm in new[] { "Arm_L", "Arm_R" })
                        {
                            Assert.That(P09AppearanceLibrary.Shared.TryRestBone(arm, out var rest), Is.True);
                            var drape = skin.sharedMesh.bindposes[System.Array.IndexOf(part.CutBones, arm)].inverse;
                            Assert.That(Vector4.Distance(drape.GetColumn(3), rest.GetColumn(3)), Is.LessThan(.0001f));
                            Assert.That(drape.MultiplyVector(Vector3.up).y, Is.LessThan(-.9f));
                            if (spec.Id == "wayfarer_cape" || (spec.Id == "ember_cape" && arm == "Arm_L"))
                            {
                                // The elbow must still meet the upper arm after both
                                // bind poses have been rotated down at the shoulder.
                                string elbow = arm == "Arm_L" ? "forearm_L" : "forearm_R";
                                int index = System.Array.IndexOf(part.CutBones, elbow);
                                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                                Assert.That(P09AppearanceLibrary.Shared.TryRestBone(elbow, out var straight), Is.True);
                                var bent = skin.sharedMesh.bindposes[index].inverse;
                                var expected = drape * rest.inverse * straight;
                                for (int column = 0; column < 4; column++)
                                    Assert.That(Vector4.Distance(bent.GetColumn(column), expected.GetColumn(column)),
                                        Is.LessThan(.0001f), elbow);
                            }
                        }
                        gear.Remove(EquipmentSlot.Outerwear);
                        Apply();
                        Assert.That(blouse.GetBlendShapeWeight(fold), Is.Zero);
                        gear[EquipmentSlot.Outerwear] = spec.Id;
                        Apply();
                        Assert.That(blouse.GetBlendShapeWeight(fold), Is.EqualTo(100f));
                    }
                    if (spec.Id == "ember_cap") shortCap = hair.sharedMesh;
                    if (spec.Id == "keeper_cap") Assert.That(hair.sharedMesh, Is.Not.SameAs(shortCap));
                    if (spec.Id == "majung_cape")
                    {
                        var mesh = skin.sharedMesh;
                        var vertices = mesh.vertices;
                        var delta = new Vector3[mesh.vertexCount];
                        var ends = part.PanelEnds(look.Male);
                        foreach (int side in new[] { -1, 1 })
                        {
                            int sweep = mesh.GetBlendShapeIndex(side < 0 ? "WB.Sweep.L" : "WB.Sweep.R");
                            Assert.That(sweep, Is.GreaterThanOrEqualTo(0));
                            int back = mesh.GetBlendShapeIndex(side < 0 ? "WB.Trail.L" : "WB.Trail.R");
                            Assert.That(back, Is.GreaterThanOrEqualTo(0));
                            mesh.GetBlendShapeFrameVertices(back, 0, delta, null, null);
                            Assert.That(delta.Any(d => d.z < -.05f && side * d.x > .03f), Is.True);
                            foreach (var fold in new[] { "Press", "Trail", "Turn" })
                            {
                                int index = mesh.GetBlendShapeIndex($"WB.{fold}.{(side < 0 ? "L" : "R")}");
                                mesh.GetBlendShapeFrameVertices(index, 0, delta, null, null);
                                for (int i = 0; i < vertices.Length; i++)
                                {
                                    var p = vertices[i];
                                    bool opposite = i < ends.y && (i < ends.x) != (side > 0);
                                    bool seam = p.z < 0 && Mathf.Abs(p.x) < .025f;
                                    if ((opposite || seam || p.y >= 1.25f) && delta[i] != Vector3.zero)
                                        Assert.Fail($"{fold} displaced the opposite panel, back seam or collar.");
                                }
                            }
                            int frames = mesh.GetBlendShapeFrameCount(sweep);
                            Assert.That(frames, Is.GreaterThanOrEqualTo(3));
                            for (int frame = 0; frame < frames; frame++)
                            {
                                mesh.GetBlendShapeFrameVertices(sweep, frame, delta, null, null);
                                bool opens = false, liftsShoulder = false;
                                for (int i = 0; i < vertices.Length; i++)
                                {
                                    var p = vertices[i];
                                    bool opposite = i < ends.y && (i < ends.x) != (side > 0);
                                    bool clasp = Mathf.Abs(p.x) < .105f && p.y >= 1.21f && i >= ends.y;
                                    if ((opposite || clasp || p.y > 1.36f) && delta[i] != Vector3.zero)
                                        Assert.Fail("A moving arm displaced the opposite panel, clasp or collar.");
                                    if (p.y < .85f && delta[i].x * side > .035f) opens = true;
                                    if (p.y > 1.14f && delta[i].y > .04f && i >= ends.y) liftsShoulder = true;
                                }
                                if (mesh.GetBlendShapeFrameWeight(sweep, frame) >= CloakDrape.Parted)
                                    Assert.That(opens, Is.True);
                                Assert.That(liftsShoulder, Is.EqualTo(mesh.GetBlendShapeFrameWeight(sweep, frame) >= CloakDrape.Shoulder));
                            }
                        }
                    }
                }
                var hat = settings.FindItem(gear[EquipmentSlot.Head]);
                Assert.That(new EquipmentCondition(95, 0).TryWithDye(hat.ToSpec(), "trim", "cloth_dye", "leaf", out var tinted), Is.True);
                var hatRenderer = Worn(EquipmentSlot.Head);
                var hatFabric = hatRenderer.sharedMaterial;
                Assert.That(hatFabric, Is.SameAs(Worn(EquipmentSlot.Outerwear).sharedMaterial));
                dyes.Add(new[] { hatRenderer }, hat, tinted);
                dyes.Apply();
                Assert.That(hatRenderer.sharedMaterial, Is.Not.SameAs(hatFabric));
                Assert.That(shirt.sharedMaterial, Is.SameAs(originalFabric));
                Assert.That(Worn(EquipmentSlot.Outerwear).sharedMaterial, Is.SameAs(hatFabric));
                dyes.Clear();
                Assert.That(hatRenderer.sharedMaterial, Is.SameAs(hatFabric));
                gear[EquipmentSlot.Head] = "ember_cap";
                Apply();
                Assert.That(hair.sharedMesh, Is.SameAs(shortCap));
                gear.Remove(EquipmentSlot.Head);
                Apply();
                Assert.That(hair.sharedMesh, Is.SameAs(original));
                Assert.That(Worn(EquipmentSlot.Outerwear).enabled, Is.True);
            }
            finally { Object.DestroyImmediate(model); }
        }

        [Test]
        public void FittedPiecesChangeCutOnTheSameRigAndFollowBodyMorphs()
        {
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/RefugeeCampSettings.asset");
            var look = new CharacterLook { face = 1, hair = 1, bodyShape = new CharacterBodyShape { build = 20 } };
            var model = CharacterAssembler.Build(settings.Player, null, look);
            try
            {
                var driver = CharacterDeformation.Attach(model.transform, settings.Player, look);
                var meshAssets = new HashSet<Mesh>();
                var gear = new Dictionary<EquipmentSlot, string>();
                var rig = model.transform.GetChild(0);
                foreach (var top in TownWardrobe.Pieces.Where(s => s.EquipmentSlot == EquipmentSlot.Body))
                {
                    int start = TownWardrobe.Index(top.Id);
                    foreach (var spec in TownWardrobe.Pieces.Skip(start).Take(4))
                    {
                        var item = settings.FindItem(spec.Id);
                        Assert.That(item.EquipmentSlot, Is.EqualTo(spec.EquipmentSlot));
                        var cut = item.EquipmentPart;
                        Assert.That(cut.Tailored, Is.True);
                        Assert.That(meshAssets.Add(cut.Pattern(true)) && meshAssets.Add(cut.Pattern(false)), Is.True);
                        Assert.That(cut.Pattern(true).vertices.SequenceEqual(cut.Pattern(false).vertices), Is.False);
                        gear[spec.EquipmentSlot] = spec.Id;
                    }
                    foreach (int body in new[] { 0, 1 })
                    {
                        look.body = body;
                        P09Wardrobe.Apply(model.transform, look, gear, settings, true);
                        P09Wardrobe.Apply(rig, look, gear, settings, true);
                        driver.ApplyLook(look, true);
                        var active = rig.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled).ToArray();
                        string skin = body == 1 ? "Male" : "Female";
                        Assert.That(active.Any(r => r.name == skin + "_Body_Chest" || r.name == skin + "_Body_Leg"), Is.False);
                        Assert.That(active.Count(r => r.name.StartsWith("Tailored_")), Is.EqualTo(5));
                        foreach (var entry in gear)
                        {
                            var part = settings.FindItem(entry.Value).EquipmentPart;
                            string name = "Tailored_" + part.Pattern(look.Male).name + (entry.Key == EquipmentSlot.Feet ? "_Leg" : "");
                            var renderer = active.Single(r => r.name == name);
                            Assert.That(renderer.bones.Select(b => b.name), Is.EqualTo(part.CutBones));
                            Assert.That(renderer.sharedMesh.boneWeights.Length, Is.EqualTo(renderer.sharedMesh.vertexCount));
                        }
                        foreach (int amount in new[] { 85, -85 })
                        {
                            look.bodyShape = new CharacterBodyShape { waist = amount, hips = amount, build = amount,
                                bust = amount, height = amount, shoulders = amount, arms = amount, abdomen = amount };
                            driver.ApplyLook(look);
                            foreach (var channel in new[] { AppearanceControl.Waist, AppearanceControl.Abdomen, AppearanceControl.Hips })
                            {
                                var module = active.Single(r => r.name.StartsWith("Tailored_") &&
                                    r.name.Contains(channel == AppearanceControl.Hips ? "_boots_" : "_waist_"));
                                var mesh = module.sharedMesh;
                                int on = mesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(channel, amount > 0));
                                int off = mesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(channel, amount < 0));
                                Assert.That(on >= 0 && off >= 0, Is.True, module.name + " " + channel);
                                Assert.That(module.GetBlendShapeWeight(on), Is.GreaterThan(0));
                                Assert.That(module.GetBlendShapeWeight(off), Is.Zero);
                            }
                        }

                        // A meal updates the already worn shirt and belt without another gear event.
                        look.bodyShape = default;
                        driver.ApplyLook(look);
                        driver.SetFullness(1);
                        driver.Advance(.4f);
                        var waist = active.Single(r => r.name.StartsWith("Tailored_") && r.name.Contains("_waist_"));
                        int belly = waist.sharedMesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.Abdomen, true));
                        Assert.That(waist.GetBlendShapeWeight(belly), Is.EqualTo(45f).Within(.01f));
                        driver.SetFullness(0);
                        driver.Advance(.4f);
                        Assert.That(waist.GetBlendShapeWeight(belly), Is.Zero);
                    }
                }
                P09Wardrobe.Apply(rig, look, null, settings, true);
                driver.RefreshWardrobe();
                Assert.That(model.GetComponentsInChildren<Renderer>().Any(r => r.name.StartsWith("Tailored_")), Is.False);
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase(0, "Fem", "Female")]
        [TestCase(1, "Male", "Male")]
        public void P09OutfitPiecesKeepTheirNativeBones(int body, string armor, string face)
        {
            var original = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Mira.asset");
            Assert.That(original != null && original.UsesP09, Is.True);
            var model = CharacterAssembler.Build(original, null, new CharacterLook { body = body, hair = 7, outfit = 4, face = 2 });
            try
            {
                var rig = model.transform.GetChild(0);
                var meshes = rig.GetComponentsInChildren<SkinnedMeshRenderer>();
                Assert.That(meshes.Any(mesh => mesh.name == $"{face}_Face_02" && mesh.enabled), Is.True);
                Assert.That(meshes.Any(mesh => mesh.name == "Hair_07" && mesh.enabled), Is.True);
                foreach (var piece in new[] { "Chest", "Arm", "Leg" })
                {
                    var skin = meshes.Single(mesh => mesh.name == $"{armor}_Armor_004_{piece}");
                    Assert.That(skin.enabled, Is.True);
                    Assert.That(skin.bones.Length, Is.GreaterThan(0));
                    Assert.That(skin.bones.All(b => b != null && b.IsChildOf(rig)), Is.True);
                }
                Assert.That(original.DefaultLook.outfit, Is.EqualTo(2));
                Assert.That(original.EquipmentOnlyClothing, Is.False);
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase(0, "Female", "Fem")]
        [TestCase(1, "Male", "Male")]
        public void PlayersStartWithAuthoredUnderwearAndOnlyShowEquipmentTheyWear(int body, string prefix, string armor)
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/VillageSettings.asset");
            Assert.That(definition.EquipmentOnlyClothing, Is.True);
            Assert.That(definition.DefaultLook.outfit, Is.Zero);
            var oldProfile = new CharacterLook { body = body, hair = 7, face = 1, outfit = 12 };
            var model = CharacterAssembler.Build(definition, null, oldProfile);
            try
            {
                SkinnedMeshRenderer[] Visible() => model.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled).ToArray();
                void VerifyUnderwear()
                {
                    var visible = Visible();
                    Assert.That(visible.Any(r => r.name.Contains("_Armor_") || r.name.Contains("_Nakid_")), Is.False);
                    foreach (string piece in new[] { "Chest", "Arm", "Leg" })
                        Assert.That(visible.Any(r => r.name == prefix + "_Body_" + piece), Is.True);
                    Assert.That(visible.SelectMany(r => r.sharedMaterials).Any(m => m != null && m.name == "P09_" + prefix + "_UnderWear"), Is.True);
                    Assert.That(model.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Nakid_Body").gameObject.activeSelf, Is.False);
                }
                VerifyUnderwear();
                var coat = settings.FindItem("field_coat")?.EquipmentPart;
                Assert.That(coat, Is.Not.Null);
                Assert.That(coat.P09ArmorSet, Is.EqualTo(4));
                Assert.That(coat.Prefab, Is.Null, "Native P09 armor does not instantiate an old character rig.");
                var equipped = new Dictionary<EquipmentSlot, string> { [EquipmentSlot.Body] = "field_coat" };
                P09Wardrobe.Apply(model.transform, oldProfile, equipped, settings, equipmentOnly: true);
                Assert.That(Visible().Any(r => r.name == armor + "_Armor_004_Chest"), Is.True);
                Assert.That(Visible().Any(r => r.name == prefix + "_Body_Chest"), Is.False);
                Assert.That(Visible().Any(r => r.name == prefix + "_Body_Leg"), Is.True);
                equipped.Clear();
                P09Wardrobe.Apply(model.transform, oldProfile, equipped, settings, equipmentOnly: true);
                VerifyUnderwear();
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase(0, "Female", "Fem")]
        [TestCase(1, "Male", "Male")]
        public void WaistAndOuterwearAreIndependentOfTheTopAndBoots(int body, string skin, string prefix)
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/VillageSettings.asset");
            var look = new CharacterLook { body = body, hair = 1, face = 1 };
            var model = CharacterAssembler.Build(definition, null, look);
            try
            {
                bool Visible(string name) => model.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r => r.enabled && r.name == name);
                var gear = new Dictionary<EquipmentSlot, string>
                {
                    [EquipmentSlot.Body] = "field_coat",
                    [EquipmentSlot.Feet] = "field_boots",
                    [EquipmentSlot.Waist] = "field_belt",
                    [EquipmentSlot.Outerwear] = "travel_cloak"
                };
                void Apply() => P09Wardrobe.Apply(model.transform, look, gear, settings, equipmentOnly: true);
                string coat = prefix + "_Armor_004_Chest", belt = prefix + "_Armor_004_Waist";
                string pants = prefix + "_Armor_004_Leg", cape = "Tailored_travel_cloak_" + (look.Male ? "M" : "F");
                Apply();
                var travel = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == cape);
                Assert.That(travel.GetComponent<CloakDrape>(), Is.Not.Null);
                foreach (var side in new[] { "L", "R" })
                {
                    var mesh = travel.sharedMesh;
                    int index = mesh.GetBlendShapeIndex("WB.Stride." + side);
                    Assert.That(index, Is.GreaterThanOrEqualTo(0));
                    var delta = new Vector3[mesh.vertexCount];
                    mesh.GetBlendShapeFrameVertices(index, 0, delta, null, null);
                    var positions = mesh.vertices;
                    Assert.That(delta.Any(d => d.z < -.10f), Is.True);
                    for (int i = 0; i < delta.Length; i++)
                        if (positions[i].y >= .90f || positions[i].z >= 0)
                            Assert.That(delta[i], Is.EqualTo(Vector3.zero));
                }
                Assert.That(Visible(prefix + "_Armor_012_Chest_Cloak"), Is.False);
                Assert.That(Visible(coat) && Visible(belt) && Visible(pants) && Visible(cape), Is.True);
                Assert.That(Visible(prefix + "_Armor_012_Chest"), Is.False, "Do not draw the cape's original chest piece.");
                gear.Remove(EquipmentSlot.Feet);
                Apply();
                Assert.That(Visible(belt) && Visible(skin + "_Body_Leg") && !Visible(pants), Is.True);
                gear[EquipmentSlot.Feet] = "field_boots";
                gear.Remove(EquipmentSlot.Waist);
                Apply();
                Assert.That(Visible(coat) && Visible(pants) && Visible(cape), Is.True);
                Assert.That(Visible(belt), Is.False);
                gear.Remove(EquipmentSlot.Body);
                Apply();
                Assert.That(Visible(cape) && Visible(skin + "_Body_Chest") && Visible(pants), Is.True);
                gear.Remove(EquipmentSlot.Outerwear);
                Apply();
                Assert.That(Visible(cape), Is.False);
                Assert.That(Visible(skin + "_Body_Chest") && Visible(pants), Is.True);
            }
            finally { Object.DestroyImmediate(model); }
        }

        [Test]
        public void DyeVariantsChangeOnlyTheEquippedSurfaceAndRestoreItsSharedMaterial()
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/VillageSettings.asset");
            var look = new CharacterLook { body = 1, hair = 1, face = 1 };
            var gear = new Dictionary<EquipmentSlot, string>
            {
                [EquipmentSlot.Body] = "field_coat", [EquipmentSlot.Waist] = "field_belt"
            };
            var model = CharacterAssembler.Build(definition, null, look);
            var other = CharacterAssembler.Build(definition, null, look);
            using var dyes = new ItemDyeVisuals();
            try
            {
                P09Wardrobe.Apply(model.transform, look, gear, settings, equipmentOnly: true);
                P09Wardrobe.Apply(other.transform, look, gear, settings, equipmentOnly: true);
                var item = settings.FindItem("field_coat");
                var spec = item.ToSpec();
                var condition = new EquipmentCondition(41, 8);
                Assert.That(condition.TryWithDye(spec, "fabric", "cloth_dye", "indigo", out var dyed), Is.True);
                var coat = P09Wardrobe.RenderersFor(model.transform, look, EquipmentSlot.Body, 4).Single();
                var belt = P09Wardrobe.RenderersFor(model.transform, look, EquipmentSlot.Waist, 4).Single();
                var otherCoat = P09Wardrobe.RenderersFor(other.transform, look, EquipmentSlot.Body, 4).Single();
                var originals = coat.sharedMaterials;
                var beltOriginal = belt.sharedMaterials[0];
                var baseTexture = originals[0].GetTexture("_MainTex");
                dyes.Add(new[] { coat }, item, dyed);
                dyes.Apply();
                Assert.That(coat.sharedMaterials[0], Is.Not.SameAs(originals[0]));
                Assert.That(coat.sharedMaterials[0].GetTexture("_MainTex"), Is.Not.SameAs(baseTexture));
                Assert.That(coat.sharedMaterials[1], Is.SameAs(originals[1]), "Never dye the skin submesh.");
                Assert.That(belt.sharedMaterials[0], Is.SameAs(beltOriginal));
                Assert.That(otherCoat.sharedMaterials[0], Is.SameAs(originals[0]));
                Assert.That(originals[0].GetTexture("_MainTex"), Is.SameAs(baseTexture));
                dyes.Clear();
                Assert.That(coat.sharedMaterials, Is.EqualTo(originals));
                var saved = new EquipmentEntrySave { slot = EquipmentSlot.Body, itemId = spec.Id, condition = dyed };
                var reloaded = JsonUtility.FromJson<EquipmentEntrySave>(JsonUtility.ToJson(saved));
                Assert.That(reloaded.condition, Is.EqualTo(dyed));
            }
            finally
            {
                dyes.Clear();
                Object.DestroyImmediate(model);
                Object.DestroyImmediate(other);
            }
        }

#if !UNITY_SERVER
        [Test]
        public void P09BaseGarmentRaisesItsOriginalRearWaistlineWithoutPatchingTriangles()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/P09_Modular_Humanoid/Model_DATA/Prefab/P09_Human.prefab");
            var model = Object.Instantiate(source);
            Mesh coverage = null;
            try
            {
                var renderer = model.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .Single(r => r.name == "Female_Body_Leg");
                var mesh = renderer.sharedMesh;
                var library = P09AppearanceLibrary.Shared;
                Assert.That(library.TryMeshFrame(renderer, false, out var frame), Is.True);
                int fabric = System.Array.FindIndex(renderer.sharedMaterials, mat => mat != null &&
                    mat.name.StartsWith("P09_Female_UnderWear", System.StringComparison.Ordinal));
                var original = mesh.vertices;
                coverage = P09ModestyMesh.ExtendRearCoverage(renderer, frame);
                Assert.That(coverage, Is.Not.SameAs(mesh));
                Assert.That(coverage.vertexCount, Is.EqualTo(mesh.vertexCount));
                Assert.That(coverage.subMeshCount, Is.EqualTo(mesh.subMeshCount));
                for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
                    Assert.That(coverage.GetIndices(submesh), Is.EqualTo(mesh.GetIndices(submesh)));
                Assert.That(coverage.uv, Is.EqualTo(mesh.uv), "Keep the real fabric texture and seam.");
                Assert.That(coverage.boneWeights, Is.EqualTo(mesh.boneWeights));
                Assert.That(coverage.bindposes, Is.EqualTo(mesh.bindposes));
                Assert.That(mesh.vertices, Is.EqualTo(original), "Never edit the imported shared mesh.");
                var fitted = coverage.vertices;
                var indices = mesh.GetIndices(fabric).Distinct().ToArray();
                float before = indices.Max(i => frame.MultiplyPoint3x4(original[i]).y);
                float after = indices.Max(i => frame.MultiplyPoint3x4(fitted[i]).y);
                Assert.That(after - before, Is.InRange(.03f, .05f));
                for (int i = 0; i < original.Length; i++)
                {
                    Vector3 point = frame.MultiplyPoint3x4(original[i]);
                    if (point.z >= -.012f || point.y >= 1.015f || point.y <= .855f)
                        Assert.That(fitted[i], Is.EqualTo(original[i]), "Front and modular joins stay in place.");
                }
                var triangles = mesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    Vector3 oldNormal = Vector3.Cross(original[b] - original[a], original[c] - original[a]);
                    Vector3 newNormal = Vector3.Cross(fitted[b] - fitted[a], fitted[c] - fitted[a]);
                    if (oldNormal.sqrMagnitude > 1e-16f)
                        Assert.That(Vector3.Dot(oldNormal, newNormal), Is.Positive, "No flipped faces in the new waistline.");
                }
            }
            finally
            {
                if (coverage != null && (coverage.hideFlags & HideFlags.DontSave) != 0)
                    Object.DestroyImmediate(coverage);
                Object.DestroyImmediate(model);
            }
        }

        [Test]
        public void AllP09HairStylesAndLooseGarmentsHaveValidMagicaClothAnchors()
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Mira.asset");
            var model = CharacterAssembler.Build(definition, null);
            try
            {
                var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var hairs = renderers.Where(r => P09ClothRig.IsHair(r.name)).ToArray();
                Assert.That(hairs.Select(r => r.name).Distinct().Count(), Is.EqualTo(CharacterLook.NativeHairCount));
                foreach (var renderer in hairs)
                {
                    var roots = P09ClothRig.StrandRoots(renderer);
                    Assert.That(roots, Is.Not.Empty, renderer.name);
                    Assert.That(roots.All(b => b.parent.name.StartsWith("Hair_", System.StringComparison.OrdinalIgnoreCase) &&
                        b.parent.name.EndsWith("_Root", System.StringComparison.OrdinalIgnoreCase)), Is.True, renderer.name);
                }
                var garments = renderers.Where(r => P09ClothRig.IsLooseGarment(r.name)).ToArray();
                Assert.That(garments.Length, Is.EqualTo(12));
                foreach (var garment in garments)
                {
                    var selection = P09ClothRig.GarmentSelection(garment, P09AppearanceLibrary.Shared);
                    Assert.That(selection, Is.Not.Null, garment.name);
                    Assert.That(selection.Length, Is.EqualTo(garment.sharedMesh.vertexCount));
                    Assert.That(selection.Contains(VertexAttribute.Fixed), Is.True, garment.name);
                    Assert.That(selection.Contains(VertexAttribute.Move), Is.True, garment.name);
                }
                var cape = new CharacterLook { body = 0, hair = 12, face = 1, outfit = 12 };
                P09Wardrobe.Apply(model.transform, cape);
                Assert.That(model.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r => r.name == "Fem_Armor_012_Chest_Cloak"), Is.True);
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase("VillageSettings")]
        [TestCase("RefugeeCampSettings")]
        public void ActionLibraryUsesRealHumanoidClipsAndPreservesVendorWork(string settingsName)
        {
            const string root = "Assets/Workerborn/Data/";
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>(root + settingsName + ".asset");
            var clips = settings.Actions;
            Assert.That(clips, Is.Not.Null);
            var fields = typeof(CharacterActionClips).GetFields(
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (var field in fields.Where(f => f.FieldType == typeof(AnimationClip)))
            {
                var clip = (AnimationClip)field.GetValue(clips);
                Assert.That(clip, Is.Not.Null, field.Name);
                Assert.That(clip.isHumanMotion, Is.True, field.Name);
                Assert.That(clip.length, Is.GreaterThan(.1f), field.Name);
            }
            Assert.That(clips.liftCarrier.length, Is.EqualTo(clips.liftPassenger.length).Within(.001f));
            Assert.That(clips.liftCarrierLimp.length, Is.EqualTo(clips.liftPassengerLimp.length).Within(.001f));
            Assert.That(clips.liftCarrier.isLooping || clips.liftPassenger.isLooping, Is.False);
            Assert.That(clips.fanEmbers.isLooping, Is.True);
            Assert.That(clips.fanEmbers.length, Is.EqualTo(FanStroke.Seconds).Within(.01f));
            Assert.That(clips.tendLeft, Is.Not.SameAs(clips.tendRight));
            Assert.That(clips.daggerThrust, Is.Not.SameAs(settings.BasicAttack));
            var punches = Enumerable.Range(1, clips.PunchCount).Select(clips.Punch).ToArray();
            Assert.That(punches.Take(clips.TreePunchCount).Select(c => c.name), Is.EqualTo(new[]
            {
                "HumanM@AttackPunch01_R", "HumanM@AttackPunch01_L", "HumanM@AttackPunch02_R", "HumanM@AttackPunch02_L"
            }));
            Assert.That(punches.Skip(clips.TreePunchCount).Select(c => c.name), Is.EqualTo(new[]
            {
                "HumanM@AttackPunch03_R", "HumanM@AttackPunch03_L"
            }));
            Assert.That(punches.All(c => c.isHumanMotion && c.length > 0), Is.True);
            Assert.That(clips.Punch(0), Is.Null);
            Assert.That(clips.Punch(int.MaxValue), Is.Null);
            var fishing = AssetDatabase.LoadAssetAtPath<WorkAnimationDefinition>(root + "Characters/Work/Fishing.asset");
            var wood = settings.Timber.Felling.WorkAnimation;
            var firewood = AssetDatabase.LoadAssetAtPath<CropDefinition>(root + "Gathering/GatherFirewood.asset").WorkAnimation;
            foreach (var clip in new[] { wood.Begin, wood.Loop, wood.Finish, firewood.Loop, fishing.Begin, fishing.Loop, fishing.Finish,
                settings.BasicAttack, clips.drink, clips.hammerAnvil, clips.hammerWall, clips.hammerGround, clips.hammerTable })
                Assert.That(AssetDatabase.GetAssetPath(clip), Does.StartWith("Assets/Kevin Iglesias/"));
            Assert.That(wood.Loop.name, Is.EqualTo("HumanM@TreeChopping02 - Loop"));
            Assert.That(wood.LoopImpact, Is.EqualTo(21f / 52f).Within(.00001f));
            Assert.That(firewood.Loop.name, Is.EqualTo("HumanM@TreeChopping01 - Loop"));
            Assert.That(firewood.LoopImpact, Is.EqualTo(25f / 52f).Within(.00001f));
            Assert.That(settings.Timber.Split, Is.SameAs(firewood.Loop));
            Assert.That(settings.Timber.SplitImpact, Is.EqualTo(firewood.LoopImpact));
            Assert.That(fishing.Begin.name, Does.Contain("FishingThrow"));
        }

        [Test]
        public void WorkshopsUseTheOriginalHammerVariantsAndFollowTheActiveMechanism()
        {
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/VillageSettings.asset");
            var library = settings.Actions;
            var orders = Enumerable.Range(1, 3).SelectMany(SettlementStory.Chapter).Concat(SettlementStory.Jobs);
            Handwork Trial(Milestone id) => new Handwork(orders.Single(o => o.Id == id));
            (AnimationClip clip, float phase) Sample(Handwork trial) => library.AtStation(trial, settings.Timber);

            foreach (var (id, original) in new[]
            {
                (Milestone.Raise, library.hammerWall), (Milestone.Install, library.hammerGround),
                (Milestone.Forge, library.hammerAnvil), (Milestone.Hinge, library.hammerTable)
            })
            {
                var clip = Sample(Trial(id)).clip;
                Assert.That(clip, Is.SameAs(original), id.ToString());
                Assert.That(library.ToolFor(clip), Is.SameAs(library.hammer));
            }
            Assert.That(library.hammer, Is.Not.Null);
            Assert.That(library.pickaxe, Is.Not.Null);
            Assert.That(library.wateringCan, Is.Not.Null);
            Assert.That(Sample(Trial(Milestone.Spark)).clip, Is.SameAs(settings.Timber.Split));
            Assert.That(Sample(Trial(Milestone.Draw)).clip, Is.SameAs(library.vesselDip));
            Assert.That(Sample(Trial(Milestone.Fill)).clip, Is.SameAs(library.vesselPour));
            Assert.That(Sample(Trial(Milestone.Spin)).clip, Is.SameAs(library.spinThread));
            Assert.That(Sample(Trial(Milestone.Sew)).clip, Is.SameAs(library.stitch));
            Assert.That(Sample(Trial(Milestone.Plan)).clip, Is.Null);

            var furnace = Trial(Milestone.Bronze);
            furnace.Pump = .36;
            Assert.That(Sample(furnace), Is.EqualTo((library.workBellows, .36f)));
            furnace.Tilt = .72;
            Assert.That(Sample(furnace), Is.EqualTo((library.tipCrucible, .72f)));

            var loom = Trial(Milestone.Weave);
            var left = Sample(loom);
            loom.Press(Handwork.ShuttleGoal);
            var right = Sample(loom);
            Assert.That(right.clip, Is.SameAs(library.weave));
            Assert.That(Mathf.Abs(right.phase - left.phase), Is.EqualTo(.5f).Within(.001f));
            Assert.That(Sample(loom), Is.EqualTo(right), "A paused trial must not keep animating");
        }

        [Test]
        public void ToolSocketTravelsInTheDaggerClip()
        {
            const string name = "DaggerThrust";
            var path = $"Assets/Workerborn/Models/Actions/{name}.fbx";
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Single(c => c.name == name);
            Assert.That(clip.isHumanMotion, Is.True);
            Assert.That(AnimationUtility.GetCurveBindings(clip).Any(b =>
                b.type == typeof(Transform) && b.path.EndsWith("/hand_R/Weapon_Target_Hand_R")), Is.True);
        }

        [Test]
        public void FittedHairFollowsTheLockAroundBendsAndKeepsTheVendorUVSeams()
        {
            // This side-swept style is made entirely of quad tubes. Each
            // triangle still has a lengthwise edge after reduction.
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Workerborn/Models/StylizedHair/AlmaHair_12.asset");
            var strand = mesh.uv2;
            var indices = mesh.triangles;
            int sections = 0;
            for (int i = 0; i < indices.Length; i += 3)
            {
                float a = strand[indices[i]].x, b = strand[indices[i + 1]].x, c = strand[indices[i + 2]].x;
                if (a == 0 && b == 0 && c == 0) continue;
                if (a != b && b != c && c != a)
                    Assert.Fail($"Triangle {i / 3} stretches the texture across a bend.");
                ++sections;
            }
            Assert.That(sections, Is.GreaterThan(0));
            var vendor = mesh.uv;
            var points = mesh.vertices;
            Assert.That(Enumerable.Range(0, points.Length).GroupBy(i => points[i]).Any(group =>
                group.Select(i => vendor[i]).Distinct().Count() > 1 &&
                group.Select(i => strand[i]).Distinct().Count() == 1), Is.True, "UV seam with continuous dye coordinates");
            Assert.That(P09CurlGuides.Needed(mesh), Is.False);
        }

        [TestCase(0, 23)]
        [TestCase(1, 26)]
        [TestCase(0, 32)]
        [TestCase(0, 33)]
        [TestCase(0, 39)]
        [TestCase(1, 39)]
        public void CurledStylesUseBoundedBoneGuidesInsteadOfRenderingTheSolverMesh(int body, int hair)
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
            var model = CharacterAssembler.Build(definition, null, new CharacterLook { body = body, hair = hair, face = 1 });
            try
            {
                var renderer = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(P09StylizedHair.Owns);
                var guides = renderer.GetComponentInParent<P09StylizedHair>().GuideRoots;
                Assert.That(guides.Length, Is.EqualTo(8));
                var mesh = renderer.sharedMesh;
                Assert.That(mesh.bindposes.Length, Is.EqualTo(41));
                Assert.That(renderer.bones.Length, Is.EqualTo(mesh.bindposes.Length));
                Assert.That(renderer.bones.All(b => b != null), Is.True);
                var weights = mesh.boneWeights;
                Assert.That(weights.Length, Is.EqualTo(mesh.vertexCount));
                Assert.That(weights.All(w => w.weight0 >= w.weight1 && w.weight1 >= w.weight2 && w.weight2 >= w.weight3 &&
                    Mathf.Abs(w.weight0 + w.weight1 + w.weight2 + w.weight3 - 1f) < .0001f &&
                    Mathf.Max(w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3) < 41), Is.True);
                Assert.That(weights.Any(w => w.boneIndex0 > 0 && w.weight0 > .5f), Is.True);
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase(0, 14)]
        [TestCase(0, 25)]
        [TestCase(0, 43)]
        [TestCase(1, 43)]
        [TestCase(0, 51)]
        [TestCase(1, 51)]
        [TestCase(1, 53)]
        public void StylizedHairUsesTheP09RigAndCanSwitchBackToNativeHair(int body, int style)
        {
            var library = P09StylizedHairLibrary.Shared;
            Assert.That(library, Is.Not.Null);
            Assert.That(library.Count, Is.EqualTo(CharacterLook.StylizedHairCount));
            Assert.That(library.Previews, Is.Not.Null);
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
            var look = new CharacterLook { body = body, hair = style, face = 1 };
            var model = CharacterAssembler.Build(definition, null, look);
            try
            {
                var skin = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(P09StylizedHair.Owns);
                var native = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Single(r => r.name == "Hair_01").sharedMaterial;
                Assert.That(skin.sharedMaterial.shader, Is.SameAs(native.shader));
                Assert.That(skin.sharedMaterial.renderQueue, Is.EqualTo(native.renderQueue));
                Assert.That(skin.sharedMaterial.GetFloat("_ZWrite"), Is.EqualTo(native.GetFloat("_ZWrite")));
                Assert.That(skin.sharedMaterial.GetFloat("_ShadowBlur"), Is.GreaterThanOrEqualTo(native.GetFloat("_ShadowBlur")));
                Assert.That(skin.sharedMaterial.GetTexture("_MainTex"), Is.SameAs(native.GetTexture("_MainTex")));
                Assert.That(skin.sharedMaterial.GetColor("_ReflectionColor"), Is.EqualTo(native.GetColor("_ReflectionColor")));
                var tinted = look.WithTint(AppearanceControl.HairColor, CharacterLook.PackTint(122, 24, 65))
                    .WithTint(AppearanceControl.HairAccentColor, CharacterLook.PackTint(195, 82, 31));
                P09Wardrobe.Apply(model.transform, tinted);
                Assert.That(skin.sharedMaterial.GetColor("_Color2nd"), Is.EqualTo(P09TintMaterials.TintColor(tinted.hairTint)));
                Assert.That(skin.sharedMaterial.GetColor("_Color3rd"), Is.EqualTo(P09TintMaterials.TintColor(tinted.hairAccentTint)));
                Assert.That(skin.sharedMaterial.GetTexture("_Main3rdTex").name, Is.EqualTo("HairGradient"));
                Assert.That(native.GetFloat("_UseMain2ndTex"), Is.Zero);
                P09Wardrobe.Apply(model.transform, look);
                Assert.That(skin.sharedMaterial.GetFloat("_UseMain2ndTex"), Is.Zero);
                var mesh = skin.sharedMesh;
                var source = AssetDatabase.LoadAssetAtPath<Mesh>(
                    $"Assets/Workerborn/Models/StylizedHair/AlmaHair_{style - CharacterLook.NativeHairCount:00}.asset");
                var fitted = mesh.vertices;
                var original = source.vertices;
                Assert.That(fitted.Length, Is.EqualTo(original.Length));
                Assert.That(Enumerable.Range(0, original.Length).Where(i => original[i].y >= 1.38f)
                    .All(i => original[i] == fitted[i]), Is.True, "Keep the fitted crown intact");
                if (style == 51)
                {
                    Assert.That(P09ClothRig.DrapeLength(mesh), Is.GreaterThan(.8f));
                    Assert.That(Enumerable.Range(0, original.Length).Any(i =>
                        original[i].y < 1.2f && fitted[i].z > original[i].z + .025f), Is.True);
                }
                Assert.That(mesh.normals.Length, Is.EqualTo(mesh.vertexCount));
                Assert.That(mesh.uv.All(v => v.x >= .57f && v.x <= .981f && v.y > .03f && v.y <= .981f), Is.True);
                var strands = mesh.uv3;
                Assert.That(strands, Is.EqualTo(source.uv));
                var dye = mesh.uv2;
                var uv = mesh.uv;
                var normals = mesh.normals;
                var originalNormals = source.normals;
                Assert.That(Enumerable.Range(0, original.Length).All(i =>
                    Mathf.Abs(uv[i].x - Mathf.Lerp(.57f, .98f, dye[i].x)) < .0001f &&
                    Vector3.Dot(normals[i], originalNormals[i]) > .98f), Is.True);
                Assert.That(strands.Length, Is.EqualTo(mesh.vertexCount));
                Assert.That(dye.Length, Is.EqualTo(mesh.vertexCount));
                Assert.That(strands.Max(v => v.x) - strands.Min(v => v.x), Is.GreaterThan(.4f));
                Assert.That(dye.Any(v => v.x == 0f && v.y == 0f), Is.True, "Fixed root layer");
                Assert.That(dye.Any(v => v.y > .75f), Is.True, "Independently tinted ends");
                var volumes = P09HairDrape.ForBody(look.Male);
                float minGap = float.PositiveInfinity;
                for (int i = 0; i < fitted.Length; i++)
                {
                    if (dye[i].x == 0f)
                        continue;
                    foreach (var volume in volumes)
                        minGap = Mathf.Min(minGap, Vector3.Distance(fitted[i], volume.Center)
                            - volume.RadiusFor(look.bodyShape) - P09HairDrape.ParticleRadius);
                }
                Assert.That(minGap, Is.GreaterThan(.001f), "Rest hair must clear the solver's body volumes");
                if (style == 43)
                {
                    var rear = fitted.Where(v => v.y < 1.17f && v.z < 0f).ToArray();
                    Assert.That(rear, Is.Not.Empty);
                    Assert.That(rear.Average(v => -v.z), Is.InRange(.08f, .135f));
                    Assert.That(fitted.Where(v => v.y < 1.18f).Max(v => v.z), Is.LessThan(.145f));
                }
                var cloth = P09ClothRig.StylizedHairSelection(mesh);
                Assert.That(cloth, Is.Not.Null);
                Assert.That(cloth.Length, Is.EqualTo(mesh.vertexCount));
                Assert.That(cloth.Contains(VertexAttribute.Move), Is.True);
                Assert.That(Enumerable.Range(0, cloth.Length).Where(i => dye[i].x == 0f)
                    .All(i => cloth[i].Equals(VertexAttribute.Fixed)), Is.True);
                Assert.That(skin.sharedMesh.bindposes.Length, Is.EqualTo(2));
                Assert.That(skin.bones[0], Is.SameAs(model.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head)));
                P09Wardrobe.Apply(model.transform, look.With(AppearanceControl.Hair, 7));
                Assert.That(skin.gameObject.activeInHierarchy, Is.False);
                Assert.That(model.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r => r.name == "Hair_07" && r.enabled), Is.True);
            }
            finally { Object.DestroyImmediate(model); }
        }
#endif

        [Test]
        public void JsonSavesAndIncarnationPacketsKeepEveryNewAppearanceParameter()
        {
            var look = new CharacterLook { body = 1, hair = 12, face = 3, outfit = 5, expression = 6, beard = 4,
                skinColor = 3, hairColor = 8, eyeColor = 5,
                hairTint = CharacterLook.PackTint(12, 34, 56), browTint = CharacterLook.PackTint(0, 0, 0),
                hairAccentTint = CharacterLook.PackTint(150, 65, 20),
                eyeTint = CharacterLook.PackTint(78, 90, 123), skinTint = CharacterLook.PackTint(200, 180, 160),
                faceShape = new CharacterFaceShape { eyeSize = 90, eyeSpacing = -21, chinLength = 50 },
                bodyShape = new CharacterBodyShape { abdomen = -40, height = 32 } };
            var packet = new SessionPacket { type = SessionMessage.Command, action = CampaignAction.Incarnate,
                hasIncarnationLook = true, incarnationLook = look };
            var decoded = JsonUtility.FromJson<SessionPacket>(JsonUtility.ToJson(packet));
            Assert.That(decoded.hasIncarnationLook, Is.True);
            Assert.That(decoded.incarnationLook, Is.EqualTo(look));
            var legacy = JsonUtility.FromJson<CharacterLook>("{\"body\":1,\"hair\":2,\"face\":3,\"outfit\":4}").Validated();
            Assert.That(legacy.faceShape, Is.EqualTo(default(CharacterFaceShape)));
            Assert.That(legacy.bodyShape, Is.EqualTo(default(CharacterBodyShape)));
            Assert.That(legacy.hairColor, Is.Zero);
            Assert.That(legacy.hairAccentTint, Is.Zero);
            var retired = JsonUtility.FromJson<CharacterLook>("{\"bodyShape\":{\"height\":20,\"legs\":100}}").Validated();
            Assert.That(retired.bodyShape, Is.EqualTo(new CharacterBodyShape { height = 20 }));
        }

        [TestCase(0, 1)]
        [TestCase(0, 2)]
        [TestCase(0, 3)]
        [TestCase(1, 1)]
        [TestCase(1, 2)]
        [TestCase(1, 3)]
        public void EachImportedFaceGetsIndependentStructuralShapesWithoutEditingTheVendorMesh(int body, int variant)
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
            var look = new CharacterLook { body = body, hair = 10, face = variant, outfit = 3,
                hairColor = 2, eyeColor = 4, skinColor = 2, beard = body == 1 ? 3 : 0, expression = 1,
                faceShape = new CharacterFaceShape { eyeSize = 70, noseHeight = -60, mouthSize = 45 } }.Validated();
            var model = CharacterAssembler.Build(definition, null, look);
            try
            {
                string prefix = body == 1 ? "Male" : "Female";
                var skin = model.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Single(renderer => renderer.name == $"{prefix}_Face_{variant:00}");
                var vendor = skin.sharedMesh;
                int originals = vendor.blendShapeCount;
                Assert.That(originals, Is.EqualTo(36));
                var library = P09AppearanceLibrary.Shared;
                Assert.That(library, Is.Not.Null);
                Assert.That(library.TryMeshFrame(skin, true, out var frame), Is.True);
                Assert.That(vendor.vertices.Select(v => frame.MultiplyPoint3x4(v).y).Max(), Is.InRange(1.45f, 1.60f),
                    "The Unity-imported vertices must map into the measured neutral FBX frame.");
                var change = CharacterDeformation.Attach(model.transform, definition, look);
                var mesh = skin.sharedMesh;
                Assert.That(mesh, Is.Not.SameAs(vendor));
                Assert.That(vendor.blendShapeCount, Is.EqualTo(originals));
                Assert.That(mesh.blendShapeCount, Is.EqualTo(originals + 16));
                foreach (AppearanceControl control in System.Enum.GetValues(typeof(AppearanceControl)))
                    if (control >= AppearanceControl.EyeSize && control < AppearanceControl.Height)
                    {
                        int index = mesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(control, true));
                        Assert.That(index, Is.GreaterThanOrEqualTo(originals), control.ToString());
                        var deltas = new Vector3[mesh.vertexCount];
                        mesh.GetBlendShapeFrameVertices(index, 0, deltas, null, null);
                        Assert.That(deltas.Any(d => d.sqrMagnitude > .0000001f), Is.True, control.ToString());
                    }
                Assert.That(skin.GetBlendShapeWeight(mesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.EyeSize, true))), Is.EqualTo(70).Within(.01f));
                Assert.That(skin.GetBlendShapeWeight(mesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.NoseHeight, false))), Is.EqualTo(60).Within(.01f));
                Assert.That(skin.sharedMaterials.Any(m => m.name == "P09_Eye_Cyan"), Is.True);
                Assert.That(skin.sharedMaterials.Any(m => m.name == $"P09_{prefix}_Skin_Bright"), Is.True);
                var hair = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == "Hair_10");
                Assert.That(hair.sharedMaterials.Any(m => m.name == "P09_Hair_10_Blue"), Is.True);
                Assert.That(skin.GetBlendShapeWeight(mesh.GetBlendShapeIndex("Mouth_Smile")), Is.GreaterThan(0f));
                if (body == 1)
                {
                    var beard = model.GetComponentsInChildren<SkinnedMeshRenderer>()
                        .Single(renderer => renderer.name.StartsWith("Male_FacialHair_"));
                    Assert.That(beard.name, Is.EqualTo("Male_FacialHair_03"));
                    Assert.That(beard.sharedMesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.MouthSize, true)), Is.GreaterThanOrEqualTo(0));
                }

                // A second actor using the same source shares the authored
                // morph mesh but never the other actor's weights or colours.
                var secondLook = look.With(AppearanceControl.EyeSize, -20).With(AppearanceControl.EyeColor, 1);
                var second = CharacterAssembler.Build(definition, null, secondLook);
                try
                {
                    CharacterDeformation.Attach(second.transform, definition, secondLook);
                    var secondSkin = second.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == skin.name);
                    Assert.That(secondSkin.sharedMesh, Is.SameAs(mesh));
                    Assert.That(secondSkin.GetBlendShapeWeight(mesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.EyeSize, false))), Is.EqualTo(20).Within(.01f));
                    Assert.That(skin.GetBlendShapeWeight(mesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.EyeSize, true))), Is.EqualTo(70).Within(.01f));
                    Assert.That(secondSkin.sharedMaterials.Any(m => m.name == "P09_Eye_Yellow"), Is.True);
                    Assert.That(skin.sharedMaterials.Any(m => m.name == "P09_Eye_Cyan"), Is.True);
                }
                finally { Object.DestroyImmediate(second); }

                change.ApplyLook(look.With(AppearanceControl.EyeSize, 0).With(AppearanceControl.NoseHeight, 0)
                    .With(AppearanceControl.Expression, 0).With(AppearanceControl.EyeColor, 0));
                Assert.That(skin.GetBlendShapeWeight(mesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.EyeSize, true))), Is.Zero);
                Assert.That(skin.GetBlendShapeWeight(mesh.GetBlendShapeIndex("Mouth_Smile")), Is.Zero);
            }
            finally { Object.DestroyImmediate(model); }
        }

        [Test]
        public void SharedAbdomenVolumePeaksAboveTheLowerBelly()
        {
            var channel = P09AppearanceLibrary.Shared.Morphs.Single(morph => morph.control == AppearanceControl.Abdomen);
            var upper = channel.Delta(new Vector3(0f, 1.115f, .085f));
            var lower = channel.Delta(new Vector3(0f, .965f, .085f));
            Assert.That(upper.z, Is.GreaterThan(lower.z * 1.6f));
            Assert.That(channel.Delta(new Vector3(0f, 1.4f, .08f)), Is.EqualTo(Vector3.zero));
        }

        [TestCase(0, "Fem")]
        [TestCase(1, "Male")]
        public void ActualFullnessKeepsTheSavedAbdomenAndOutfitBlendShape(int body, string armor)
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Mira.asset");
            var look = new CharacterLook { body = body, hair = 3, face = 1, outfit = 4,
                bodyShape = new CharacterBodyShape { abdomen = 40, build = 20, waist = 25, height = 50, arms = 50 } };
            var model = CharacterAssembler.Build(definition, null, look);
            try
            {
                Vector3 originalScale = model.transform.localScale;
                var driver = CharacterDeformation.Attach(model.transform, definition, look);
                Assert.That(model.transform.localScale.y, Is.EqualTo(originalScale.y * 1.05f).Within(.001f));
                Assert.That(model.transform.localScale.x, Is.EqualTo(originalScale.x * 1.05f).Within(.001f));
                Assert.That(model.transform.localScale.z, Is.EqualTo(originalScale.z * 1.05f).Within(.001f));
                var arm = model.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.LeftUpperArm);
                Vector3 scaledArm = arm.localScale;
                var chest = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == $"{armor}_Armor_004_Chest");
                int shape = chest.sharedMesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.Abdomen, true));
                Assert.That(shape, Is.GreaterThanOrEqualTo(0));
                float baseline = chest.GetBlendShapeWeight(shape);
                Assert.That(baseline, Is.EqualTo(22f).Within(.01f));

                driver.SetFullness(.8f);
                driver.Advance(1f);
                float fed = chest.GetBlendShapeWeight(shape);
                Assert.That(fed, Is.EqualTo(58f).Within(.01f));
                Assert.That(driver.Look, Is.EqualTo(look));

                // Equipment changes do not silently switch the actor back
                // to the neutral shape or make a second unique mesh.
                var next = look; next.outfit = 3;
                P09Wardrobe.Apply(model.transform, next);
                driver.ApplyLook(next, true);
                chest = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == $"{armor}_Armor_003_Chest");
                shape = chest.sharedMesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.Abdomen, true));
                Assert.That(chest.GetBlendShapeWeight(shape), Is.EqualTo(fed).Within(.01f));
                driver.SetFullness(0);
                for (int i = 0; i < 30; i++) driver.Advance(.1f);
                Assert.That(chest.GetBlendShapeWeight(shape), Is.EqualTo(baseline).Within(.01f));
                Assert.That(arm.localScale.x, Is.EqualTo(scaledArm.x).Within(.0001f), "Skeletal shape must not accumulate each frame.");
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase(0, 4)]
        [TestCase(1, 10)]
        public void HeightScalesHeadUniformlyAndLengthensLegsRelativelyWhileHairFollows(int body, int hairIndex)
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
            var look = new CharacterLook { body = body, hair = hairIndex, face = 1, outfit = 3 };
            var model = CharacterAssembler.Build(definition, null, look);
            try
            {
                var driver = CharacterDeformation.Attach(model.transform, definition, look);
                var animator = model.GetComponentInChildren<Animator>();
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                var foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                var arm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                var elbow = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                var hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                float ArmSpan() => Vector3.Distance(arm.position, elbow.position) + Vector3.Distance(elbow.position, hand.position);
                float armSpan = ArmSpan();
                float height = head.position.y - foot.position.y;
                float hipHeight = hips.position.y - foot.position.y;
                Vector3 headScale = head.lossyScale;
                Vector3 rootScale = model.transform.localScale;
                var hair = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == $"Hair_{hairIndex:00}");
                var attachment = model.GetComponentsInChildren<ParentConstraint>().Single(c => c.sourceCount == 1 &&
                    c.GetSource(0).sourceTransform == head && hair.bones.Any(b => b == c.transform || b.IsChildOf(c.transform)));
                for (int direction = -100; direction <= 100; direction += 200)
                {
                    float heightScale = CharacterProportions.HeightScale(direction);
                    driver.ApplyLook(look.With(AppearanceControl.Height, direction));
                    driver.Advance(.1f);
                    float currentHeight = head.position.y - foot.position.y;
                    Assert.That(currentHeight, Is.EqualTo(height * heightScale).Within(.025f));
                    Assert.That(((hips.position.y - foot.position.y) / currentHeight - hipHeight / height) * direction, Is.Positive);
                    Assert.That(ArmSpan(), Is.EqualTo(armSpan * heightScale).Within(.003f));
                    Assert.That(Vector3.Distance(model.transform.localScale, rootScale * heightScale), Is.LessThan(.001f));
                    Assert.That(head.lossyScale.x / headScale.x, Is.EqualTo(heightScale).Within(.002f));
                    Assert.That(head.lossyScale.y / headScale.y, Is.EqualTo(heightScale).Within(.002f));
                    Assert.That(head.lossyScale.z / headScale.z, Is.EqualTo(heightScale).Within(.002f));
                    Assert.That(Vector3.Distance(attachment.transform.position, head.position), Is.LessThan(.003f));
                    for (int frame = 0; frame < 20; frame++) driver.Advance(.01f);
                    Assert.That(head.position.y - foot.position.y, Is.EqualTo(height * heightScale).Within(.025f));
                    Assert.That(Vector3.Distance(attachment.transform.position, head.position), Is.LessThan(.003f));
                }
                driver.ApplyLook(look);
                Assert.That(head.position.y - foot.position.y, Is.EqualTo(height).Within(.003f));
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase(0, 4)]
        [TestCase(1, 10)]
        public void CustomTintsUseIndependentLayersAndReuseOnlyTheActorsOwnMaterials(int body, int hairIndex)
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
            var look = new CharacterLook { body = body, hair = hairIndex, face = 1, outfit = 3 };
            var model = CharacterAssembler.Build(definition, null, look);
            try
            {
                var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>();
                var face = renderers.Single(r => r.name.Contains("_Face_"));
                var hair = renderers.Single(r => r.name == $"Hair_{hairIndex:00}");
                var originals = face.sharedMaterials;
                var hairOriginal = hair.sharedMaterials[0];
                var originalReflection = hairOriginal.GetTexture("_ReflectionColorTex");
                var originalRim = hairOriginal.GetColor("_RimColor");
                var driver = CharacterDeformation.Attach(model.transform, definition, look);
                var custom = look.WithTint(AppearanceControl.HairColor, CharacterLook.PackTint(30, 120, 225))
                    .WithTint(AppearanceControl.BrowColor, CharacterLook.PackTint(0, 0, 0))
                    .WithTint(AppearanceControl.SkinColor, CharacterLook.PackTint(170, 110, 78))
                    .WithTint(AppearanceControl.EyeColor, CharacterLook.PackTint(84, 205, 120));
                driver.ApplyLook(custom);
                var skin = face.sharedMaterials.Single(m => m.name.Contains("_Skin"));
                var eyes = face.sharedMaterials.Single(m => m.name.StartsWith("P09_Eye"));
                var tintedHair = hair.sharedMaterials[0];
                Assert.That(skin.GetFloat("_UseMain2ndTex"), Is.EqualTo(1));
                Assert.That(skin.GetFloat("_UseMain3rdTex"), Is.EqualTo(1));
                Assert.That(skin.GetTexture("_Main3rdTex").name, Is.EqualTo(body == 0 ? "BrowFemale" : "BrowMale"));
                Assert.That(eyes.GetTexture("_Main2ndTex").name, Is.EqualTo("Eye"));
                Assert.That(tintedHair.GetTexture("_Main2ndTex").name, Is.EqualTo(hairIndex == 10 ? "Hair10" : "Hair"));
                Assert.That(tintedHair.GetTexture("_Main3rdTex").name,
                    Is.EqualTo(hairIndex == 10 ? "Hair10Gradient" : "HairGradient"));
                Assert.That(tintedHair.GetFloat("_UseMain3rdTex"), Is.EqualTo(1));
                Assert.That(tintedHair.GetColor("_Color3rd"), Is.EqualTo(tintedHair.GetColor("_Color2nd")));
                Assert.That(tintedHair.GetTexture("_ReflectionColorTex").name,
                    Is.EqualTo(hairIndex == 10 ? "Hair10Reflection" : "Hair"));
                if (hairIndex == 10)
                    Assert.That(tintedHair.GetTexture("_RimColorTex").name, Is.EqualTo("Hair10"));
                Assert.That(tintedHair.GetTexture("_MatCapBlendMask"), Is.SameAs(hairOriginal.GetTexture("_MatCapBlendMask")));
                Assert.That(tintedHair.GetColor("_ReflectionColor").b, Is.GreaterThan(tintedHair.GetColor("_ReflectionColor").r));
                Assert.That(originals.All(m => m.GetFloat("_UseMain2ndTex") == 0), Is.True);
                Assert.That(hairOriginal.GetFloat("_UseMain2ndTex"), Is.Zero);
                var twoColors = custom.WithTint(AppearanceControl.HairAccentColor, CharacterLook.PackTint(220, 65, 30));
                driver.ApplyLook(twoColors);
                Assert.That(tintedHair.GetColor("_Color2nd"), Is.EqualTo(P09TintMaterials.TintColor(custom.hairTint)));
                Assert.That(tintedHair.GetColor("_Color3rd"), Is.EqualTo(P09TintMaterials.TintColor(twoColors.hairAccentTint)));
                Assert.That(tintedHair.GetColor("_ReflectionColor").r, Is.GreaterThan(tintedHair.GetColor("_ReflectionColor").b));
                Assert.That(tintedHair.GetColor("_RimColor").r, Is.GreaterThan(tintedHair.GetColor("_RimColor").b));
                driver.ApplyLook(custom.WithTint(AppearanceControl.HairColor, CharacterLook.PackTint(0, 0, 0)));
                foreach (string property in new[] { "_Color2nd", "_Color3rd" })
                {
                    Color black = tintedHair.GetColor(property);
                    Assert.That(black.r + black.g + black.b, Is.EqualTo(0f).Within(.0001f), property);
                }
                foreach (string property in new[] { "_ReflectionColor", "_RimColor", "_RimIndirColor" })
                {
                    Color shine = tintedHair.GetColor(property);
                    Assert.That(shine.r, Is.EqualTo(shine.g).Within(.0001f), property);
                    Assert.That(shine.b, Is.EqualTo(shine.g).Within(.0001f), property);
                    Assert.That(shine.maxColorComponent, Is.LessThanOrEqualTo(.161f), property);
                }
                Assert.That(hairOriginal.GetTexture("_ReflectionColorTex"), Is.SameAs(originalReflection));
                Assert.That(hairOriginal.GetColor("_RimColor"), Is.EqualTo(originalRim));
                driver.ApplyLook(look.WithTint(AppearanceControl.HairAccentColor, twoColors.hairAccentTint));
                Assert.That(tintedHair.GetFloat("_UseMain2ndTex"), Is.Zero);
                Assert.That(tintedHair.GetFloat("_UseMain3rdTex"), Is.EqualTo(1));
                driver.ApplyLook(custom.WithTint(AppearanceControl.BrowColor, CharacterLook.PackTint(210, 60, 80)));
                Assert.That(face.sharedMaterials.Single(m => m.name.Contains("_Skin")), Is.SameAs(skin));
                Assert.That(hair.sharedMaterials[0], Is.SameAs(tintedHair));
                driver.ApplyLook(look);
                Assert.That(face.sharedMaterials, Is.EqualTo(originals));
                Assert.That(hair.sharedMaterials[0], Is.SameAs(hairOriginal));
            }
            finally { Object.DestroyImmediate(model); }
        }

        [TestCase("HuntingDagger")]
        [TestCase("LegendAxe")]
        [TestCase("WoodcuttingAxe")]
        public void P09ToolReachesTheGrip(string name)
        {
            var part = AssetDatabase.LoadAssetAtPath<CharacterPartDefinition>($"Assets/Workerborn/Data/Characters/Parts/{name}.asset");
            var grip = Quaternion.Inverse(Quaternion.Euler(part.GripRotation(true))) * -part.GripPosition(true);
            var mesh = part.Prefab.GetComponent<MeshFilter>().sharedMesh;
            var bounds = mesh.bounds;
            Assert.That(bounds.SqrDistance(grip / part.LocalScale.x), Is.LessThan(.0001f), name);
        }

        [Test]
        public void P09TrialUsesTheImportedHumanoidAndItsToolSocket()
        {
            var trial = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_P09_Trial.asset");
            var axe = AssetDatabase.LoadAssetAtPath<CharacterPartDefinition>("Assets/Workerborn/Data/Characters/Parts/WoodcuttingAxe.asset");
            Assert.That(trial, Is.Not.Null);
            Assert.That(axe, Is.Not.Null);
            var model = CharacterAssembler.Build(trial, null);
            try
            {
                var rig = model.transform.GetChild(0);
                var animator = rig.GetComponentInChildren<Animator>();
                Assert.That(animator != null && animator.avatar != null && animator.avatar.isValid && animator.avatar.isHuman, Is.True);
                Assert.That(new[] { trial.Idle, trial.Walk, trial.Run, trial.Work }.All(clip => clip != null && clip.humanMotion), Is.True);
                Assert.That(rig.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Where(renderer => renderer.enabled)
                    .SelectMany(renderer => renderer.sharedMaterials)
                    .Any(material => material != null && material.shader != null && material.shader.name.Contains("lilToon")), Is.True);

                var vendorWeapons = rig.GetComponentsInChildren<Transform>(true).Single(transform => transform.name == "Weapon");
                Assert.That(vendorWeapons.gameObject.activeSelf, Is.False);
                var handSocket = rig.GetComponentsInChildren<Transform>().Single(transform => transform.name == "Weapon_Target_Hand_R");
                var tool = CharacterAssembler.AttachPart(axe, rig, appearance: trial);
                Assert.That(tool != null && tool.transform.parent == handSocket, Is.True);
                Assert.That(tool.transform.localPosition, Is.EqualTo(axe.GripPosition(trial.UsesP09)));
                Assert.That(Quaternion.Angle(tool.transform.localRotation, Quaternion.Euler(axe.GripRotation(trial.UsesP09))), Is.LessThan(.01f));
            }
            finally { Object.DestroyImmediate(model); }
        }

        [Test]
        public void VillageContainsEditableObjectsBeforePlay()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Workerborn/Scenes/VillagePrototype.unity");
            try
            {
                var roots = scene.GetRootGameObjects();
                var actors = roots.SelectMany(r => r.GetComponentsInChildren<CharacterActor>(true)).ToArray();
                var crops = roots.SelectMany(r => r.GetComponentsInChildren<HarvestableCrop>(true)).ToArray();
                Assert.That(actors.Length, Is.EqualTo(5));
                Assert.That(actors.All(a => a.VisualRoot != null && a.Appearance != null && a.Appearance.Run != null
                    && a.Appearance.Run != a.Appearance.Walk && a.VisualRoot.GetComponentInChildren<Animator>(true)?.avatar?.isHuman == true), Is.True);
                Assert.That(crops.Count(c => c.Definition.ItemId == ItemIds.Potato), Is.EqualTo(24));
                Assert.That(crops.Count(c => c.Definition.ItemId == ItemIds.Egg), Is.EqualTo(2));
                Assert.That(crops.Count(c => c.Definition.ItemId == ItemIds.Timber), Is.EqualTo(3));
                Assert.That(crops.Select(c => c.PersistentId).Distinct().Count(), Is.EqualTo(crops.Length));
                Assert.That(roots.SelectMany(r => r.GetComponentsInChildren<VillageFarmSite>(true)).Select(site => site.SiteId), Is.EquivalentTo(new[] { "meadow", "south" }));
                Assert.That(roots.SelectMany(r => r.GetComponentsInChildren<VillageInteractable>(true)).All(n => n.Definition != null), Is.True);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
