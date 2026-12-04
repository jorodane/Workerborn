using System;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class CharacterLookTests
    {
        [Test]
        public void LegacyAppearanceUsesTheNeutralMeshAndAuthoredColors()
        {
            var old = new CharacterLook { body = 1, hair = 4, face = 3, outfit = 7 };
            Assert.That(old.Validated(), Is.EqualTo(old));
            Assert.That(old.faceShape, Is.EqualTo(default(CharacterFaceShape)));
            Assert.That(old.bodyShape, Is.EqualTo(default(CharacterBodyShape)));
            Assert.That(old.hairColor + old.eyeColor + old.skinColor + old.expression + old.beard, Is.Zero);
            Assert.That(CharacterLook.TryFromSelection(old.ToSelection(), out var decoded), Is.True);
            Assert.That(decoded, Is.EqualTo(old));
        }

        [Test]
        public void ColorWheelValuesAndIndividualTabResetsArePortableAndIndependent()
        {
            var original = new CharacterLook { hair = 4, face = 1, outfit = 3, hairColor = 2 }.Validated();
            int black = CharacterLook.PackTint(0, 0, 0);
            Assert.That(black, Is.EqualTo(1));
            Assert.That(CharacterLook.UnpackTint(black), Is.EqualTo((0, 0, 0)));
            Assert.That(CharacterLook.UnpackTint(CharacterLook.PackTint(255, 0, 137)), Is.EqualTo((255, 0, 137)));
            var edited = original.With(AppearanceControl.Hair, 7).With(AppearanceControl.NoseWidth, -25)
                .With(AppearanceControl.Legs, 50).WithTint(AppearanceControl.HairColor, black)
                .WithTint(AppearanceControl.BrowColor, CharacterLook.PackTint(210, 34, 80));
            Assert.That(edited.hairColor, Is.Zero);
            Assert.That(edited.hairTint, Is.EqualTo(black));
            Assert.That(edited.SameAppearance(original), Is.False);
            var colorReset = edited.RestoreCategory(AppearanceCategory.Color, original);
            Assert.That(colorReset.SameColors(original), Is.True);
            Assert.That(colorReset.hair, Is.EqualTo(7));
            Assert.That(colorReset.faceShape.noseWidth, Is.EqualTo(-25));
            Assert.That(colorReset.bodyShape.legs, Is.EqualTo(50));
            var bodyReset = edited.RestoreCategory(AppearanceCategory.Body, original);
            Assert.That(bodyReset.bodyShape, Is.EqualTo(original.bodyShape));
            Assert.That(bodyReset.browTint, Is.EqualTo(edited.browTint));
            Assert.That(edited.RestoreCategory(AppearanceCategory.Face, original).faceShape, Is.EqualTo(original.faceShape));
            Assert.That(edited.RestoreCategory(AppearanceCategory.Basic, original).hair, Is.EqualTo(original.hair));
            var state = VillageState.BeforeFirstLife(PrototypeTestContent.Rules());
            Assert.That(state.TryIncarnate(edited), Is.True);
            Assert.That(VillageState.Restore(state.Export(), state.Rules).LifeLook, Is.EqualTo(edited));
        }

        [TestCase(-100)]
        [TestCase(-50)]
        [TestCase(0)]
        [TestCase(50)]
        [TestCase(100)]
        public void LegRatioKeepsNeutralTotalSpanAndHeightChangesWidthLess(int legs)
        {
            const float leg = .793f, torso = .421f;
            var ratios = new CharacterProportions(new CharacterBodyShape { height = 100, arms = 50, legs = legs }, leg, torso);
            Assert.That(ratios.Legs * leg + ratios.Torso * torso, Is.EqualTo(leg + torso).Within(.0001f));
            Assert.That(ratios.Height, Is.EqualTo(1.1f).Within(.0001f));
            Assert.That(ratios.Breadth, Is.EqualTo(1.025f).Within(.0001f));
            Assert.That(ratios.Arms, Is.EqualTo(1.04f).Within(.0001f));
        }

        [Test]
        public void AllVisibleControlsParticipateInTheAppearanceComparison()
        {
            var neutral = new CharacterLook { body = 1, hair = 1, face = 1, outfit = 3 };
            foreach (AppearanceControl control in Enum.GetValues(typeof(AppearanceControl)))
            {
                if (control == AppearanceControl.Body || control == AppearanceControl.FullnessPreview ||
                    !CharacterLook.Available(control, neutral))
                    continue;
                int value = neutral.ValueOf(control);
                var range = CharacterLook.RangeOf(control);
                int different = value < range.Maximum ? value + 1 : value - 1;
                var edited = neutral.With(control, different);
                Assert.That(edited.ValueOf(control), Is.EqualTo(different), control.ToString());
                Assert.That(neutral.SameAppearance(edited), Is.False, control.ToString());
                Assert.That(neutral.ToSelection() == edited.ToSelection() || control is AppearanceControl.Hair or AppearanceControl.Face,
                    Is.True, "The old selection encoding only contains the legacy parts.");
            }
            var female = neutral.With(AppearanceControl.Body, 0);
            Assert.That(female.SameAppearance(female.With(AppearanceControl.Bust, 100)), Is.False);
            Assert.That(female.With(AppearanceControl.Beard, 8).beard, Is.Zero);
            Assert.That(neutral.With(AppearanceControl.Bust, 100).bodyShape.bust, Is.Zero);
        }

        [Test]
        public void CorruptOrExtremeSavedValuesAreBounded()
        {
            var look = new CharacterLook
            {
                body = 17, hair = -3, outfit = 99, face = 12, hairColor = 999,
                eyeColor = -8, skinColor = 50, expression = -20, beard = 37,
                faceShape = new CharacterFaceShape { eyeSize = int.MaxValue, noseHeight = int.MinValue },
                bodyShape = new CharacterBodyShape { height = 115, bust = 55, abdomen = -160 }
            }.Validated();
            Assert.That(look.body, Is.Zero);
            Assert.That((look.hair, look.outfit, look.face), Is.EqualTo((1, 3, 1)));
            Assert.That(look.hairColor, Is.EqualTo(CharacterLook.HairColorCount));
            Assert.That(look.eyeColor, Is.Zero);
            Assert.That(look.skinColor, Is.EqualTo(CharacterLook.SkinColorCount));
            Assert.That(look.expression, Is.Zero);
            Assert.That(look.beard, Is.Zero);
            Assert.That(look.faceShape.eyeSize, Is.EqualTo(100));
            Assert.That(look.faceShape.noseHeight, Is.EqualTo(-100));
            Assert.That(look.bodyShape.height, Is.EqualTo(100));
            Assert.That(look.bodyShape.abdomen, Is.EqualTo(-100));
            Assert.That(look.bodyShape.bust, Is.EqualTo(55));
        }

        [TestCase(-100)]
        [TestCase(0)]
        [TestCase(100)]
        public void SameAbdomenChannelCombinesTheBaselineAndTemporaryFullness(int baseline)
        {
            var shape = new CharacterBodyShape { abdomen = baseline };
            float resting = shape.AbdomenWithFullness(0f);
            Assert.That(resting, Is.EqualTo(.55f * baseline / 100f).Within(.0001f));
            Assert.That(shape.AbdomenWithFullness(.5f), Is.EqualTo(resting + .225f).Within(.0001f));
            Assert.That(shape.AbdomenWithFullness(1f), Is.EqualTo(resting + .45f).Within(.0001f));
            Assert.That(shape.AbdomenWithFullness(1f), Is.InRange(-1f, 1f));
            Assert.That(shape.AbdomenWithFullness(float.NaN), Is.EqualTo(resting));
            Assert.That(shape.abdomen, Is.EqualTo(baseline));
        }

        [Test]
        public void CompleteLookSurvivesSaveRebirthAndAutomaticKeepAppearance()
        {
            var rules = PrototypeTestContent.Rules();
            var original = new CharacterLook
            {
                body = 1, hair = 10, face = 2, outfit = 3, hairColor = 6, eyeColor = 3, skinColor = 2, beard = 4, expression = 2,
                faceShape = new CharacterFaceShape { eyeSize = -40, noseHeight = 75, mouthSize = 30 },
                bodyShape = new CharacterBodyShape { height = 35, shoulders = 19, arms = 20, legs = -27, abdomen = 42 }
            };
            var state = VillageState.BeforeFirstLife(rules);
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.EditAppearance), Is.True);
            Assert.That(state.TryIncarnate(original), Is.True);
            state = VillageState.Restore(state.Export(), rules);
            Assert.That(state.LifeLook, Is.EqualTo(original));
            state.RebirthPersonalLife();
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.KeepAppearance), Is.True);
            Assert.That(state.TryIncarnate(new CharacterLook { hair = 1 }), Is.True);
            Assert.That(state.LifeLook, Is.EqualTo(original));
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Same));
            state.RebirthPersonalLife();
            var edited = original.With(AppearanceControl.NoseHeight, 76);
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.EditAppearance), Is.True);
            Assert.That(state.TryIncarnate(edited), Is.True);
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Different));
            Assert.That(VillageState.Restore(state.Export(), rules).LifeLook, Is.EqualTo(edited));
        }

        [Test]
        public void ResidentAppearanceUsesTheSameSaveValueWithoutStartingANewLife()
        {
            var rules = PrototypeTestContent.Rules();
            var look = new CharacterLook { hair = 8, face = 3, outfit = 4, skinColor = 2,
                bodyShape = new CharacterBodyShape { hips = 24, abdomen = -15 } }.Validated();
            var state = new VillageState(rules);
            state.RememberInitialAppearance(look);
            state = VillageState.Restore(state.Export(), rules);
            state.RememberInitialAppearance(default);
            Assert.That(state.LifeLook, Is.EqualTo(look));
            Assert.That(state.Life, Is.EqualTo(1));
            Assert.That(state.AppearanceChange, Is.EqualTo(LifeAppearanceChange.Unknown));
        }
    }
}
