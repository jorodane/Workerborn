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
    // An additive UI-only scene. The cloud mode edits the actual world
    // character; the launch menu only establishes the portable identity.
    public sealed class CharacterCreationView : MonoBehaviour
    {
        private enum Category { Basic, Face, Body }

        [Serializable]
        private sealed class LookSelector
        {
            public AppearanceControl part;
            public RectTransform bubble;
            public TMP_Text value;
            public Button previous;
            public Button next;
        }

        [Serializable]
        private sealed class MorphSelector
        {
            public AppearanceControl part;
            public RectTransform bubble;
            public TMP_Text value;
            public Slider slider;
        }

        [Serializable]
        private sealed class AppearancePage
        {
            public Category category;
            public GameObject page;
            public Button button;
            public RectTransform left, right;
        }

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
        [SerializeField] private LookSelector[] selectors;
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

        private CharacterCreationFlow.Request request;
        private VillagePrototype world;
        private CharacterLook original, draft;
        private Category category;
        private int fullnessPreview;
        private bool finishing, bindingsReady, refreshingControls;
        private bool IsLifeEditor => request?.Mode is CharacterCreationMode.FirstLife or CharacterCreationMode.Rebirth;
        internal CharacterLook DraftLook => draft;
        internal bool IsReady { get; private set; }
        internal bool AllowsWorldNavigation => IsLifeEditor && world != null && IsReady && !finishing &&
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
                    profileStatus.text = "캐릭터 편집 씬 구성을 확인해 주세요.";
                return;
            }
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
            profilePanel.SetActive(!IsLifeEditor);
            cloudPanel.gameObject.SetActive(IsLifeEditor);
            arrivalConfirmation.SetActive(false);
            actionButtons.SetActive(true);
            if (IsLifeEditor)
            {
                world = request.Owner as VillagePrototype;
                if (world == null || !world.IsAppearanceEditing || !world.InRebirthZone)
                {
                    Debug.LogError("Life appearance editing requires the actual cloud character.", this);
                    FinishScene(null);
                    return;
                }
                heading.text = request.Life == 1 ? "첫 생의 모습" : $"{request.Life}번째 생의 모습";
                foreach (var selector in selectors)
                {
                    var row = selector;
                    row.previous.onClick.AddListener(() => Cycle(row.part, -1));
                    row.next.onClick.AddListener(() => Cycle(row.part, 1));
                    row.previous.interactable = row.next.interactable = world.PlayerActor.Appearance.UsesP09;
                }
                foreach (var selector in morphSelectors)
                {
                    var row = selector;
                    row.slider.onValueChanged.AddListener(value => ChangeMorph(row.part, Mathf.RoundToInt(value)));
                }
                foreach (var tab in pages)
                {
                    var page = tab;
                    page.button.onClick.AddListener(() => SelectCategory(page.category));
                }
                ShowCategory();
                confirm.onClick.AddListener(AskArrival);
                cancel.onClick.AddListener(Cancel);
                reset.onClick.AddListener(ResetLook);
                confirmArrival.onClick.AddListener(ConfirmLife);
                keepEditing.onClick.AddListener(DismissArrivalConfirmation);
                RefreshLook();
                PositionBubbles();
            }
            else
            {
                bool editing = request?.Mode == CharacterCreationMode.EditProfile;
                profileHeading.text = editing ? "캐릭터 이름 변경" : "새 캐릭터 만들기";
                profileConfirmLabel.text = editing ? "이름 확정" : "생성하기";
                characterName.SetTextWithoutNotify(request?.Name ?? "일꾼");
                profileStatus.text = request == null ? "독립 씬 미리보기" : "";
                profileConfirm.onClick.AddListener(ConfirmProfile);
                profileCancel.onClick.AddListener(Cancel);
            }
            StartCoroutine(Reveal());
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
            var authored = selectors ?? Array.Empty<LookSelector>();
            selectors = Enum.GetValues(typeof(AppearanceControl)).Cast<AppearanceControl>()
                .Where(part => part < AppearanceControl.EyeSize).Select(part =>
            {
                var row = authored.FirstOrDefault(entry => entry != null && entry.part == part) ??
                    new LookSelector { part = part };
                row.bubble = Require(row.bubble, part + " bubble");
                if (row.bubble != null)
                {
                    row.value = Require(row.value, part + " value", row.bubble);
                    row.previous = RequireButton(row.previous, "Previous " + part, row.bubble);
                    row.next = RequireButton(row.next, "Next " + part, row.bubble);
                }
                return row;
            }).ToArray();
            var authoredMorphs = morphSelectors ?? Array.Empty<MorphSelector>();
            morphSelectors = Enum.GetValues(typeof(AppearanceControl)).Cast<AppearanceControl>()
                .Where(part => part >= AppearanceControl.EyeSize).Select(part =>
            {
                var row = authoredMorphs.FirstOrDefault(entry => entry != null && entry.part == part) ??
                    new MorphSelector { part = part };
                row.bubble = Require(row.bubble, part + " bubble");
                if (row.bubble != null)
                {
                    row.value = Require(row.value, part + " value", row.bubble);
                    row.slider = Require(row.slider, part + " slider", row.bubble);
                    if (row.slider != null)
                    {
                        if (row.slider.onValueChanged == null)
                            row.slider.onValueChanged = new Slider.SliderEvent();
                        var handle = Require(row.slider.handleRect, "Handle", row.slider.transform);
                        var fill = Require(row.slider.fillRect, "Fill", row.slider.transform);
                        if (handle != null && fill != null)
                        {
                            row.slider.handleRect = handle;
                            row.slider.fillRect = fill;
                            if (row.slider.targetGraphic == null)
                                row.slider.targetGraphic = handle.GetComponent<Graphic>();
                        }
                        if (row.slider.targetGraphic == null)
                            missing.Add(part + " slider target graphic");
                        var range = CharacterLook.RangeOf(part);
                        row.slider.minValue = range.Minimum;
                        row.slider.maxValue = range.Maximum;
                        row.slider.wholeNumbers = true;
                    }
                }
                return row;
            }).ToArray();
            tabBar = RequireObject(tabBar, "Appearance tabs");
            var authoredPages = pages ?? Array.Empty<AppearancePage>();
            pages = Enum.GetValues(typeof(Category)).Cast<Category>().Select(tab =>
            {
                var page = authoredPages.FirstOrDefault(entry => entry != null && entry.category == tab) ??
                    new AppearancePage { category = tab };
                page.page = RequireObject(page.page, tab + " page");
                page.button = RequireButton(page.button, tab + " tab");
                if (page.page != null)
                {
                    page.left = Require(page.left, tab + " left", page.page.transform);
                    page.right = Require(page.right, tab + " right", page.page.transform);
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
            if (standaloneInput != null && standaloneInput.GetComponent<InputSystemUIInputModule>() == null)
                missing.Add("Standalone EventSystem input module");
            missingBindings = string.Join(", ", missing);
            return missing.Count == 0;
        }

        private void Update()
        {
            if (finishing || !IsReady)
                return;
            if (request != null && request.Owner == null || IsLifeEditor &&
                (world == null || !world.IsAppearanceEditing || !world.InRebirthZone))
            {
                Finish(null);
                return;
            }
            if ((IsLifeEditor || !characterName.isFocused) && EventSystem.current?.currentInputModule is InputSystemUIInputModule input &&
                input.cancel?.action?.WasPressedThisFrame() == true)
                Cancel();
        }

        private void LateUpdate()
        {
            if (world != null && !finishing)
                PositionBubbles();
        }

        private void PositionBubbles()
        {
            var camera = world.WorldCamera;
            var actor = world.PlayerActor;
            Vector3 feet = actor.transform.position;
            float height = actor.VisualHeight;
            Vector3 target = category == Category.Face ? world.CameraRig.AppearanceHeadFocus :
                feet + Vector3.up * height * .55f;
            Vector2 Project(Vector3 position)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(cloudPanel,
                    camera.WorldToScreenPoint(position), null, out var point);
                return point;
            }

            var page = pages.First(entry => entry.category == category);
            Vector2 center = Project(target);
            float radius = category == Category.Face ? height * .100f : height * .235f;
            float halfWidth = Mathf.Max(38f, Mathf.Abs(Project(target + camera.transform.right * radius).x - center.x));
            Rect viewport = cloudPanel.rect;
            void Place(RectTransform stack, float side)
            {
                Vector2 size = stack.rect.size;
                float lower = viewport.yMin + size.y * .5f + 110f;
                float upper = viewport.yMax - size.y * .5f - 136f;
                float y = lower <= upper ? Mathf.Clamp(center.y, lower, upper) : (lower + upper) * .5f;
                float x = center.x + side * (halfWidth + size.x * .5f + 16f);
                stack.anchoredPosition = new Vector2(
                    Mathf.Clamp(x, viewport.xMin + size.x * .5f + 12f, viewport.xMax - size.x * .5f - 12f), y);
            }
            Place(page.left, -1f);
            Place(page.right, 1f);
        }

        private void SelectCategory(Category next)
        {
            if (!AllowsWorldNavigation || category == next)
                return;
            if (category == Category.Body)
                ClearFullnessPreview();
            category = next;
            ShowCategory();
            world.CameraRig.FocusAppearance(category == Category.Face);
            PositionBubbles();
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

        private void ClearFullnessPreview()
        {
            fullnessPreview = 0;
            world?.PreviewAppearanceFullness(null);
            foreach (var selector in morphSelectors)
                if (selector.part == AppearanceControl.FullnessPreview)
                {
                    SetSliderValue(selector.slider, 0);
                    selector.value.text = "0%";
                }
        }

        private void Cycle(AppearanceControl part, int step)
        {
            if (!AllowsWorldNavigation || !world.PlayerActor.Appearance.UsesP09 || !CharacterLook.Available(part, draft))
                return;
            var range = CharacterLook.RangeOf(part);
            int count = range.Maximum - range.Minimum + 1;
            int next = range.Minimum + (draft.ValueOf(part) - range.Minimum + step + count) % count;
            draft = draft.With(part, next);
            RefreshLook();
        }

        private void SetSliderValue(Slider slider, int value)
        {
            bool wasRefreshing = refreshingControls;
            refreshingControls = true;
            slider.value = value;
            refreshingControls = wasRefreshing;
        }

        private void ChangeMorph(AppearanceControl part, int value)
        {
            if (refreshingControls || !AllowsWorldNavigation || !world.PlayerActor.Appearance.UsesP09 || !CharacterLook.Available(part, draft))
                return;
            if (part == AppearanceControl.FullnessPreview)
            {
                fullnessPreview = Mathf.Clamp(value, 0, 100);
                world.PreviewAppearanceFullness(fullnessPreview / 100f);
                foreach (var selector in morphSelectors)
                    if (selector.part == part)
                        selector.value.text = CharacterLook.DisplayValue(part, fullnessPreview);
                return;
            }
            draft = draft.With(part, value);
            RefreshLook();
        }

        private void ResetLook()
        {
            if (!AllowsWorldNavigation)
                return;
            ClearFullnessPreview();
            draft = original;
            RefreshLook();
        }

        private void RefreshLook()
        {
            bool supported = world.PlayerActor.Appearance.UsesP09;
            foreach (var selector in selectors)
            {
                bool available = supported && CharacterLook.Available(selector.part, draft);
                selector.previous.interactable = selector.next.interactable = available;
                selector.value.text = available ? CharacterLook.DisplayValue(selector.part, draft.ValueOf(selector.part)) : "해당 없음";
            }
            foreach (var selector in morphSelectors)
            {
                bool available = supported && CharacterLook.Available(selector.part, draft);
                int value = selector.part == AppearanceControl.FullnessPreview ? fullnessPreview : draft.ValueOf(selector.part);
                selector.slider.interactable = available;
                SetSliderValue(selector.slider, value);
                selector.value.text = available ? CharacterLook.DisplayValue(selector.part, value) : "해당 없음";
            }
            continuity.text = request.Life > 1
                ? draft.SameAppearance(original) ? "이전 생과 같은 모습이에요." : "이전 생과 달라진 모습이에요."
                : "실제 모습을 보며 원하는 외형을 선택하세요.";
            world.ApplyAppearanceDraft(draft);
        }

        private void ConfirmProfile()
        {
            if (finishing || !IsReady)
                return;
            if (request == null)
            {
                profileStatus.text = "실제 캐릭터 생성은 시작 화면에서 진행하세요.";
                return;
            }
            Finish(new CharacterCreationResult(PortableCharacter.CleanName(characterName.text, "일꾼"), original));
        }

        private void AskArrival()
        {
            if (!AllowsWorldNavigation)
                return;
            world.Worker.Cancel();
            ClearFullnessPreview();
            foreach (var page in pages) page.page.SetActive(false);
            tabBar.SetActive(false);
            arrivalQuestion.text = request.Mode == CharacterCreationMode.Rebirth ? "이 모습으로 환생할까요?" : "이 모습으로 첫 생을 시작할까요?";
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
            if (IsLifeEditor && arrivalConfirmation.activeSelf)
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
            if (world != null)
                ClearFullnessPreview();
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
            if (world != null)
                world.PreviewAppearanceFullness(null);
            CharacterCreationFlow.ViewDestroyed(this);
        }
    }
}
