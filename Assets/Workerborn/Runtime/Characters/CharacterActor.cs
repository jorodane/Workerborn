using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    [ExecuteAlways]
    public sealed class CharacterActor : MonoBehaviour
    {
        [SerializeField]
        private CharacterDefinition appearance;
        [SerializeField]
        private NpcDefinition npc;
        [SerializeField]
        private VillageSettings playerSettings;
        [SerializeField]
        private Transform visualRoot;
        [SerializeField, Range(0, 31)]
        private int renderLayer = 2;
        private CharacterDefinition trialAppearance = null;
        private CharacterLook? customLook;
        private CharacterDeformation deformation;
        private VillageState equipmentState;
        private VillageSettings equipmentSettings;
        private IReadOnlyDictionary<EquipmentSlot, string> previewEquipment;
        private IReadOnlyDictionary<EquipmentSlot, string> residentClothing;
        private Dictionary<EquipmentSlot, string> dressed;
        private IReadOnlyDictionary<EquipmentSlot, string> VisibleEquipment => previewEquipment ?? dressed ?? equipmentState?.Equipment;
        private CharacterEquipmentVisuals equipmentVisuals;
        private bool mealInHand;
        private Transform headBone;
        public CharacterDefinition Appearance => trialAppearance != null ? trialAppearance :
            npc != null ? npc.Appearance : playerSettings != null ? playerSettings.Player : appearance;
        public Transform VisualRoot => visualRoot;
        internal int RenderLayer => renderLayer;
        public Vector3 NamePosition
        {
            get
            {
                if (headBone == null)
                {
                    var animator = Animator;
                    if (animator != null && animator.avatar != null && animator.avatar.isValid && animator.isHuman)
                        headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                }
                return headBone != null ? headBone.position + Vector3.up * .32f
                    : (visualRoot != null ? visualRoot.position : transform.position) + Vector3.up * ((Appearance?.Height ?? 1.7f) + .21f);
            }
        }
        internal CharacterLook CurrentLook => customLook ?? (Appearance?.DefaultLook ?? default(CharacterLook).Validated());
        internal CharacterDeformation Deformation => deformation;
        internal CharacterPartInstance HandTool => equipmentVisuals?.HandTool;
        internal void ShowHandTool(bool visible) => equipmentVisuals?.ShowHandTool(visible);
        internal float VisualHeight => (Appearance?.Height ?? 1.7f) * (deformation?.HeightFactor ?? 1f);

        // Runtime residents have no player inventory. Use their authored wardrobe
        // from the first build, including after the district is rebuilt.
        internal void BindResident(CharacterDefinition definition)
        {
            appearance = definition;
            RebuildAppearance();
        }

        internal void BindPlayerSettings(VillageSettings settings)
        {
            // The village can apply a profile before this actor's OnEnable.
            ResolveAppearance();
            var previous = Appearance;
            playerSettings = settings;
            if (Appearance != previous)
                RebuildAppearance();
        }

        internal void ApplyProfileLook(CharacterLook look)
        {
            var previous = CurrentLook;
            customLook = look.Validated();
            if (visualRoot == null)
                return;
            bool wardrobeChanged = !previous.SameWardrobe(CurrentLook);
            bool appearanceChanged = !previous.SameAppearance(CurrentLook);
            if (appearanceChanged)
                equipmentVisuals?.ClearDyes();
            if (Appearance?.UsesP09 == true && wardrobeChanged)
                P09Wardrobe.Apply(visualRoot, CurrentLook, VisibleEquipment, equipmentSettings, Appearance.EquipmentOnlyClothing, Appearance.OmitMantle);
            if (Application.isPlaying)
            {
                bool existed = deformation != null && deformation.transform == visualRoot;
                EnsureDeformation();
                if (existed && appearanceChanged)
                    deformation.ApplyLook(CurrentLook, wardrobeChanged);
            }
            if (appearanceChanged)
                equipmentVisuals?.ApplyDyes(CurrentLook);
        }
        // The village's Awake can bind the animation graph before an
        // individual resident's OnEnable. Always give it the ACTUAL actor's
        // deformation host; never create a second, generic belly effect.
        internal CharacterDeformation EnsureDeformation()
        {
            if (visualRoot == null || Appearance == null)
                return null;
            if (deformation != null && deformation.transform == visualRoot)
                return deformation;
            if (Appearance.UsesP09)
                P09Wardrobe.Apply(visualRoot, CurrentLook, VisibleEquipment, equipmentSettings, Appearance.EquipmentOnlyClothing, Appearance.OmitMantle);
            Appearance.ToonPalette?.Apply(visualRoot);
            deformation = CharacterDeformation.Attach(visualRoot, Appearance, CurrentLook);
            return deformation;
        }

        public Animator Animator => visualRoot != null ? visualRoot.GetComponentInChildren<Animator>(true) : null;

        // CharacterAssembler owns only direct Appearance/Rig branches. Other
        // children (including attachments with their own animators) are unrelated.
        private static bool IsAppearance(Transform child) =>
            child.name == "Appearance" && child.Find("Rig") != null && !child.TryGetComponent<CharacterActor>(out _);

        private Animator ResolveAppearance()
        {
            if (visualRoot != null && visualRoot.parent != transform)
            {
                visualRoot = null;
                headBone = null;
            }
            var current = Animator;
            if (current != null && visualRoot.gameObject.activeSelf)
                return current;
            // A lost prefab override can leave both the inherited rig and the
            // scene rig here. Prefer the one already driving the character.
            var bound = TryGetComponent<WorkerAnimation>(out var driver) ? driver.BoundAnimator : null;
            Transform selected = null;
            foreach (Transform child in transform)
            {
                if (!child.gameObject.activeSelf || !IsAppearance(child))
                    continue;
                var candidate = child.GetComponentInChildren<Animator>(true);
                if (candidate == null)
                    continue;
                if (selected == null || candidate == bound)
                {
                    selected = child;
                    current = candidate;
                }
                if (bound == null || bound == candidate)
                    break;
            }
            if (selected != null)
            {
                headBone = null;
                visualRoot = selected;
            }
            return current;
        }

        private void RetireOtherAppearances(Transform previous = null)
        {
            for (int i = transform.childCount - 1; i >= 0; --i)
            {
                var child = transform.GetChild(i);
                if (child == visualRoot || (child != previous && !IsAppearance(child)))
                    continue;
#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    UnityEditor.Undo.DestroyObjectImmediate(child.gameObject);
                    continue;
                }
#endif
                if (child != previous && !child.gameObject.activeSelf)
                    continue;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (child != previous)
                    Debug.Log($"Workerborn: removed an extra Appearance/Rig from {name} before animation binding.", this);
#endif
                CharacterAssembler.Discard(child.gameObject);
            }
        }

        internal Animator EnsureAnimator()
        {
            var animator = ResolveAppearance();
            if (animator != null)
            {
                if (Application.isPlaying)
                    RetireOtherAppearances();
                return animator;
            }
            RebuildAppearance();
            return Animator;
        }

        [SerializeField, HideInInspector]
        private string appliedAppearanceHash;
        public string AppliedAppearanceHash => appliedAppearanceHash;

        internal void SetMealInHand(bool active)
        {
            mealInHand = active;
            equipmentVisuals?.SetMealInHand(active);
        }

        public void ShowEquipment(VillageState state, VillageSettings settings)
        {
            equipmentState = state;
            equipmentSettings = settings;
            RefreshEquipmentVisuals();
        }

        // An editor can temporarily dress the live actor without equipping,
        // granting or changing the condition of any item.
        internal void PreviewEquipment(IReadOnlyDictionary<EquipmentSlot, string> outfit, VillageSettings settings)
        {
            previewEquipment = outfit;
            equipmentSettings = settings;
            RefreshEquipmentVisuals();
        }

        private EquipmentCondition residentShirt;
        internal void DressResident(IReadOnlyDictionary<EquipmentSlot, string> clothing, VillageSettings settings,
            EquipmentCondition shirt = default)
        {
            residentShirt = shirt;
            residentClothing = clothing;
            equipmentSettings = settings;
            RefreshEquipmentVisuals();
        }

        private void RefreshEquipmentVisuals()
        {
            if (residentClothing != null || dressed != null)
            {
                dressed ??= new Dictionary<EquipmentSlot, string>();
                dressed.Clear();
                if (residentClothing != null)
                    foreach (var item in residentClothing) dressed[item.Key] = item.Value;
                // Owned equipment (including a worker's tool) always takes precedence.
                if (equipmentState != null)
                    foreach (var item in equipmentState.Equipment) dressed[item.Key] = item.Value;
            }
            if (VisibleEquipment == null || visualRoot == null || visualRoot.childCount == 0 || Appearance == null)
                return;
            if (Application.isPlaying)
                EnsureDeformation();
            if (equipmentVisuals == null)
            {
                equipmentVisuals = new CharacterEquipmentVisuals(visualRoot.GetChild(0), Appearance, equipmentSettings, renderLayer);
                equipmentVisuals.SetMealInHand(mealInHand);
            }
            equipmentVisuals.Show(VisibleEquipment, slot => previewEquipment == null &&
                equipmentState?.Equipment.ContainsKey(slot) == true ? equipmentState.EquippedCondition(slot) :
                slot == EquipmentSlot.Body && residentClothing != null && previewEquipment == null ? residentShirt : default, CurrentLook, deformation);
        }

        public void SetPortraitLayer(bool portrait)
        {
            if (visualRoot != null)
                foreach (var child in visualRoot.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = portrait ? 10 : renderLayer;
        }

        private void OnEnable()
        {
            if (Application.isPlaying && ResolveAppearance() != null)
                RetireOtherAppearances();
            ApplyAppearance();
        }

        private void ApplyAppearance()
        {
            equipmentVisuals?.ClearDyes();
            if (Application.isPlaying)
                SuppressBodyCollision(gameObject);
            if (Appearance?.UsesP09 == true && visualRoot != null)
                P09Wardrobe.Apply(visualRoot, CurrentLook, VisibleEquipment, equipmentSettings, Appearance.EquipmentOnlyClothing, Appearance.OmitMantle);
            Appearance?.ToonPalette?.Apply(visualRoot);
            CharacterAssembler.ApplyTints(visualRoot, Appearance);
            if (visualRoot != null)
                foreach (var child in visualRoot.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = renderLayer;
            CharacterGarment.RefreshSkin(visualRoot);
            if (Application.isPlaying && visualRoot != null && Appearance != null)
                EnsureDeformation()?.ApplyLook(CurrentLook, true);
            equipmentVisuals?.ApplyDyes(CurrentLook);
        }

        private void OnDestroy() => equipmentVisuals?.Dispose();

        internal static void SuppressBodyCollision(GameObject actor)
        {
            foreach (var body in actor.GetComponentsInChildren<Rigidbody>(true))
            {
                body.isKinematic = true;
                body.useGravity = false;
            }
            foreach (var collider in actor.GetComponentsInChildren<Collider>(true))
            {
                if (collider is MeshCollider { convex: false })
                    collider.enabled = false;
                else
                    collider.isTrigger = true;
            }
        }

#if UNITY_EDITOR
        internal bool TryUseTrialAppearance(CharacterDefinition definition)
        {
            var avatar = definition != null && definition.BasePrefab != null
                ? definition.BasePrefab.GetComponentInChildren<Animator>(true)?.avatar
                : null;
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
                return false;
            trialAppearance = definition;
            RebuildAppearance();
            return true;
        }
#endif

        public void RebuildAppearance()
        {
            if (Appearance == null || Appearance.BasePrefab == null)
                return;
            var next = CharacterAssembler.Build(Appearance, transform, customLook);
            var previous = visualRoot;
            var oldEquipment = equipmentVisuals;
            var oldDeformation = deformation;
            try
            {
#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    UnityEditor.Undo.RegisterCreatedObjectUndo(next, "Build character appearance");
                    UnityEditor.Undo.RecordObject(this, "Assign character appearance");
                }
#endif
                visualRoot = next.transform;
                headBone = null;
                equipmentVisuals = null;
                ApplyAppearance();
                if (Application.isPlaying && equipmentSettings != null)
                    RefreshEquipmentVisuals();
            }
            catch
            {
                if (equipmentVisuals != oldEquipment)
                    equipmentVisuals?.Dispose();
                equipmentVisuals = oldEquipment;
                deformation = oldDeformation;
                visualRoot = previous;
                CharacterAssembler.Discard(next);
                throw;
            }
            bool rebind = Application.isPlaying && TryGetComponent<WorkerAnimation>(out var driver) &&
                driver.BoundAnimator != null;
            RetireOtherAppearances(previous);
            oldEquipment?.Dispose();
            if (rebind)
                VillagePrototype.BindCharacter(this);
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                appliedAppearanceHash = UnityEditor.AssetDatabase.GetAssetDependencyHash(UnityEditor.AssetDatabase.GetAssetPath(Appearance)).ToString();
                if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(this))
                    UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
            }
#endif
        }
    }
}
