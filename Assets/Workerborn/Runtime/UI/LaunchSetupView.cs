using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Workerborn
{
    internal enum LaunchMode { Solo, Host, Join }

    public sealed class LaunchSetupView : MonoBehaviour
    {
        [SerializeField] private GameObject worldPanel;
        [SerializeField] private GameObject characterPanel;
        [SerializeField] private GameObject hostOptions;
        [SerializeField] private GameObject destinationPanel;
        [SerializeField] private TMP_Text destination;
        [SerializeField] private TitleListView worldList;
        [SerializeField] private TitleListView characterList;
        [SerializeField] private TMP_Text worldChoice;
        [SerializeField] private TMP_Text characterChoice;
        [SerializeField] private TMP_Text status;
        [SerializeField] private GameObject creationPanel;
        [SerializeField] private TMP_InputField worldName;
        [SerializeField] private GameObject worldCapacityRow;
        [SerializeField] private TMP_InputField worldCapacity;
        [SerializeField] private Button friendsOnly;
        [SerializeField] private Sprite activeChoice;
        [SerializeField] private Button publicRoom;
        [SerializeField] private Button deleteWorld;
        [SerializeField] private Button deleteCharacter;
        [SerializeField] private GameObject removalPanel;
        [SerializeField] private TMP_Text removalQuestion;
        [SerializeField] private TMP_Text removalDetail;
        [SerializeField] private Button confirmRemoval;
        [SerializeField] private Button cancelRemoval;
        [SerializeField] private CanvasGroup choices;
        [SerializeField] private Button newWorld;
        [SerializeField] private Button saveWorld;
        [SerializeField] private Button cancelWorld;
        [SerializeField] private Button newCharacter;
        [SerializeField] private Button editCharacter;
        [SerializeField] private Button launch;
        [SerializeField] private TMP_Text launchLabel;
        [SerializeField] private CanvasGroup controls;

        private LaunchDirectory directory;
        private LocalWorld world;
        private LocalWorld previewedWorld;
        private PortableCharacter character;
        private Action<LocalWorld, PortableCharacter> start;
        private LaunchMode mode;
        private bool selectingWorld, busy, removingWorld;
        private string destinationKey;
        private TitleForest forest;
        internal bool PublicRoom { get; private set; }

        private void Awake()
        {
            forest = FindFirstObjectByType<TitleForest>();
            newWorld.onClick.AddListener(() =>
            {
                status.text = "";
                choices.interactable = false;
                creationPanel.SetActive(true);
                worldName.SetTextWithoutNotify("");
                worldName.Select();
                worldName.ActivateInputField();
            });
            cancelWorld.onClick.AddListener(CloseCreation);
            saveWorld.onClick.AddListener(CreateWorld);
            worldName.onSubmit.AddListener(_ => CreateWorld());
            friendsOnly.onClick.AddListener(() => SetPublic(false));
            publicRoom.onClick.AddListener(() => SetPublic(true));
            deleteWorld.onClick.AddListener(() => AskRemoval(true));
            deleteCharacter.onClick.AddListener(() => AskRemoval(false));
            cancelRemoval.onClick.AddListener(CloseCreation);
            confirmRemoval.onClick.AddListener(RemoveSelection);
            newCharacter.onClick.AddListener(() => OpenCharacterEditor(PortableCharacter.New(), CharacterCreationMode.NewProfile));
            editCharacter.onClick.AddListener(() => OpenCharacterEditor(character, CharacterCreationMode.EditProfile));
            launch.onClick.AddListener(Continue);
        }

        internal void Open(LaunchDirectory catalog, LaunchMode selection, Action<LocalWorld, PortableCharacter> begin,
            string destinationName = null, string worldKey = null)
        {
            directory = catalog;
            mode = selection;
            start = begin;
            world = mode == LaunchMode.Join ? null : directory.SoloWorld;
            previewedWorld = null;
            character = directory.PreferredCharacter(worldKey);
            destinationKey = worldKey;
            destination.text = destinationName ?? "";
            SetPublic(false);
            CloseCreation();
            busy = false;
            controls.interactable = true;
            Show(mode == LaunchMode.Host);
        }

        private void SetPublic(bool value)
        {
            PublicRoom = value;
            UiActionView.ShowChoice(friendsOnly, friendsOnly.GetComponentInChildren<TMP_Text>(true), activeChoice, !value);
            UiActionView.ShowChoice(publicRoom, publicRoom.GetComponentInChildren<TMP_Text>(true), activeChoice, value);
        }

        private void Show(bool chooseWorld)
        {
            selectingWorld = chooseWorld;
            status.text = "";
            worldPanel.SetActive(chooseWorld || mode == LaunchMode.Solo);
            characterPanel.SetActive(!chooseWorld);
            hostOptions.SetActive(chooseWorld);
            destinationPanel.SetActive(!chooseWorld && mode != LaunchMode.Solo);
            if (worldPanel.activeSelf)
                RefreshWorlds();
            if (characterPanel.activeSelf)
                RefreshCharacters();
            launchLabel.text = Locale.Text(chooseWorld ? "다음" : mode == LaunchMode.Solo ? "이대로 시작" : "시작하기");
            if (chooseWorld)
                forest?.ShowGuest(null);
            RefreshActions();
        }

        internal bool Back()
        {
            if (creationPanel.activeSelf || removalPanel.activeSelf)
            {
                CloseCreation();
                return true;
            }
            if (mode != LaunchMode.Host || selectingWorld)
                return false;
            Show(true);
            return true;
        }

        private void CloseCreation()
        {
            choices.interactable = true;
            removalPanel.SetActive(false);
            creationPanel.SetActive(false);
            status.text = "";
            if (directory != null) RefreshActions();
        }

        private void AskRemoval(bool removeWorld)
        {
            if (busy || !choices.interactable || (removeWorld ? world == null : character == null))
                return;
            removingWorld = removeWorld;
            string name = removeWorld ? world.name : character.name;
            removalQuestion.text = string.Format(Locale.Text(removeWorld ? "‘{0}’ 월드를 삭제하시겠습니까?" : "‘{0}’ 캐릭터를 삭제하시겠습니까?"), name);
            removalDetail.text = Locale.Text(removeWorld
                ? "이 월드의 진행 기록과 백업이 모두 삭제됩니다.\n캐릭터 목록은 유지됩니다."
                : "내 월드에서 이 캐릭터로 진행한 모든 기록이 삭제됩니다.\n다른 서버의 기록은 유지됩니다.");
            status.text = "";
            choices.interactable = false;
            removalPanel.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(cancelRemoval.gameObject);
        }

        private void RemoveSelection()
        {
            if (busy || !removalPanel.activeSelf || CharacterCreationFlow.BlocksGameplay)
                return;
            string error;
            bool success = removingWorld ? directory.DeleteWorld(world, out error) : directory.DeleteCharacter(character, out error);
            CloseCreation();
            if (!success)
            {
                status.text = Locale.Text("삭제할 수 없습니다. 저장 파일이 사용 중인지 확인해 주십시오.");
                Debug.LogWarning(error);
                return;
            }
            if (removingWorld)
            {
                world = directory.SoloWorld;
                previewedWorld = null;
                RefreshWorlds();
            }
            else
            {
                character = directory.PreferredCharacter(mode == LaunchMode.Host ? world.Key : destinationKey);
                RefreshCharacters();
            }
        }

        internal void SetBusy(bool value)
        {
            if (value == busy)
                return;
            busy = value;
            controls.interactable = !busy;
            RefreshActions();
        }

        private void RefreshActions()
        {
            bool validWorld = mode == LaunchMode.Join || world != null;
            launch.interactable = !busy && validWorld && (selectingWorld || character != null);
            editCharacter.interactable = deleteCharacter.interactable = !busy && character != null;
            deleteWorld.interactable = !busy && world != null;
            if (busy || !choices.interactable || !string.IsNullOrEmpty(status.text)) return;
            if (!validWorld)
                status.text = Locale.Text(directory.worlds.Count == 0 ? "먼저 월드를 만들어 주세요." : "시작할 월드를 선택해 주세요.");
            else if (!selectingWorld && character == null)
                status.text = Locale.Text(directory.characters.Count == 0 ? "이 월드에서 플레이할 캐릭터를 만들어 주세요." : "플레이할 캐릭터를 선택해 주세요.");
        }

        private void RefreshWorlds()
        {
            worldList.Populate(directory.worlds, w => w.name, w => Locale.Text(w.HasSave ? "이어하기" : "새로운 여정"),
                w =>
                {
                    if (world == w)
                        return;
                    if (mode == LaunchMode.Solo && !Store(w, character))
                        return;
                    world = w;
                    RefreshWorldChoice(false);
                }, Locale.Text("아직 생성한 월드가 없습니다."));
            RefreshWorldChoice(true);
        }

        private void RefreshWorldChoice(bool reveal)
        {
            worldList.Highlight(directory.worlds.IndexOf(world), reveal);
            worldChoice.text = world?.name ?? Locale.Text("월드 미선택");
            bool needsLimit = selectingWorld && world != null && !world.HasSave;
            worldCapacityRow.SetActive(needsLimit);
            if (needsLimit)
            {
                int limit = world.initialCharacterLimit;
                worldCapacity.SetTextWithoutNotify((WorldCapacity.IsValid(limit) ? limit : WorldCapacity.DefaultNewWorld).ToString());
            }
            status.text = "";
            RefreshActions();
        }

        private void CreateWorld()
        {
            if (!creationPanel.activeSelf || busy)
                return;
            string name = PortableCharacter.CleanName(worldName.text, "");
            if (name.Length == 0)
            {
                status.text = Locale.Text("월드 이름을 입력해 주십시오.");
                return;
            }
            var draft = LocalWorld.New();
            draft.name = name;
            if (!Store(draft, mode == LaunchMode.Solo ? character : null))
                return;
            world = draft;
            CloseCreation();
            RefreshWorlds();
        }

        private void RefreshCharacters()
        {
            characterList.Populate(directory.characters, c => c.name,
                c => Locale.Text(c.look.body == 0 ? "타입 1" : "타입 2"), c =>
                {
                    // Deselecting is local to this visit. Keep the last
                    // confirmed choice for the next visit to this world.
                    var selected = c == character ? null : c;
                    if (selected != null && mode == LaunchMode.Solo && !Store(world, selected))
                        return;
                    character = selected;
                    RefreshCharacterChoice(false);
                }, Locale.Text("아직 생성한 캐릭터가 없습니다."));
            RefreshCharacterChoice(true);
        }

        private void RefreshCharacterChoice(bool reveal)
        {
            forest?.ShowGuest(character);
            characterList.Highlight(directory.characters.IndexOf(character), reveal);
            characterChoice.text = character?.name ?? Locale.Text("캐릭터 미선택");
            status.text = "";
            RefreshActions();
        }

        private void OpenCharacterEditor(PortableCharacter draft, CharacterCreationMode editor)
        {
            if (draft == null || busy || !choices.interactable)
                return;
            if (!CharacterCreationFlow.Open(this, editor, draft.name, draft.look, 1, result =>
                {
                    if (!result.HasValue)
                        return;
                    var created = new PortableCharacter { id = draft.id, name = result.Value.Name, look = result.Value.Look };
                    if (!Store(mode == LaunchMode.Solo ? world : null, created))
                        return;
                    character = created;
                    RefreshCharacters();
                }))
                status.text = Locale.Text("캐릭터 편집 화면을 열 수 없습니다.");
        }

        private bool Store(LocalWorld selected, PortableCharacter profile)
        {
            if (directory.Store(selected, profile, out var error, selectSolo: mode == LaunchMode.Solo))
                return true;
            status.text = Locale.Text("월드와 캐릭터 목록을 저장할 수 없습니다.");
            Debug.LogWarning(error);
            return false;
        }

        private void Continue()
        {
            if (busy || !launch.interactable || CharacterCreationFlow.BlocksGameplay || !choices.interactable)
                return;
            if (selectingWorld)
            {
                if (worldCapacityRow.activeSelf)
                {
                    if (!int.TryParse(worldCapacity.text, out int limit) || !WorldCapacity.IsValid(limit))
                    {
                        status.text = string.Format(Locale.Text("캐릭터 정원은 1명부터 {0}명까지 설정할 수 있습니다."), WorldCapacity.MaxCharacters);
                        return;
                    }
                    world.initialCharacterLimit = limit;
                }
                destination.text = world.name;
                if (world != previewedWorld)
                {
                    character = directory.PreferredCharacter(world.Key);
                    previewedWorld = world;
                }
                Show(false);
                return;
            }
            status.text = "";
            start(world, character);
        }
    }
}
