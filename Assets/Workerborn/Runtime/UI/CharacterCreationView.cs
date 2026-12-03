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
    public sealed class CharacterCreationView : MonoBehaviour
    {
        private enum LookPart { Body, Hair, Face, Outfit }

        [Serializable]
        private sealed class LookSelector
        {
            public LookPart part;
            public TMP_Text value;
            public Button previous;
            public Button next;
        }

        [SerializeField] private TMP_Text heading;
        [SerializeField] private TMP_Text description;
        [SerializeField] private TMP_Text continuity;
        [SerializeField] private TMP_InputField characterName;
        [SerializeField] private TMP_Text confirmLabel;
        [SerializeField] private TMP_Text cancelLabel;
        [SerializeField] private TMP_Text status;
        [SerializeField] private Button confirm;
        [SerializeField] private Button cancel;
        [SerializeField] private Button reset;
        [SerializeField] private Button rotateLeft;
        [SerializeField] private Button rotateRight;
        [SerializeField] private RawImage portrait;
        [SerializeField] private LaunchCharacterPreview preview;
        [SerializeField] private LookSelector[] selectors;
        [SerializeField] private GameObject standaloneInput;
        [SerializeField] private GameObject standaloneCamera;
        [SerializeField] private GameObject arrivalConfirmation;
        [SerializeField] private TMP_Text arrivalQuestion;
        [SerializeField] private Button confirmArrival;
        [SerializeField] private Button keepEditing;
        [SerializeField] private CanvasGroup sceneFade;

        private CharacterCreationFlow.Request request;
        private CharacterLook original, draft;
        private CharacterCreationResult? arrivalChoice;
        private bool finishing, bindingsReady;
        private bool IsLifeEditor => request?.Mode is CharacterCreationMode.FirstLife or CharacterCreationMode.Rebirth;
        internal CharacterLook DraftLook => draft;
        internal bool IsReady { get; private set; }

        private void Awake() => request = CharacterCreationFlow.Attach(this);

        private void Start()
        {
            // Resolve every authored control before touching any of them.
            // In particular, the inactive confirmation panel is not exempt.
            if (!BindScene(out string missing))
            {
                Debug.LogError("CharacterCreation scene has incomplete bindings: " + missing, this);
                if (request != null)
                    FinishScene(null);
                else
                    ShowBindingError();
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
            original = (request?.Look ?? preview.DefaultLook).Validated();
            draft = original;
            portrait.texture = preview.Texture;
            var mode = request?.Mode ?? CharacterCreationMode.NewProfile;
            characterName.SetTextWithoutNotify(request?.Name ?? "일꾼");
            characterName.interactable = mode is CharacterCreationMode.NewProfile or CharacterCreationMode.EditProfile;

            heading.text = mode switch
            {
                CharacterCreationMode.NewProfile => "새 캐릭터 만들기",
                CharacterCreationMode.EditProfile => "캐릭터 외형 편집",
                CharacterCreationMode.FirstLife => "첫 생의 모습",
                _ => $"{request.Life}번째 생의 모습"
            };
            description.text = mode switch
            {
                CharacterCreationMode.NewProfile => "이름과 기본 외형을 정하세요.",
                CharacterCreationMode.EditProfile => "새 생을 시작할 때 사용할 기본 외형을 정하세요.",
                CharacterCreationMode.FirstLife => "이 모습으로 첫 생을 시작하게 됩니다.",
                _ => "이름과 누적 성장은 유지됩니다. 다음 생의 기본 외형을 정하세요."
            };
            confirmLabel.text = mode switch
            {
                CharacterCreationMode.NewProfile => "생성하기",
                _ => "외형 확정"
            };
            cancelLabel.text = IsLifeEditor ? "취소" : "돌아가기";
            if (request == null)
                status.text = "독립 씬 미리보기 · 게임 저장에는 영향을 주지 않아요.";
            else
                status.text = "";
            foreach (var selector in selectors)
            {
                var row = selector;
                row.previous.onClick.AddListener(() => Cycle(row.part, -1));
                row.next.onClick.AddListener(() => Cycle(row.part, 1));
                row.previous.interactable = row.next.interactable = preview.SupportsCustomization;
            }
            reset.onClick.AddListener(ResetLook);
            rotateLeft.onClick.AddListener(() => preview.Rotate(-45f));
            rotateRight.onClick.AddListener(() => preview.Rotate(45f));
            confirm.onClick.AddListener(Confirm);
            cancel.onClick.AddListener(Cancel);
            arrivalConfirmation.SetActive(false);
            confirmArrival.onClick.AddListener(() =>
            {
                if (arrivalChoice.HasValue)
                    Finish(arrivalChoice);
            });
            keepEditing.onClick.AddListener(DismissArrivalConfirmation);
            RefreshLook();
            StartCoroutine(RevealEditor());
        }

        private bool BindScene(out string missingBindings)
        {
            var missing = new List<string>();

            // Inspector references remain authoritative when valid. If Unity
            // lost a reference on import, recover the existing authored object,
            // not a newly constructed UI or an object in the caller's scene.
            T Require<T>(T assigned, string objectName, Transform parent = null) where T : Component
            {
                var scope = parent != null ? parent : transform;
                if (assigned != null && assigned.transform.IsChildOf(scope))
                    return assigned;
                var matches = scope.GetComponentsInChildren<T>(true)
                    .Where(component => component != null && component.name == objectName).Take(2).ToArray();
                if (matches.Length == 1)
                    return matches[0];
                missing.Add($"{objectName} ({typeof(T).Name})");
                return null;
            }

            Button RequireButton(Button assigned, string objectName, Transform parent = null)
            {
                var button = Require(assigned, objectName, parent);
                if (button == null)
                    return null;
                // A deserialized Button can exist even when its UnityEvent
                // or target graphic is missing. Bind listeners only after
                // restoring these standard component references.
                if (button.onClick == null)
                    button.onClick = new Button.ButtonClickedEvent();
                if (button.targetGraphic == null)
                    button.targetGraphic = button.GetComponent<Graphic>();
                if (button.targetGraphic == null)
                    missing.Add(objectName + ".targetGraphic");
                return button;
            }

            GameObject RequireSceneRoot<T>(GameObject assigned, string objectName) where T : Component
            {
                if (assigned != null && assigned.scene == gameObject.scene && assigned.GetComponent<T>() != null)
                    return assigned;
                var matches = gameObject.scene.GetRootGameObjects()
                    .Where(root => root.name == objectName && root.GetComponent<T>() != null).Take(2).ToArray();
                if (matches.Length == 1)
                    return matches[0];
                missing.Add($"{objectName} ({typeof(T).Name})");
                return null;
            }

            heading = Require(heading, "Heading");
            description = Require(description, "Description");
            continuity = Require(continuity, "Appearance continuity");
            status = Require(status, "Status");
            portrait = Require(portrait, "Appearance portrait");
            characterName = Require(characterName, "Character name");
            if (characterName != null)
            {
                if (characterName.textViewport == null)
                    characterName.textViewport = characterName.GetComponent<RectTransform>();
                if (characterName.targetGraphic == null)
                    characterName.targetGraphic = characterName.GetComponent<Graphic>();
                if (characterName.textViewport == null || characterName.targetGraphic == null)
                    missing.Add("Character name viewport / graphic");
                var nameText = Require(characterName.textComponent, "Name text", characterName.transform);
                if (nameText != null && characterName.textComponent != nameText)
                    characterName.textComponent = nameText;
            }
            confirm = RequireButton(confirm, "Confirm");
            cancel = RequireButton(cancel, "Cancel");
            if (confirm != null)
                confirmLabel = Require(confirmLabel, "Label", confirm.transform);
            if (cancel != null)
                cancelLabel = Require(cancelLabel, "Label", cancel.transform);
            reset = RequireButton(reset, "Reset look");
            rotateLeft = RequireButton(rotateLeft, "Rotate left");
            rotateRight = RequireButton(rotateRight, "Rotate right");

            var authoredSelectors = selectors ?? Array.Empty<LookSelector>();
            selectors = Enum.GetValues(typeof(LookPart)).Cast<LookPart>().Select(part =>
            {
                var row = authoredSelectors.FirstOrDefault(entry => entry != null && entry.part == part)
                    ?? new LookSelector { part = part };
                row.value = Require(row.value, part + " value");
                row.previous = RequireButton(row.previous, "Previous " + part);
                row.next = RequireButton(row.next, "Next " + part);
                return row;
            }).ToArray();

            var modal = Require(arrivalConfirmation != null ? arrivalConfirmation.transform : null, "Arrival confirmation");
            arrivalConfirmation = modal != null ? modal.gameObject : null;
            if (modal != null)
            {
                arrivalQuestion = Require(arrivalQuestion, "Arrival question", modal);
                confirmArrival = RequireButton(confirmArrival, "Confirm arrival", modal);
                keepEditing = RequireButton(keepEditing, "Keep editing", modal);
            }
            sceneFade = Require(sceneFade, "Editor scene fade");
            standaloneInput = RequireSceneRoot<EventSystem>(standaloneInput, "Standalone EventSystem");
            standaloneCamera = RequireSceneRoot<Camera>(standaloneCamera, "Standalone background camera");
            if (standaloneInput != null && standaloneInput.GetComponent<InputSystemUIInputModule>() == null)
                missing.Add("Standalone EventSystem input module");

            if (!BindLocalPreview())
                missing.Add("Character creation preview rig");
            else
            {
                preview.UseAppearance(request?.Appearance);
                if (preview.Appearance == null || preview.Appearance.BasePrefab == null)
                    missing.Add("Character creation preview appearance");
            }

            missingBindings = string.Join(", ", missing);
            return missing.Count == 0;
        }

        private void ShowBindingError()
        {
            if (EventSystem.current == null && standaloneInput != null)
                standaloneInput.SetActive(true);
            if (request == null && standaloneCamera != null)
                standaloneCamera.SetActive(true);
            if (arrivalConfirmation != null)
                arrivalConfirmation.SetActive(false);
            if (sceneFade != null)
                sceneFade.gameObject.SetActive(false);
            if (status != null)
                status.text = "캐릭터 편집 씬의 구성 요소를 확인해 주세요.";
            if (confirm != null)
                confirm.interactable = false;
            if (cancel != null)
            {
                if (cancel.onClick == null)
                    cancel.onClick = new Button.ButtonClickedEvent();
                cancel.onClick.AddListener(() => FinishScene(null));
            }
        }

        private bool BindLocalPreview()
        {
            // A missing scene reference must never select the preview from
            // the caller's still-loaded MainMenu scene.
            if (preview != null && preview.gameObject.scene == gameObject.scene && preview.HasPreviewRig)
                return true;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                var candidate = root.GetComponentInChildren<LaunchCharacterPreview>(true);
                if (candidate != null && candidate.HasPreviewRig)
                {
                    preview = candidate;
                    return true;
                }
            }
            return false;
        }

        private void Update()
        {
            if (finishing || !IsReady)
                return;
            if (request != null && request.Owner == null)
            {
                Finish(null);
                return;
            }
            if (!characterName.isFocused && EventSystem.current?.currentInputModule is InputSystemUIInputModule input &&
                input.cancel?.action?.WasPressedThisFrame() == true)
                Cancel();
        }

        private static int Offset(int index, int count, int step) => (index - 1 + step + count) % count + 1;

        private void Cycle(LookPart part, int step)
        {
            if (finishing || arrivalConfirmation.activeSelf || !preview.SupportsCustomization)
                return;
            switch (part)
            {
                case LookPart.Body: draft.body = 1 - draft.body; break;
                case LookPart.Hair: draft.hair = Offset(draft.hair, CharacterLook.HairCount, step); break;
                case LookPart.Face: draft.face = Offset(draft.face, CharacterLook.FaceCount, step); break;
                case LookPart.Outfit: draft.outfit = Offset(draft.outfit, CharacterLook.OutfitCount, step); break;
            }
            RefreshLook();
        }

        private void ResetLook()
        {
            if (finishing || arrivalConfirmation.activeSelf)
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
                    LookPart.Face => $"{draft.face:00} / {CharacterLook.FaceCount:00}",
                    _ => $"{draft.outfit:00} / {CharacterLook.OutfitCount:00}"
                };
            continuity.text = request?.Mode == CharacterCreationMode.Rebirth
                ? draft.SameAppearance(original) ? "이전 생과 같은 모습이에요." : "이전 생과 달라진 모습이에요."
                : "원하는 만큼 바꿔 본 뒤 확정하세요.";
            preview.Show(draft);
        }

        private void Confirm()
        {
            if (finishing || arrivalConfirmation.activeSelf)
                return;
            if (request == null)
            {
                status.text = "외형 미리보기를 완료했어요. 실제 생성은 시작 화면이나 인도자에게서 진행하세요.";
                return;
            }
            string name = characterName.interactable ? PortableCharacter.CleanName(characterName.text, "일꾼") : request.Name;
            if (IsLifeEditor)
                AskArrival(draft, originalLook: false);
            else
                Finish(new CharacterCreationResult(name, draft));
        }

        private void Cancel()
        {
            if (finishing)
                return;
            if (arrivalConfirmation.activeSelf)
                DismissArrivalConfirmation();
            else if (IsLifeEditor)
                AskArrival(original, originalLook: true);
            else
                Finish(null);
        }

        private void AskArrival(CharacterLook look, bool originalLook)
        {
            arrivalChoice = new CharacterCreationResult(request.Name, look);
            string action = request.Mode == CharacterCreationMode.Rebirth ? "환생할까요?" : "첫 생을 시작할까요?";
            arrivalQuestion.text = (originalLook ? "원래 모습으로 " : "이 모습으로 ") + action;
            arrivalConfirmation.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        private void DismissArrivalConfirmation()
        {
            if (finishing)
                return;
            arrivalChoice = null;
            arrivalConfirmation.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(null);
        }

        private void Finish(CharacterCreationResult? result)
        {
            if (finishing)
                return;
            finishing = true;
            confirm.interactable = cancel.interactable = false;
            StartCoroutine(CloseWithFade(result));
        }

        private IEnumerator RevealEditor()
        {
            IsReady = false;
            yield return FadeEditor(1f, 0f, .30f);
            sceneFade.gameObject.SetActive(false);
            IsReady = true;
        }

        private IEnumerator CloseWithFade(CharacterCreationResult? result)
        {
            yield return FadeEditor(0f, 1f, .22f);
            FinishScene(result);
        }

        private IEnumerator FadeEditor(float from, float to, float duration)
        {
            sceneFade.alpha = from;
            sceneFade.gameObject.SetActive(true);
            float started = Time.unscaledTime;
            for (float progress = 0f; progress < 1f; progress = (Time.unscaledTime - started) / duration)
            {
                sceneFade.alpha = Mathf.SmoothStep(from, to, progress);
                yield return null;
            }
            sceneFade.alpha = to;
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
            if (!bindingsReady)
            {
                ShowBindingError();
                return;
            }
            confirm.interactable = cancel.interactable = true;
            status.text = "편집 화면을 닫지 못했어요. 다시 시도해 주세요.";
            StartCoroutine(RevealEditor());
        }

        private void OnDestroy() => CharacterCreationFlow.ViewDestroyed(this);
    }
}
