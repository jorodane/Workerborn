using System;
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

        private CharacterCreationFlow.Request request;
        private CharacterLook original, draft;
        private bool finishing;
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
            preview.UseAppearance(request?.Appearance);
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
                CharacterCreationMode.EditProfile => "외형 확정",
                CharacterCreationMode.FirstLife => "첫 생 시작하기",
                _ => "환생하기"
            };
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
            cancel.onClick.AddListener(() => Finish(null));
            RefreshLook();
            IsReady = true;
        }

        private void Update()
        {
            if (finishing)
                return;
            if (request != null && request.Owner == null)
            {
                Finish(null);
                return;
            }
            if (!characterName.isFocused && EventSystem.current?.currentInputModule is InputSystemUIInputModule input &&
                input.cancel?.action?.WasPressedThisFrame() == true)
                Finish(null);
        }

        private static int Offset(int index, int count, int step) => (index - 1 + step + count) % count + 1;

        private void Cycle(LookPart part, int step)
        {
            if (finishing || !preview.SupportsCustomization)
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
            if (request == null)
            {
                status.text = "외형 미리보기를 완료했어요. 실제 생성은 시작 화면이나 인도자에게서 진행하세요.";
                return;
            }
            string name = characterName.interactable ? PortableCharacter.CleanName(characterName.text, "일꾼") : request.Name;
            Finish(new CharacterCreationResult(name, draft));
        }

        private void Finish(CharacterCreationResult? result)
        {
            if (finishing)
                return;
            finishing = true;
            confirm.interactable = cancel.interactable = false;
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
        }

        private void OnDestroy() => CharacterCreationFlow.ViewDestroyed(this);
    }
}
