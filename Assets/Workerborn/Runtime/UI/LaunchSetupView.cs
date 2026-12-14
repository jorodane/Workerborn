using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
        [SerializeField] private Button visibility;
        [SerializeField] private TMP_Text visibilityValue;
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
        private bool selectingWorld, busy;
        private TitleForest forest;
        internal bool PublicRoom { get; private set; }

        private void Awake()
        {
            forest = FindFirstObjectByType<TitleForest>();
            newWorld.onClick.AddListener(() =>
            {
                status.text = "";
                creationPanel.SetActive(true);
                worldName.SetTextWithoutNotify("");
                worldName.ActivateInputField();
            });
            cancelWorld.onClick.AddListener(CloseCreation);
            saveWorld.onClick.AddListener(CreateWorld);
            worldName.onSubmit.AddListener(_ => CreateWorld());
            visibility.onClick.AddListener(() => SetPublic(!PublicRoom));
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
            visibilityValue.text = value ? "공개" : "친구만";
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
            launchLabel.text = chooseWorld ? "다음" : mode == LaunchMode.Solo ? "이대로 시작" : "시작하기";
            if (mode != LaunchMode.Solo)
                forest?.ShowGuest(chooseWorld ? null : character);
            RefreshActions();
        }

        internal bool Back()
        {
            if (creationPanel.activeSelf)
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
            creationPanel.SetActive(false);
            status.text = "";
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
            editCharacter.interactable = !busy && character != null;
        }

        private void RefreshWorlds()
        {
            worldList.Populate(directory.worlds, w => w.name, w => w.HasSave ? "이어하기" : "새로운 여정",
                w =>
                {
                    if (world == w)
                        return;
                    if (mode == LaunchMode.Solo && !Store(w, character))
                        return;
                    world = w;
                    RefreshWorldChoice(false);
                }, "아직 월드가 없어요.");
            RefreshWorldChoice(true);
        }

        private void RefreshWorldChoice(bool reveal)
        {
            worldList.Highlight(directory.worlds.IndexOf(world), reveal);
            worldChoice.text = world?.name ?? "월드 미선택";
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
                status.text = "월드 이름을 입력해 주세요.";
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
                c => c.look.body == 0 ? "타입 1" : "타입 2", c =>
                {
                    if (c == character || mode == LaunchMode.Solo && !Store(world, c))
                        return;
                    character = c;
                    RefreshCharacterChoice(false);
                    if (mode != LaunchMode.Solo)
                        forest?.ShowGuest(character);
                }, "아직 캐릭터가 없어요.");
            RefreshCharacterChoice(true);
        }

        private void RefreshCharacterChoice(bool reveal)
        {
            characterList.Highlight(directory.characters.IndexOf(character), reveal);
            characterChoice.text = character?.name ?? "캐릭터 미선택";
            status.text = "";
            RefreshActions();
        }

        private void OpenCharacterEditor(PortableCharacter draft, CharacterCreationMode editor)
        {
            if (draft == null || busy)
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
                    if (mode != LaunchMode.Solo)
                        forest?.ShowGuest(character);
                }))
                status.text = "캐릭터 편집 화면을 열지 못했어요.";
        }

        private bool Store(LocalWorld selected, PortableCharacter profile)
        {
            if (directory.Store(selected, profile, out var error, selectSolo: mode == LaunchMode.Solo))
                return true;
            status.text = "월드와 캐릭터 목록을 저장하지 못했어요.";
            Debug.LogWarning(error);
            return false;
        }

        private void Continue()
        {
            if (busy || !launch.interactable || CharacterCreationFlow.BlocksGameplay || creationPanel.activeSelf)
                return;
            if (selectingWorld)
            {
                if (worldCapacityRow.activeSelf)
                {
                    if (!int.TryParse(worldCapacity.text, out int limit) || !WorldCapacity.IsValid(limit))
                    {
                        status.text = $"캐릭터 정원을 1명부터 {WorldCapacity.MaxCharacters}명까지 입력해 주세요.";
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
