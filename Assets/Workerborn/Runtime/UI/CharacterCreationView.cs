using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Workerborn
{
    // Both profile creation and incarnation use the same appearance controls.
    public sealed class CharacterCreationView : MonoBehaviour
    {
        [Serializable]
        private sealed class MorphSelector
        {
            public AppearanceControl part;
            public AppearanceSliderView control;
        }

        [Serializable]
        private sealed class AppearancePage
        {
            public AppearanceCategory category;
            public GameObject page;
            public Button button;
            public Button reset;
            public RectTransform left, right;
        }

        private static readonly AppearanceControl[] MorphParts =
        {
            AppearanceControl.EyeSize, AppearanceControl.EyeSpacing, AppearanceControl.EyeHeight,
            AppearanceControl.NoseHeight, AppearanceControl.NoseWidth, AppearanceControl.MouthSize,
            AppearanceControl.JawWidth, AppearanceControl.ChinLength,
            AppearanceControl.Height, AppearanceControl.Shoulders, AppearanceControl.Arms,
            AppearanceControl.Waist, AppearanceControl.Hips, AppearanceControl.Abdomen, AppearanceControl.Bust
        };

        [SerializeField] private GameObject profilePanel;
        [SerializeField] private TMP_Text profileHeading;
        [SerializeField] private TMP_InputField characterName;
        [SerializeField] private TMP_Text profileConfirmLabel;
        [SerializeField] private TMP_Text profileStatus;
        [SerializeField] private Button profileConfirm;
        [SerializeField] private Button profileCancel;
        [SerializeField] private RectTransform cloudPanel;
        [SerializeField] private TMP_Text heading;
        [SerializeField] private TMP_Text continuity;
        [SerializeField] private AppearanceChoiceCell[] choices;
        [SerializeField] private TMP_Text beardValue;
        [SerializeField] private Button previousBeard;
        [SerializeField] private Button nextBeard;
        [SerializeField] private AppearanceColorPickerView colorPicker;
        [SerializeField] private MorphSelector[] morphSelectors;
        [SerializeField] private AppearancePage[] pages;
        [SerializeField] private GameObject tabBar;
        [SerializeField] private GameObject actionButtons;
        [SerializeField] private Button confirm;
        [SerializeField] private Button cancel;
        [SerializeField] private Button reset;
        [SerializeField] private GameObject arrivalConfirmation;
        [SerializeField] private TMP_Text arrivalQuestion;
        [SerializeField] private Button confirmArrival;
        [SerializeField] private Button keepEditing;
        [SerializeField] private CanvasGroup transition;
        [SerializeField] private GameObject standaloneInput;
        [SerializeField] private GameObject standaloneCamera;
        [SerializeField] private GameObject profileStage;

        private const int StylizedHairPageSize = 16;
        private AppearanceChoiceCell[] hairCells;
        private int hairPage, lastHairPage;
        private TMP_Text hairTitle;
        private Button previousHairPage, nextHairPage;
        private CharacterCreationFlow.Request request;
        private VillagePrototype world;
        private CharacterActor appearanceActor;
        private VillageCameraRig appearanceCamera;
        private bool previewingClothes;
        private string draftName;
        private CharacterLook original, draft;
        private AppearanceCategory category;
        private bool finishing, bindingsReady;
        private bool UsesWorldActor => request?.Mode is CharacterCreationMode.FirstLife or CharacterCreationMode.Rebirth;
        private readonly List<RaycastResult> pointerHits = new List<RaycastResult>();
        internal CharacterLook DraftLook => draft;
        internal CharacterActor AppearanceActor => appearanceActor;
        internal bool IsReady { get; private set; }
        internal bool AllowsEditorInput => appearanceActor != null && IsReady && !finishing &&
            arrivalConfirmation != null && !arrivalConfirmation.activeSelf;

        private void Awake() => request = CharacterCreationFlow.Attach(this);

        private void Start()
        {
            if (!BindScene(out string missing))
            {
                Debug.LogError("CharacterCreation scene has incomplete bindings: " + missing, this);
                if (request != null)
                    FinishScene(null);
                else if (profileStatus != null)
                    profileStatus.text = "캐릭터 편집 화면을 불러올 수 없습니다.";
                return;
            }
            Locale.BindLabels(gameObject);
            bindingsReady = true;
            if (request != null && request.Owner == null)
            {
                Finish(null);
                return;
            }
            if (EventSystem.current == null)
                standaloneInput.SetActive(true);
            if (request == null)
                standaloneCamera.SetActive(true);

            original = (request?.Look ?? default).Validated();
            draft = original;
            draftName = request?.Name ?? "일꾼";
            arrivalConfirmation.SetActive(false);
            actionButtons.SetActive(true);
            if (UsesWorldActor)
            {
                world = request.Owner as VillagePrototype;
                if (world == null || !world.IsAppearanceEditing || !world.InRebirthZone)
                {
                    Debug.LogError("Life appearance editing requires the actual cloud character.", this);
                    FinishScene(null);
                    return;
                }
                if (!ShowAppearance(world.PlayerActor, world.CameraRig, world.Settings))
                {
                    FinishScene(null);
                    return;
                }
            }
            else
            {
                bool editing = request?.Mode == CharacterCreationMode.EditProfile;
                profilePanel.SetActive(true);
                cloudPanel.gameObject.SetActive(false);
                profileHeading.text = Locale.Text(editing ? "캐릭터 편집" : "새 캐릭터 만들기");
                profileConfirmLabel.text = Locale.Text("외형 편집");
                characterName.SetTextWithoutNotify(draftName);
                profileStatus.text = request == null ? "독립 씬 미리보기" : "";
                profileConfirm.onClick.AddListener(ConfirmProfile);
                profileCancel.onClick.AddListener(Cancel);
            }
            StartCoroutine(Reveal());
        }

        private bool ShowAppearance(CharacterActor actor, VillageCameraRig camera, VillageSettings settings)
        {
            if (actor == null || camera == null)
            {
                Debug.LogError($"CharacterCreation missing scene binding: {(actor == null ? "character actor" : "orbit camera")}.", this);
                return false;
            }
            if ((!UsesWorldActor || actor.Animator == null) && !VillagePrototype.BindCharacter(actor))
                return false;
            cloudPanel.gameObject.SetActive(true);
            if (!BindAppearanceControls(out string missing))
            {
                cloudPanel.gameObject.SetActive(false);
                Debug.LogError($"CharacterCreation could not bind {missing}.", this);
                return false;
            }
            appearanceActor = actor;
            appearanceCamera = camera;
            profilePanel.SetActive(false);
            heading.text = !UsesWorldActor ? Locale.Text("캐릭터 외형") : request.Life == 1 ? Locale.Text("첫 생의 모습") :
                Locale.English ? $"Life {request.Life}" : $"{request.Life}번째 생의 모습";
            ShowCategory();
            BindClothingPreview(settings);
            confirm.onClick.AddListener(ConfirmAppearance);
            cancel.onClick.AddListener(Cancel);
            reset.onClick.AddListener(ResetLook);
            confirmArrival.onClick.AddListener(ConfirmLife);
            keepEditing.onClick.AddListener(DismissArrivalConfirmation);
            RefreshLook();
            return true;
        }

        private void BindClothingPreview(VillageSettings settings)
        {
            var outfit = new Dictionary<EquipmentSlot, string>();
            bool worn = world != null && world.State.Equipment.Count > 0;
            if (!worn && request.Mode != CharacterCreationMode.Rebirth && settings.StartingOutfit != null)
                foreach (var id in settings.StartingOutfit)
                    if (settings.FindItem(id) is { EquipmentSlot: not EquipmentSlot.None } item)
                        outfit[item.EquipmentSlot] = id;
            if (!worn && outfit.Count == 0) return;

            var toggle = Instantiate(reset, reset.transform.parent);
            toggle.name = "Toggle clothing preview";
            var label = toggle.GetComponentInChildren<TMP_Text>();
            var empty = new Dictionary<EquipmentSlot, string>();
            bool visible = true;
            Position(toggle, -211f, 120f);
            Position(reset, -80f, 120f);
            Position(cancel, 40f, 98f);
            Position(confirm, 186f, 166f);
            previewingClothes = true;
            toggle.onClick.AddListener(() => { visible = !visible; Apply(); });
            Apply();

            void Apply()
            {
                label.text = Locale.Text(visible ? "옷 숨기기" : "옷 보이기");
                appearanceActor.PreviewEquipment(!visible ? empty : worn ? null : outfit, settings);
            }

            static void Position(Button button, float x, float width)
            {
                var rect = (RectTransform)button.transform;
                rect.anchoredPosition = new Vector2(x, 0f);
                rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
                var text = button.GetComponentInChildren<TMP_Text>();
                text.fontSizeMax = text.fontSize;
                text.enableAutoSizing = true;
            }
        }

        private bool BindScene(out string missingBindings)
        {
            var missing = new List<string>();
            T Require<T>(T assigned, string name, Transform parent = null) where T : Component
            {
                var scope = parent != null ? parent : transform;
                if (assigned != null && assigned.transform.IsChildOf(scope))
                    return assigned;
                var matches = scope.GetComponentsInChildren<T>(true)
                    .Where(component => component != null && component.name == name).Take(2).ToArray();
                if (matches.Length == 1)
                    return matches[0];
                missing.Add($"{name} ({typeof(T).Name})");
                return null;
            }
            GameObject RequireObject(GameObject assigned, string name)
            {
                var root = Require(assigned != null ? assigned.transform : null, name);
                return root != null ? root.gameObject : null;
            }
            Button RequireButton(Button assigned, string name, Transform parent = null)
            {
                var button = Require(assigned, name, parent);
                if (button != null)
                {
                    if (button.onClick == null)
                        button.onClick = new Button.ButtonClickedEvent();
                    if (button.targetGraphic == null)
                        button.targetGraphic = button.GetComponent<Graphic>();
                    if (button.targetGraphic == null)
                        missing.Add(name + ".targetGraphic");
                }
                return button;
            }
            GameObject RequireRoot<T>(GameObject assigned, string name) where T : Component
            {
                if (assigned != null && assigned.scene == gameObject.scene && assigned.GetComponent<T>() != null)
                    return assigned;
                var matches = gameObject.scene.GetRootGameObjects().Where(root => root.name == name &&
                    root.GetComponent<T>() != null).Take(2).ToArray();
                if (matches.Length == 1)
                    return matches[0];
                missing.Add($"{name} ({typeof(T).Name})");
                return null;
            }

            profilePanel = RequireObject(profilePanel, "Profile editor");
            profileHeading = Require(profileHeading, "Profile heading");
            characterName = Require(characterName, "Character name");
            if (characterName != null)
            {
                if (characterName.textViewport == null)
                    characterName.textViewport = characterName.GetComponent<RectTransform>();
                if (characterName.targetGraphic == null)
                    characterName.targetGraphic = characterName.GetComponent<Graphic>();
                var text = Require(characterName.textComponent, "Name text", characterName.transform);
                if (text != null && characterName.textComponent != text)
                    characterName.textComponent = text;
                if (characterName.textViewport == null || characterName.targetGraphic == null)
                    missing.Add("Character name viewport / graphic");
            }
            profileConfirm = RequireButton(profileConfirm, "Save name");
            profileCancel = RequireButton(profileCancel, "Cancel name");
            if (profileConfirm != null)
                profileConfirmLabel = Require(profileConfirmLabel, "Label", profileConfirm.transform);
            profileStatus = Require(profileStatus, "Profile status");
            cloudPanel = Require(cloudPanel, "Cloud editor");
            heading = Require(heading, "Cloud heading");
            continuity = Require(continuity, "Continuity");
            actionButtons = RequireObject(actionButtons, "Action buttons");
            confirm = RequireButton(confirm, "Confirm");
            cancel = RequireButton(cancel, "Cancel");
            reset = RequireButton(reset, "Reset look");
            choices = cloudPanel != null ? cloudPanel.GetComponentsInChildren<AppearanceChoiceCell>(true) :
                Array.Empty<AppearanceChoiceCell>();
            foreach (var part in new[] { AppearanceControl.Body, AppearanceControl.Hair, AppearanceControl.Face, AppearanceControl.Expression })
            {
                var range = part == AppearanceControl.Hair ? (Minimum: 1, Maximum: CharacterLook.NativeHairCount) :
                    CharacterLook.RangeOf(part);
                if (!choices.Where(cell => cell.Part == part).Select(cell => cell.Value).OrderBy(n => n)
                    .SequenceEqual(Enumerable.Range(range.Minimum, range.Maximum - range.Minimum + 1)))
                    missing.Add(part + " choice grid");
            }
            beardValue = Require(beardValue, "Beard value");
            previousBeard = RequireButton(previousBeard, "Previous Beard");
            nextBeard = RequireButton(nextBeard, "Next Beard");
            colorPicker = Require(colorPicker, "Color page");
            var authoredMorphs = morphSelectors ?? Array.Empty<MorphSelector>();
            morphSelectors = MorphParts.Select(part =>
            {
                var row = authoredMorphs.FirstOrDefault(entry => entry != null && entry.part == part) ??
                    new MorphSelector { part = part };
                row.control = Require(row.control, part + " bubble");
                return row;
            }).ToArray();
            tabBar = RequireObject(tabBar, "Appearance tabs");
            var authoredPages = pages ?? Array.Empty<AppearancePage>();
            pages = Enum.GetValues(typeof(AppearanceCategory)).Cast<AppearanceCategory>().Select(tab =>
            {
                var page = authoredPages.FirstOrDefault(entry => entry != null && entry.category == tab) ??
                    new AppearancePage { category = tab };
                page.page = RequireObject(page.page, tab + " page");
                page.button = RequireButton(page.button, tab + " tab");
                if (page.page != null)
                {
                    page.left = Require(page.left, tab + " left", page.page.transform);
                    page.right = Require(page.right, tab + " right", page.page.transform);
                    page.reset = RequireButton(page.reset, "Reset " + tab, page.page.transform);
                }
                return page;
            }).ToArray();
            arrivalConfirmation = RequireObject(arrivalConfirmation, "Arrival confirmation");
            if (arrivalConfirmation != null)
            {
                arrivalQuestion = Require(arrivalQuestion, "Arrival question", arrivalConfirmation.transform);
                confirmArrival = RequireButton(confirmArrival, "Confirm arrival", arrivalConfirmation.transform);
                keepEditing = RequireButton(keepEditing, "Keep editing", arrivalConfirmation.transform);
            }
            transition = Require(transition, gameObject.name);
            standaloneInput = RequireRoot<EventSystem>(standaloneInput, "Standalone EventSystem");
            standaloneCamera = RequireRoot<Camera>(standaloneCamera, "Standalone background camera");
            profileStage = RequireRoot<Transform>(profileStage, "Profile character stage");
            if (standaloneInput != null && standaloneInput.GetComponent<InputSystemUIInputModule>() == null)
                missing.Add("Standalone EventSystem input module");
            missingBindings = string.Join(", ", missing);
            return missing.Count == 0;
        }

        private bool BindAppearanceControls(out string missing)
        {
            AddHairPager();
            foreach (var cell in choices)
            {
                if (!cell.Bind(ChangePart))
                {
                    missing = cell.name;
                    return false;
                }
            }
            ShowSelectedHairPage();
            foreach (var selector in morphSelectors)
            {
                var row = selector;
                var (low, high) = CharacterLook.RangeOf(row.part);
                if (!row.control.Bind(low, high, value => ChangePart(row.part, value)))
                {
                    missing = row.control.name;
                    return false;
                }
            }
            previousBeard.onClick.AddListener(() => CycleBeard(-1));
            nextBeard.onClick.AddListener(() => CycleBeard(1));
            foreach (var entry in pages)
            {
                var page = entry;
                page.button.onClick.AddListener(() => SelectCategory(page.category));
                page.reset.onClick.AddListener(() => ResetCategory(page.category));
            }
            missing = colorPicker.name;
            return colorPicker.Bind(ChangeColor);
        }

        private void Update()
        {
            if (finishing || !IsReady)
                return;
            if (request != null && request.Owner == null || UsesWorldActor &&
                (world == null || !world.IsAppearanceEditing || !world.InRebirthZone))
            {
                Finish(null);
                return;
            }
            var selected = EventSystem.current?.currentSelectedGameObject;
            bool typing = selected != null && selected.GetComponent<TMP_InputField>()?.isFocused == true;
            if (!typing && EventSystem.current?.currentInputModule is InputSystemUIInputModule input &&
                input.cancel?.action?.WasPressedThisFrame() == true)
                Cancel();
        }

        private void SelectCategory(AppearanceCategory next)
        {
            if (!AllowsEditorInput || category == next)
                return;
            category = next;
            ShowCategory();
            appearanceCamera.FocusAppearance(category is AppearanceCategory.Face or AppearanceCategory.Color);
        }

        private void ShowCategory()
        {
            foreach (var page in pages)
            {
                bool selected = page.category == category;
                page.page.SetActive(selected);
                page.button.interactable = !selected;
                if (page.button.targetGraphic != null)
                    page.button.targetGraphic.color = selected ? new Color(.83f, .93f, .96f, 1f) : new Color(1f, .98f, .92f, 1f);
            }
            tabBar.SetActive(true);
        }

        private void AddHairPager()
        {
            var library = P09StylizedHairLibrary.Shared;
            if (library == null || library.Count == 0 || library.Previews == null)
                return;
            var authored = choices.Where(cell => cell.Part == AppearanceControl.Hair).OrderBy(cell => cell.Value).ToArray();
            var parent = authored[0].transform.parent;
            hairCells = new AppearanceChoiceCell[StylizedHairPageSize];
            Array.Copy(authored, hairCells, authored.Length);
            for (int i = authored.Length; i < hairCells.Length; i++)
            {
                var cell = Instantiate(authored[authored.Length - 1], parent);
                ((RectTransform)cell.transform).anchoredPosition = new Vector2((i % 4 - 1.5f) * 78f, 88f - i / 4 * 78f);
                hairCells[i] = cell;
            }
            choices = choices.Concat(hairCells.Skip(authored.Length)).ToArray();
            hairTitle = parent.Find("Hair title")?.GetComponent<TMP_Text>();
            lastHairPage = (library.Count + StylizedHairPageSize - 1) / StylizedHairPageSize;
            previousHairPage = PageButton(previousBeard, "Previous hair page", -133f, -1);
            nextHairPage = PageButton(nextBeard, "Next hair page", 133f, 1);

            Button PageButton(Button template, string name, float x, int direction)
            {
                var button = Instantiate(template, parent);
                button.name = name;
                var rect = (RectTransform)button.transform;
                rect.anchoredPosition = new Vector2(x, 130f);
                rect.sizeDelta = new Vector2(33f, 25f);
                button.onClick = new Button.ButtonClickedEvent();
                button.onClick.AddListener(() =>
                {
                    if (!CanEdit(AppearanceControl.Hair))
                        return;
                    ShowHairPage(hairPage + direction);
                    RefreshLook();
                });
                return button;
            }
        }

        private void ShowSelectedHairPage()
        {
            ShowHairPage(draft.hair <= CharacterLook.NativeHairCount ? 0 :
                1 + (draft.hair - CharacterLook.NativeHairCount - 1) / StylizedHairPageSize);
        }

        private void ShowHairPage(int page)
        {
            if (hairCells == null)
                return;
            hairPage = Mathf.Clamp(page, 0, lastHairPage);
            int first = hairPage == 0 ? 1 : CharacterLook.NativeHairCount + 1 + (hairPage - 1) * StylizedHairPageSize;
            int last = hairPage == 0 ? CharacterLook.NativeHairCount : CharacterLook.HairCount;
            for (int i = 0; i < hairCells.Length; i++)
            {
                int value = first + i;
                hairCells[i].SetHairOption(value <= last ? value : 0);
            }
            if (hairTitle != null)
                hairTitle.text = Locale.Text("머리") + $"  {hairPage + 1}/{lastHairPage + 1}";
        }

        private bool CanEdit(AppearanceControl part) => AllowsEditorInput &&
            appearanceActor.Appearance.UsesP09 && CharacterLook.Available(part, draft);

        private void ChangePart(AppearanceControl part, int value)
        {
            if (!CanEdit(part))
                return;
            draft = draft.With(part, value);
            RefreshLook();
        }

        private void ChangeColor(AppearanceControl part, int tint)
        {
            if (!CanEdit(part))
                return;
            draft = draft.WithTint(part, tint);
            RefreshLook();
        }

        private void CycleBeard(int direction) =>
            ChangePart(AppearanceControl.Beard, (draft.beard + direction + CharacterLook.BeardCount + 1) % (CharacterLook.BeardCount + 1));

        private void ResetCategory(AppearanceCategory tab)
        {
            if (!AllowsEditorInput)
                return;
            draft = draft.RestoreCategory(tab, original);
            if (tab == AppearanceCategory.Basic)
                ShowSelectedHairPage();
            RefreshLook();
        }

        private void ResetLook()
        {
            if (!AllowsEditorInput)
                return;
            draft = original;
            ShowSelectedHairPage();
            RefreshLook();
        }

        private void RefreshLook()
        {
            bool supported = appearanceActor.Appearance.UsesP09;
            if (previousHairPage != null)
            {
                previousHairPage.interactable = supported && hairPage > 0;
                nextHairPage.interactable = supported && hairPage < lastHairPage;
            }
            foreach (var cell in choices)
                cell.Refresh(draft, supported);
            foreach (var selector in morphSelectors)
                selector.control.Refresh(draft.ValueOf(selector.part), supported && CharacterLook.Available(selector.part, draft));
            bool beard = supported && CharacterLook.Available(AppearanceControl.Beard, draft);
            previousBeard.interactable = nextBeard.interactable = beard;
            beardValue.text = Locale.Text(beard ? CharacterLook.DisplayValue(AppearanceControl.Beard, draft.beard) : "해당 없음");
            colorPicker.Refresh(draft, supported);
            continuity.text = Locale.Text(request.Life > 1
                ? draft.SameAppearance(original) ? "이전 생과 같은 모습입니다." : "이전 생과 달라진 모습입니다."
                : "원하는 외형을 선택해 주십시오.");
            if (UsesWorldActor)
                world.ApplyAppearanceDraft(draft);
            else
                appearanceActor.ApplyProfileLook(draft);
        }

        internal bool PointerOverEditor(Vector2 position)
        {
            var input = EventSystem.current;
            if (input == null)
                return false;
            pointerHits.Clear();
            input.RaycastAll(new PointerEventData(input) { position = position }, pointerHits);
            return pointerHits.Count > 0;
        }

        private void ConfirmProfile()
        {
            if (finishing || !IsReady || appearanceActor != null)
                return;
            if (request == null)
            {
                profileStatus.text = "캐릭터는 시작 화면에서 생성할 수 있습니다.";
                return;
            }
            draftName = PortableCharacter.CleanName(characterName.text, "일꾼");
            var actor = profileStage.GetComponent<CharacterActor>();
            var camera = standaloneCamera.GetComponent<VillageCameraRig>();
            var settings = VillageStartup.Load()?.PlayerSettings;
            if (settings == null || settings.Player == null || settings.Player.BasePrefab == null || settings.Player.Idle == null)
            {
                profileStatus.text = "기본 캐릭터를 불러올 수 없습니다.";
                Debug.LogError("The title character editor needs a player appearance with a model and idle clip in VillageStartup.", this);
                return;
            }
            profileStage.SetActive(true);
            actor?.ApplyProfileLook(draft);
            actor?.BindPlayerSettings(settings);
            if (!ShowAppearance(actor, camera, settings))
            {
                profileStage.SetActive(false);
                profileStatus.text = "캐릭터 외형 편집 화면을 열 수 없습니다.";
                return;
            }
            standaloneCamera.SetActive(true);
            camera.InitializeAppearance(this);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        private void ConfirmAppearance()
        {
            if (!AllowsEditorInput)
                return;
            if (!UsesWorldActor)
            {
                Finish(new CharacterCreationResult(draftName, draft));
                return;
            }
            world.Worker.Cancel();
            foreach (var page in pages) page.page.SetActive(false);
            tabBar.SetActive(false);
            arrivalQuestion.text = Locale.Text(request.Mode == CharacterCreationMode.Rebirth ? "이 모습으로 환생하시겠습니까?" : "이 모습으로 첫 생을 시작하시겠습니까?");
            actionButtons.SetActive(false);
            arrivalConfirmation.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        private void ConfirmLife()
        {
            if (IsReady && !finishing && arrivalConfirmation.activeSelf)
                Finish(new CharacterCreationResult(request.Name, draft));
        }

        private void DismissArrivalConfirmation()
        {
            if (finishing)
                return;
            arrivalConfirmation.SetActive(false);
            actionButtons.SetActive(true);
            ShowCategory();
            EventSystem.current?.SetSelectedGameObject(null);
        }

        private void Cancel()
        {
            if (finishing)
                return;
            if (appearanceActor != null && arrivalConfirmation.activeSelf)
                DismissArrivalConfirmation();
            else
                Finish(null);
        }

        private void Finish(CharacterCreationResult? result)
        {
            if (finishing)
                return;
            finishing = true;
            IsReady = false;
            world?.Worker.Cancel();
            StartCoroutine(CloseWithFade(result));
        }

        private IEnumerator Reveal()
        {
            IsReady = false;
            yield return FadeInterface(0f, 1f, .20f);
            IsReady = true;
        }

        private IEnumerator CloseWithFade(CharacterCreationResult? result)
        {
            yield return FadeInterface(1f, 0f, .16f);
            FinishScene(result);
        }

        private IEnumerator FadeInterface(float from, float to, float duration)
        {
            transition.blocksRaycasts = false;
            transition.alpha = from;
            float started = Time.unscaledTime;
            for (float progress = 0f; progress < 1f; progress = (Time.unscaledTime - started) / duration)
            {
                transition.alpha = Mathf.SmoothStep(from, to, progress);
                yield return null;
            }
            transition.alpha = to;
            transition.blocksRaycasts = to > 0f;
        }

        private void FinishScene(CharacterCreationResult? result)
        {
            if (request == null)
                SceneManager.LoadScene(VillageSession.MenuScene);
            else
                CharacterCreationFlow.Finish(this, result);
        }

        internal void ResumeAfterFailedClose()
        {
            finishing = false;
            if (bindingsReady)
                StartCoroutine(Reveal());
        }

        private void OnDestroy()
        {
            if (previewingClothes && world != null && appearanceActor != null)
                appearanceActor.PreviewEquipment(null, world.Settings);
            CharacterCreationFlow.ViewDestroyed(this);
        }
    }
}
