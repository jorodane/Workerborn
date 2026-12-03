using System;
using System.Collections;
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
        private bool finishing;
        private bool IsLifeEditor => request?.Mode is CharacterCreationMode.FirstLife or CharacterCreationMode.Rebirth;
        internal CharacterLook DraftLook => draft;
        internal bool IsReady { get; private set; }

        private void Awake() => request = CharacterCreationFlow.Attach(this);

        private void Start()
        {
            if (request != null && request.Owner == null)
            {
                Finish(null);
                return;
            }
            if (EventSystem.current == null)
                standaloneInput.SetActive(true);
            if (request == null)
                standaloneCamera.SetActive(true);
            if (!BindLocalPreview())
            {
                Debug.LogError("CharacterCreation scene needs its own configured character preview rig.", this);
                if (request != null)
                    FinishScene(null);
                else
                {
                    status.text = "캐릭터 미리보기 참조를 확인해 주세요.";
                    sceneFade.gameObject.SetActive(false);
                    cancel.onClick.AddListener(() => FinishScene(null));
                }
                return;
            }
            preview.UseAppearance(request?.Appearance);
            if (preview.Appearance == null || preview.Appearance.BasePrefab == null)
            {
                Debug.LogError("CharacterCreation preview needs a character appearance.", this);
                FinishScene(null);
                return;
            }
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
            confirm.interactable = cancel.interactable = true;
            status.text = "편집 화면을 닫지 못했어요. 다시 시도해 주세요.";
            StartCoroutine(RevealEditor());
        }

        private void OnDestroy() => CharacterCreationFlow.ViewDestroyed(this);
    }
}
