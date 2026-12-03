using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Workerborn.Tests
{
    public sealed class CharacterAuthoringTests
    {
        [TestCase(0, "Fem", "Female")]
        [TestCase(1, "Male", "Male")]
        public void P09OutfitPiecesKeepTheirNativeBones(int body, string armor, string face)
        {
            var original = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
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
                Assert.That(original.DefaultLook.outfit, Is.EqualTo(3));
            }
            finally { Object.DestroyImmediate(model); }
        }

        [Test]
        public void JsonSavesAndIncarnationPacketsKeepEveryNewAppearanceParameter()
        {
            var look = new CharacterLook { body = 1, hair = 12, face = 3, outfit = 5, expression = 6, beard = 4,
                skinColor = 3, hairColor = 8, eyeColor = 5,
                faceShape = new CharacterFaceShape { eyeSize = 90, eyeSpacing = -21, chinLength = 50 },
                bodyShape = new CharacterBodyShape { abdomen = -40, legs = 65, height = 32 } };
            var packet = new SessionPacket { type = SessionMessage.Command, action = CampaignAction.Incarnate,
                hasIncarnationLook = true, incarnationLook = look };
            var decoded = JsonUtility.FromJson<SessionPacket>(JsonUtility.ToJson(packet));
            Assert.That(decoded.hasIncarnationLook, Is.True);
            Assert.That(decoded.incarnationLook, Is.EqualTo(look));
            var legacy = JsonUtility.FromJson<CharacterLook>("{\"body\":1,\"hair\":2,\"face\":3,\"outfit\":4}").Validated();
            Assert.That(legacy.faceShape, Is.EqualTo(default(CharacterFaceShape)));
            Assert.That(legacy.bodyShape, Is.EqualTo(default(CharacterBodyShape)));
            Assert.That(legacy.hairColor, Is.Zero);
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

        [TestCase(0, "Fem")]
        [TestCase(1, "Male")]
        public void AbdomenPreviewAndActualFullnessDriveTheSameOutfitBlendShape(int body, string armor)
        {
            var definition = AssetDatabase.LoadAssetAtPath<CharacterDefinition>("Assets/Workerborn/Data/Characters/Player_Default.asset");
            var look = new CharacterLook { body = body, hair = 3, face = 1, outfit = 4,
                bodyShape = new CharacterBodyShape { abdomen = 40, build = 20, waist = 25, height = 50, arms = 50 } };
            var model = CharacterAssembler.Build(definition, null, look);
            try
            {
                Vector3 originalScale = model.transform.localScale;
                var driver = CharacterDeformation.Attach(model.transform, definition, look);
                Assert.That(model.transform.localScale.x, Is.EqualTo(originalScale.x * 1.05f).Within(.001f));
                var arm = model.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.LeftUpperArm);
                Vector3 scaledArm = arm.localScale;
                var chest = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == $"{armor}_Armor_004_Chest");
                int shape = chest.sharedMesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.Abdomen, true));
                Assert.That(shape, Is.GreaterThanOrEqualTo(0));
                float baseline = chest.GetBlendShapeWeight(shape);
                Assert.That(baseline, Is.EqualTo(22f).Within(.01f));

                driver.SetPreviewFullness(.8f);
                driver.Advance(1f);
                float preview = chest.GetBlendShapeWeight(shape);
                Assert.That(preview, Is.EqualTo(58f).Within(.01f));
                Assert.That(driver.Look, Is.EqualTo(look));
                driver.SetPreviewFullness(null);
                Assert.That(chest.GetBlendShapeWeight(shape), Is.EqualTo(baseline).Within(.01f));
                driver.SetFullness(.8f);
                driver.Advance(1f);
                Assert.That(chest.GetBlendShapeWeight(shape), Is.EqualTo(preview).Within(.01f));

                // Equipment changes do not silently switch the actor back
                // to the neutral shape or make a second unique mesh.
                var next = look; next.outfit = 3;
                P09Wardrobe.Apply(model.transform, next);
                driver.ApplyLook(next, true);
                chest = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single(r => r.name == $"{armor}_Armor_003_Chest");
                shape = chest.sharedMesh.GetBlendShapeIndex(P09MorphMesh.ShapeName(AppearanceControl.Abdomen, true));
                Assert.That(chest.GetBlendShapeWeight(shape), Is.EqualTo(preview).Within(.01f));
                driver.SetFullness(0);
                for (int i = 0; i < 30; i++) driver.Advance(.1f);
                Assert.That(chest.GetBlendShapeWeight(shape), Is.EqualTo(baseline).Within(.01f));
                Assert.That(arm.localScale.x, Is.EqualTo(scaledArm.x).Within(.0001f), "Skeletal shape must not accumulate each frame.");
            }
            finally { Object.DestroyImmediate(model); }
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
