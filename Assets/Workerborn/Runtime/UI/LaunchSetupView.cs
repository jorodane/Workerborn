using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Workerborn
{
    public sealed class LaunchSetupView : MonoBehaviour
    {
        [SerializeField] private GameObject worldPanel;
        [SerializeField] private GameObject characterPanel;
        [SerializeField] private TMP_Text worldChoice;
        [SerializeField] private TMP_Text characterChoice;
        [SerializeField] private TMP_Text status;
        [SerializeField] private TMP_InputField worldName;
        [SerializeField] private GameObject worldCapacityRow;
        [SerializeField] private TMP_InputField worldCapacity;
        [SerializeField] private Button previousWorld;
        [SerializeField] private Button nextWorld;
        [SerializeField] private Button newWorld;
        [SerializeField] private Button useWorld;
        [SerializeField] private Button previousCharacter;
        [SerializeField] private Button nextCharacter;
        [SerializeField] private Button newCharacter;
        [SerializeField] private Button editCharacter;
        [SerializeField] private Button launch;
        [SerializeField] private RawImage portrait;

        private LaunchDirectory directory;
        private List<LocalWorld> worlds;
        private LocalWorld world;
        private PortableCharacter character;
        private Action<LocalWorld, PortableCharacter> start;
        private LaunchCharacterPreview preview;
        private int worldIndex, characterIndex;
        private bool selectingWorld;
        private bool hosting;

        private void Awake()
        {
            previousWorld.onClick.AddListener(() => ChooseWorld(-1));
            nextWorld.onClick.AddListener(() => ChooseWorld(1));
            newWorld.onClick.AddListener(NewWorld);
            useWorld.onClick.AddListener(UseWorld);
            previousCharacter.onClick.AddListener(() => ChooseCharacter(-1));
            nextCharacter.onClick.AddListener(() => ChooseCharacter(1));
            newCharacter.onClick.AddListener(CreateCharacter);
            editCharacter.onClick.AddListener(EditCharacter);
            launch.onClick.AddListener(Launch);
        }

        internal void Open(LaunchDirectory catalog, List<LocalWorld> choices, Action<LocalWorld, PortableCharacter> begin, bool hosting)
        {
            directory = catalog;
            worlds = choices;
            start = begin;
            this.hosting = hosting;
            preview = FindFirstObjectByType<LaunchCharacterPreview>();
            if (preview != null)
                portrait.texture = preview.Texture;
            status.text = "";
            world = null;
            character = null;
            if (worlds == null)
            {
                ShowCharacter();
                return;
            }
            if (worlds.Count > 0)
            {
                worldIndex = 0;
                world = worlds[worldIndex];
            }
            else
                NewWorld();
            ShowWorld();
        }

        internal bool Back()
        {
            if (worlds == null || selectingWorld)
                return false;
            ShowWorld();
            return true;
        }

        internal void SetBusy(bool busy)
        {
            busy |= CharacterCreationFlow.IsOpen;
            launch.interactable = editCharacter.interactable = !busy && character != null;
            previousCharacter.interactable = nextCharacter.interactable = !busy && directory != null && directory.characters.Count > 0;
            newCharacter.interactable = !busy;
        }

        private void ShowWorld()
        {
            selectingWorld = true;
            worldPanel.SetActive(true);
            characterPanel.SetActive(false);
            preview?.Hide();
            UpdateWorldChoice();
        }

        private void ChooseWorld(int direction)
        {
            if (worlds.Count == 0)
                return;
            worldIndex = worldIndex < 0 ? (direction > 0 ? 0 : worlds.Count - 1)
                : (worldIndex + direction + worlds.Count) % worlds.Count;
            world = worlds[worldIndex];
            UpdateWorldChoice();
        }

        private void NewWorld()
        {
            worldIndex = -1;
            world = LocalWorld.New();
            UpdateWorldChoice();
        }

        private void UpdateWorldChoice()
        {
            bool draft = worldIndex < 0;
            worldChoice.text = draft ? "새 월드" : world.name;
            worldName.gameObject.SetActive(draft);
            if (draft)
                worldName.SetTextWithoutNotify(world.name);
            bool setCapacity = hosting && !world.FromLegacySolo && !world.HasSave;
            worldCapacityRow.SetActive(setCapacity);
            if (setCapacity)
            {
                int limit = WorldCapacity.IsValid(world.initialCharacterLimit) ? world.initialCharacterLimit : WorldCapacity.DefaultNewWorld;
                worldCapacity.SetTextWithoutNotify(limit.ToString());
            }
            status.text = "";
            previousWorld.interactable = nextWorld.interactable = worlds.Count > 0;
        }

        private void UseWorld()
        {
            if (world == null)
                return;
            if (worldCapacityRow.activeSelf)
            {
                if (!int.TryParse(worldCapacity.text, out int limit) || !WorldCapacity.IsValid(limit))
                {
                    status.text = $"캐릭터 정원을 1명부터 {WorldCapacity.MaxCharacters}명까지 입력해 주세요.";
                    return;
                }
                world.initialCharacterLimit = limit;
            }
            if (worldIndex < 0)
                world.name = PortableCharacter.CleanName(worldName.text, "새 월드");
            status.text = "";
            ShowCharacter();
        }

        private void ShowCharacter()
        {
            selectingWorld = false;
            worldPanel.SetActive(false);
            characterPanel.SetActive(true);
            if (character == null && directory.characters.Count > 0)
                SetCharacter(0);
            else
                UpdateCharacterChoice();
        }

        private void ChooseCharacter(int direction)
        {
            int count = directory.characters.Count;
            if (count > 0)
                SetCharacter(characterIndex < 0 ? (direction > 0 ? 0 : count - 1) : (characterIndex + direction + count) % count);
        }

        private void SetCharacter(int index)
        {
            characterIndex = index;
            var saved = directory.characters[index];
            character = new PortableCharacter { id = saved.id, name = saved.name, look = saved.look.Validated() };
            UpdateCharacterChoice();
        }

        private void CreateCharacter()
        {
            var draft = PortableCharacter.New();
            if (preview != null)
                draft.look = preview.DefaultLook;
            OpenCharacterEditor(draft, -1, CharacterCreationMode.NewProfile);
        }

        private void EditCharacter()
        {
            if (character != null)
                OpenCharacterEditor(character, characterIndex, CharacterCreationMode.EditProfile);
        }

        private void OpenCharacterEditor(PortableCharacter draft, int index, CharacterCreationMode mode)
        {
            if (!CharacterCreationFlow.Open(this, preview != null ? preview.Appearance : null, mode,
                draft.name, draft.look, 1, result =>
                {
                    if (result.HasValue)
                    {
                        character = new PortableCharacter { id = draft.id, name = result.Value.Name, look = result.Value.Look };
                        characterIndex = index;
                        status.text = "";
                    }
                    UpdateCharacterChoice();
                }))
                status.text = "캐릭터 편집 화면을 열지 못했어요.";
            else
                preview?.Hide();
        }

        private void UpdateCharacterChoice()
        {
            if (character == null)
            {
                characterIndex = -1;
                characterChoice.text = "캐릭터를 만들어 주세요.";
                preview?.Hide();
            }
            else
            {
                characterChoice.text = characterIndex < 0 ? character.name :
                    $"{characterIndex + 1}/{directory.characters.Count}  {character.name}";
                preview?.Show(character.look);
            }
            SetBusy(false);
        }

        private void Launch()
        {
            if (character == null || CharacterCreationFlow.IsOpen)
                return;
            character.look = character.look.Validated();
            if (!directory.Store(world, character, out var error))
            {
                status.text = "월드와 캐릭터 선택을 저장하지 못했어요.";
                Debug.LogWarning(error);
                return;
            }
            status.text = "";
            start(world, character);
        }

        private void OnDisable() => preview?.Hide();
    }
}
