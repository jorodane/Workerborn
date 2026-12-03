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
        private enum LookPart { Body, Hair, Face }

        [Serializable]
        private sealed class LookSelector
        {
            public LookPart part;
            public RectTransform bubble;
            public TMP_Text value;
            public Button previous;
            public Button next;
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
        private bool finishing, bindingsReady;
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
            selectors = Enum.GetValues(typeof(LookPart)).Cast<LookPart>().Select(part =>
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
            float height = actor.Appearance.Height;
            Vector2 Project(Vector3 position)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(cloudPanel,
                    camera.WorldToScreenPoint(position), null, out var point);
                return point;
            }

            Vector2 center = Project(feet + Vector3.up * height * .55f);
            Vector2 head = Project(feet + Vector3.up * height * .88f);
            Vector2 waist = Project(feet + Vector3.up * height * .35f);
            float halfWidth = Mathf.Max(38f, Mathf.Abs(Project(feet + Vector3.up * height * .55f + camera.transform.right * .4f).x - center.x));
            Rect viewport = cloudPanel.rect;
            // Reserve two vertical slots on the left, even at an extreme
            // zoom or when the projected head is close to a screen edge.
            float hairHeight = selectors.First(row => row.part == LookPart.Hair).bubble.rect.height;
            float bodyHeight = selectors.First(row => row.part == LookPart.Body).bubble.rect.height;
            float gap = (hairHeight + bodyHeight) * .5f + 12f;
            float hairY = Mathf.Clamp(head.y, viewport.yMin + bodyHeight * .5f + 108f + gap,
                viewport.yMax - hairHeight * .5f - 76f);
            foreach (var row in selectors)
            {
                var size = row.bubble.rect.size;
                float side = row.part == LookPart.Face ? 1f : -1f;
                float y = row.part == LookPart.Body ? Mathf.Min(waist.y, hairY - gap)
                    : row.part == LookPart.Hair ? hairY : head.y;
                // Follow the projected character, including when the user
                // walks or orbits; reserve space for the lower action dock.
                float x = center.x + side * (halfWidth + size.x * .5f + 16f);
                row.bubble.anchoredPosition = new Vector2(
                    Mathf.Clamp(x, viewport.xMin + size.x * .5f + 12f, viewport.xMax - size.x * .5f - 12f),
                    Mathf.Clamp(y, viewport.yMin + size.y * .5f + 108f, viewport.yMax - size.y * .5f - 76f));
            }
        }

        private static int Offset(int index, int count, int step) => (index - 1 + step + count) % count + 1;
        private void Cycle(LookPart part, int step)
        {
            if (!AllowsWorldNavigation || !world.PlayerActor.Appearance.UsesP09)
                return;
            switch (part)
            {
                case LookPart.Body: draft.body = 1 - draft.body; break;
                case LookPart.Hair: draft.hair = Offset(draft.hair, CharacterLook.HairCount, step); break;
                case LookPart.Face: draft.face = Offset(draft.face, CharacterLook.FaceCount, step); break;
            }
            RefreshLook();
        }

        private void ResetLook()
        {
            if (!AllowsWorldNavigation)
                return;
            draft = original;
            RefreshLook();
        }

        private void RefreshLook()
        {
            foreach (var selector in selectors)
                selector.value.text = selector.part switch
                {
                    LookPart.Body => $"{draft.body + 1} / 2",
                    LookPart.Hair => $"{draft.hair:00} / {CharacterLook.HairCount:00}",
                    _ => $"{draft.face:00} / {CharacterLook.FaceCount:00}"
                };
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

        private void OnDestroy() => CharacterCreationFlow.ViewDestroyed(this);
    }
}
