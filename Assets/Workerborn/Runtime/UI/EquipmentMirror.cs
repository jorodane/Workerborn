using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using static Workerborn.VillageUiElements;

namespace Workerborn
{
    // Own the mannequin and its animator. Never move, pose or dress the live actor.
    internal sealed class EquipmentMirror : MonoBehaviour, IDragHandler
    {
        private const int Layer = 10;
        private VillagePrototype game;
        private VillageHud hud;
        private GameObject studio, mannequin;
        private RenderTexture output;
        private Camera lens;
        private CharacterLook look;
        private CharacterDefinition definition;
        private CharacterDeformation deformation;
        private CharacterEquipmentVisuals clothes;
        private readonly Dictionary<EquipmentSlot, string> outfit = new();
        private InventoryEntry held;
        private float yaw;
        private TMPro.TMP_Text rotationHint;

        internal void Bind(VillagePrototype village, VillageHud owner)
        {
            game = village;
            hud = owner;
            var backdrop = AddGraphic<RawImage>(Rect("Blue studio", transform, 0, 0, 295, 328));
            backdrop.texture = Resources.Load<Texture2D>("DressingStudio");
            backdrop.raycastTarget = false;
            var shadow = Panel("Contact shadow", transform, 78, 278, 139, 20, new Color(0, .03f, .08f, .48f), false);
            shadow.sprite = hud.Library.SkillBalloon.GetComponent<Image>().sprite;
            var portrait = AddGraphic<RawImage>(Rect("Equipped character", transform, 0, 0, 295, 328));
            portrait.raycastTarget = false;
            output = new RenderTexture(590, 656, 24, RenderTextureFormat.ARGB32) { name = "Equipment preview" };
            portrait.texture = output;
            TrailArt.Frame(transform);
            rotationHint = Label("Rotation hint", transform, owner.Library.ActionButton.GetComponentInChildren<TMPro.TMP_Text>(true),
                60, 6, 226, 20, 13, new Color(.9f, .96f, 1f, .86f), TMPro.TextAlignmentOptions.MidlineRight);
        }

        public void OnDrag(PointerEventData data) => Rotate(-data.delta.x * .65f);
        internal void Rotate(float degrees)
        {
            yaw = Mathf.Repeat(yaw + degrees, 360);
            if (mannequin != null) mannequin.transform.localRotation = Quaternion.Euler(0, yaw, 0);
        }

        private void MakeStudio()
        {
            studio = new GameObject("Equipment studio");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(studio, gameObject.scene);
            studio.transform.position = Vector3.down * 1000;
            lens = new GameObject("Equipment portrait").AddComponent<Camera>();
            lens.transform.SetParent(studio.transform, false);
            lens.cullingMask = 1 << Layer;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = Color.clear;
            lens.orthographic = true;
            lens.allowHDR = false;
            lens.allowMSAA = false;
            lens.nearClipPlane = .1f;
            lens.farClipPlane = 7;
            lens.targetTexture = output;
            LightAt(new Vector3(-1, 2.4f, 1.8f), Color.white, 2);
            LightAt(new Vector3(1, 2, -1), new Color(.52f, .77f, 1), 1.5f);

            void LightAt(Vector3 position, Color tint, float intensity)
            {
                var light = new GameObject("Portrait light").AddComponent<Light>();
                light.transform.SetParent(studio.transform, false);
                light.transform.localPosition = position;
                light.type = LightType.Point;
                light.cullingMask = 1 << Layer;
                light.range = 5;
                light.color = tint;
                light.intensity = intensity;
            }
        }

        private void Dress(CharacterActor actor)
        {
            clothes?.Dispose();
            if (mannequin != null) CharacterAssembler.Discard(mannequin);
            definition = actor.Appearance;
            look = actor.CurrentLook;
            mannequin = new GameObject("Standing mannequin");
            mannequin.transform.SetParent(studio.transform, false);
            Rotate(0);
            var model = CharacterAssembler.Build(definition, mannequin.transform, look);
            CharacterActor.SuppressBodyCollision(model);
            foreach (var child in model.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = Layer;
            var motion = mannequin.AddComponent<WorkerAnimation>();
            var animator = model.GetComponentInChildren<Animator>(true);
            motion.Initialize(animator, definition.Idle, definition.Run, definition.Work, definition.Walk);
            deformation = model.GetComponent<CharacterDeformation>();
            clothes = new CharacterEquipmentVisuals(model.transform.GetChild(0), definition, game.Settings, Layer);
            float height = actor.VisualHeight;
            lens.orthographicSize = height / 1.54f;
            lens.transform.localPosition = new Vector3(0, height * .49f + .21f, 3);
            lens.transform.localRotation = Quaternion.Euler(4, 180, 0);
        }

        private EquipmentCondition Condition(EquipmentSlot slot) =>
            held?.Spec.EquipmentSlot == slot ? held.Condition : game.State.EquippedCondition(slot);

        private void LateUpdate()
        {
            rotationHint.text = hud.PadActive
                ? (Locale.English ? "R stick to rotate" : "R 스틱으로 회전")
                : (Locale.English ? "↔ Drag to rotate" : "↔ 드래그로 회전");
            var actor = game?.PlayerActor;
            if (actor == null || actor.Appearance == null) return;
            if (studio == null) MakeStudio();
            if (mannequin == null || definition != actor.Appearance || !look.SameAppearance(actor.CurrentLook) ||
                !look.SameWardrobe(actor.CurrentLook)) Dress(actor);
            held = hud.HeldEntry;
            outfit.Clear();
            foreach (var pair in game.State.Equipment) outfit.Add(pair.Key, pair.Value);
            if (held != null && held.Spec.EquipmentSlot != EquipmentSlot.None)
                outfit[held.Spec.EquipmentSlot] = held.ItemId;
            clothes.Show(outfit, Condition, look, deformation);
        }

        private void OnEnable() { if (studio != null) studio.SetActive(true); }
        private void OnDisable() { if (studio != null) studio.SetActive(false); }
        private void OnDestroy()
        {
            clothes?.Dispose();
            if (lens != null) lens.targetTexture = null;
            if (studio != null) Destroy(studio);
            if (output != null) Destroy(output);
        }
    }
}
