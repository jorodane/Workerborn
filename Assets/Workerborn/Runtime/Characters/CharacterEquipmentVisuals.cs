using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Workerborn
{
    // The same wardrobe is used for controlled players, NPCs and remote
    // replicas. A worn item carries an identity and its own finish, not just
    // the definition ID. Dye-only edits do not restart cloth/animation.
    internal sealed class CharacterEquipmentVisuals : IDisposable
    {
        private sealed class WornPart
        {
            internal string Id;
            internal EquipmentCondition Condition;
            internal GameObject Visual;
            internal readonly List<CharacterGarment> HiddenGarments = new List<CharacterGarment>();
            internal readonly List<Renderer> HiddenHair = new List<Renderer>();
        }

        private readonly Transform rig;
        private readonly CharacterDefinition appearance;
        private readonly VillageSettings settings;
        private readonly int renderLayer;
        private readonly Dictionary<EquipmentSlot, WornPart> worn = new Dictionary<EquipmentSlot, WornPart>();
        private readonly List<EquipmentSlot> removed = new List<EquipmentSlot>();
        private readonly ItemDyeVisuals dyes = new ItemDyeVisuals();
        private readonly WorkerAnimation animation;
        private CharacterDeformation host;
        internal CharacterPartInstance HandTool { get; private set; }
        private bool mealInHand;

        internal CharacterEquipmentVisuals(Transform rig, CharacterDefinition appearance, VillageSettings settings, int renderLayer)
        {
            this.rig = rig;
            this.appearance = appearance;
            this.settings = settings;
            this.renderLayer = renderLayer;
            animation = rig.GetComponentInParent<WorkerAnimation>(true);
        }

        internal void SetMealInHand(bool active)
        {
            if (mealInHand == active) return;
            mealInHand = active;
            if (worn.TryGetValue(EquipmentSlot.MainHand, out var held) && held.Visual != null)
                held.Visual.SetActive(!active);
        }

        internal void PoseHands()
        {
            if (HandTool == null || animation == null || !animation.isActiveAndEnabled) return;
            bool show = !mealInHand && animation.PoseHandTool(HandTool);
            if (HandTool.gameObject.activeSelf != show) HandTool.gameObject.SetActive(show);
        }

        internal void ClearDyes() => dyes.Clear();

        internal void ApplyDyes(CharacterLook look)
        {
            foreach (var entry in worn)
            {
                var item = settings.FindItem(entry.Value.Id);
                var part = item?.EquipmentPart;
                if (part == null || entry.Value.Condition.dyes == null)
                    continue;
                if (appearance.UsesP09 && part.Tailored)
                    dyes.Add(TailoredGarment.RenderersFor(rig, part, entry.Key, look.Male), item, entry.Value.Condition);
                else if (appearance.UsesP09 && part.P09ArmorSet > 0)
                    dyes.Add(P09Wardrobe.RenderersFor(rig, look, entry.Key, part.ArmorSetFor(look)), item, entry.Value.Condition);
                else if (entry.Value.Visual != null)
                    dyes.Add(entry.Value.Visual.GetComponentsInChildren<Renderer>(true), item, entry.Value.Condition);
            }
            dyes.Apply();
        }

        internal void Show(IReadOnlyDictionary<EquipmentSlot, string> equipment, Func<EquipmentSlot, EquipmentCondition> condition,
            CharacterLook look, CharacterDeformation deformation)
        {
            if (rig == null || settings == null)
                return;
            if (deformation != null && appearance.UsesP09 && host != deformation)
            {
                if (host != null && host.Equipment == this) host.Equipment = null;
                host = deformation;
                host.Equipment = this;
            }
            bool changedParts = worn.Count != equipment.Count;
            bool changedDyes = false;
            removed.Clear();
            foreach (var entry in worn)
            {
                if (!equipment.TryGetValue(entry.Key, out var id) || id != entry.Value.Id)
                {
                    removed.Add(entry.Key);
                    changedParts = true;
                }
                else
                {
                    var next = condition(entry.Key);
                    changedDyes |= !entry.Value.Condition.SameDyes(next);
                    entry.Value.Condition = next;
                }
            }
            if (!changedParts && !changedDyes)
                return;
            ClearDyes();
            foreach (var slot in removed)
            {
                var previous = worn[slot];
                if (slot == EquipmentSlot.MainHand) HandTool = null;
                if (previous.Visual != null)
                {
                    previous.Visual.SetActive(false);
                    Object.Destroy(previous.Visual);
                }
                foreach (var garment in previous.HiddenGarments)
                    if (garment != null)
                        garment.gameObject.SetActive(true);
                foreach (var hair in previous.HiddenHair)
                    if (hair != null)
                        hair.enabled = true;
                worn.Remove(slot);
            }
            foreach (var entry in equipment)
            {
                if (worn.ContainsKey(entry.Key))
                    continue;
                var part = settings.FindItem(entry.Value)?.EquipmentPart;
                var applied = new WornPart { Id = entry.Value, Condition = condition(entry.Key) };
                worn.Add(entry.Key, applied);
                if (part == null || appearance.UsesP09 && (part.P09ArmorSet > 0 || part.Tailored))
                    continue;
                var defaults = rig.GetComponentsInChildren<CharacterGarment>();
                var partVisual = CharacterAssembler.AttachPart(part, rig, appearance: appearance, optional: appearance.UsesP09,
                    femaleRig: appearance.UsesP09 ? look.body == 0 : (bool?)null);
                if (partVisual == null)
                    continue;
                applied.Visual = partVisual;
                if (entry.Key == EquipmentSlot.MainHand && appearance.UsesP09 && part.Grip != ToolGrip.None)
                    HandTool = partVisual.GetComponent<CharacterPartInstance>();
                foreach (var garment in defaults)
                    if (garment.Slot == entry.Key)
                    {
                        applied.HiddenGarments.Add(garment);
                        garment.gameObject.SetActive(false);
                    }
                if (part.HideHair)
                    foreach (var renderer in rig.GetComponentsInChildren<Renderer>())
                        if (renderer.enabled && CharacterAssembler.IsHair(renderer.name))
                        {
                            applied.HiddenHair.Add(renderer);
                            renderer.enabled = false;
                        }
                foreach (var child in partVisual.GetComponentsInChildren<Transform>(true))
                    child.gameObject.layer = renderLayer;
                if (mealInHand && entry.Key == EquipmentSlot.MainHand)
                    partVisual.SetActive(false);
            }
            if (changedParts)
            {
                if (appearance.UsesP09)
                    P09Wardrobe.Apply(rig, look, equipment, settings, appearance.EquipmentOnlyClothing, appearance.OmitMantle);
                CharacterGarment.RefreshSkin(rig);
                deformation?.RefreshWardrobe();
            }
            ApplyDyes(look);
        }

        public void Dispose()
        {
            if (host != null && host.Equipment == this) host.Equipment = null;
            HandTool = null;
            ClearDyes();
        }
    }
}
