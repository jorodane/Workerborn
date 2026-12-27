using UnityEngine;

namespace Workerborn
{
    public enum CharacterPartSlot { Hair, Outfit, Eyes, Eyebrows, Mouth, Headwear, RightHand, LeftHand, Top, Trousers, Boots, Gloves, Waist, Outerwear, Bag }

    [CreateAssetMenu(menuName = "Workerborn/Characters/Part", fileName = "CharacterPart")]
    public sealed class CharacterPartDefinition : ScriptableObject
    {
        [SerializeField] private CharacterPartSlot slot;
        [SerializeField] private GameObject prefab;
        [SerializeField] private GameObject femalePrefab;
        [SerializeField] private bool hideHair;
        [SerializeField, Tooltip("Leave empty for skinned modules or modules authored in rig coordinates.")]
        private string attachmentBone;
        [SerializeField] private Vector3 localPosition;
        [SerializeField] private Vector3 localEulerAngles;
        [SerializeField] private Vector3 localScale = Vector3.one;
        [SerializeField] private Material[] materials;
        [SerializeField] private Color tint = Color.white;
        [SerializeField, Tooltip("For a material-only part, leave Prefab empty and provide one material above.")]
        private string materialRenderer;
        [SerializeField, Min(0)] private int materialIndex;

        [Header("P09 attachment")]
        [SerializeField, Range(0, CharacterLook.OutfitCount)]
        private int p09ArmorSet;
        [SerializeField, Range(0, CharacterLook.OutfitCount), Tooltip("Male variant. Zero keeps the shared set.")]
        private int maleP09ArmorSet;
        [SerializeField] private bool useP09Grip;
        [SerializeField] private Vector3 p09Position;
        [SerializeField] private Vector3 p09EulerAngles;

        [Header("Tailored garment")]
        [SerializeField] private Mesh maleCut;
        [SerializeField] private Mesh femaleCut;
        [SerializeField, Tooltip("Keep long hair underneath a draped headpiece at the nape.")]
        private bool tuckNape;
        internal bool TuckNape => tuckNape;
        [SerializeField, Tooltip("This cloak has separate front and back edges at each wrist.")]
        private bool sideVents;
        internal bool SideVents => sideVents;
        [SerializeField] private string[] cutBones;
        internal string[] CutBones => cutBones;
        internal bool Tailored => maleCut != null && femaleCut != null && cutBones is { Length: > 0 } &&
            materials is { Length: > 0 } && materials[0] != null;
        internal Mesh Pattern(bool male) => male ? maleCut : femaleCut;

        public int P09ArmorSet => p09ArmorSet;
        public int ArmorSetFor(CharacterLook look) => look.Male && maleP09ArmorSet > 0 ? maleP09ArmorSet : p09ArmorSet;
        public Vector3 GripPosition(bool p09) => p09 && useP09Grip ? p09Position : localPosition;
        public Vector3 GripRotation(bool p09) => p09 && useP09Grip ? p09EulerAngles : localEulerAngles;
        public CharacterPartSlot Slot => slot;
        public GameObject Prefab => prefab;
        public GameObject PrefabForRig(bool female) => female && femalePrefab != null ? femalePrefab : prefab;
        public bool HideHair => hideHair;
        public string AttachmentBone => attachmentBone;
        public Vector3 LocalPosition => localPosition;
        public Vector3 LocalEulerAngles => localEulerAngles;
        public Vector3 LocalScale => localScale;
        public Material[] Materials => materials;
        public Color Tint => tint;
        public string MaterialRenderer => materialRenderer;
        public int MaterialIndex => materialIndex;
    }
}
