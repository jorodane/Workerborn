using System;

namespace Workerborn
{
    // Values are signed integer percentages, rather than floating-point
    // renderer state. Zero is the original rig/mesh, including in old saves.
    [Serializable]
    public struct CharacterFaceShape
    {
        public int eyeSize, eyeSpacing, eyeHeight, noseHeight, noseWidth, mouthSize, jawWidth, chinLength;

        internal CharacterFaceShape Validated() => new CharacterFaceShape
        {
            eyeSize = CharacterLook.ClampShape(eyeSize), eyeSpacing = CharacterLook.ClampShape(eyeSpacing),
            eyeHeight = CharacterLook.ClampShape(eyeHeight), noseHeight = CharacterLook.ClampShape(noseHeight),
            noseWidth = CharacterLook.ClampShape(noseWidth), mouthSize = CharacterLook.ClampShape(mouthSize),
            jawWidth = CharacterLook.ClampShape(jawWidth), chinLength = CharacterLook.ClampShape(chinLength)
        };
    }

    [Serializable]
    public struct CharacterBodyShape
    {
        public int height, shoulders, arms, legs, build, waist, hips, abdomen, bust;

        internal CharacterBodyShape Validated(bool male) => new CharacterBodyShape
        {
            height = CharacterLook.ClampShape(height), shoulders = CharacterLook.ClampShape(shoulders),
            arms = CharacterLook.ClampShape(arms), legs = CharacterLook.ClampShape(legs),
            build = CharacterLook.ClampShape(build), waist = CharacterLook.ClampShape(waist),
            hips = CharacterLook.ClampShape(hips), abdomen = CharacterLook.ClampShape(abdomen),
            bust = male ? 0 : CharacterLook.ClampShape(bust)
        };

        // One deformation channel for the person's baseline abdomen and
        // temporary fullness. Even the largest baseline still has room for
        // the full transient effect; the preview and gameplay call this
        // exact function. Neither changes the saved baseline.
        public float AbdomenWithFullness(float fullness) =>
            .55f * CharacterLook.ClampShape(abdomen) / 100f + .45f * CharacterLook.UnitInterval(fullness);
    }

    public enum AppearanceControl
    {
        Body, Hair, Face, HairColor, EyeColor, SkinColor, Expression, Beard,
        EyeSize, EyeSpacing, EyeHeight, NoseHeight, NoseWidth, MouthSize, JawWidth, ChinLength,
        Height, Shoulders, Arms, Legs, Build, Waist, Hips, Abdomen, Bust, FullnessPreview
    }

    [Serializable]
    public struct CharacterLook
    {
        public const int HairCount = 13;
        public const int OutfitCount = 12;
        public const int FaceCount = 3;
        public const int HairColorCount = 9;
        public const int EyeColorCount = 5;
        public const int SkinColorCount = 3;
        public const int BeardCount = 8;
        public const int ExpressionCount = 10;
        public int body;
        public int hair;
        public int outfit;
        public int face;
        // Color zero preserves the authored material. Beard zero is none;
        // expression zero is neutral. Old records therefore keep their look.
        public int hairColor, eyeColor, skinColor, expression, beard;
        public CharacterFaceShape faceShape;
        public CharacterBodyShape bodyShape;

        internal static int ClampShape(int value) => Math.Clamp(value, -100, 100);
        internal static float UnitInterval(float value) => float.IsNaN(value) ? 0f : Math.Clamp(value, 0f, 1f);
        public bool Male => body == 1;

        public CharacterLook Validated() => new CharacterLook
        {
            body = Male ? 1 : 0,
            hair = hair >= 1 && hair <= HairCount ? hair : 1,
            outfit = outfit >= 1 && outfit <= OutfitCount ? outfit : 3,
            face = face >= 1 && face <= FaceCount ? face : 1,
            hairColor = Math.Clamp(hairColor, 0, HairColorCount),
            eyeColor = Math.Clamp(eyeColor, 0, EyeColorCount),
            skinColor = Math.Clamp(skinColor, 0, SkinColorCount),
            expression = Math.Clamp(expression, 0, ExpressionCount - 1),
            beard = Male ? Math.Clamp(beard, 0, BeardCount) : 0,
            faceShape = faceShape.Validated(),
            bodyShape = bodyShape.Validated(Male)
        };

        public int ValueOf(AppearanceControl control) => control switch
        {
            AppearanceControl.Body => body, AppearanceControl.Hair => hair, AppearanceControl.Face => face,
            AppearanceControl.HairColor => hairColor, AppearanceControl.EyeColor => eyeColor,
            AppearanceControl.SkinColor => skinColor, AppearanceControl.Expression => expression, AppearanceControl.Beard => beard,
            AppearanceControl.EyeSize => faceShape.eyeSize, AppearanceControl.EyeSpacing => faceShape.eyeSpacing,
            AppearanceControl.EyeHeight => faceShape.eyeHeight, AppearanceControl.NoseHeight => faceShape.noseHeight,
            AppearanceControl.NoseWidth => faceShape.noseWidth, AppearanceControl.MouthSize => faceShape.mouthSize,
            AppearanceControl.JawWidth => faceShape.jawWidth, AppearanceControl.ChinLength => faceShape.chinLength,
            AppearanceControl.Height => bodyShape.height, AppearanceControl.Shoulders => bodyShape.shoulders,
            AppearanceControl.Arms => bodyShape.arms, AppearanceControl.Legs => bodyShape.legs,
            AppearanceControl.Build => bodyShape.build, AppearanceControl.Waist => bodyShape.waist,
            AppearanceControl.Hips => bodyShape.hips, AppearanceControl.Abdomen => bodyShape.abdomen,
            AppearanceControl.Bust => bodyShape.bust, _ => 0
        };

        public CharacterLook With(AppearanceControl control, int value)
        {
            var next = this;
            switch (control)
            {
                case AppearanceControl.Body: next.body = value; break;
                case AppearanceControl.Hair: next.hair = value; break;
                case AppearanceControl.Face: next.face = value; break;
                case AppearanceControl.HairColor: next.hairColor = value; break;
                case AppearanceControl.EyeColor: next.eyeColor = value; break;
                case AppearanceControl.SkinColor: next.skinColor = value; break;
                case AppearanceControl.Expression: next.expression = value; break;
                case AppearanceControl.Beard: next.beard = value; break;
                case AppearanceControl.EyeSize: next.faceShape.eyeSize = value; break;
                case AppearanceControl.EyeSpacing: next.faceShape.eyeSpacing = value; break;
                case AppearanceControl.EyeHeight: next.faceShape.eyeHeight = value; break;
                case AppearanceControl.NoseHeight: next.faceShape.noseHeight = value; break;
                case AppearanceControl.NoseWidth: next.faceShape.noseWidth = value; break;
                case AppearanceControl.MouthSize: next.faceShape.mouthSize = value; break;
                case AppearanceControl.JawWidth: next.faceShape.jawWidth = value; break;
                case AppearanceControl.ChinLength: next.faceShape.chinLength = value; break;
                case AppearanceControl.Height: next.bodyShape.height = value; break;
                case AppearanceControl.Shoulders: next.bodyShape.shoulders = value; break;
                case AppearanceControl.Arms: next.bodyShape.arms = value; break;
                case AppearanceControl.Legs: next.bodyShape.legs = value; break;
                case AppearanceControl.Build: next.bodyShape.build = value; break;
                case AppearanceControl.Waist: next.bodyShape.waist = value; break;
                case AppearanceControl.Hips: next.bodyShape.hips = value; break;
                case AppearanceControl.Abdomen: next.bodyShape.abdomen = value; break;
                case AppearanceControl.Bust: next.bodyShape.bust = value; break;
            }
            return next.Validated();
        }

        public static bool Available(AppearanceControl control, CharacterLook look) =>
            control != AppearanceControl.Beard && control != AppearanceControl.Bust ||
            (control == AppearanceControl.Beard ? look.Male : !look.Male);

        public static (int Minimum, int Maximum) RangeOf(AppearanceControl control) => control switch
        {
            AppearanceControl.Body => (0, 1),
            AppearanceControl.Hair => (1, HairCount),
            AppearanceControl.Face => (1, FaceCount),
            AppearanceControl.HairColor => (0, HairColorCount),
            AppearanceControl.EyeColor => (0, EyeColorCount),
            AppearanceControl.SkinColor => (0, SkinColorCount),
            AppearanceControl.Expression => (0, ExpressionCount - 1),
            AppearanceControl.Beard => (0, BeardCount),
            AppearanceControl.FullnessPreview => (0, 100),
            _ => (-100, 100)
        };

        public static string LabelOf(AppearanceControl control) => control switch
        {
            AppearanceControl.Body => "체형", AppearanceControl.Hair => "머리", AppearanceControl.Face => "얼굴",
            AppearanceControl.HairColor => "머리색", AppearanceControl.EyeColor => "눈동자색",
            AppearanceControl.SkinColor => "피부색", AppearanceControl.Expression => "평소 표정", AppearanceControl.Beard => "수염",
            AppearanceControl.EyeSize => "눈 크기", AppearanceControl.EyeSpacing => "눈 간격", AppearanceControl.EyeHeight => "눈 높이",
            AppearanceControl.NoseHeight => "코 높이", AppearanceControl.NoseWidth => "코 너비", AppearanceControl.MouthSize => "입 크기",
            AppearanceControl.JawWidth => "턱 너비", AppearanceControl.ChinLength => "턱 길이",
            AppearanceControl.Height => "키", AppearanceControl.Shoulders => "어깨 너비", AppearanceControl.Arms => "팔 비율",
            AppearanceControl.Legs => "다리 비율", AppearanceControl.Build => "체형 볼륨", AppearanceControl.Waist => "허리 너비",
            AppearanceControl.Hips => "골반 너비", AppearanceControl.Abdomen => "배 볼륨", AppearanceControl.Bust => "가슴 크기",
            AppearanceControl.FullnessPreview => "과식 변형 미리보기", _ => ""
        };

        private static readonly string[] HairNames = { "기본", "갈색", "파랑", "금색", "초록", "상아색", "주황", "분홍", "보라", "빨강" };
        private static readonly string[] EyeNames = { "기본", "황금", "밝은색", "보라", "청록", "빨강" };
        private static readonly string[] SkinNames = { "기본", "보통", "밝게", "어둡게" };
        private static readonly string[] Expressions =
        { "기본", "미소", "즐거움", "또렷함", "새침함", "슬픔", "놀람", "화남", "아픔", "난처함" };

        public static string DisplayValue(AppearanceControl control, int value)
        {
            var range = RangeOf(control);
            value = Math.Clamp(value, range.Minimum, range.Maximum);
            return control switch
            {
                AppearanceControl.Body => value == 1 ? "남성" : "여성",
                AppearanceControl.Hair => $"{value:00} / {HairCount:00}",
                AppearanceControl.Face => $"{value:00} / {FaceCount:00}",
                AppearanceControl.HairColor => HairNames[value],
                AppearanceControl.EyeColor => EyeNames[value],
                AppearanceControl.SkinColor => SkinNames[value],
                AppearanceControl.Expression => Expressions[value],
                AppearanceControl.Beard => value == 0 ? "없음" : $"{value:00} / {BeardCount:00}",
                AppearanceControl.FullnessPreview => $"{value}%",
                _ => value == 0 ? "기본" : value.ToString("+0;-0")
            };
        }

        // Legacy four-part encoding, retained for old callers and old tests.
        // New incarnation commands send the complete value, never this ID.
        internal int ToSelection()
        {
            var look = Validated();
            return ((look.body * HairCount + look.hair - 1) * OutfitCount + look.outfit - 1) * FaceCount + look.face - 1;
        }

        internal bool SameWardrobe(CharacterLook other) =>
            body == other.body && hair == other.hair && face == other.face && outfit == other.outfit && beard == other.beard;

        public bool SameAppearance(CharacterLook other)
        {
            var first = Validated();
            var next = other.Validated();
            return first.body == next.body && first.hair == next.hair && first.face == next.face &&
                first.outfit == next.outfit && first.hairColor == next.hairColor && first.eyeColor == next.eyeColor &&
                first.skinColor == next.skinColor && first.expression == next.expression && first.beard == next.beard &&
                first.faceShape.Equals(next.faceShape) && first.bodyShape.Equals(next.bodyShape);
        }

        internal static bool TryFromSelection(int selection, out CharacterLook look)
        {
            look = default;
            if (selection < 0 || selection >= 2 * HairCount * OutfitCount * FaceCount)
                return false;
            look.face = selection % FaceCount + 1;
            selection /= FaceCount;
            look.outfit = selection % OutfitCount + 1;
            selection /= OutfitCount;
            look.hair = selection % HairCount + 1;
            look.body = selection / HairCount;
            return true;
        }
    }

    public enum LifeAppearanceChange { Unknown, Same, Different }

    public enum IncarnationDeparture { None, KeepAppearance, EditAppearance }

    // Read-only compatibility with schema 26. New records never accumulate
    // these spans; only their most recent comparison is migrated.
    [Serializable]
    public struct LegacyLifeAppearanceSpan
    {
        public int firstLife;
        public int lastLife;
        public CharacterLook look;
    }
}
