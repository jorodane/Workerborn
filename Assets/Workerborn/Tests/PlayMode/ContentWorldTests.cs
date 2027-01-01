#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Workerborn.Tests
{
    public sealed class ContentWorldTests
    {
        private const string AssetRoot = "Assets/Workerborn/";
        private Scene scene;
        private string saveDirectory;
        private readonly List<Object> ownedAssets = new List<Object>();
        private GameObject worldRoot;
        private LocalWorld sceneWorld;
        private PortableCharacter sceneProfile;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            var previous = SceneManager.GetActiveScene();
            scene = SceneManager.CreateScene("Workerborn independent world " + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(scene);
            if (previous.IsValid() && previous.isLoaded)
                yield return SceneManager.UnloadSceneAsync(previous);
            saveDirectory = Path.Combine(Application.temporaryCachePath, "workerborn-content-" + Guid.NewGuid().ToString("N"));
            VillageSaveStore.DirectoryOverride = saveDirectory;
            sceneWorld = null;
            sceneProfile = null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            var creator = SceneManager.GetSceneByPath(CharacterCreationFlow.ScenePath);
            if (creator.isLoaded)
                yield return SceneManager.UnloadSceneAsync(creator);
            if (worldRoot != null)
                Object.Destroy(worldRoot);
            var empty = SceneManager.CreateScene("Workerborn content test cleanup " + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(empty);
            if (scene.IsValid() && scene.isLoaded)
                yield return SceneManager.UnloadSceneAsync(scene);
            foreach (var asset in ownedAssets)
                if (asset != null)
                    Object.Destroy(asset);
            ownedAssets.Clear();
            CloseTestSession();
            VillageSaveStore.DirectoryOverride = null;
            ItemCatalog.ResetDefaults();
            if (Directory.Exists(saveDirectory))
                Directory.Delete(saveDirectory, recursive: true);
        }

        private static Image AssertPainting(Component root, string expected, bool popup = false)
        {
            var painting = root.GetComponentsInChildren<Image>().Single(image => image.name == "Painting" &&
                (!popup || image.transform.parent.parent.name == "Confirmation illustration"));
            Assert.That(painting.enabled && !painting.raycastTarget, Is.True);
            Assert.That(painting.sprite?.name, Is.EqualTo(expected));
            return painting;
        }

        [UnityTest]
        public IEnumerator TitlePreviewsSelectedTravelerAtWorkbenchAndCampfire()
        {
            var directory = new LaunchDirectory();
            var solo = PortableCharacter.New();
            solo.name = "아일라";
            var host = PortableCharacter.New();
            host.name = "핀";
            var home = LocalWorld.New();
            home.name = "숲속 길";
            Assert.That(directory.Store(home, solo, out _, selectSolo: true), Is.True);
            Assert.That(directory.Store(home, host, out _, visitedWorld: home.Key), Is.True);
            yield return SceneManager.LoadSceneAsync(AssetRoot + "Scenes/MainMenu.unity", LoadSceneMode.Single);
            scene = SceneManager.GetActiveScene();
            yield return null;
            var menu = Object.FindFirstObjectByType<FrontEndMenu>();
            var forest = Object.FindFirstObjectByType<TitleForest>();
            Button Find(string text) => menu.GetComponentsInChildren<Button>()
                .Single(button => button.GetComponentInChildren<TMP_Text>()?.text == text);
            void Click(string label)
            {
                var button = Find(label);
                Assert.That(button.interactable, Is.True, label);
                button.onClick.Invoke();
            }
            Assert.That(menu.GetComponentsInChildren<Button>().Length, Is.EqualTo(5));
            Assert.That(Find("빠른 시작 (테스트)").interactable, Is.True);
            var wordmark = menu.GetComponentsInChildren<TMP_Text>().Single(t => t.text == "WORKERBORN");
            Assert.That(wordmark.font.name, Is.EqualTo("Tenada-Title-SDF"));
            wordmark.ForceMeshUpdate();
            Assert.That(wordmark.isTextOverflowing, Is.False);
            var soloButton = Find("혼자서 플레이");
            Assert.That(soloButton.GetComponentInChildren<TMP_Text>().font, Is.Not.EqualTo(wordmark.font));
            Assert.That(soloButton.image.type, Is.EqualTo(Image.Type.Sliced));
            soloButton.Select();
            Assert.That(soloButton.image.overrideSprite, Is.EqualTo(soloButton.spriteState.highlightedSprite));
            var rightHand = GameObject.Find("Cook").GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.RightHand);
            var ladle = GameObject.Find("Ladle").transform;
            var spoon = ladle.Find("Spoon");
            var broth = GameObject.Find("Stew surface").transform;
            for (int i = 0; i < 4; ++i)
            {
                yield return null;
                Assert.That(Vector3.Distance(ladle.position, rightHand.TransformPoint(WorkerAnimation.LadlePalm)), Is.LessThan(.003f));
                Assert.That(Vector3.Distance(spoon.position, broth.position), Is.LessThan(.16f));
            }
            var camera = Camera.main;
            Assert.That(camera.orthographic, Is.False);
            Quaternion initial = camera.transform.rotation;
            Find("게임 종료").Select();
            Click("게임 종료");
            AssertPainting(menu, "QuitGame", popup: true);
            Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "게임을 종료하시겠습니까?"), Is.True);
            Assert.That(soloButton.gameObject.activeInHierarchy, Is.True);
            Assert.That(soloButton.IsInteractable(), Is.False);
            Assert.That(Find("취소").IsInteractable(), Is.True);
            Assert.That(Find("취소").FindSelectableOnRight(), Is.EqualTo(Find("종료")));
            Assert.That(Find("종료").FindSelectableOnLeft(), Is.EqualTo(Find("취소")));
            Assert.That(UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject, Is.EqualTo(Find("취소").gameObject));
            Click("취소");
            Assert.That(soloButton.IsInteractable(), Is.True);
            Assert.That(UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject, Is.EqualTo(Find("게임 종료").gameObject));
            Click("환경설정");
            var settings = menu.GetComponentInChildren<TitleSettingsView>();
            AssertPainting(settings, "Gameplay");
            bool HasSetting(string label) => settings.GetComponentsInChildren<TMP_Text>().Any(text => text.text == label);
            Assert.That(HasSetting("시간 표시") && HasSetting("온도 단위"), Is.True);
            Click("오디오");
            Assert.That(settings.GetComponentsInChildren<PreferenceRowView>().Length, Is.EqualTo(7));
            Assert.That(HasSetting("자막 표시") && HasSetting("폐쇄 자막") && HasSetting("자막 크기"), Is.True);
            Assert.That(HasSetting("On") && HasSetting("Off"), Is.True);
            Click("비디오");
            Assert.That(HasSetting("해상도") && HasSetting("프레임 제한"), Is.True);
            Click("조작");
            Assert.That(HasSetting("좌우 회전 반전") && HasSetting("앞으로") && HasSetting("단축키 1"), Is.True);
            Click("접근성");
            AssertPainting(settings, "Accessibility");
            Assert.That(HasSetting("UI 읽어주기") && HasSetting("색약 보정"), Is.True);
            Click("국가 및 지역");
            AssertPainting(settings, "Language");
            Assert.That(HasSetting("표시 언어") && !HasSetting("시간 표시"), Is.True);
            Click("‹   뒤로");
            Assert.That(Quaternion.Angle(initial, camera.transform.rotation), Is.LessThan(.1f));
            Click("혼자서 플레이");
            Assert.That(menu.GetComponentsInChildren<TitleListView>().Length, Is.EqualTo(2));
            Assert.That(Find("이대로 시작").interactable, Is.True);
            Assert.That(menu.GetComponentsInChildren<TMP_Text>().Count(label => label.text == solo.name), Is.EqualTo(2));
            yield return Until(() => Quaternion.Angle(initial, camera.transform.rotation) > 80f, 5f);
            Assert.That(menu.GetComponentsInChildren<RawImage>().Count(image => image.name == "Portrait" && image.texture != null), Is.EqualTo(2));
            yield return Until(() => forest.Guest.CurrentAction == (int)WorkerMotion.Idle, 8f);
            var atTable = forest.Guest;
            var mark = atTable.transform.position;
            Click(solo.name);
            Assert.That(forest.Guest, Is.SameAs(atTable));
            Assert.That(Find("이대로 시작").interactable, Is.False);
            yield return Until(() => atTable != null && atTable.CurrentAction == (int)WorkerMotion.Walk &&
                Vector3.Distance(atTable.transform.position, mark) > .3f, 5f);
            Click(solo.name);
            Assert.That(forest.Guest, Is.SameAs(atTable));
            Assert.That(forest.TravelerCount, Is.EqualTo(1));
            yield return Until(() => Vector3.Distance(atTable.transform.position, mark) < .02f, 2f);
            Assert.That(forest.Guest, Is.SameAs(atTable), "Re-selecting must turn around the original traveler");
            Click(solo.name);
            yield return Until(() => forest.Guest == null, 8f);
            Click(host.name);
            yield return Until(() => forest.Guest.CurrentAction == (int)WorkerMotion.Idle, 8f);
            var previous = forest.Guest;
            Click(solo.name);
            Assert.That(forest.TravelerCount, Is.EqualTo(2));
            var incoming = forest.Guest;
            Assert.That(incoming, Is.Not.SameAs(previous));
            yield return Until(() => previous != null && previous.CurrentAction == (int)WorkerMotion.Walk &&
                incoming.CurrentAction == (int)WorkerMotion.Walk, 2f);
            yield return Until(() => forest.Guest != null && forest.Guest != previous &&
                forest.Guest.CurrentAction == (int)WorkerMotion.Idle, 10f);
            Click("캐릭터 삭제");
            Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(label => label.text == $"‘{solo.name}’ 캐릭터를 삭제하시겠습니까?"), Is.True);
            Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(label =>
                label.text == "내 월드에서 이 캐릭터로 진행한 모든 기록이 삭제됩니다.\n다른 서버의 기록은 유지됩니다."), Is.True);
            Click("취소");
            Assert.That(LaunchDirectory.Load().characters.Count, Is.EqualTo(2));
            Click("새 월드 만들기");
            menu.GetComponentInChildren<TMP_InputField>().SetTextWithoutNotify("두 번째 공터");
            Click("월드 만들기");
            Assert.That(LaunchDirectory.Load().SoloWorld.name, Is.EqualTo("두 번째 공터"));
            Click("월드 삭제");
            Assert.That(menu.GetComponentsInChildren<TMP_Text>().Any(label => label.text == "‘두 번째 공터’ 월드를 삭제하시겠습니까?"), Is.True);
            Click("삭제");
            Assert.That(LaunchDirectory.Load().SoloWorld.id, Is.EqualTo(home.id));
            Click("‹   뒤로");
            Click("다 함께 플레이");
            Click("방 만들기");
            yield return Until(() => forest.Guest == null, 8f);
            Assert.That(Find("친구만").interactable, Is.True);
            Click("공개");
            Assert.That(menu.GetComponentInChildren<LaunchSetupView>().PublicRoom, Is.True);
            Click("친구만");
            Assert.That(menu.GetComponentInChildren<LaunchSetupView>().PublicRoom, Is.False);
            Click(home.name);
            Click("다음");
            Assert.That(menu.GetComponentsInChildren<TMP_Text>().Count(label => label.text == host.name), Is.EqualTo(2));
            Assert.That(forest.Guest.CurrentAction, Is.EqualTo((int)WorkerMotion.Walk));
            yield return Until(() => forest.Guest.CurrentAction == (int)WorkerMotion.GroundSit, 8f);
            var atFire = forest.Guest;
            yield return new WaitForSeconds(1.5f);
            Click(host.name);
            Assert.That(Find("시작하기").interactable, Is.False);
            Assert.That(forest.Guest, Is.SameAs(atFire));
            Assert.That(atFire.IsStandingUp, Is.True);
            Click(solo.name);
            Assert.That(forest.TravelerCount, Is.EqualTo(2));
            Assert.That(forest.Guest, Is.Not.SameAs(atFire));
            Assert.That(forest.Guest.CurrentAction, Is.EqualTo((int)WorkerMotion.Walk));
            yield return Until(() => atFire != null && atFire.CurrentAction == (int)WorkerMotion.Walk, 5f);
            yield return Until(() => forest.Guest != null && forest.Guest != atFire &&
                forest.Guest.CurrentAction == (int)WorkerMotion.GroundSit, 10f);
            Assert.That(Find("시작하기").interactable, Is.True);
            Click("캐릭터 삭제");
            Click("삭제");
            Assert.That(LaunchDirectory.Load().characters.Single().id, Is.EqualTo(host.id));
            Click("캐릭터 삭제");
            Click("삭제");
            Assert.That(Find("시작하기").interactable, Is.False);
            yield return Until(() => forest.Guest == null, 8f);
            Click("‹   뒤로");
            Assert.That(forest.Guest, Is.Null);
            Assert.That(Find("다음").interactable, Is.True);
            Assert.That(Object.FindFirstObjectByType<VillagePrototype>(), Is.Null);
        }

        private static void AssertSinglePlayerModel(CharacterActor actor)
        {
            var animator = actor.Animator;
            Assert.That(animator, Is.Not.Null);
            Assert.That(actor.GetComponent<WorkerAnimation>().BoundAnimator, Is.SameAs(animator));
            Assert.That(actor.GetComponentsInChildren<Animator>().Where(a => a.isHuman), Is.EquivalentTo(new[] { animator }));
            Assert.That(actor.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled)
                .All(r => r.transform.IsChildOf(actor.VisualRoot)), Is.True,
                "All visible player meshes must belong to the animated appearance.");
        }

        private sealed class TestRoom : ISteamRoomHost
        {
            public bool available = true, publish = true, isPublic;
            public int publications, leaves;
            public LocalWorld world;
            public Action<bool> complete;

            public bool Initialize(Action<ulong> invited) => available;
            public void Host(LocalWorld current, bool visible, Action<bool> completed)
            {
                world = current;
                isPublic = visible;
                complete = completed;
            }
            public bool Publish(int version)
            {
                publications++;
                return publish;
            }
            public void Leave() => leaves++;
        }

        [UnityTest]
        public IEnumerator OpenCurrentWorldKeepsSoloOnFailureAndPublishesOnlyTheRestoredSave()
        {
            yield return SceneManager.LoadSceneAsync(AssetRoot + "Scenes/MainMenu.unity", LoadSceneMode.Single);
            var session = VillageSession.Instance;
            Object.FindFirstObjectByType<FrontEndMenu>().GetComponentsInChildren<Button>()
                .Single(button => button.name == "Quick start").onClick.Invoke();
            yield return Until(() => Object.FindFirstObjectByType<VillagePrototype>()?.CanOpenRoom == true, 15f);
            scene = SceneManager.GetActiveScene();
            var game = Object.FindFirstObjectByType<VillagePrototype>();
            var character = session.SelectedCharacter.id;
            var region = scene.path;
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Gold, 37), Is.True);
            Assert.That(game.Hud.OpenWindow("server-admin"), Is.Null);
            Assert.That(game.Hud.OpenWindow("era"), Is.Null);
            var journal = (JournalWindowView)game.Hud.OpenWindow("system");
            Button ButtonNamed(string name) => journal.GetComponentsInChildren<Button>().Single(b => b.name == name);
            ButtonNamed("Open multiplayer").onClick.Invoke();
            Assert.That(journal.Confirmation.Visible, Is.True);
            Assert.That(ButtonNamed("Cancel load").navigation.selectOnUp, Is.SameAs(ButtonNamed("Friends only")));
            Assert.That(ButtonNamed("Public room").navigation.selectOnDown, Is.SameAs(ButtonNamed("Confirm load")));
            ButtonNamed("Public room").onClick.Invoke();
            var banner = AssertPainting(journal, "OpenRoom", popup: true);
            journal.Confirmation.Close();
            ButtonNamed("Quit application").onClick.Invoke();
            Assert.That(AssertPainting(journal, "QuitGame", popup: true), Is.SameAs(banner));
            journal.Confirmation.Close();
            ButtonNamed("Open multiplayer").onClick.Invoke();
            Assert.That(ButtonNamed("Friends only").image.overrideSprite, Is.EqualTo(game.Hud.Library.activeTab));
            Assert.That(AssertPainting(journal, "OpenRoom", popup: true), Is.SameAs(banner));
            journal.Confirmation.Close();

            var room = new TestRoom { available = false };
            string failure = null;
            session.OpenCurrentRoom(false, error => failure = error, room);
            Assert.That(failure, Is.Not.Empty);
            Assert.That(game.CanOpenRoom, Is.True);
            room.available = true;
            session.OpenCurrentRoom(false, Assert.Fail, room);
            Assert.That(room.isPublic, Is.False);
            Assert.That(game.CanOpenRoom, Is.False);
            var stale = room.complete;
            session.CancelRoomOpening();
            Assert.That(room.leaves, Is.EqualTo(1));
            failure = null;
            session.OpenCurrentRoom(false, error => failure = error, room);
            stale(true);
            Assert.That(game.IsWorldTransitioning, Is.False);
            room.complete(false);
            Assert.That(failure, Is.Not.Empty);
            Assert.That(room.leaves, Is.EqualTo(2));
            Assert.That(session.Online, Is.False);
            Assert.That(game.CanOpenRoom, Is.True);
            Assert.That(LaunchDirectory.Load().worlds, Is.Empty);

            IEnumerator OpenAndRestore(bool publish)
            {
                room.publish = publish;
                var before = game;
                session.OpenCurrentRoom(true, Assert.Fail, room);
                Assert.That(room.isPublic, Is.True);
                Assert.That(session.Online, Is.False);
                room.complete(true);
                Assert.That(session.Online, Is.False, "The scene is still fading out.");
                yield return Until(() => before == null && Object.FindFirstObjectByType<VillagePrototype>()?.State != null, 15f);
                scene = SceneManager.GetActiveScene();
                game = Object.FindFirstObjectByType<VillagePrototype>();
                yield return Until(() => !game.IsWorldTransitioning, 8f);
                Assert.That(scene.path, Is.EqualTo(region));
                Assert.That(session.SelectedCharacter.id, Is.EqualTo(character));
                Assert.That(LaunchDirectory.Load().worlds.Single().id, Is.EqualTo(room.world.id));
                Assert.That(LaunchDirectory.Load().characters.Single().id, Is.EqualTo(character));
                Assert.That(game.IsOnline, Is.EqualTo(publish));
                Assert.That(game.CanManageServer, Is.EqualTo(publish));
                Assert.That(game.CanOpenRoom, Is.EqualTo(!publish));
            }

            yield return OpenAndRestore(false);
            Assert.That(room.leaves, Is.EqualTo(3));
            Assert.That(game.State.Gold, Is.EqualTo(37));
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Gold, 5), Is.True);
            yield return OpenAndRestore(true);
            Assert.That(room.publications, Is.EqualTo(2));
            Assert.That(game.State.Gold, Is.EqualTo(42));
            Assert.That(game.CanReloadSavedGame, Is.False);
            Assert.That(session.SteamHost, Is.True);
            journal = (JournalWindowView)game.Hud.OpenWindow("server-admin");
            Assert.That(journal.SystemPage, Is.EqualTo("server-admin"));
            Assert.That(journal.GetComponentsInChildren<Button>().Any(b => b.name == "Open multiplayer"), Is.False);
            ButtonNamed("Save and close server").onClick.Invoke();
            AssertPainting(journal, "StopServer", popup: true);
            Assert.That(journal.Confirmation.Visible, Is.True);
            journal.Confirmation.Close();
            ButtonNamed("Era window").onClick.Invoke();
            Assert.That(journal.SystemPage, Is.EqualTo("era"));
            Assert.That(journal.BackFromSystemPage(), Is.True);
            Assert.That(journal.SystemPage, Is.EqualTo("server-admin"));
            Assert.That(journal.BackFromSystemPage(), Is.True);
            Assert.That(journal.SystemPage, Is.EqualTo("settings"));
            ButtonNamed("Main menu").onClick.Invoke();
            AssertPainting(journal, "ReturnToTitle", popup: true);
            Assert.That(journal.Confirmation.Visible, Is.True);
            journal.Confirmation.Close();
            Assert.That(session.SteamHost, Is.True);
        }

        [UnityTest]
        public IEnumerator SoloOnlyWritesOnSaveAndCanRecreateAMissingWorld()
        {
            string title = AssetRoot + "Scenes/MainMenu.unity";
            yield return SceneManager.LoadSceneAsync(title, LoadSceneMode.Single);
            var session = VillageSession.Instance;
            VillagePrototype game = null;
            IEnumerator Enter(LocalWorld savedWorld = null, PortableCharacter profile = null)
            {
                if (savedWorld == null)
                    Object.FindFirstObjectByType<FrontEndMenu>().GetComponentsInChildren<Button>()
                        .Single(button => button.name == "Quick start").onClick.Invoke();
                else
                    session.SinglePlayer(savedWorld, profile);
                yield return Until(() => Object.FindFirstObjectByType<VillagePrototype>()?.State != null, 12f);
                scene = SceneManager.GetActiveScene();
                game = Object.FindFirstObjectByType<VillagePrototype>();
                yield return Until(() => !game.IsWorldTransitioning, 6f);
                Assert.That(scene.path, Is.EqualTo(AssetRoot + "Scenes/RefugeeCamp.unity"));
                Assert.That(CharacterCreationFlow.IsOpen, Is.False);
                Assert.That(game.State.LifeLook, Is.EqualTo(session.SelectedCharacter.look));
                AssertSinglePlayerModel(game.PlayerActor);
                Assert.That(game.State.Equipment[EquipmentSlot.Body], Is.EqualTo("traveler_coat"));
                Assert.That(game.State.Opening, Is.EqualTo(WalkOpening.LookAround));
                Assert.That(game.Hud.CurrentDialogue, Is.Null);
            }

            IEnumerator Leave()
            {
                session.ReturnToMenu();
                yield return Until(() => SceneManager.GetActiveScene().path == title, 10f);
            }

            void SaveNewRecord()
            {
                var menu = game.Hud.OpenWindow("system");
                menu.Refresh();
                var save = menu.GetComponentsInChildren<Button>().Single(button => button.name == "Save");
                Assert.That(save.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(Locale.Text("새로 저장")));
                save.onClick.Invoke();
                Assert.That(save.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(Locale.Text("저장")));
                menu.GetComponentsInChildren<Button>().Single(button => button.name == "Load").onClick.Invoke();
                AssertPainting(menu, "LoadGame", popup: true);
                ((JournalWindowView)menu).Confirmation.Close();
                Assert.That(game.CanReloadSavedGame, Is.True);
            }

            yield return Enter();
            var discarded = session.SelectedCharacter.id;
            Assert.That(game.CanReloadSavedGame, Is.False);
            Assert.That(game.SaveGame(false), Is.False);
            yield return Leave();
            Assert.That(LaunchDirectory.Load().worlds, Is.Empty);
            Assert.That(LaunchDirectory.Load().characters, Is.Empty);
            Assert.That(!Directory.Exists(VillageSaveStore.WorldFolder) ||
                !Directory.EnumerateFiles(VillageSaveStore.WorldFolder).Any(), Is.True);

            yield return Enter();
            Assert.That(session.SelectedCharacter.id, Is.Not.EqualTo(discarded));
            Assert.That(LaunchDirectory.Load().worlds, Is.Empty);
            SaveNewRecord();
            var catalog = LaunchDirectory.Load();
            var world = catalog.worlds.Single();
            var character = catalog.characters.Single();
            Assert.That(catalog.PreferredCharacter(world.Key).id, Is.EqualTo(character.id));
            byte[] original = File.ReadAllBytes(world.FilePath);
            yield return Leave();

            yield return Enter(world, character);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Gold, 17), Is.True);
            Assert.That(game.SaveGame(false), Is.False);
            yield return Leave();
            Assert.That(File.ReadAllBytes(world.FilePath), Is.EqualTo(original));
            Assert.That(File.Exists(world.FilePath + ".bak"), Is.False);

            yield return Enter(world, character);
            File.Delete(world.FilePath);
            Assert.That(game.CanReloadSavedGame, Is.False);
            Assert.That(game.NeedsLocalRecord, Is.True);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Gold, 21), Is.True);
            SaveNewRecord();
            Assert.That(game.NeedsLocalRecord, Is.False);
            Assert.That(File.ReadAllBytes(world.FilePath), Is.Not.EqualTo(original));
            Assert.That(LaunchDirectory.Load().worlds.Single().id, Is.EqualTo(world.id));
            Assert.That(LaunchDirectory.Load().characters.Single().id, Is.EqualTo(character.id));
        }

        [UnityTest]
        public IEnumerator MenuProfileCreationSetsFirstLifeAppearanceBeforeEnteringTheCamp()
        {
            string menuPath = AssetRoot + "Scenes/MainMenu.unity";
            yield return SceneManager.LoadSceneAsync(menuPath, LoadSceneMode.Single);
            scene = SceneManager.GetActiveScene();
            yield return null;
            var menu = Object.FindFirstObjectByType<FrontEndMenu>();
            Assert.That(menu, Is.Not.Null);
            var setup = menu.GetComponentInChildren<LaunchSetupView>(true);
            setup.gameObject.SetActive(true);
            // The test directory owns both the catalog and the camp save.
            setup.Open(new LaunchDirectory(), LaunchMode.Join, (_, _) => Assert.Fail("Closing the editor must not launch the game."));
            Button ButtonForLabel(Component root, string label) =>
                root.GetComponentsInChildren<Button>().Single(button => button.GetComponentInChildren<TMP_Text>()?.text == label);
            Assert.That(ButtonForLabel(setup, "시작하기").interactable, Is.False);
            ButtonForLabel(setup, "새 캐릭터 만들기").onClick.Invoke();
            yield return Until(() => Object.FindFirstObjectByType<CharacterCreationView>() is { IsReady: true }, 8f);
            var editor = Object.FindFirstObjectByType<CharacterCreationView>();
            Assert.That(scene.path, Is.EqualTo(menuPath));
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
            Assert.That(editor.GetComponentInChildren<TMP_InputField>(), Is.Not.Null);
            Assert.That(editor.AppearanceActor, Is.Null);
            Assert.That(Object.FindFirstObjectByType<VillagePrototype>(), Is.Null);
            editor.GetComponentInChildren<TMP_InputField>().SetTextWithoutNotify("에이든");
            ButtonForLabel(editor, "외형 편집").onClick.Invoke();
            yield return Until(() => editor.AllowsEditorInput, 5f);
            Assert.That(editor.AppearanceActor.Appearance, Is.SameAs(VillageStartup.Load().PlayerSettings.Player));
            Assert.That(editor.AppearanceActor.Animator.isHuman, Is.True);
            var outfit = VillageStartup.Load().PlayerSettings;
            var coat = outfit.StartingOutfit.Select(id => outfit.FindItem(id)).Single(item => item.EquipmentSlot == EquipmentSlot.Body);
            bool WearingCoat() => P09Wardrobe.RenderersFor(editor.AppearanceActor.VisualRoot, editor.AppearanceActor.CurrentLook,
                EquipmentSlot.Body, coat.EquipmentPart.ArmorSetFor(editor.AppearanceActor.CurrentLook)).Any();
            void SelectBody(int body)
            {
                editor.GetComponentsInChildren<Button>(true).Single(button => button.name == "Body " + body).onClick.Invoke();
                Assert.That(editor.AppearanceActor.CurrentLook.body, Is.EqualTo(body));
                Assert.That(coat.EquipmentPart.ArmorSetFor(editor.AppearanceActor.CurrentLook), Is.EqualTo(body == 1 ? 3 : 2));
                Assert.That(WearingCoat(), Is.True);
            }
            SelectBody(0);
            SelectBody(1);
            ButtonForLabel(editor, "옷 숨기기").onClick.Invoke();
            Assert.That(WearingCoat(), Is.False);
            ButtonForLabel(editor, "옷 보이기").onClick.Invoke();
            Assert.That(WearingCoat(), Is.True);
            Assert.That(editor.AppearanceActor.gameObject.scene, Is.EqualTo(editor.gameObject.scene));
            var camera = editor.gameObject.scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>())
                .Single(view => view.isActiveAndEnabled);
            Assert.That(camera.targetTexture, Is.Null);
            Assert.That(camera.cullingMask & (1 << editor.AppearanceActor.RenderLayer), Is.Not.Zero);
            Assert.That(WorkerbornInput.Current, Is.SameAs(camera.GetComponent<WorkerbornInput>()));
            Assert.That(WorkerbornInput.TryGetPointerPosition(out _), Is.True);
            Assert.That(editor.AppearanceActor.transform.Find("Portrait studio floor").gameObject.activeInHierarchy, Is.True);
            var rig = camera.GetComponent<VillageCameraRig>();
            var fullPosition = camera.transform.position;
            var fullRotation = camera.transform.rotation;
            rig.ZoomBy(240f);
            yield return Until(() => rig.Distance < 3.15f, 2f);
            var turnDistance = rig.Distance;
            rig.ZoomBy(960f);
            rig.ZoomBy(-120f);
            yield return Until(() => rig.Distance > turnDistance, 2f);
            // Retarget while the wheel is still moving. The pose at each
            // sample must lie on the same path as one direct face-tab zoom.
            var samples = new List<(float Distance, Vector3 Position, Quaternion Rotation)>();
            for (int i = 0; i < 16; i++)
                rig.ZoomBy(120f);
            yield return Until(() =>
            {
                samples.Add((rig.Distance, camera.transform.position, camera.transform.rotation));
                return Mathf.Abs(rig.Distance - OrbitZoom.FaceDistance) < .0001f;
            }, 2f);
            var facePosition = camera.transform.position;
            var faceRotation = camera.transform.rotation;
            void AssertOnTrack(float distance, Vector3 position, Quaternion rotation)
            {
                float t = Mathf.InverseLerp(OrbitZoom.AppearanceDistance, OrbitZoom.FaceDistance, distance);
                Assert.That(Vector3.Distance(position, Vector3.Lerp(fullPosition, facePosition, t)), Is.LessThan(.001f));
                Assert.That(Quaternion.Angle(rotation, Quaternion.Slerp(fullRotation, faceRotation, t)), Is.LessThan(.1f));
            }
            foreach (var sample in samples)
                AssertOnTrack(sample.Distance, sample.Position, sample.Rotation);
            Vector3 center = camera.WorldToViewportPoint(rig.AppearanceHeadFocus);
            Assert.That(center.x, Is.EqualTo(.5f).Within(.03f));
            Assert.That(center.y, Is.EqualTo(.5f).Within(.03f));
            var eyes = editor.AppearanceActor.Animator.GetComponentsInChildren<Transform>()
                .First(t => t.name == "eye_L");
            Assert.That(camera.WorldToViewportPoint(eyes.position).y, Is.InRange(.39f, .61f),
                "The actual eyes must be near the middle, even when the nominal character height differs");
            float facePitch = rig.CaptureOrbit().Pitch;
            rig.ZoomBy(-480f);
            yield return Until(() => rig.Distance > 1.5f, 2f);
            AssertOnTrack(rig.Distance, camera.transform.position, camera.transform.rotation);
            var middle = rig.CaptureOrbit();
            Vector3 Pivot()
            {
                var view = camera.transform;
                var axis = editor.AppearanceActor.transform.position;
                float horizontal = Vector3.ProjectOnPlane(axis - view.position, Vector3.up).magnitude;
                return view.position + view.forward * (horizontal / Vector3.ProjectOnPlane(view.forward, Vector3.up).magnitude);
            }
            var pivot = Pivot();
            float radius = Vector3.Distance(camera.transform.position, pivot);
            rig.RotateBy(new Vector2(0, 2000));
            yield return null;
            var low = camera.transform.position;
            Assert.That(Vector3.Distance(Pivot(), pivot), Is.LessThan(.001f));
            Assert.That(Vector3.Distance(low, pivot), Is.EqualTo(radius).Within(.001f));
            rig.RotateBy(new Vector2(0, 80));
            yield return null;
            Assert.That(camera.transform.position, Is.EqualTo(low));
            rig.RotateBy(new Vector2(120, 80));
            yield return null;
            Assert.That(camera.transform.position.y, Is.EqualTo(low.y).Within(.001f));
            Assert.That(rig.CaptureOrbit().Yaw, Is.Not.EqualTo(middle.Yaw));
            Assert.That(Vector3.Distance(Pivot(), pivot), Is.LessThan(.001f));
            Assert.That(rig.Distance, Is.EqualTo(middle.Distance));
            rig.BlendOrbit(middle, middle, 1f);
            editor.GetComponentsInChildren<Button>().Single(button => button.name == "Face tab").onClick.Invoke();
            yield return Until(() => Mathf.Abs(rig.Distance - OrbitZoom.FaceDistance) < .0001f, 2f);
            Assert.That(rig.CaptureOrbit().Pitch, Is.EqualTo(facePitch).Within(.05f));
            Assert.That(camera.WorldToViewportPoint(rig.AppearanceHeadFocus).y, Is.EqualTo(.5f).Within(.03f));
            editor.GetComponentsInChildren<Button>().Single(button => button.name == "Basic tab").onClick.Invoke();
            yield return Until(() => Mathf.Abs(rig.Distance - OrbitZoom.AppearanceDistance) < .0001f, 2f);
            rig.ZoomBy(-120f);
            yield return null;
            Assert.That(rig.Distance, Is.EqualTo(OrbitZoom.AppearanceDistance));
            editor.GetComponentsInChildren<Button>().Single(button => button.name == "Hair 4").onClick.Invoke();
            var chosen = editor.DraftLook;
            Assert.That(chosen.hair, Is.EqualTo(4));
            Assert.That(editor.AppearanceActor.CurrentLook, Is.EqualTo(chosen));
            ButtonForLabel(editor, "외형 확정").onClick.Invoke();
            yield return Until(() => !CharacterCreationFlow.IsOpen, 5f);
            Assert.That(ButtonForLabel(setup, "시작하기").interactable, Is.True);
            Assert.That(setup.GetComponentsInChildren<TMP_Text>().Any(text => text.text == "에이든"), Is.True);
            // Lose the complete set of view references, including inactive
            // controls, not just the first one that previously threw.
            SceneManager.sceneLoaded += VillageFlowTests.ForgetCreatorBindings;
            try
            {
                ButtonForLabel(setup, "선택한 캐릭터 편집").onClick.Invoke();
                yield return Until(() => Object.FindFirstObjectByType<CharacterCreationView>() is { IsReady: true }, 8f);
            }
            finally
            {
                SceneManager.sceneLoaded -= VillageFlowTests.ForgetCreatorBindings;
            }
            editor = Object.FindFirstObjectByType<CharacterCreationView>();
            Assert.That(editor.DraftLook, Is.EqualTo(chosen));
            editor.GetComponentInChildren<TMP_InputField>().SetTextWithoutNotify("취소되는 이름");
            ButtonForLabel(editor, "외형 편집").onClick.Invoke();
            yield return Until(() => editor.AllowsEditorInput, 5f);
            editor.GetComponentsInChildren<Button>().Single(button => button.name == "Hair 6").onClick.Invoke();
            Assert.That(editor.DraftLook.hair, Is.EqualTo(6));
            ButtonForLabel(editor, "취소").onClick.Invoke();
            yield return Until(() => !CharacterCreationFlow.IsOpen, 5f);
            Assert.That(setup.GetComponentsInChildren<TMP_Text>().Any(text => text.text == "에이든"), Is.True);

            var selected = (PortableCharacter)typeof(LaunchSetupView).GetField("character", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(setup);
            Assert.That(selected.look, Is.EqualTo(chosen));
            VillageSession.Instance.SinglePlayer(LocalWorld.New(), selected);
            yield return Until(() => Object.FindFirstObjectByType<VillagePrototype>()?.State != null, 12f);
            scene = SceneManager.GetActiveScene();
            var game = Object.FindFirstObjectByType<VillagePrototype>();
            Assert.That(scene.path, Is.EqualTo(AssetRoot + "Scenes/RefugeeCamp.unity"));
            Assert.That(game.Worker.GetComponent<UnityEngine.AI.NavMeshAgent>().isOnNavMesh, Is.True);
            Assert.That(game.State.Journey, Is.EqualTo(SoulJourney.Refugee));
            Assert.That(game.State.AwaitingIncarnation || game.InRebirthZone, Is.False);
            Assert.That(game.State.LifeLook, Is.EqualTo(chosen));
            Assert.That(game.PlayerActor.CurrentLook, Is.EqualTo(chosen));
            yield return RejoinRefugees(game);
            Assert.That(game.Hud.CurrentDialogue?.WalkQuest?.Kind, Is.EqualTo(QuestKind.CampArrival));
            Assert.That(game.Hud.CurrentDialogue.Line, Is.Not.Null.And.Not.Empty);
            Assert.That(game.TryGetQuestWalkObjective(VillageQuestPage.CampWork, out var objective, out var leader), Is.True);
            Assert.That(leader, Is.SameAs(game.CampLeader));
            Assert.That(objective.Text, Does.StartWith(leader.DisplayName));
            var party = game.Interactables.Where(n => n.Routine != null).Select(n => n.GetComponent<HarvestWorker>()).ToArray();
            Assert.That(party.Length, Is.EqualTo(3));
            yield return Until(() => party.All(n => game.NpcQuestState(n.CharacterId) != null && n.IsWalking) &&
                game.Worker.IsWalking, 3f);
            yield return null;
            Assert.That(game.PresentedWalk, Is.Not.Null);
            Assert.That(game.WalkPace(game.Worker), Is.EqualTo(game.PresentedWalk.Pace));
            Assert.That(game.ClockPauses.IsPaused, Is.True);
            Assert.That(game.State.Equipment[EquipmentSlot.Body], Is.EqualTo("traveler_coat"));
            Assert.That(game.State.Equipment.ContainsKey(EquipmentSlot.Waist), Is.False);
            Assert.That(game.State.Equipment[EquipmentSlot.Feet], Is.EqualTo("traveler_boots"));
            Assert.That(game.State.Equipment[EquipmentSlot.Hands], Is.EqualTo("traveler_gloves"));
            Assert.That(game.State.Equipment[EquipmentSlot.Legs], Is.EqualTo("traveler_belt"));
            Assert.That(game.PlayerActor.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Any(r => r.enabled && r.name.EndsWith(chosen.Male ? "_Armor_003_Leg" : "_Armor_002_Leg")), Is.True);
            Assert.That(party.All(n => game.WalkPace(n) == game.WalkPace(game.Worker)), Is.True);
            Assert.That(game.ControlsBlocked, Is.False);
            Assert.That(game.Hud.ConversationTarget, Is.SameAs(game.CampLeader));
            Assert.That(game.Hud.CurrentDialogue.LineActor, Is.SameAs(game.CampLeader.GetComponent<HarvestWorker>()));
            Assert.That(game.BuildPlots.Any(plot => plot.Id == "refugee-shelter" || plot.Id == "camp-kitchen"), Is.False);
            var travelers = party.Append(game.Worker).ToArray();
            // Joining on foot blends from the idle pose over several frames.
            yield return Until(() => travelers.All(actor => actor.GetComponent<WorkerAnimation>().WalkWeight >= .98f), 2f);
            Assert.That(travelers.All(actor => actor.GetComponent<WorkerAnimation>().CurrentAction == (int)WorkerMotion.Walk), Is.True);
            foreach (var traveler in travelers)
            {
                var motion = traveler.GetComponent<WorkerAnimation>();
                Assert.That(traveler.FeetSinking && motion.HighStepping, Is.True);
                var speed = traveler.MeanTravelSpeed;
                Assert.That(speed, Is.InRange(.01f, SoftGround.MaxMeanSpeed));
                Assert.That(motion.WalkRate, Is.EqualTo(speed / SoftGround.MaxMeanSpeed).Within(.01d));
            }
            var starts = travelers.Select(actor => actor.StandingPosition).ToArray();
            yield return Until(() => !game.IsWorldTransitioning &&
                travelers.Select((actor, i) => Vector3.Distance(actor.StandingPosition, starts[i])).All(distance => distance > .2f), 5f);
            Assert.That(game.ControlsBlocked, Is.False);
            Assert.That(game.Worker.AcceptsDirectMovement, Is.True);
            Assert.That(game.Hud.AllowsGroundItems, Is.False);
#if !UNITY_SERVER
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                // A current contact must compress the cell under the rendered
                // boot, even when joining the walk mid-stride.
                var skin = game.Worker.Actor.Deformation;
                Assert.That(skin, Is.Not.Null);
                bool LoadedBoot()
                {
                    var field = game.GetComponentInChildren<SurfaceInteractions>();
                    if (field == null || !field.TryGetComponent<MeshRenderer>(out var sheet) || !sheet.enabled)
                        return false;
                    bool Bearing(bool left)
                    {
                        if (!skin.TrySampleSole(left, out var heel, out var toe)) return false;
                        return Loaded(heel) || Loaded(toe);
                    }
                    bool Loaded(Vector3 pad) => game.TrySoleContact(pad, out var contact) &&
                        contact.Surface == FootingSurface.Snow && contact.Load > .7f && contact.Top - pad.y > .25f &&
                        field.CompressionAt(pad, FootingSurface.Snow) > .15f;
                    return Bearing(true) || Bearing(false);
                }
                yield return Until(LoadedBoot, 3f);
                var renderer = game.GetComponentInChildren<SurfaceInteractions>().GetComponent<MeshRenderer>();
                Assert.That(renderer.sharedMaterial.GetTexture("_Pressure").width, Is.EqualTo(GroundPressure.Size));
            }
#endif
            var ongoing = game.Hud.CurrentDialogue;
            var dialogue = Object.FindFirstObjectByType<ConversationWindowView>();
            Assert.That(dialogue.CanLeave, Is.False);
            Assert.That(dialogue.GetComponentsInChildren<TMP_Text>().Any(text => text.text == "대화 끝내기"), Is.False);
            game.Hud.CloseWindow("conversation");
            game.Hud.CloseDialogue();
            game.OpenConversation(game.CampLeader);
            Assert.That(game.Hud.CurrentDialogue, Is.SameAs(ongoing));
            Assert.That(game.Worker.AcceptsDirectMovement, Is.True);
            Assert.That(game.PresentedWalk, Is.Not.Null);
            var miniMap = game.Hud.transform.Find("Normal HUD/Mini map/Map image");
            Assert.That(miniMap.GetComponent<VillageMapView>().isActiveAndEnabled, Is.True);
            Assert.That(miniMap.GetComponentsInParent<CanvasGroup>().All(group => group.alpha > 0f), Is.True);
            var status = game.Hud.transform.Find("Normal HUD/Character status");
            Assert.That(status.gameObject.activeInHierarchy, Is.True);
            Assert.That(status.GetComponentsInParent<CanvasGroup>().All(group => group.alpha > 0f), Is.True);
            var sinking = status.Find("Status effects/발 빠짐");
            Assert.That(sinking.gameObject.activeInHierarchy, Is.True);
            Assert.That(sinking.GetComponent<UiHoverHint>().Text, Does.Contain("달리기 불가"));
            Assert.That(sinking.Find("Icon").GetComponent<Image>().sprite, Is.Not.Null);
            Assert.That(sinking.Find("Seconds").GetComponent<TMP_Text>().enabled, Is.False);
            Assert.That(game.State.Minute, Is.EqualTo(780f));

            VillageSession.Instance.ReturnToMenu();
            yield return Until(() => SceneManager.GetActiveScene().path == menuPath && Object.FindFirstObjectByType<FrontEndMenu>() != null, 10f);
            scene = SceneManager.GetActiveScene();
            Assert.That(Object.FindFirstObjectByType<VillagePrototype>(), Is.Null);
        }

        [UnityTest]
        public IEnumerator TitleOpensOnlyTheSelectedWorldAndKeepsTheOldFiles()
        {
            Directory.CreateDirectory(saveDirectory);
            string oldSave = Path.Combine(saveDirectory, "workerborn-village-v1.json");
            File.WriteAllText(oldSave, "{\"schema\":2,\"gold\":140}");
            byte[] original = File.ReadAllBytes(oldSave);
            string campPath = AssetRoot + "Scenes/RefugeeCamp.unity";
            yield return SceneManager.LoadSceneAsync(campPath, LoadSceneMode.Single);
            var preview = Object.FindFirstObjectByType<VillagePrototype>();
            Assert.That(preview.SaveGame(false), Is.False);
            Assert.That(preview.CanReloadSavedGame, Is.False);
            Assert.That(Directory.Exists(VillageSaveStore.WorldFolder), Is.False);

            string title = AssetRoot + "Scenes/MainMenu.unity";
            yield return SceneManager.LoadSceneAsync(title, LoadSceneMode.Single);
            Assert.That(LaunchDirectory.Load().worlds, Is.Empty);
            var world = LocalWorld.New();
            var profile = PortableCharacter.New();
            Assert.That(LaunchDirectory.Load().Store(world, profile, out _), Is.True);
            VillageSession.Instance.SinglePlayer(world, profile);
            yield return Until(() => SceneManager.GetActiveScene().path == campPath, 10f);
            scene = SceneManager.GetActiveScene();
            var game = Object.FindFirstObjectByType<VillagePrototype>();
            Assert.That(game.State.Gold, Is.Zero);
            Assert.That(game.State.Journey, Is.EqualTo(SoulJourney.Refugee));
            yield return Until(() => !game.IsWorldTransitioning, 5f);
            yield return RejoinRefugees(game);
            var opening = game.Hud.CurrentDialogue;
            Assert.That(game.AdvanceWalkLine(opening), Is.True);
            string resumeLine = opening.Line;
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Gold, 31), Is.True);
            Assert.That(game.SaveGame(true), Is.True);
            Assert.That(game.CanReloadSavedGame, Is.True);

            VillageSession.Instance.ReturnToMenu();
            yield return Until(() => SceneManager.GetActiveScene().path == title, 10f);
            var record = JsonUtility.FromJson<CampaignRecord>(File.ReadAllText(world.FilePath));
            record.profiles.Single().character.nutritionAt = record.world.Clock + .000061d;
            record.profiles.Single().character.nourishment = (float)VillageState.FedNourishment;
            File.WriteAllText(world.FilePath, JsonUtility.ToJson(record));
            var catalog = LaunchDirectory.Load();
            VillageSession.Instance.SinglePlayer(catalog.worlds.Single(), catalog.characters.Single());
            yield return Until(() => SceneManager.GetActiveScene().path == campPath, 10f);
            scene = SceneManager.GetActiveScene();
            yield return null;
            var reopened = Object.FindFirstObjectByType<VillagePrototype>();
            Assert.That(reopened.State.Gold, Is.EqualTo(31));
            Assert.That(reopened.Hud.IsDialogueOpen, Is.True);
            Assert.That(reopened.Hud.CurrentDialogue.Line, Is.EqualTo(resumeLine));
            Assert.That(reopened.ClockPauses.IsPaused, Is.True);
            Assert.That(File.ReadAllBytes(oldSave), Is.EqualTo(original));
            Assert.That(Directory.GetFiles(VillageSaveStore.WorldFolder, "*.corrupt-*"), Is.Empty);
        }

        [UnityTest]
        public IEnumerator UnreadableWorldReturnsToTheMenuWithoutReplacingEitherRecord()
        {
            string title = AssetRoot + "Scenes/MainMenu.unity";
            yield return SceneManager.LoadSceneAsync(title, LoadSceneMode.Single);
            var world = LocalWorld.New();
            var profile = PortableCharacter.New();
            var session = VillageSession.Instance;
            session.SinglePlayer(world, profile);
            yield return Until(() => Object.FindFirstObjectByType<VillagePrototype>()?.State != null, 12f);
            Assert.That(Object.FindFirstObjectByType<VillagePrototype>().SaveGame(true), Is.True);
            session.ReturnToMenu();
            yield return Until(() => SceneManager.GetActiveScene().path == title, 10f);
            var record = JsonUtility.FromJson<CampaignRecord>(File.ReadAllText(world.FilePath));
            record.profiles.Single().character.nourishment = 2;
            string primary = JsonUtility.ToJson(record);
            string backup = JsonUtility.ToJson(record, true);
            File.WriteAllText(world.FilePath, primary);
            File.WriteAllText(world.FilePath + ".bak", backup);
            for (int i = 0; i < 2; i++)
                LogAssert.Expect(LogType.Warning, "Workerborn could not read a world record: Invalid nourishment: 2.");
            LogAssert.Expect(LogType.Error, "Workerborn could not start the session: Both world records are unreadable.");
            var oldMenu = Object.FindFirstObjectByType<FrontEndMenu>();
            session.SinglePlayer(world, profile);
            yield return Until(() => oldMenu == null && Object.FindFirstObjectByType<FrontEndMenu>() != null, 15f);
            scene = SceneManager.GetActiveScene();
            Assert.That(session.Busy || session.HasLocalWorld, Is.False);
            Assert.That(session.MenuMessage, Does.Contain("저장 기록"));
            Assert.That(File.ReadAllText(world.FilePath), Is.EqualTo(primary));
            Assert.That(File.ReadAllText(world.FilePath + ".bak"), Is.EqualTo(backup));
        }

        [UnityTest]
        public IEnumerator RefugeesWithoutABuiltShelterReserveSeparateGroundSleepingPlaces()
        {
            yield return SceneManager.LoadSceneAsync(AssetRoot + "Scenes/RefugeeCamp.unity", LoadSceneMode.Single);
            scene = SceneManager.GetActiveScene();
            yield return null;
            var game = Object.FindFirstObjectByType<VillagePrototype>();
            yield return Until(() => !game.IsWorldTransitioning, 5f);
            yield return RejoinRefugees(game);
            Assert.That(game.State.TryGetQuestWalk(game.State.Rules.Story.campArrivalQuestId, out var arrival), Is.True);
            Assert.That(game.State.PassQuestWalkCheckpoint(arrival, 0, partyArrived: true, requirementsMet: true), Is.True);
            Assert.That(game.PerformWorld(CampaignAction.AcceptCampWork, game.CampLeader.Definition.Id), Is.True);
            game.Hud.CloseDialogue();
            Assert.That(game.State.FacilityAt("refugee-shelter"), Is.Null);
            LightCamp(game);
            var residents = game.Interactables.Where(npc => npc.Routine != null).Select(npc => npc.GetComponent<HarvestWorker>()).ToArray();
            Assert.That(residents.Length, Is.EqualTo(3));
            AdvanceTo(60);
            yield return Until(() => residents.All(resident => resident.IsGroundSleeping), 25f);
            var leader = game.CampLeader;
            var sleepingResident = residents.Select(resident => resident.GetComponent<VillageInteractable>()).First(npc => npc != leader);
            Assert.That(game.CanWakeResident(sleepingResident), Is.True);
            var actions = new List<WorldContextAction>();
            sleepingResident.AddContextActions(game, actions);
            Assert.That(actions.Any(action => action.Label == "깨우기"), Is.True);
            game.Hud.OpenDialogue(sleepingResident);
            Assert.That(game.Hud.IsDialogueOpen, Is.False);
            Assert.That(game.StartConversation(game.Worker, sleepingResident), Is.Null);
            for (int i = 0; i < residents.Length; i++)
            {
                Assert.That(residents[i].Action, Is.Not.EqualTo(WorkerAction.Sitting));
                Assert.That(residents[i].TryRestFootprint(out Vector3 first, out float firstRadius), Is.True);
                for (int j = i + 1; j < residents.Length; j++)
                {
                    Assert.That(residents[j].TryRestFootprint(out Vector3 second, out float secondRadius), Is.True);
                    Vector3 delta = first - second;
                    Assert.That(NpcRestPolicy.FootprintsOverlap(delta.x * delta.x + delta.z * delta.z, firstRadius, secondRadius), Is.False);
                }
            }
            var sleeper = sleepingResident.GetComponent<HarvestWorker>();
            Assert.That(sleepingResident.Routine.WakeForVisitor(), Is.True);
            Assert.That(sleeper.IsWaking, Is.True);
            Assert.That(game.StartConversation(game.Worker, sleepingResident), Is.Null);
            yield return Until(() => !sleeper.IsResting, 8f);
            var conversation = game.StartConversation(game.Worker, sleepingResident);
            Assert.That(conversation, Is.Not.Null);
            conversation.End();
            AdvanceTo(420);
            yield return Until(() => residents.All(resident => !resident.IsResting), 8f);

            void AdvanceTo(int minute)
            {
                var state = game.State;
                state.AdvanceTime((float)((VillageCalendar.NextOccurrence(state.WorldMinute, state.Day, minute) -
                    state.WorldMinute) / state.Rules.MinutesPerSecond));
            }
        }

        [UnityTest]
        public IEnumerator VesselContentsCanBeShownImmediatelyAfterAttachment()
        {
            var settings = Load<VillageSettings>("Data/RefugeeCampSettings.asset");
            worldRoot = new GameObject("Vessel models");
            foreach (string id in new[] { ItemIds.WaterJug, ItemIds.Pot, ItemIds.Ladle })
            {
                var item = settings.FindItem(id);
                var model = Object.Instantiate(item.WorldPrefab, worldRoot.transform);
                model.SetActive(id != ItemIds.Ladle);
                var fill = VesselFill.Attach(model, item, settings.VesselLiquid);
                Assert.That(fill, Is.Not.Null, id);
                var renderer = fill.GetComponent<MeshRenderer>();
                int capacity = item.ToSpec().CapacityMl;
                fill.Show(VesselContents.Water, capacity, capacity);
                Assert.That(renderer.enabled && renderer.HasPropertyBlock(), Is.True, id);
                if (id == ItemIds.WaterJug)
                {
                    Assert.That(fill.Surface.y, Is.LessThan(fill.Rim.y));
                    Assert.That(model.GetComponentsInChildren<MeshRenderer>().Any(r => r.name.Contains("handle")), Is.True);
                    var mesh = fill.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(mesh.bounds.size.y, Is.LessThan(.0001f));
                    float full = fill.Surface.y;
                    fill.Show(VesselContents.Water, capacity / 2, capacity);
                    yield return Until(() => fill.Surface.y < full && mesh.bounds.extents.x < item.VesselProfile.w, 2);
                }
                else Assert.That(fill.Surface, Is.EqualTo(fill.Rim), id);
                fill.Show(VesselContents.Water, 0, capacity);
                yield return Until(() => !renderer.enabled, 2);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator SolidPiecesShrinkAboveRisingLiquidAndDisappearAfterMelting()
        {
            var settings = Load<VillageSettings>("Data/RefugeeCampSettings.asset");
            var item = settings.FindItem(ItemIds.Pot);
            worldRoot = Object.Instantiate(item.WorldPrefab);
            var fill = VesselFill.Attach(worldRoot, item, settings.VesselLiquid);
            var surface = fill.GetComponent<MeshRenderer>();
            int Chunks() => fill.GetComponentsInChildren<MeshRenderer>().Count(r => r != surface && r.enabled);
            fill.ShowSnow(300, 0, 2400);
            var first = fill.transform.GetChild(0);
            float original = first.localScale.x, bottom = fill.Surface.y;
            Assert.That(surface.enabled, Is.False);
            fill.ShowSnow(100, 200, 2400);
            yield return Until(() => surface.enabled && fill.Surface.y > bottom, 2);
            Assert.That(first.localScale.x, Is.LessThan(original));
            Assert.That(Chunks(), Is.GreaterThan(0));
            fill.Show(VesselContents.Water, 300, 2400);
            Assert.That(Chunks(), Is.Zero);

            var order = SettlementStory.Chapter(2).Single(o => o.Id == Milestone.MeltCopper);
            var batch = new StationBatch { index = 1, splitMask = 1 };
            fill.ShowMetal(new MetalCharge(order, batch, 29, 1), 0);
            yield return Until(() => !surface.enabled, 2);
            Assert.That(Chunks(), Is.EqualTo(5));
            fill.ShowMetal(new MetalCharge(order, batch, 48, 1), 0);
            yield return Until(() => surface.enabled, 2);
            Assert.That(Chunks(), Is.EqualTo(2));
            fill.ShowMetal(new MetalCharge(order, batch, 55, 1), 0);
            Assert.That(Chunks(), Is.Zero);
            Assert.That(surface.enabled, Is.True);
        }

        private static readonly string[] ReunionResidents = { "campcook", "campwoodcutter", "camphunter" };

        [UnityTest]
        public IEnumerator ClickingARefugeeStopsShortAndStartsTheGuidesWalk([ValueSource(nameof(ReunionResidents))] string residentId)
        {
            yield return SceneManager.LoadSceneAsync(AssetRoot + "Scenes/RefugeeCamp.unity", LoadSceneMode.Single);
            scene = SceneManager.GetActiveScene();
            var game = Object.FindFirstObjectByType<VillagePrototype>();
            yield return RejoinRefugees(game, clickResident: residentId);
            var dialogue = game.Hud.CurrentDialogue;
            Assert.That(dialogue.Partner, Is.SameAs(game.CampLeader.GetComponent<HarvestWorker>()));
            Assert.That(dialogue.WalkQuest, Is.SameAs(game.Settings.CampArrivalQuest));
            Assert.That(game.Hud.DialogueStartedInReach, Is.True);
            yield return Until(() => dialogue.Partner.IsWalking && game.Worker.IsWalking, 3f);
            Assert.That(game.Hud.CurrentDialogue, Is.SameAs(dialogue));
        }

        private static IEnumerator ClickRefugee(VillagePrototype game, VillageInteractable contact)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                contact.RequestInteraction(game.Worker);
                yield break;
            }

            var mouse = InputSystem.AddDevice<Mouse>();
            var camera = game.WorldCamera;
            game.CameraRig.enabled = false;
            try
            {
                Vector3 center = contact.TargetCenter;
                camera.transform.position = center + new Vector3(0, 1.8f, -3f);
                camera.transform.LookAt(center);
                game.Targeting.InvalidatePicking();
                Vector2 pixel = camera.WorldToScreenPoint(center);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel });
                yield return Until(() => game.Targeting.CurrentTarget == contact, 3f);
                Assert.That(game.Targeting.CursorKind, Is.EqualTo(InteractionCursor.Talk));
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel, buttons = 1 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = pixel });
                yield return null;
            }
            finally
            {
                game.CameraRig.enabled = true;
                InputSystem.RemoveDevice(mouse);
            }
        }

        private static IEnumerator RejoinRefugees(VillagePrototype game, bool onFoot = false, bool walkRoad = false,
            string clickResident = null)
        {
            yield return Until(() => !game.IsWorldTransitioning, 6f);
            yield return null;
            Assert.That(game.Hud.CurrentDialogue, Is.Null);
            Assert.That(game.State.Opening, Is.EqualTo(WalkOpening.LookAround));
            Assert.That(game.QuestStatus(VillageQuestPage.CampWork), Is.EqualTo(QuestProgressStatus.Inactive));
            Assert.That(game.Hud.GetComponentInChildren<TutorialFocus>().Caption.text, Does.Contain("둘러보기"));
            var leader = game.CampLeader.GetComponent<HarvestWorker>();
            Assert.That(game.Worker.InReach(leader.StandingPosition, 45f), Is.False);
            Assert.That(game.Worker.InReach(leader.StandingPosition, 62f), Is.True);
            Assert.That(game.Targeting.CanPointAt(game.CampLeader), Is.False);
            Assert.That(game.StoryRelic.gameObject.activeSelf, Is.True);
            Assert.That(game.StoryRelic.InteractionVerbFor(game.Worker), Is.EqualTo("살펴보기"));
            Assert.That(game.State.CanMakeWish, Is.False);
            Assert.That(game.Worker.AcceptsDirectMovement, Is.True);
            var camera = game.CameraRig;
            camera.RotateBy(Vector2.right * 4);
            Assert.That(game.State.Opening, Is.EqualTo(WalkOpening.LookAround));
            camera.RotateBy(Vector2.right * 110);
            camera.RotateBy(Vector2.left * 114);
            yield return null;
            Assert.That(game.State.Opening, Is.EqualTo(WalkOpening.Rejoin));
            Assert.That(game.Hud.CurrentDialogue, Is.Null);
            Assert.That(game.QuestTrackingTarget(VillageQuestPage.CampWork), Is.SameAs(game.CampLeader));
            Assert.That(game.Hud.transform.Find("Quest update/Next objective").GetComponent<TMP_Text>().text,
                Is.EqualTo("모이라에게 돌아가기"));
            Assert.That(game.Hud.GetComponentInChildren<TutorialFocus>().Caption.text, Does.Contain("이동").And.Not.Contain("모이라"));
            Assert.That(leader.Action, Is.EqualTo(WorkerAction.Idle));
            var opening = game.Settings.CampArrivalQuest.WalkAndTalk.CheckpointAt(0);
            var start = game.Worker.StandingPosition;
            Assert.That(game.TrailHeading(start, game.CampLeader).normalized.x, Is.LessThan(-.7f));
            Assert.That(game.State.TryGetQuestWalk(game.State.Rules.FirstWalkId, out var before) && !before.greeted, Is.True);
            var waypoints = opening.Approach;
            var meeting = waypoints[waypoints.Length - 1];
            Assert.That(leader.InReach(game.SurfacePosition(meeting.x, meeting.y), .2f), Is.True,
                "A resident's collision box must not force them off their authored meeting point.");
            for (int i = walkRoad ? 1 : waypoints.Length - 2; i < waypoints.Length - 1; i++)
            {
                var point = game.SurfacePosition(waypoints[i].x, waypoints[i].y);
                Assert.That(game.Worker.TryGetReachablePoint(point, 0f, out var pathPoint), Is.True, $"Bend {i}");
                if (walkRoad)
                {
                    game.Worker.CommandMove(pathPoint);
                    float travel = Vector3.Distance(game.Worker.StandingPosition, point) / SoftGround.MaxMeanSpeed;
                    yield return Until(() => game.Worker.InReach(point, .45f), travel + 4f);
                }
                else Assert.That(game.Worker.WarpTo(pathPoint), Is.True);
            }
            yield return Until(() => game.State.TryGetQuestWalk(game.State.Rules.FirstWalkId, out var joined) && joined.greeted, 2f);
            Assert.That(game.Hud.CurrentDialogue, Is.Null);
            Assert.That(game.Targeting.CanPointAt(game.CampLeader), Is.True);
            var orbit = camera.CaptureOrbit();
            camera.BlendOrbit(orbit, new VillageCameraRig.OrbitPose(225f, orbit.Pitch, orbit.Distance), 1f);
            if (onFoot)
                game.Worker.CommandMove(leader.StandingPosition + Vector3.forward * (game.CampLeader.InteractionDistance * .65f),
                    walk: false, precise: true);
            else if (clickResident != null)
            {
                var contact = game.QuestResident(clickResident).GetComponent<VillageInteractable>();
                yield return ClickRefugee(game, contact);
                Assert.That(game.Worker.IsInteractingWith(contact), Is.True, "The click must not become a ground move.");
            }
            else
                game.CampLeader.RequestInteraction(game.Worker);
            yield return Until(() => game.PresentedWalk != null, 9f);
            foreach (string id in ReunionResidents)
                Assert.That(game.Worker.InReach(game.QuestResident(id).StandingPosition, .6f), Is.False, id);
            yield return null;
            Assert.That(game.State.Opening, Is.EqualTo(WalkOpening.None));
            Assert.That(game.Hud.GetComponentInChildren<TutorialFocus>(), Is.Null);
        }

        [Test]
        public void PartyPaceFollowsTheRemainingRouteAndIgnoresDetours()
        {
            var corners = new[] { Vector3.zero, Vector3.forward * 5, new Vector3(8, 0, 5) };
            Assert.That(VillagePrototype.DistanceAhead(corners, new Vector3(4, 0, 5)), Is.EqualTo(9f).Within(.01f));
            Assert.That(VillagePrototype.DistanceAhead(corners, Vector3.back), Is.Zero);
            Assert.That(VillagePrototype.DistanceAhead(corners, new Vector3(4, 0, 1)), Is.Zero);
            Assert.That(VillagePrototype.DistanceAhead(corners, Vector3.forward * 9), Is.Zero);
        }

        private static IEnumerator CheckSnowSteps(HarvestWorker traveler)
        {
            var motion = traveler.GetComponent<WorkerAnimation>();
            float stationary = 0f;
            int pushes = 0;
            float deadline = Time.time + 4f;
            while (pushes < 2 && Time.time < deadline)
            {
                var from = traveler.StandingPosition;
                yield return null;
                if (Time.deltaTime <= 0f) continue;
                if (!traveler.FeetSinking || !traveler.IsWalking || !motion.HighStepping)
                {
                    stationary = 0f;
                    continue;
                }
                float pace = traveler.MeanTravelSpeed;
                Assert.That(pace, Is.InRange(.01f, SoftGround.MaxMeanSpeed));
                Assert.That(motion.WalkRate, Is.EqualTo(pace / SoftGround.MaxMeanSpeed).Within(.01d));
                // Check actual horizontal progress, not just the agent's speed setting.
                float speed = Vector3.ProjectOnPlane(traveler.StandingPosition - from, Vector3.up).magnitude / Time.deltaTime;
                if (speed < .01f)
                    stationary += Time.deltaTime;
                else if (speed > pace * 1.35f)
                {
                    if (stationary >= .15f) pushes++;
                    stationary = 0f;
                }
            }
            Assert.That(pushes, Is.EqualTo(2), "Both feet must alternate between planting and advancing.");
        }

        [UnityTest]
        public IEnumerator DeepSnowPreventsRunningEvenWhenSteeringAheadOfTheParty()
        {
            yield return SceneManager.LoadSceneAsync(AssetRoot + "Scenes/RefugeeCamp.unity", LoadSceneMode.Single);
            scene = SceneManager.GetActiveScene();
            var game = Object.FindFirstObjectByType<VillagePrototype>();
            AssertSinglePlayerModel(game.PlayerActor);
            yield return RejoinRefugees(game, onFoot: true);
            var leader = game.CampLeader.GetComponent<HarvestWorker>();
            yield return Until(() => leader.IsWalking, 2f);
            var agent = leader.GetComponent<UnityEngine.AI.NavMeshAgent>();
            Vector3 destination = agent.destination;
            game.Worker.CommandMove(Vector3.MoveTowards(leader.StandingPosition, destination, 6f));
            yield return Until(() => game.Worker.IsWalking && game.Worker.GetComponent<WorkerAnimation>().HighStepping, 3f);
            Assert.That(game.Worker.FeetSinking && leader.FeetSinking, Is.True);
            Assert.That(leader.MeanTravelSpeed, Is.LessThanOrEqualTo(SoftGround.MaxMeanSpeed));
            Assert.That(agent.destination, Is.EqualTo(destination));
            Assert.That(game.Hud.CurrentDialogue.PlayerSteering, Is.True);
            Assert.That(game.RunningWithParty(game.Worker), Is.False);
            yield return CheckSnowSteps(game.Worker);
            yield return Until(() => leader.IsWalking && !game.RunningWithParty(leader), 4f);
            Assert.That(game.Hud.CurrentDialogue.WalkQuest, Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator RefugeeWalkAcceptsSteeringAndPinsTheCurrentSpeakerToTheCameraEdge()
        {
            yield return SceneManager.LoadSceneAsync(AssetRoot + "Scenes/RefugeeCamp.unity", LoadSceneMode.Single);
            scene = SceneManager.GetActiveScene();
            var game = Object.FindFirstObjectByType<VillagePrototype>();
            yield return Until(() => !game.IsWorldTransitioning, 6f);
            yield return RejoinRefugees(game);
            var worker = game.Worker;
            var dialogue = game.Hud.CurrentDialogue;
            var camera = game.WorldCamera;
            float originalDistance = game.CameraRig.Distance;
            game.CameraRig.ZoomBy(-1f);
            yield return null;
            Assert.That(game.CameraRig.Distance, Is.GreaterThan(originalDistance));
            Assert.That(Vector3.Distance(camera.transform.position, worker.StandingPosition), Is.GreaterThan(6f));
            game.CameraRig.ZoomBy(1f);
            var tracker = game.Hud.GetComponentInChildren<QuestProgressView>();
            Assert.That(tracker.GetComponentsInChildren<TMP_Text>().Any(label => label.text.Contains("안전한 곳으로 피난하기")), Is.True);
            Assert.That(tracker.GetComponentsInChildren<TMP_Text>().Any(label => label.text.Contains("모이라를 따라가며 대화하기")), Is.True);
            var names = game.Hud.GetComponentInChildren<PickupNames>();
            Assert.That(names.GetComponent<CanvasGroup>()?.alpha ?? 1f, Is.Positive);
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                var start = worker.StandingPosition;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                yield return CheckSnowSteps(worker);
                yield return Until(() => Vector3.Dot(worker.StandingPosition - start, camera.transform.right) > .25f, 2f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return Until(() => worker.Action == WorkerAction.Idle, 2f);
                var stopped = worker.StandingPosition;
                yield return new WaitForSeconds(.4f);
                Assert.That(worker.InReach(stopped, .05f), Is.True);
                Assert.That(game.Hud.CurrentDialogue, Is.SameAs(dialogue));

                // Route a real click through the restricted world input path.
                Vector2 cursor = default;
                Vector3 destination = default;
                bool found = false;
                foreach (float side in new[] { .7f, .3f, .8f, .2f })
                {
                    cursor = camera.ViewportToScreenPoint(new Vector3(side, .23f));
                    if (game.Targeting.UiAt(cursor) != null || !game.Targeting.TryMovementPoint(cursor, out destination) ||
                        worker.InReach(destination, .5f) || !worker.TryGetReachablePoint(destination, 0f, out _)) continue;
                    found = true;
                    break;
                }
                Assert.That(found, Is.True, "Expected clear ground near the moving party.");
                InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor, buttons = 1 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = cursor });
                float travel = Vector3.Distance(worker.StandingPosition, destination) / SoftGround.MaxMeanSpeed;
                yield return Until(() => worker.InReach(destination, .3f) && worker.Action == WorkerAction.Idle, travel + 3f);
                Assert.That(game.Hud.CurrentDialogue, Is.SameAs(dialogue));
                Assert.That(game.Worker.AcceptsDirectMovement, Is.True);

                Assert.That(worker.DialogueFollowTarget, Is.SameAs(game.CampLeader));
                Assert.That(game.Targeting.CanPointAt(game.CampLeader), Is.True);
                Assert.That(game.CampLeader.InteractionVerbFor(worker), Is.EqualTo("함께 걷기"));
                game.CampLeader.RequestInteraction(worker);
                Assert.That(game.Hud.CurrentDialogue, Is.SameAs(dialogue));
                Assert.That(dialogue.PlayerSteering, Is.False);
                Assert.That(worker.DialogueFollowTarget, Is.Null);

                var kieran = game.QuestResident("campwoodcutter");
                yield return Until(() => dialogue.LineActor == kieran && kieran.IsCollapsed && !dialogue.WalkLineBlocked, 65f);
                var panel = Object.FindFirstObjectByType<ConversationWindowView>();
                var subject = kieran.GetComponent<VillageInteractable>();
                game.CameraRig.enabled = false;
                foreach (float side in new[] { 1f, -1f })
                {
                    // Right and in front, then left and behind the lens.
                    camera.transform.SetPositionAndRotation(subject.NamePosition - new Vector3(10f, 0f, 1f) * side,
                        Quaternion.identity);
                    yield return null;
                    float edge = (game.Hud.CanvasRect.rect.width - panel.Rect.rect.width) * .5f - 10f;
                    Assert.That(panel.Rect.anchoredPosition.x, Is.EqualTo(side * edge).Within(.5f));
                }
                Assert.That(panel.TryAdvancePage(), Is.False);
                yield return Until(() => dialogue.LineActor == dialogue.Partner, 8f);
                Assert.That(game.Hud.CurrentDialogue, Is.SameAs(dialogue));
                Assert.That(dialogue.LineActor, Is.SameAs(dialogue.Partner));
            }
            finally
            {
                game.CameraRig.enabled = true;
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
            }
        }

        [UnityTest]
        public IEnumerator RefugeesReceiveCareUntilTheFirstMorning()
        {
            yield return SceneManager.LoadSceneAsync(AssetRoot + "Scenes/RefugeeCamp.unity", LoadSceneMode.Single);
            scene = SceneManager.GetActiveScene();
            yield return null;
            var game = Object.FindFirstObjectByType<VillagePrototype>();
            Assert.That(game, Is.Not.Null);
            Assert.That(game.State.Rules.MapId, Is.EqualTo("refugee_camp"));
            Assert.That(game.Interactables.Count, Is.EqualTo(4)); // three refugees + the relic
            Assert.That(game.BuildPlots.Count(), Is.EqualTo(2)); // two future-era plots
            Assert.That(game.State.Journey, Is.EqualTo(SoulJourney.Refugee));
            Assert.That(game.State.Date.Season, Is.EqualTo(VillageSeason.Samhain));
            Assert.That(game.State.Date.DayOfSeason, Is.EqualTo(8));
            Assert.That(game.State.Date.IsFestival, Is.False);
            Assert.That(game.State.Minute, Is.EqualTo(780f).Within(1f));
            Assert.That(game.WeatherName, Is.EqualTo("눈보라"));
            Assert.That(game.State.Rules.FindFacility("potato_field"), Is.Not.Null);
            Assert.That(game.RebirthArea.Guide.GetComponent<CharacterActor>().Animator, Is.Not.Null);
            Assert.That(game.State.IsSkillLearned(SkillId.SoulGrowth), Is.False);
            Assert.That(game.State.FacilityAt("refugee-shelter"), Is.Null);
            Assert.That(game.State.FacilityAt("camp-kitchen"), Is.Null);
            Assert.That(game.PerformWorld(CampaignAction.AcceptCampWork, game.CampLeader.Definition.Id), Is.False);
            yield return RejoinRefugees(game, walkRoad: true);
            Assert.That(game.AvailableQuestWalk(game.CampLeader), Is.Not.Null);
            Assert.That(game.RelatedQuests(game.CampLeader).Any(quest => quest.Mark == QuestNpcMark.Available), Is.False);
            Assert.That(game.Hud.CurrentDialogue?.WalkQuest?.Kind, Is.EqualTo(QuestKind.CampArrival));
            var weather = game.WeatherVisibility;
            Assert.That(weather.Range, Is.GreaterThan(0f));
            Assert.That(weather.Snow, Is.True);
            var startMinute = game.State.WorldMinute;
            var conversation = game.Hud.CurrentDialogue;
            var openingLine = conversation.Line;
            yield return Until(() => game.Hud.CurrentDialogue?.Line != openingLine, 12f);
            Assert.That(game.PresentedWalk, Is.Not.Null);
            var dialogue = Object.FindFirstObjectByType<ConversationWindowView>();
            var leader = game.CampLeader.GetComponent<HarvestWorker>();
            var kieran = game.QuestResident("campwoodcutter");
            var nieve = game.QuestResident("camphunter");
            var trail = game.PresentedWalk.CheckpointAt(0);
            Vector3 Stop(int index)
            {
                Vector2 point = trail.Trail[trail.Rescues[index].trailStop];
                return game.SurfacePosition(point.x, point.y);
            }
            Assert.That(kieran.IsCollapsed || nieve.IsCollapsed, Is.False);
            // Crossing a trail marker, not clicking a response, advances speech.
            Assert.That(dialogue.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "다음"), Is.False);
            yield return Until(() => conversation.LineActor == kieran && kieran.IsCollapsed && !conversation.WalkLineBlocked, 65f);
            Assert.That(kieran.InReach(Stop(0), 2.1f), Is.True);
            Assert.That(leader.Passenger, Is.Null);
            Assert.That(nieve.IsCollapsed, Is.False);
            Assert.That(dialogue.TryAdvancePage(), Is.False);
            yield return Until(() => conversation.LineActor == leader && leader.Passenger == kieran, 15f);
            yield return Until(() => conversation.LineActor == nieve && nieve.IsCollapsed && !conversation.WalkLineBlocked, 70f);
            Assert.That(nieve.InReach(Stop(1), 2.1f), Is.True);
            Assert.That(game.WaitingForPassenger, Is.False);
            Assert.That(game.Hud.transform.Find("Quest update")?.gameObject.activeSelf, Is.Not.True);
            Assert.That(dialogue.TryAdvancePage(), Is.False);
            yield return Until(() => game.WaitingForPassenger, 15f);
            yield return null;
            Assert.That(conversation.LineActor, Is.SameAs(leader));
            Assert.That(dialogue.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "다음"), Is.False);
            Assert.That(dialogue.TryAdvancePage(), Is.False);
            var tracker = game.Hud.GetComponentInChildren<QuestProgressView>();
            Assert.That(tracker.GetComponent<CanvasGroup>()?.alpha ?? 1f, Is.Positive);
            Assert.That(tracker.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("쓰러진 니브를 업어주기")), Is.True);
            var update = game.Hud.transform.Find("Quest update").GetComponent<CanvasGroup>();
            Assert.That(update.blocksRaycasts, Is.False);
            Assert.That(UpdateLine("Quest update heading"), Is.EqualTo("안전한 곳으로 피난하기"));
            Assert.That(UpdateLine("Next objective"), Is.EqualTo("쓰러진 니브를 업어주기"));
            Assert.That(leader.Passenger, Is.SameAs(kieran));
            Assert.That(game.State.CampArrivalComplete, Is.False);
            yield return Until(() => !update.gameObject.activeSelf, 6f);
            tracker.Refresh();
            Assert.That(update.gameObject.activeSelf, Is.False, "Refreshing the same task must not repeat the notice.");
            var beforeDetour = game.Worker.StandingPosition;
            string pausedLine = conversation.Line;
            // Backtrack along the valley far enough to lose the speaker.
            Assert.That(game.Worker.TryGetReachablePoint(Stop(0), 0f, out var detour), Is.True);
            Assert.That(game.Worker.WarpTo(detour), Is.True);
            yield return Until(() => game.CurrentWalkTask == VillagePrototype.WalkTask.Return &&
                update.gameObject.activeSelf && UpdateLine("Next objective") == "일행에게 돌아가기", 2f);
            Assert.That(game.TryGetQuestWalkObjective(VillageQuestPage.CampWork, out var regroup, out var guide), Is.True);
            Assert.That(regroup.Text, Is.EqualTo("일행에게 돌아가기"));
            Assert.That(guide, Is.SameAs(game.CampLeader));
            Assert.That(conversation.WalkLineBlocked, Is.True);
            Assert.That(game.Worker.WarpTo(beforeDetour), Is.True);
            yield return Until(() => game.CurrentWalkTask == VillagePrototype.WalkTask.Lift &&
                update.gameObject.activeSelf && UpdateLine("Next objective") == "쓰러진 니브를 업어주기", 2f);
            Assert.That(conversation.Line, Is.EqualTo(pausedLine));
            var patient = game.Interactables.Single(n => game.IsCarryTarget(n));
            Assert.That(game.Targeting.CanPointAt(patient), Is.True);
            Assert.That(patient.InteractionVerbFor(game.Worker), Is.EqualTo("업기"));
            Assert.That(patient.CursorFor(game.Worker), Is.EqualTo(InteractionCursor.PickUp));
            var fallen = patient.GetComponent<HarvestWorker>();
            patient.RequestInteraction(game.Worker);
            yield return Until(() => game.Worker.Passenger != null, 12f);
            Assert.That(game.Worker.ChangingCarry, Is.True);
            Assert.That(fallen.CarriedUnconscious, Is.True);
            yield return Until(() => game.Worker.CarryPhase >= .35f, 3f);
            Assert.That(update.gameObject.activeSelf, Is.False);
            var liftBubble = game.Hud.GetComponentInChildren<SkillBalloonView>(true);
            liftBubble.GetComponent<Button>().onClick.Invoke();
            yield return Until(() => game.WaitingForPassenger && fallen.IsCollapsed, 4f);
            yield return null;
            Assert.That(UpdateLine("Next objective"), Does.StartWith("쓰러진 니브를 업어주기"));
            Assert.That(game.Worker.Passenger, Is.Null);
            Assert.That(game.PresentedWalk, Is.Not.Null);
            patient.RequestInteraction(game.Worker);
            yield return Until(() => game.Worker.Passenger == fallen && !game.Worker.ChangingCarry, 6f);
            yield return null;
            Assert.That(UpdateLine("Next objective"), Is.EqualTo("모이라를 따라가며 대화하기"));
            VillageFlowTests.CheckPiggybackPose(game.Worker);
            VillageFlowTests.CheckPiggybackPose(leader);
            Assert.That(liftBubble.gameObject.activeInHierarchy, Is.True);
            var canvas = game.Hud.CanvasRect;
            float BubbleGap()
            {
                float Top(HarvestWorker actor)
                {
                    var head = game.WorldCamera.WorldToScreenPoint(actor.ConversationNamePosition);
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, head, null, out var local);
                    return local.y;
                }
                return liftBubble.Rect.anchoredPosition.y + canvas.rect.yMin - Mathf.Max(Top(game.Worker), Top(fallen));
            }
            var visibleSpeech = game.Hud.GetComponentsInChildren<SpeechBubbleView>().Where(b => b.LineActor == game.Worker).ToArray();
            if (visibleSpeech.Length == 0)
                Assert.That(BubbleGap(), Is.InRange(-5f, 50f));
            foreach (var speech in visibleSpeech)
            {
                var bounds = speech.Rect.rect;
                bounds.yMin -= speech.SpaceBelow;
                bounds.yMax += speech.SpaceAbove;
                var min = speech.Rect.InverseTransformPoint(liftBubble.Rect.TransformPoint(liftBubble.Rect.rect.min));
                var max = speech.Rect.InverseTransformPoint(liftBubble.Rect.TransformPoint(liftBubble.Rect.rect.max));
                Assert.That(bounds.Overlaps(Rect.MinMaxRect(min.x, min.y, max.x, max.y)), Is.False);
            }
            Assert.That(liftBubble.Icon.sprite, Is.SameAs(game.Hud.Library.PutDownIcon));
            Assert.That(liftBubble.Icon.sprite, Is.Not.Null);
            // Hold the camera still and pass a different speaker right over the button.
            var placeSkill = typeof(VillageHud).GetMethod("PositionSkillBubble", BindingFlags.Instance | BindingFlags.NonPublic);
            void PlaceSkill() => placeSkill.Invoke(game.Hud, new object[] { game.Worker });
            PlaceSkill();
            var cancelAt = liftBubble.Rect.anchoredPosition;
            var passing = Object.Instantiate(game.Hud.Library.SpeechBubble, canvas);
            passing.Bind(game.Hud, passing.Rect, () => { }, true);
            passing.gameObject.SetActive(true);
            // Make the entire passing panel interactive to exercise the worst overlap.
            passing.Backdrop.raycastTarget = true;
            passing.Rect.position = liftBubble.Rect.position;
            passing.Rect.sizeDelta = new Vector2(260, 82);
            passing.LineActor = leader;
            PlaceSkill();
            Assert.That(liftBubble.Rect.anchoredPosition, Is.EqualTo(cancelAt));
            Assert.That(liftBubble.Rect.GetSiblingIndex(), Is.GreaterThan(passing.Rect.GetSiblingIndex()));
            Canvas.ForceUpdateCanvases();
            var click = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, liftBubble.Rect.TransformPoint(liftBubble.Rect.rect.center))
            };
            var hits = new List<UnityEngine.EventSystems.RaycastResult>();
            game.Hud.GetComponent<GraphicRaycaster>().Raycast(click, hits);
            Assert.That(hits.Any(hit => hit.gameObject == passing.Backdrop.gameObject), Is.True);
            Assert.That(hits[0].gameObject.GetComponentInParent<SkillBalloonView>(), Is.SameAs(liftBubble));
            passing.LineActor = game.Worker;
            PlaceSkill();
            Assert.That(liftBubble.Rect.anchoredPosition, Is.Not.EqualTo(cancelAt));
            passing.gameObject.SetActive(false);
            Object.Destroy(passing.gameObject);
            PlaceSkill();
            Assert.That(game.Targeting.CanPointAt(patient), Is.False);
            Assert.That(game.Targeting.CanPointAt(kieran.GetComponent<VillageInteractable>()), Is.False);
            Assert.That(liftBubble.GetComponent<UiHoverHint>(), Is.Null);
            liftBubble.OnPointerEnter(null);
            var mark = liftBubble.transform.Find("Cancel mark");
            Assert.That(mark.gameObject.activeSelf, Is.True);
            Assert.That(liftBubble.Icon.enabled, Is.True);
            Assert.That(liftBubble.Icon.sprite, Is.SameAs(game.Hud.Library.PutDownIcon));
            var strokes = mark.GetComponentsInChildren<Image>();
            Assert.That(strokes.Length, Is.EqualTo(2));
            Assert.That(strokes.All(s => s.color.r > s.color.g && s.color.a > 0 && s.color.a < 1 && !s.raycastTarget), Is.True);
            liftBubble.OnPointerExit(null);
            Assert.That(mark.gameObject.activeSelf, Is.False);

            // A patient dropped outside speech range must still be reachable
            // through the restricted interaction path, even after regrouping.
            var rejoin = game.Worker.StandingPosition;
            Assert.That(game.Worker.WarpTo(detour), Is.True);
            yield return Until(() => game.CurrentWalkTask == VillagePrototype.WalkTask.Return, 2f);
            game.Worker.LeavePiggyback();
            yield return Until(() => game.Worker.Passenger == null && game.IsCarryTarget(patient), 8f);
            var dropped = game.Worker.StandingPosition;
            Assert.That(game.CurrentWalkTask, Is.EqualTo(VillagePrototype.WalkTask.Lift));
            Assert.That(game.Worker.WarpTo(rejoin), Is.True);
            yield return null;
            Assert.That(game.IsCarryTarget(patient), Is.True);
            Assert.That(game.Worker.WarpTo(dropped), Is.True);
            yield return Until(() => game.IsCarryTarget(patient) && game.Targeting.CanPointAt(patient), 3f);
            patient.RequestInteraction(game.Worker);
            yield return Until(() => game.Worker.Passenger == fallen && !game.Worker.ChangingCarry, 8f);
            Assert.That(game.Worker.WarpTo(rejoin), Is.True);
            yield return null;
            if (game.Worker.DialogueFollowTarget != null) game.CampLeader.RequestInteraction(game.Worker);

            yield return Until(() => game.ClearingCampSnow, 100f);
            Assert.That(game.CurrentWalkTask, Is.EqualTo(VillagePrototype.WalkTask.ClearSnow));
            Assert.That(game.PreparingRestMat || game.CanPlacePassenger, Is.False);
            game.Worker.LeavePiggyback();
            Assert.That(game.Worker.ChangingCarry, Is.False);
            yield return Until(() => game.State.CampTorchProgress >= 1f, 20f);
            var sites = game.State.Rules.CampRestSites;
            Assert.That(sites.Count, Is.EqualTo(2));
            Assert.That(game.State.SnowDepthAt(sites[0]), Is.Zero);
            Assert.That(game.State.SnowAt(sites[1]), Is.True);
            yield return Until(() => game.PreparingRestMat, 25f);
            Assert.That(game.ClearingCampSnow, Is.False);
            Assert.That(game.State.Fires, Is.Empty);
            foreach (var site in sites)
                Assert.That(game.SoftGroundDepth(game.SurfacePosition(site.x, site.z)), Is.LessThan(.01f));
            Assert.That(game.Worker.AcceptsDirectMovement, Is.True);
            Assert.That(game.WaitingForDrop, Is.False);
            Assert.That(game.CurrentWalkTask, Is.EqualTo(VillagePrototype.WalkTask.PrepareSite));
            Assert.That(game.Worker.PreparedLanding.HasValue, Is.True);
            var bed = game.Worker.PreparedLanding.Value;
            game.Worker.LeavePiggyback();
            Assert.That(game.Worker.ChangingCarry, Is.False);
            yield return Until(() => game.WaitingForDrop, 30f);
            yield return null;
            Assert.That(UpdateLine("Next objective"), Is.EqualTo("빈 천 위에 니브 눕히기"));
            Assert.That(leader.Passenger, Is.Null);
            Assert.That(kieran.IsCollapsed, Is.True);
            Assert.That(kieran.GetComponent<NpcRoutine>().RestMat, Is.Not.Null);
            Assert.That(patient.Routine.RestMat, Is.Not.Null);
            Assert.That(game.QuestTrackingTarget(VillageQuestPage.CampWork), Is.SameAs(game.CampLeader));
            var stopped = game.Worker.StandingPosition;
            Assert.That(game.Hud.CurrentDialogue.Line, Does.Contain("눕혀 줘"));
            Assert.That(tracker.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("빈 천 위에 니브 눕히기")), Is.True);
            Assert.That(dialogue.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "다음"), Is.False);
            yield return new WaitForSeconds(.5f);
            Assert.That(game.Worker.Passenger, Is.SameAs(fallen));
            Assert.That(game.Worker.AcceptsDirectMovement, Is.True);
            Assert.That(game.Worker.InReach(stopped, .05f), Is.True);

            var sitKeyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(sitKeyboard, new KeyboardState(Key.Space));
                yield return null;
                InputSystem.QueueStateEvent(sitKeyboard, new KeyboardState());
                yield return null;
                Assert.That(game.PlacementInput, Is.False);
                Assert.That(game.Worker.Passenger, Is.SameAs(fallen));
                Assert.That(game.Worker.ChangingCarry, Is.False);
                Assert.That(game.Worker.Action, Is.Not.EqualTo(WorkerAction.Sitting));
            }
            finally
            {
                InputSystem.RemoveDevice(sitKeyboard);
            }

            // A distant request does not dispatch the carrier. A short step
            // from a narrow end is allowed and can be cancelled by a new move.
            var center = patient.Routine.MatCenter;
            var end = center + patient.Routine.RestMat.right * 1.65f;
            game.Worker.CommandMove(center - game.Worker.MatSide * 3.5f);
            yield return Until(() => game.Worker.Action == WorkerAction.Idle, 6f);
            game.Worker.LeavePiggyback();
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));
            Assert.That(game.Worker.ChangingCarry, Is.False);
            game.Worker.CommandMove(end, walk: false, precise: true);
            yield return Until(() => game.Worker.InReach(end, .1f) && game.Worker.Action == WorkerAction.Idle, 6f);
            Assert.That(game.Worker.ResolveLanding(end, 0f, out var onCloth), Is.True);
            Assert.That(game.Worker.PlacePassenger(onCloth), Is.True);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
            game.Worker.CommandMove(bed.Position);
            yield return Until(() => !game.Worker.FeetSinking && game.Worker.Action == WorkerAction.Moving, 3f);
            Assert.That(game.Worker.IsWalking, Is.False, "The same move command can run again on cleared soil.");
            yield return Until(() => game.Worker.InReach(bed.Position, .2f) && game.Worker.Action == WorkerAction.Idle, 5f);
            Assert.That(game.Worker.FeetSinking, Is.False);
            Assert.That(game.Worker.Passenger, Is.SameAs(fallen));
            Assert.That(game.Worker.TryLanding(bed.Position, bed.Yaw, out _), Is.False);
            Assert.That(game.Worker.ResolveLanding(bed.Position, bed.Yaw, out var adjusted), Is.True);
            Assert.That(adjusted.Position, Is.EqualTo(bed.Position));
            stopped = game.Worker.StandingPosition;
            var landingPoint = bed.Position + Vector3.forward * .35f;
            void ChoosePlacement()
            {
                Assert.That(game.Hud.TryOpenGroundContext(landingPoint, game.WorldCamera.WorldToScreenPoint(landingPoint)), Is.True);
                Assert.That(game.PlacementInput, Is.False);
                var menu = game.Hud.GetComponentInChildren<WorldContextView>();
                var choices = menu.GetComponentsInChildren<UiActionView>();
                Assert.That(choices.Length, Is.EqualTo(1));
                Assert.That(choices[0].GetComponentInChildren<TMP_Text>().text, Is.EqualTo("내려놓기"));
                choices[0].GetComponentInChildren<Button>().onClick.Invoke();
                Assert.That(game.CanMoveDuringTool, Is.True);
            }

            ChoosePlacement();
            var passengerPreview = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .First(p => p.transform.parent != null && p.transform.parent.name == "Placement preview");
            Assert.That(passengerPreview.transform.parent.gameObject.activeInHierarchy, Is.True);
            Assert.That(Vector3.ProjectOnPlane(passengerPreview.transform.parent.position - bed.Position, Vector3.up).magnitude,
                Is.LessThan(.11f));
            Assert.That(passengerPreview.sharedMesh.vertexCount, Is.Positive);
            Assert.That(passengerPreview.GetComponent<Collider>(), Is.Null);
            Assert.That(game.CancelPlacement(), Is.True);
            yield return null;
            Assert.That(game.Worker.Passenger, Is.SameAs(fallen));
            Assert.That(game.Worker.ChangingCarry, Is.False);
            Assert.That(game.Worker.TryLanding(stopped + Vector3.forward * 4f, 30f, out _), Is.False);

            // The bubble steps off the occupied cloth before lowering.
            ChoosePlacement();
            liftBubble.GetComponent<Button>().onClick.Invoke();
            Assert.That(game.CanMoveDuringTool, Is.False);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
            Assert.That(game.Worker.ChangingCarry, Is.False);
            Assert.That(game.Worker.Passenger, Is.SameAs(fallen));
            yield return Until(() => game.Worker.ChangingCarry, 5f);
            Assert.That(game.Worker.InReach(stopped, .4f), Is.False);
            yield return Until(() => game.State.CampArrivalComplete && game.PresentedWalk == null, 6f);
            Assert.That(fallen.IsCollapsed, Is.True);
            Assert.That(fallen.InReach(game.Worker.StandingPosition, CarryLanding.MaxDistance), Is.True);
            Assert.That(fallen.InReach(bed.Position, .11f), Is.True);
            yield return null;
            Assert.That(liftBubble.gameObject.activeSelf, Is.False);
            Assert.That(leader.Passenger, Is.Null);
            Assert.That(game.Worker.Passenger, Is.Null);
            Assert.That(game.PresentedWalk, Is.Null);
            Assert.That(game.Hud.CurrentDialogue, Is.SameAs(conversation));
            Assert.That(game.Worker.AcceptsDirectMovement, Is.False, "The stationary follow-up still owns the controls.");
            Assert.That(UpdateLine("Next objective"), Is.EqualTo("모이라에게 다음 할 일을 물어보기"));
            Assert.That(game.ClockPauses.IsPaused, Is.True);
            Assert.That(game.WeatherVisibility, Is.EqualTo(weather));
            Assert.That(game.State.WorldMinute, Is.EqualTo(startMinute));
            Assert.That(game.State.CanBeginCampWork, Is.True);
            var prose = dialogue.GetComponentsInChildren<TMP_Text>().Single(label => label.name == "Dialogue");
            Assert.That(prose.text, Does.Contain("내가 곁에서 살필게"));
            Assert.That(prose.text, Does.Not.Contain("|-"));
            Assert.That(prose.text, Does.Not.Contain("<page>"));
            yield return null;
            var bubble = dialogue.GetComponent<RectTransform>();
            Vector2 size = bubble.sizeDelta;
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                Assert.That(bubble.sizeDelta, Is.EqualTo(size), "The current passage must not resize itself");
            }
            for (int i = 0; i < 8 && !prose.text.Contains("부탁 하나만"); i++)
            {
                Assert.That(dialogue.TryAdvancePage(), Is.True);
                yield return null;
            }
            Assert.That(prose.text, Does.StartWith("부탁 하나만"));
            Assert.That(prose.text, Does.Not.Contain("니브!"));
            game.Hud.TryLeaveDialogue();
            Assert.That(game.Hud.IsDialogueOpen, Is.True);
            Assert.That(dialogue.CanLeave, Is.False);
            // Recompute both positions on the same frame, while the camera and speaker are stationary.
            var arrangeBubble = typeof(ConversationWindowView).GetMethod("LayoutBubble", BindingFlags.Instance | BindingFlags.NonPublic);
            arrangeBubble.Invoke(dialogue, null);
            var readingAt = bubble.anchoredPosition;
            dialogue.TryAdvancePage();
            arrangeBubble.Invoke(dialogue, null);
            Assert.That(Vector2.Distance(bubble.anchoredPosition, readingAt), Is.LessThan(.1f));
            var promise = dialogue.GetComponentsInChildren<Button>().Single(button =>
                button.GetComponentInChildren<TMP_Text>()?.text == "나뭇가지를 가져올게");
            var caption = promise.GetComponentsInChildren<TMP_Text>().Single();
            var plate = (RectTransform)promise.transform;
            Assert.That(plate.anchoredPosition.x, Is.EqualTo(0f).Within(.1f));
            Assert.That(plate.anchoredPosition.y, Is.Negative);
            Assert.That(plate.rect.width - caption.preferredWidth, Is.InRange(27f, 30f));
            Assert.That(caption.alignment, Is.EqualTo(TextAlignmentOptions.Center));
            Assert.That(caption.rectTransform.anchoredPosition, Is.EqualTo(Vector2.zero));
            Assert.That(plate.Find("Choice number rim"), Is.Null);
            yield return Until(() => promise.GetComponent<CanvasGroup>().blocksRaycasts, 1f);
            promise.onClick.Invoke();
            Assert.That(game.State.Journey, Is.EqualTo(SoulJourney.CampHelper));
            Assert.That(game.ClockPauses.IsPaused, Is.True);
            Assert.That(game.State.Inventory.Count(ItemIds.Axe), Is.Zero);
            Assert.That(game.State.Inventory.Count("camp_rabbit_stew"), Is.Zero);
            Assert.That(game.Worker.AcceptsDirectMovement, Is.True);
            game.Hud.CloseDialogue();
            using (game.ClockPauses.Pause())
            {
                yield return null;
                yield return null;
                Assert.That(game.State.WorldMinute, Is.EqualTo(startMinute));
            }
            Assert.That(game.State.WorldMinute, Is.EqualTo(startMinute));
            Assert.That(UpdateLine("Quest phase"), Is.EqualTo("퀘스트 수락"));
            Assert.That(UpdateLine("Quest update heading"), Is.EqualTo("공용 캠프 마련"));
            Assert.That(update.transform.Find("Next objective").gameObject.activeSelf, Is.False);
            Assert.That(update.transform.Find("Ceremony ribbon").GetComponent<Image>().enabled, Is.True);
            Assert.That(update.transform.Find("Quest emblem").GetComponent<Image>().sprite.name, Is.EqualTo("Accepted"));
            Assert.That(game.WeatherVisibility, Is.EqualTo(weather));
            var companions = game.Interactables.Where(n => n.Routine != null && n != game.CampLeader)
                .Select(n => n.GetComponent<HarvestWorker>()).ToArray();
            Assert.That(companions.Length, Is.EqualTo(2));
            yield return Until(() => companions.All(n => n.IsCollapsed), 12f);
            foreach (var companion in companions)
            {
                var resident = companion.GetComponent<VillageInteractable>();
                Assert.That(companion.RestingUnderCare, Is.True);
                Assert.That(game.Worker.CanLift(companion), Is.False);
                Assert.That(game.Worker.CanRequestInteraction(resident), Is.False);
                Assert.That(game.Targeting.CanPointAt(resident), Is.False);
                var actions = new List<WorldContextAction>();
                resident.AddContextActions(game, actions);
                Assert.That(actions, Is.Empty);
                resident.RequestInteraction(game.Worker);
                Assert.That(game.Worker.Passenger, Is.Null);
                var mat = resident.Routine.RestMat;
                Assert.That(mat, Is.Not.Null);
                Assert.That(mat.GetComponentInChildren<Collider>(), Is.Null);
                Assert.That(companion.GetComponent<WorkerAnimation>().TryLyingAxis(out var head, out var feet, out _), Is.True);
                Assert.That(Vector3.ProjectOnPlane(mat.position - (head + feet) * .5f, Vector3.up).magnitude, Is.LessThan(.22f));
            }
            Assert.That(Object.FindObjectsByType<AnimalNpc>(FindObjectsSortMode.None), Is.Empty);
            Assert.That(game.State.CampFireSites().Count(), Is.EqualTo(1));
            Assert.That(game.State.NeedsCampFire, Is.True);
            Assert.That(game.State.CanLearnIgnition, Is.False);
            Assert.That(tracker.GetComponentsInChildren<TMP_Text>().Any(t => t.text.Contains("나무를 맨손으로")), Is.True);
            var branch = tracker.GetComponentsInChildren<QuestMaterialTooltip>().Single(tile => tile.Item == ItemIds.Branch);
            var pointer = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
            branch.OnPointerEnter(pointer);
            var tooltip = game.Hud.GetComponentInChildren<ItemTooltipView>();
            Assert.That(tooltip.GetComponentsInChildren<TMP_Text>().Any(t =>
                t.text.Contains(ItemCatalog.Get(ItemIds.Branch).Description)), Is.True);
            branch.OnPointerExit(pointer);
            Assert.That(tooltip.gameObject.activeInHierarchy, Is.False);
            Assert.That(game.State.HasWorldProgress("sheltered-clearing"), Is.True);
            var journal = (JournalWindowView)game.Hud.OpenWindow("progress");
            Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.Progress));
            journal.Select(JournalWindowView.Tab.Character);
            foreach (string filter in new[] { "생활", "전투", "성장", "전체" })
                journal.GetComponentsInChildren<Button>().Single(button => button.name == filter).onClick.Invoke();
            journal.Select(JournalWindowView.Tab.Progress);
            TMP_Text TextNamed(string id) => journal.GetComponentsInChildren<TMP_Text>().Single(text => text.name == id);
            Assert.That(TextNamed("Selected date").text, Does.StartWith(game.State.Date.Title));
            journal.GetComponentsInChildren<Button>().Single(b => b.name == "Change journal view").onClick.Invoke();
            Assert.That(TextNamed("Milestone title").text, Does.Contain("적합한 장소"));
            Assert.That(TextNamed("Acquisition").text, Does.Contain("접속"));
            Assert.That(TextNamed("Reward").text, Does.Contain("점화"));
            Assert.That(journal.GetComponentsInChildren<TMP_Text>(true).Any(t => t.text.Contains("식량이 바닥")), Is.False);
            Assert.That(game.Hud.GetComponentsInChildren<Button>().Any(b => b.name == "Light a fire"), Is.False);
            game.Hud.CloseWindow("progress");
            yield return Until(() => !journal.gameObject.activeInHierarchy, 3f);

            var caregiver = game.CampLeader.GetComponent<HarvestWorker>();
            var rig = caregiver.Actor.Animator;
            var leftPalm = rig.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var rightPalm = rig.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
            bool OnShoulder(Transform palm, Transform shoulder)
            {
                var offset = palm.position - shoulder.position;
                return offset.y > .025f && offset.y < .105f &&
                    Vector3.ProjectOnPlane(offset, Vector3.up).magnitude < .065f;
            }
            bool Touching(HarvestWorker resident)
            {
                if (caregiver.Action != WorkerAction.Sitting || !resident.IsCollapsed) return false;
                var pose = resident.GetComponent<WorkerAnimation>();
                return pose.TryShoulders(out var left, out var right) &&
                    (OnShoulder(leftPalm, left) || OnShoulder(leftPalm, right) ||
                     OnShoulder(rightPalm, left) || OnShoulder(rightPalm, right));
            }
            HarvestWorker current = null;
            float contactSince = 0;
            bool HoldingContact(HarvestWorker exclude)
            {
                var touched = companions.FirstOrDefault(n => n != exclude && Touching(n));
                if (touched != current)
                {
                    current = touched;
                    contactSince = Time.time;
                }
                return current != null && Time.time - contactSince >= .3f;
            }
            yield return Until(() => HoldingContact(null), 18f);
            var first = current;
            game.Hud.OpenDialogue(game.CampLeader);
            yield return Until(() => caregiver.Action == WorkerAction.Moving, 10f);
            Assert.That(game.Hud.IsDialogueOpen, Is.True);
            game.Hud.CloseDialogue();
            yield return Until(() => HoldingContact(first), 20f);

            Assert.That(update.gameObject.activeSelf, Is.False);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Branch, 2), Is.True);
            game.Hud.RefreshWindows();
            yield return null;
            yield return null;
            Assert.That(branch.GetComponent<Outline>().enabled, Is.True);
            if (!TitleSettingsView.ReducedMotion) Assert.That(branch.transform.localScale.x, Is.GreaterThan(1f));
            Assert.That(update.gameObject.activeSelf, Is.False);
            Assert.That(game.State.Inventory.TryRemove(ItemIds.Branch, 1), Is.True);
            game.Hud.RefreshWindows();
            yield return null;
            yield return null;
            if (!TitleSettingsView.ReducedMotion) Assert.That(branch.transform.localScale.x, Is.LessThan(1f));
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(branch.transform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(branch.GetComponent<Outline>().enabled, Is.False);
            Assert.That(update.gameObject.activeSelf, Is.False);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Branch, 4), Is.True);
            game.Hud.RefreshWindows();
            string UpdateLine(string id) => game.Hud.GetComponentsInChildren<TMP_Text>().Single(t => t.name == id).text;
            Assert.That(UpdateLine("Quest phase"), Is.EqualTo("목표 갱신"));
            Assert.That(update.transform.Find("Ceremony ribbon").GetComponent<Image>().enabled, Is.False);
            Assert.That(update.transform.Find("Next objective").gameObject.activeSelf, Is.True);
            Assert.That(UpdateLine("Quest update heading"), Is.EqualTo("공용 캠프 마련에 필요한 아이템을 모두 모았다."));
            Assert.That(UpdateLine("Next objective"), Is.EqualTo("모이라에게 돌아가 점화 배우기"));
            game.Hud.OpenDialogue(game.CampLeader);
            yield return null;
            Assert.That(dialogue.CanLeave, Is.False);
            game.Hud.CloseDialogue();
            Assert.That(game.State.IsSkillLearned(SkillId.Ignition), Is.False);
            game.Hud.OpenDialogue(game.CampLeader);
            yield return null;
            for (int i = 0; i < 12 && !dialogue.CanLeave; i++)
            {
                Assert.That(dialogue.TryAdvancePage(), Is.True);
                yield return null;
            }
            Assert.That(dialogue.ShowingFireLocation, Is.True);
            Assert.That(prose.text, Does.Contain("저 원 안에 모닥불"));
            Assert.That(game.GroundGuideRoot.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && r.name == "Fire site"), Is.True);
            Assert.That(dialogue.GetComponentsInChildren<TMP_Text>().Any(t => t.text == "점화를 배운다"), Is.False);
            game.Hud.TryLeaveDialogue();
            Assert.That(game.Hud.IsDialogueOpen, Is.False);
            Assert.That(game.State.RankOf(SkillId.Ignition), Is.EqualTo(1));
            journal = (JournalWindowView)game.Hud.OpenWindow("progress");
            journal.Refresh();
            Assert.That(TextNamed("Acquisition").text, Does.Contain("습득함"));
            game.Hud.CloseWindow("progress");
            yield return Until(() => !journal.gameObject.activeInHierarchy, 3f);
            var lesson = game.Hud.GetComponentInChildren<TutorialFocus>();
            Assert.That(lesson.Caption.text, Does.Contain("스킬 창"));
            Assert.That(lesson.GetComponentsInChildren<Graphic>().All(g => !g.raycastTarget), Is.True);
            var skillsButton = game.Hud.GetComponentsInChildren<Button>().Single(b => b.name == "Skills button");
            skillsButton.onClick.Invoke();
            yield return null;
            Assert.That(journal.Selected, Is.EqualTo(JournalWindowView.Tab.Character));
            Assert.That(lesson.Caption.text, Does.Contain("드래그"));
            var drag = journal.GetComponentsInChildren<SkillShortcutDrag>().Single(d => d.Skill == SkillId.Ignition);
            pointer.button = UnityEngine.EventSystems.PointerEventData.InputButton.Left;
            pointer.position = RectTransformUtility.WorldToScreenPoint(null, drag.transform.position);
            drag.OnBeginDrag(pointer);
            yield return null;
            Assert.That(lesson.Caption.text, Does.Contain("빈 칸"));
            var slot = game.Hud.GetComponentsInChildren<ItemShortcutSlotView>().Single(s => s.Binding == 3);
            var slotRect = (RectTransform)slot.transform;
            pointer.position = RectTransformUtility.WorldToScreenPoint(null, slotRect.TransformPoint(slotRect.rect.center));
            drag.OnDrag(pointer);
            drag.OnEndDrag(pointer);
            yield return null;
            Assert.That(game.State.SkillShortcutAt(3), Is.EqualTo(SkillId.Ignition));
            Assert.That(lesson.Caption.text, Does.Contain("점화 사용하기"));
            slot.OnPointerClick(pointer);
            yield return null;
            Assert.That(lesson.Caption.text, Does.Contain("배치하기"));
            var recipe = game.State.CampFire;
            var choice = game.Hud.GetComponentsInChildren<Button>().Single(b => b.name == recipe.id);
            var selection = choice.transform.parent;
            var targetArt = selection.Find("Target").GetComponent<UnityEngine.UI.Image>().sprite;
            Assert.That(targetArt, Is.Not.Null.And.Not.EqualTo(game.Settings.FindSkill(SkillId.Ignition).Icon));
            var material = selection.Find("Required materials/Material/Item icon").GetComponent<UnityEngine.UI.Image>();
            Assert.That(material.sprite, Is.EqualTo(game.Settings.FindItem(recipe.material).Icon));
            Assert.That(game.State.Inventory.TryRemove(recipe.material, 1), Is.True);
            game.Hud.RefreshWindows();
            Assert.That(choice.interactable, Is.False);
            Assert.That(choice.GetComponent<UiHoverHint>().Text, Does.Contain("나뭇가지 1개"));
            choice.onClick.Invoke();
            Assert.That(game.PlacementInput, Is.False);
            Assert.That(game.State.Inventory.TryAdd(recipe.material, 1), Is.True);
            game.Hud.RefreshWindows();
            Assert.That(choice.interactable, Is.True);
            Assert.That(choice.GetComponent<UiHoverHint>().Text, Is.Null);
            var ground = game.GroundTerrain;
            int snowyLayers = game.SnowReferenceGround?.alphamapLayers ?? ground.terrainData.alphamapLayers;
            var target = game.State.CampFireSites().First();
            float initialSurface = game.SurfacePosition(target.x, target.z).y;
            float soil = initialSurface;
            if (game.SnowReferenceGround is { } authored)
            {
                var local = game.SurfacePosition(target.x, target.z) - ground.transform.position;
                soil = ground.transform.position.y + authored.GetInterpolatedHeight(local.x / authored.size.x, local.z / authored.size.z);
                Assert.That(initialSurface - soil, Is.EqualTo(SnowCover.FullDepth).Within(.01f));
                Assert.That(ground.GetComponent<TerrainCollider>().terrainData, Is.SameAs(ground.terrainData));
            }
            Vector2 screen = game.WorldCamera.WorldToScreenPoint(game.SurfacePosition(target.x, target.z));
            var mouse = InputSystem.AddDevice<Mouse>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Assert.That(game.Targeting.TryMovementPoint(screen, out _), Is.True);
                yield return Click();
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
                Assert.That(selection.gameObject.activeInHierarchy, Is.True);
                Assert.That(game.PlacementInput, Is.False);
                choice.onClick.Invoke();
                yield return null;
                screen = game.WorldCamera.WorldToScreenPoint(game.SurfacePosition(target.x, target.z));
                Assert.That(game.Targeting.TryPlacementPoint(screen, out _, out _), Is.True);
                var preview = game.GroundGuideRoot.Find("Placement preview");
                Assert.That(preview, Is.Not.Null);
                Assert.That(preview.GetComponentsInChildren<MeshFilter>(true), Is.Not.Empty);
                Assert.That(preview.GetComponentsInChildren<Collider>(true), Is.Empty);
                Assert.That(game.MovementBlocked, Is.False);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return null;
                yield return null;
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                screen = game.WorldCamera.WorldToScreenPoint(game.SurfacePosition(target.x, target.z));
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                yield return null;
                Assert.That(preview.gameObject.activeInHierarchy, Is.True);
                Assert.That(preview.eulerAngles.y, Is.EqualTo(45f).Within(.01f));
                screen = game.WorldCamera.WorldToScreenPoint(game.SurfacePosition(target.x, target.z));
                yield return Click();
                yield return Until(() => game.Hud.GetComponentInChildren<EmberGlyph>() != null, 10f);
                Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Sitting));
                Assert.That(game.State.Inventory.AvailableCount(ItemIds.Branch), Is.Zero);
                Assert.That(game.State.Fires, Is.Empty);
                float deadline = Time.realtimeSinceStartup + recipe.duration + recipe.overtime + 1;
                while (game.IgnitionInput && Time.realtimeSinceStartup < deadline && !game.State.CampFireLit)
                {
                    yield return Click();
                    yield return new WaitForSecondsRealtime(.08f);
                }
                Assert.That(game.State.HasWorldProgress("first-camp"), Is.True);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
            }
            Assert.That(game.State.Fires.Single().yaw, Is.EqualTo(45f).Within(.01f));
            Assert.That(game.State.AwaitingFireReport, Is.True);
            Assert.That(game.State.Fires.Single().cooking, Is.False);
            yield return Until(() => UpdateLine("Next objective").Contains("모이라에게"), 3f);
            var fire = game.State.Fires.Single().point;
            yield return Until(() => game.State.SnowDepthAt(fire) < SnowCover.FullDepth, 2f);
            Assert.That(game.State.SnowDepthAt(fire), Is.Positive);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                yield return Until(() => game.SurfacePosition(target.x, target.z).y < initialSurface - .025f, 2f);
                var melting = game.SurfacePosition(target.x, target.z);
                Assert.That(initialSurface - melting.y, Is.LessThan(SnowCover.FullDepth));
                Assert.That(melting.y - game.BootSinkAt(melting), Is.EqualTo(soil).Within(.01f));
            }
            yield return Until(() => game.State.Fires.Single().snowRemaining == 0f, 20f);
            foreach (var friend in companions)
            {
                var spot = friend.StandingPosition;
                Assert.That(game.State.SnowAt(new FirePoint(spot.x, spot.z)), Is.False);
            }
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                var thawedTerrain = ground.terrainData;
                yield return Until(() => thawedTerrain.alphamapLayers == 2 * snowyLayers, 3f);
                var local = game.SurfacePosition(target.x, target.z) - ground.transform.position;
                Assert.That(local.y + ground.transform.position.y, Is.EqualTo(soil).Within(.025f));
                var settledFire = game.GroundGuideRoot.GetComponentsInChildren<CampfireView>().Single(view => view.Represents(game.State.Fires.Single()));
                Assert.That(settledFire.transform.position.y, Is.EqualTo(game.SurfacePosition(fire.x, fire.z).y).Within(.02f));
                foreach (var companion in companions)
                {
                    var mat = companion.GetComponent<NpcRoutine>().RestMat;
                    Assert.That(mat.position.y, Is.EqualTo(game.SurfacePosition(mat.position.x, mat.position.z).y + .015f).Within(.02f));
                }
                var weights = thawedTerrain.GetAlphamaps((int)(local.x * thawedTerrain.alphamapWidth / thawedTerrain.size.x),
                    (int)(local.z * thawedTerrain.alphamapHeight / thawedTerrain.size.z), 1, 1);
                Assert.That(weights.Cast<float>().Skip(snowyLayers).Sum(), Is.GreaterThan(.95f));
                Assert.That(game.GroundGuideRoot.GetComponentsInChildren<MeshFilter>(true)
                    .Any(f => f.sharedMesh != null && f.sharedMesh.name == "Thawed soil"), Is.False);
            }
            game.Hud.OpenDialogue(game.CampLeader);
            yield return null;
            Assert.That(prose.text, Does.Contain("불을 잘 피웠네"));
            for (int i = 0; i < 12 && !dialogue.CanLeave; i++)
            {
                Assert.That(dialogue.TryAdvancePage(), Is.True);
                yield return null;
            }
            game.Hud.TryLeaveDialogue();
            yield return Until(() => game.State.Supper == CampSupper.Cooking, 26f);
            Assert.That(companions.All(n => n.IsCollapsed), Is.True);
            Assert.That(game.State.WorldMinute, Is.EqualTo(startMinute));
            Assert.That(game.State.Fires.Single().cooking, Is.True);
            yield return null;
            Assert.That(game.SupperCrops().Count(), Is.EqualTo(8));
            Assert.That(game.SupperCrops().All(c => game.Hud.QuestMapCues.ContainsKey(c)), Is.True);
            var firePoint = game.State.Fires.Single().point;
            game.State.UpdateFireEffects(game.State, new FirePoint(firePoint.x + 1, firePoint.z), true, true, 4.1f);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Mushroom, 3), Is.True);
            yield return null;
            var effects = game.Hud.transform.Find("Normal HUD/Character status/Status effects");
            var restTimer = effects.Find("휴식함/Time remaining").GetComponent<Image>();
            Assert.That(restTimer.fillMethod, Is.EqualTo(Image.FillMethod.Radial360));
            Assert.That(restTimer.fillAmount, Is.GreaterThan(0f));
            var seconds = effects.Find("휴식함/Seconds").GetComponent<TMP_Text>();
            Assert.That(seconds.text, Is.Not.Empty);
            Assert.That(seconds.fontSize, Is.EqualTo(18.75f));
            Assert.That(seconds.outlineWidth, Is.GreaterThan(0f));
            Assert.That(effects.Find("휴식함/Clock"), Is.Null);
            Assert.That(effects.Find("따뜻함/Seconds").GetComponent<TMP_Text>().enabled, Is.False);
            var warmHint = effects.Find("따뜻함").GetComponent<UiHoverHint>();
            Assert.That(warmHint.EffectTime, Is.Null.Or.Empty);
            Assert.That(warmHint.Text, Does.Contain("생명력 회복 속도 +1/s").And.Contain("스태미나 회복 속도 +2/s"));
            var effectTooltip = game.Hud.GetComponentInChildren<WorldTooltipView>(true);
            effectTooltip.ShowText(warmHint.Text, warmHint, 800f);
            Assert.That(effectTooltip.transform.Find("Effect/Duration").gameObject.activeSelf, Is.False);
            Assert.That(effectTooltip.Label.alignment, Is.EqualTo(TextAlignmentOptions.Left));
            effectTooltip.ShowText("모이라  ·  피난길 동료", null, 800f);
            Assert.That(effectTooltip.Label.alignment, Is.EqualTo(TextAlignmentOptions.Center));
            Assert.That(effectTooltip.GetComponent<Image>().enabled, Is.True);
            Assert.That(effectTooltip.Label.textWrappingMode, Is.EqualTo(TextWrappingModes.NoWrap));
            Assert.That(effectTooltip.transform.Find("Effect").gameObject.activeSelf, Is.False);
            var sheet = journal.GetComponentInChildren<CharacterWindowView>(true);
            sheet.Refresh();
            Assert.That(sheet.transform.Find("Body/Status effects/따뜻함").GetComponent<UiHoverHint>().Text, Is.EqualTo(warmHint.Text));
            var feed = (RectTransform)game.Hud.GetComponentInChildren<ItemActivityFeedView>().transform;
            Assert.That(feed.position.y, Is.LessThan(effects.TransformPoint(Vector3.down * 44).y));
            yield return Until(() => Object.FindFirstObjectByType<CampfireView>()?.InteractionVerb == "조리하기", 3f);
            Object.FindFirstObjectByType<CampfireView>().RequestInteraction(game.Worker);
            yield return Until(() => game.Hud.CookingOpen, 12f);
            var kitchen = game.Hud.GetComponentInChildren<CookingWindowView>();
            var status = game.Hud.transform.Find("Normal HUD").GetComponent<CanvasGroup>();
            Assert.That(status.alpha, Is.Zero);
            yield return Until(() => kitchen.ReadyForInput, 4f);
            var surface = kitchen.GetComponentInChildren<CookingSurface>();
            Assert.That(game.ControlsBlocked, Is.True);
            Assert.That(game.State.CanServeSupper, Is.False);
            void Press(string label)
            {
                var button = kitchen.GetComponentsInChildren<Button>().First(b => b.interactable &&
                    b.GetComponentsInChildren<TMP_Text>().Any(t => t.text == label));
                button.onClick.Invoke();
                kitchen.Refresh();
            }
            Button EntryButton(string itemId)
            {
                int id = game.State.Inventory.Entries.First(e => e.ItemId == itemId).Id;
                return kitchen.GetComponentsInChildren<Button>().Single(b => b.name == "Entry " + id);
            }
            Assert.That(game.CameraRig.KitchenFocus, Is.Not.Null);
            var focus = game.CameraRig.KitchenFocus;
            var emptyLevel = focus.Surface.y;
            var rim = game.WorldCamera.WorldToViewportPoint(focus.Rim);
            Assert.That(rim.x, Is.EqualTo(.5f).Within(.02f));
            Assert.That(rim.y, Is.InRange(.44f, .52f));
            Assert.That(rim.z, Is.GreaterThan(0));
            var visibility = game.WorldCamera.GetComponent<CameraVisibility>();
            visibility.RefreshVisibility();
            Assert.That(focus.GetComponentsInChildren<Renderer>().Any(visibility.IsHidden), Is.False);
            Assert.That(kitchen.GetComponentsInChildren<Button>().Length, Is.EqualTo(5));
            Assert.That(kitchen.GetComponentsInChildren<HoldButton>().All(b =>
                RectTransformUtility.WorldToScreenPoint(null, b.transform.position).y > Screen.height * .5f), Is.True);
            Press("조리법 선택");
            yield return null;
            Assert.That(kitchen.GetComponentsInChildren<Button>().Any(b => b.name == "Recipe card 0"), Is.True);
            Press("버섯 수프");
            Press("이 조리법으로 준비");
            yield return null;
            Assert.That(game.State.KitchenAt(focus.Point).selectedRecipe, Is.EqualTo("mushroom_soup"));
            Press("덜어내기");
            Press("나무 국자");
            Assert.That(game.State.Inventory.Count(ItemIds.Ladle), Is.EqualTo(1));
            Assert.That(kitchen.SelectedEntry, Is.GreaterThan(0));
            Press("돌아가기");
            Press("돌아가기");
            Press("추가하기");
            Press("나무 물통");
            var data = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
            HoldButton Hold(string label) => kitchen.GetComponentsInChildren<HoldButton>().Single(b => b.name == label);
            var measure = Hold("붓기");
            measure.OnPointerDown(data);
            measure.OnPointerUp(data);
            Assert.That(game.State.Fires.Single().kitchen.Volume, Is.Zero);
            kitchen.Refresh();
            measure.OnPointerDown(data);
            yield return new WaitForSecondsRealtime(1.25f);
            Assert.That(focus.Surface.y, Is.GreaterThan(emptyLevel));
            Assert.That(game.State.Fires.Single().kitchen.Volume, Is.Zero);
            Assert.That(game.Worker.GetComponentInChildren<VesselFill>(), Is.Not.Null);
            measure.OnPointerUp(data);
            kitchen.Refresh();
            int poured = game.State.Fires.Single().kitchen.Volume;
            Assert.That(poured, Is.GreaterThan(0));
            var jug = game.State.Inventory.Entries.Single(e => e.ItemId == ItemIds.WaterJug);
            Assert.That(jug.Condition.contents.ml, Is.EqualTo(1800 - poured));
            measure = Hold("붓기");
            measure.OnPointerDown(data);
            measure.OnPointerUp(data);
            kitchen.Refresh();
            Assert.That(Hold("떠내기"), Is.Not.Null);
            Assert.That(game.State.Fires.Single().kitchen.Volume, Is.EqualTo(poured));
            var scoop = Hold("떠내기");
            scoop.OnPointerDown(data);
            yield return new WaitForSecondsRealtime(.75f);
            Assert.That(scoop.name, Is.EqualTo("떠내기"));
            scoop.OnPointerUp(data);
            kitchen.Refresh();
            int remaining = game.State.Fires.Single().kitchen.Volume;
            Assert.That(remaining, Is.InRange(1, poured - 1));
            poured = remaining;
            Assert.That(Hold("붓기"), Is.Not.Null);
            var sip = Hold("마시기");
            sip.OnPointerDown(data);
            yield return new WaitForSecondsRealtime(.8f);
            Assert.That(game.State.Inventory.Find(jug.Id).Condition.contents.ml, Is.EqualTo(1800 - poured));
            sip.OnPointerUp(data);
            yield return null;
            kitchen.Refresh();
            Assert.That(game.State.Inventory.Find(jug.Id).Condition.contents.ml, Is.LessThan(1800 - poured));
            Assert.That(game.State.Fullness, Is.GreaterThan(0));
            Assert.That(game.State.Fires.Single().kitchen.Volume, Is.EqualTo(poured));
            Press("돌아가기");
            Press("돌아가기");
            Press("덜어내기");
            Press("내용물 버리기");
            Assert.That(kitchen.transform.Find("Discard confirmation").gameObject.activeSelf, Is.True);
            Press("취소");
            Assert.That(game.State.Fires.Single().kitchen.Volume, Is.EqualTo(poured));
            Press("돌아가기");
            Press("추가하기");
            var currentPot = game.State.Fires.Single().kitchen;
            game.Cook(new KitchenCommand { action = CookingAction.Pour, point = focus.Point, entry = jug.Id,
                amount = 900 - poured, revision = currentPot.revision });
            Assert.That(game.State.Fires.Single().kitchen.Volume, Is.EqualTo(900));
            for (int i = 0; i < 3; i++)
            {
                EntryButton(ItemIds.Mushroom).onClick.Invoke();
                kitchen.Refresh();
            }
            Press("돌아가기");
            Assert.That(game.State.Fires.Single().kitchen.Ready, Is.False);
            Press("닫기");
            yield return Until(() => !game.Hud.CookingOpen && !game.IsWorldTransitioning, 3f);
            Assert.That(game.CameraRig.KitchenFocus, Is.Null);
            var rules = game.State.Rules.Kitchen;
            yield return Until(() => game.State.Fires.Single().kitchen.Ready, rules.secondsToBoil + rules.Dish("mushroom_soup").secondsAtHeat + 5);
            game.Hud.OpenKitchen(focus.Point);
            yield return Until(() => kitchen.ReadyForInput, 4f);
            Assert.That(game.State.KitchenAt(focus.Point).selectedRecipe, Is.EqualTo("mushroom_soup"));
            Assert.That(kitchen.GetComponentsInChildren<Button>().Length, Is.EqualTo(5));
            Press("덜어내기");
            for (int i = 1; i <= 3; i++)
            {
                Press("나무 그릇");
                var selectedBowl = kitchen.SelectedEntry;
                Assert.That(game.State.Inventory.Find(selectedBowl).Condition.contents.Empty, Is.True);
                Assert.That(game.State.SupperBowls, Is.EqualTo(i - 1));
                var serve = Hold("떠내기");
                serve.OnPointerDown(data);
                yield return new WaitForSecondsRealtime(2.65f);
                Assert.That(game.State.SupperBowls, Is.EqualTo(i - 1));
                serve.OnPointerUp(data);
                yield return null;
                kitchen.Refresh();
                Assert.That(game.State.Inventory.Find(selectedBowl).Condition.contents.ml, Is.EqualTo(300));
                Assert.That(game.State.SupperBowls, Is.EqualTo(i));
                Assert.That(game.State.KitchenAt(focus.Point).Volume, Is.EqualTo(1200 - 300 * i));
                Press("돌아가기");
            }
            var json = JsonUtility.ToJson(game.State.Export());
            var saved = VillageState.Restore(JsonUtility.FromJson<VillageSave>(json), game.State.Rules);
            Assert.That(saved.SupperBowls, Is.EqualTo(3));
            Assert.That(saved.KitchenAt(focus.Point).Volume, Is.EqualTo(300));
            Assert.That(saved.Fires.Single().yaw, Is.EqualTo(45f).Within(.01f));
            game.Hud.CloseWindow("kitchen");
            yield return Until(() => !game.Hud.CookingOpen, 3f);
            Assert.That(game.CameraRig.KitchenFocus, Is.Null);
            Assert.That(status.alpha, Is.GreaterThan(0));
            Assert.That(game.PerformWorld(CampaignAction.ServeSupper, game.CampLeader.Definition.Id), Is.True);
            Assert.That(game.State.CanRestAtHearth, Is.False);
            Assert.That(game.PerformWorld(CampaignAction.HelpCamp,"bed",180), Is.True);
            Assert.That(game.PerformWorld(CampaignAction.HelpCamp,"bed",360), Is.True);
            yield return null;
            Assert.That(game.ClockPauses.IsPaused, Is.True);

            IEnumerator Click()
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen, buttons = 1 });
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
                yield return null;
            }
            Assert.That(Object.FindObjectsByType<CampfireView>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(game.State.CampStage, Is.EqualTo(CampPhase.Survival));
            Assert.That(game.Hud.GetComponentInChildren<EraObjectiveView>(true).isActiveAndEnabled, Is.False);
            var hearth = Object.FindFirstObjectByType<CampfireView>();
            Assert.That(hearth.CanInteract, Is.True);
            Assert.That(hearth.GetComponentInChildren<ParticleSystem>(), Is.Not.Null);
            hearth.RequestInteraction(game.Worker);
            yield return Until(() => game.Worker.IsGroundSleeping, 12f);
            Assert.That(game.ClockPauses.IsPaused, Is.True);
            yield return Until(() => game.State.Supper == CampSupper.Morning, 16f);
            Assert.That(game.ClockPauses.IsPaused, Is.False);
            yield return Until(() => companions.All(n => !n.IsCollapsed), 8f);
            Assert.That(companions.All(n => !n.RestingUnderCare && n.GetComponent<NpcRoutine>().RestMat == null), Is.True);
        }

        private static void MakeSoup(VillageState state)
        {
            var point = state.Fires[state.HearthIndex].point;
            Assert.That(state.Rules.Kitchen.Valid, Is.True);
            Assert.That(state.CanServeSupper, Is.False);
            void Do(CookingAction action, int amount = 0, int entry = 0, CookingPoint[] path = null)
            {
                Assert.That(state.TryCook(new KitchenCommand { point = point, action = action,
                    revision = state.KitchenAt(point).revision, amount = amount, entry = entry, path = path }, point), Is.True);
            }
            Do(CookingAction.PourWater, 900);
            Do(CookingAction.Add, 3, state.Inventory.Entries.First(e => e.ItemId == ItemIds.Mushroom).Id);
            state.AdvanceKitchens(15f);
            Assert.That(state.KitchenAt(point).Ready, Is.False);
            state.AdvanceKitchens(state.Rules.Kitchen.secondsToBoil + state.Rules.Kitchen.Dish("mushroom_soup").secondsAtHeat - 15f);
            for (int i = 0; i < 4; i++)
            {
                Do(CookingAction.TakeBowl);
                var bowl = state.Inventory.Entries.First(e => e.ItemId == ItemIds.Bowl && e.Condition.contents.Empty);
                Do(CookingAction.Portion, 300, bowl.Id);
            }
            Assert.That(state.SupperBowls, Is.EqualTo(4));
        }

        private static void LightCamp(VillagePrototype game)
        {
            var state = game.State;
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 5), Is.True);
            Assert.That(game.PerformWorld(CampaignAction.LearnIgnition, game.CampLeader.Definition.Id), Is.True);
            var point = state.CampFireSites().First();
            var source = new HeatSource { recipe = state.CampFire.id, point = point };
            Assert.That(state.TryStartIgnition(source, point, out var trial), Is.True);
            for (int i = 0; i < 80 && trial.Result == IgnitionResult.Fanning; i++)
                trial.Fan(.18 * i);
            Assert.That(state.TryLightFire(trial), Is.True);
            Assert.That(state.Inventory.AvailableCount(ItemIds.Branch), Is.Zero);
            Assert.That(state.TryReportCampFire(state.Rules.Story.campLeaderId), Is.True);
            Assert.That(state.TrySetCookingPot(), Is.True);
            Assert.That(state.Inventory.TryAdd(ItemIds.Mushroom, 3), Is.True);
            MakeSoup(state);
            Assert.That(state.TryServeSupper(state.Rules.Story.campLeaderId), Is.True);
            Assert.That(state.TryCampAction("bed",180,point), Is.True);
            Assert.That(state.TryCampAction("bed",360,point), Is.True);
            Assert.That(state.TryWakeAtHearth(point), Is.True);
        }

        [UnityTest]
        public IEnumerator FirstActivationPreservesAnInjuredDeerFromASave()
        {
            var profile = AssetDatabase.LoadAssetAtPath<AnimalCombatProfile>(AssetRoot + "Data/Combat/HillDeer.asset");
            Assert.That(profile, Is.Not.Null);
            worldRoot = new GameObject("Saved deer");
            worldRoot.SetActive(false);
            var deer = worldRoot.AddComponent<MonsterInteractable>();
            deer.SetupHunt("고갯길 사슴", "hill-deer-0", profile);
            deer.RestoreEncounter(profile.Health - 1, false);
            worldRoot.SetActive(true);
            yield return null;
            Assert.That(deer.Health, Is.EqualTo(profile.Health - 1));
        }

        [UnityTest]
        public IEnumerator TheCompletedCampTriggersTheShoreEncounterAndFirstRebirth()
        {
            yield return SceneManager.LoadSceneAsync(AssetRoot + "Scenes/RefugeeCamp.unity", LoadSceneMode.Single);
            scene = SceneManager.GetActiveScene();
            yield return null;
            var game = Object.FindFirstObjectByType<VillagePrototype>();
            Assert.That(game.State.HasJourneyStory && game.State.IsPrologue, Is.True);
            Assert.That(game.PerformWorld(CampaignAction.AcceptCampWork, game.CampLeader.Definition.Id), Is.False);
            yield return Until(() => !game.IsWorldTransitioning, 5f);
            yield return RejoinRefugees(game);
            Assert.That(game.State.TryGetQuestWalk(game.State.Rules.Story.campArrivalQuestId, out var arrival), Is.True);
            Assert.That(game.State.PassQuestWalkCheckpoint(arrival, 0, partyArrived: true, requirementsMet: true), Is.True);
            Assert.That(game.PerformWorld(CampaignAction.AcceptCampWork, game.CampLeader.Definition.Id), Is.True);
            game.Hud.CloseDialogue();
            LightCamp(game);

            Assert.That(game.State.CanMakeWish, Is.False);
            Assert.That(game.State.CampTitle, Is.EqualTo("언덕 너머의 사슴 무리"));
            // Resume at the last construction step. The full sequence of camp
            // transactions is covered in CookingTests.
            var world = game.State.ExportWorld();
            world.campProjects = new CampProjects
            {
                revision = 100, windbreaks = 2, hunting = true, reported = true, barracks = true,
                furnishings = CampProjects.Furniture, kitchen = true, courses = 3, logging = true
            };
            game.State.ApplyWorld(world);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Timber,CampProjects.Wood), Is.True);
            Assert.That(game.State.TryCampAction("light",0,game.State.CampFireSites().First()), Is.True);
            for (int pole=0; pole<4; pole++)
                Assert.That(game.State.TryCampAction("lamp",pole,game.State.CampFireSites().First()), Is.True);
            Assert.That(game.State.CanMakeWish, Is.True);
            yield return Until(() => game.StoryRelic.gameObject.activeSelf, 2f);
            Assert.That(game.QuestTrackingTarget(VillageQuestPage.CampWork), Is.SameAs(game.StoryRelic));
            var clearing = game.State.Rules.CampJoinPoint.Value;
            var direction = game.TrailHeading(game.SurfacePosition(clearing.X, clearing.Z), game.StoryRelic);
            Assert.That(direction.x, Is.Positive);
            Assert.That(direction.z, Is.Negative, "Retrace the road before crossing the ridge.");
            var shrine = game.StoryRelic.transform.position;
            Assert.That(game.Worker.WarpTo(game.SurfacePosition(shrine.x-2f,shrine.z)), Is.True);
            yield return Until(() => game.CameraRig.StoryShot != null, 3f);
            Assert.That(game.ControlsBlocked, Is.True);
            yield return Until(() => game.InRebirthZone && !game.IsWorldTransitioning, 22f);
            Assert.That(game.CameraRig.StoryShot, Is.Null);
            Assert.That(game.State.Journey, Is.EqualTo(SoulJourney.AwaitingGuide));
            Assert.That(game.State.IsSkillLearned(SkillId.SoulGrowth), Is.False);

            game.Hud.OpenDialogue(game.RebirthArea.Guide);
            yield return Choose("영혼의 성장과 시대 목표를 받는다");
            Assert.That(game.State.IsSkillLearned(SkillId.SoulGrowth), Is.True);
            yield return Choose("이 모습 그대로 환생");
            yield return Until(() => !game.State.AwaitingIncarnation && !game.IsWorldTransitioning && !game.InRebirthZone, 8f);
            Assert.That(game.State.HasStartedJourney, Is.True);
            Assert.That(game.State.EraGoal.id, Is.EqualTo("forge-town"));
            Assert.That(game.State.CampFireLit, Is.False);
            Assert.That(game.State.HasWorldProgress("first-camp"), Is.True);

            IEnumerator Choose(string label)
            {
                float deadline = Time.realtimeSinceStartup + 12f;
                while (Time.realtimeSinceStartup < deadline)
                {
                    var dialogue = game.Hud.GetComponentInChildren<ConversationWindowView>();
                    if (dialogue != null)
                    {
                        var selected = ButtonFor(dialogue, label);
                        if (selected != null && selected.interactable)
                        {
                            selected.onClick.Invoke();
                            yield break;
                        }
                        var next = ButtonFor(dialogue, "다음");
                        if (next != null && next.interactable)
                            next.onClick.Invoke();
                    }
                    yield return null;
                }
                Assert.Fail("Missing story choice: " + label);
            }
        }

        [UnityTest, Explicit("Run in a graphical Unity Editor with the Game view visible.")]
        public IEnumerator CaptureSettlementWorkstationsThroughDinner()
        {
            yield return TheCompletedCampTriggersTheShoreEncounterAndFirstRebirth();
            var game = Object.FindFirstObjectByType<VillagePrototype>();
            var s = game.State;
            var folder = Path.GetFullPath("Library/WorkerbornCaptures");
            Directory.CreateDirectory(folder);
            for (int era = 1; era <= 4; era++)
            {
                yield return Until(() => s.TownActive && game.TownSpot(s.NextWork.Site) != null, 8f);
                while (s.NextWork is { } work)
                {
                    yield return null;
                    if (work.Id == Milestone.Listen)
                    {
                        var resident = game.Shopper(s.InterviewTarget(work));
                        var actor = resident.GetComponent<CharacterActor>();
                        Assert.That(actor.Appearance, Is.SameAs(game.Settings.LookForResident(resident.DisplayName)));
                        var outfit = TownWardrobe.Outfit(resident.Neighbour, s.Day, s.Date);
                        var visible = actor.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled).ToArray();
                        foreach (var slot in outfit)
                        {
                            var part = game.Settings.FindItem(slot.Value).EquipmentPart;
                            string cut = part.Pattern(actor.CurrentLook.Male).name;
                            Assert.That(visible.Any(r => r.name.StartsWith("Tailored_" + cut)), Is.True, cut);
                        }
                        Assert.That(game.QuestTrackingTarget(VillageQuestPage.EraGoal), Is.SameAs(resident));
                        Assert.That(game.Worker.WarpTo(resident.transform.position + Vector3.right), Is.True);
                        game.Hud.OpenDialogue(resident);
                        var chat = game.Hud.GetComponentInChildren<ConversationWindowView>();
                        yield return Until(() => ButtonFor(chat, "대화하기") != null, 3);
                        Assert.That(ButtonFor(chat, "안부 묻기"), Is.Null);
                        ButtonFor(chat, "대화하기").onClick.Invoke();
                        yield return Until(() => ButtonFor(chat, "안부 묻기") != null, 3);
                        Assert.That(ButtonFor(chat, "주변 소문"), Is.Not.Null);
                        Assert.That(ButtonFor(chat, "요즘 유행"), Is.Null);
                        Assert.That(ButtonFor(chat, "판촉하기"), Is.Null);
                        ButtonFor(chat, "안부 묻기").onClick.Invoke();
                        yield return Until(() => s.NextWork.Id == Milestone.Recommend, 3);
                        game.Hud.CloseDialogue();
                        continue;
                    }
                    if (work.Id == Milestone.Recommend)
                    {
                        if (s.Minute < 360 || s.Minute >= 1150) s.TrySleep(false);
                        for (int i = 0; i < 144; i++)
                        {
                            work = s.NextWork;
                            var m = s.Town.market;
                            int visitor = m.Visitor(MarketState.Index(work.Site), s.WorldMinute);
                            if (visitor >= 0 && !m.Post(MarketState.Index(work.Site)).Away &&
                                s.WorldMinute - m.visits[visitor].departed < MarketState.Checkout - 20) break;
                            s.AdvanceTime(10f);
                        }
                        yield return null;
                    }
                    var station = game.TownSpot(work.Site);
                    Assert.That(station, Is.Not.Null, work.Title);
                    Assert.That(station.Footing, Is.Not.Null, work.Title);
                    Assert.That(game.QuestTrackingTarget(VillageQuestPage.EraGoal), Is.SameAs(station), work.Title);
                    Assert.That(game.Worker.WarpTo(station.Footing.Value), Is.True, work.Title);
                    if (work.Game == Craft.Service)
                    {
                        int shop = MarketState.Index(work.Site);
                        int who = s.Town.market.Visitor(shop, s.WorldMinute);
                        s.Town.market.Release(game.LegendPlayerId);
                        if (work.Id is Milestone.Sweep or Milestone.Display)
                        {
                            Assert.That(station.Awning, Is.Not.Null);
                            var center = station.transform.position;
                            Assert.That(station.Awning.Obstructs(center + 5 * Vector3.up, center), Is.True);
                            Assert.That(station.Awning.Obstructs(center + Vector3.up * 1.45f + Vector3.back * 4,
                                center + Vector3.back * 2), Is.False);
                            if (game.AtCounter(shop) != null)
                            {
                                station.Use();
                                yield return Until(() => game.Hud.IsDialogueOpen, 2);
                                var dialogue = game.Hud.GetComponentInChildren<ConversationWindowView>();
                                yield return Until(() => ButtonFor(dialogue, "거래하기") != null, 3);
                                Assert.That(game.Hud.IsShopOpen, Is.False);
                                ButtonFor(dialogue, "거래하기").onClick.Invoke();
                                Assert.That(game.Hud.IsShopOpen, Is.True);
                                game.Hud.CloseDialogue();
                            }
                            int action = work.Id == Milestone.Sweep ? (int)MarketAction.Sweep :
                                (int)(s.Town.market.stock[2 * shop].shelf < MarketState.Slots ? MarketAction.FillA : MarketAction.FillB);
                            Assert.That(game.PerformWorld(CampaignAction.HelpCamp, s.MarketCommand(work.Site), action), Is.True);
                        }
                        else
                        {
                            Assert.That(who, Is.GreaterThanOrEqualTo(0));
                            Assert.That(game.PerformWorld(CampaignAction.HelpCamp, s.ServiceCommand("cover", shop), 0), Is.True);
                            var customer = game.Shopper(who);
                            Assert.That(game.QuestTrackingTarget(VillageQuestPage.EraGoal), Is.SameAs(customer));
                            game.Hud.OpenDialogue(customer);
                            var dialogue = game.Hud.GetComponentInChildren<ConversationWindowView>();
                            yield return Until(() => ButtonFor(dialogue, "판촉하기") != null, 3);
                            Assert.That(ButtonFor(dialogue, "대화하기"), Is.Not.Null);
                            Assert.That(ButtonFor(dialogue, "안부 묻기"), Is.Null);
                            ButtonFor(dialogue, "판촉하기").onClick.Invoke();
                            Assert.That(game.Hud.Recommending, Is.True);
                            Assert.That(game.Hud.IsShopOpen, Is.False);
                            game.Hud.TryLeaveDialogue();
                            Assert.That(game.Hud.Recommending, Is.False);
                            Assert.That(game.Hud.IsDialogueOpen, Is.True);
                            yield return Until(() => ButtonFor(dialogue, "판촉하기") != null, 3);
                            ButtonFor(dialogue, "판촉하기").onClick.Invoke();
                            // Escape backs out of the stock grid. The bubble's X ends the conversation.
                            yield return Until(() => ButtonFor(dialogue, "대화 끝내기") != null, 3);
                            ButtonFor(dialogue, "대화 끝내기").onClick.Invoke();
                            Assert.That(game.Hud.Recommending, Is.False);
                            Assert.That(game.Hud.IsDialogueOpen, Is.False);
                            game.Hud.OpenDialogue(customer);
                            yield return Until(() => ButtonFor(dialogue, "판촉하기") != null, 3);
                            ButtonFor(dialogue, "판촉하기").onClick.Invoke();
                            int item = s.Town.market.WantedItem(who, s.Day, s.Date);
                            var stock = game.Hud.GetComponentInChildren<ShopWindowView>();
                            Assert.That(stock, Is.Not.Null);
                            Assert.That(ButtonFor(dialogue, MarketState.Name(item)), Is.Null);
                            Assert.That(game.Hud.TryBuyShopItem(MarketState.Items[item], 1, false), Is.False);
                            yield return null;
                            var tile = stock.GetComponentsInChildren<UiItemView>().First(x =>
                                x.GetComponentsInChildren<UnityEngine.UI.Image>().Any(icon =>
                                    icon.sprite == game.Settings.FindItem(MarketState.Items[item]).InventoryIcon));
                            tile.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                            Assert.That(game.Hud.Recommending, Is.False);
                            Assert.That(s.Town.market.served, Is.False);
                            yield return Until(() => s.Town.market.served, 4);
                            game.Hud.CloseDialogue();
                        }
                        Assert.That(game.Hud.GetComponentInChildren<WorkshopPanel>(), Is.Null);
                        continue;
                    }
                    if (work.Steps.Length > 0 && s.Station(work).Step.Action != StationAction.Hand)
                    {
                        var stage = s.Station(work);
                        var target = game.TownSpot(work.Site);
                        var command = s.StationCommand(stage);
                        if (stage.Step.Timed)
                        {
                            s.AdvanceTime(stage.Seconds + .05f);
                            yield return new WaitForSecondsRealtime(.2f);
                            Assert.That(s.Station(work).Batch.index, Is.GreaterThan(stage.Batch.index));
                            continue;
                        }
                        if (stage.Step.Transfer)
                        {
                            target.Use();
                            Assert.That(game.Hud.MeasuringVessel, Is.True);
                            Assert.That(game.Hud.GetComponentInChildren<WorkshopPanel>(), Is.Null);
                            game.Hud.ReleaseMeasure(null);
                            Assert.That(game.PerformWorld(CampaignAction.HelpCamp, command, stage.Step.Limit - stage.Batch.amount), Is.True);
                        }
                        else
                        {
                            target.Use();
                            Assert.That(s.StationCommand(stage), Is.Not.EqualTo(command), work.Title);
                        }
                        continue;
                    }
                    game.Hud.OpenHandwork(work, station.transform);
                    yield return new WaitForSecondsRealtime(.65f);
                    var panel = game.Hud.GetComponentInChildren<WorkshopPanel>();
                    Assert.That(panel, Is.Not.Null, work.Title);
                    yield return new WaitForEndOfFrame();
                    if (new Handwork(work, s.Town).AtBench)
                    {
                        var surface = panel.GetComponentInChildren<RawImage>();
                        Assert.That(surface, Is.Not.Null, work.Title);
                        Assert.That(surface.texture is RenderTexture rt && rt.IsCreated(), Is.True, work.Title);
                        Assert.That(surface.raycastTarget, Is.False, work.Title);
                    }
                    foreach (var label in panel.GetComponentsInChildren<TMP_Text>())
                        Assert.That(label.isTextTruncated, Is.False, label.text);
                    var texture = ScreenCapture.CaptureScreenshotAsTexture();
                    try
                    {
                        Assert.That(texture.width, Is.Positive);
                        File.WriteAllBytes(Path.Combine(folder, $"{era + 1}-{s.Town.step + 1:00}-{work.Id}.png"), texture.EncodeToPNG());
                    }
                    finally { Object.Destroy(texture); }
                    game.Hud.CloseHandwork();
                    int result = work.Game == Craft.Decide ? 0 : work.Goal;
                    string stationAction = s.WorkCommand(work);
                    if (work.Steps.Length > 0)
                    {
                        var current = s.Station(work);
                        stationAction = s.StationCommand(current);
                        if (work.Game != Craft.Decide) result = current.Step.Limit;
                    }
                    Assert.That(game.PerformWorld(CampaignAction.HelpCamp, stationAction, result), Is.True, work.Title);
                }
                if (era == 4) break;
                if (era == 3) Assert.That(s.DinnerComplete && s.CommerceOpen, Is.True);
                Assert.That(s.TryProposeEraGoal(s.EraGoal.managerId), Is.True);
                Assert.That(s.TryAdvanceEra(), Is.True);
                Assert.That(s.TryReceiveEraGoal(), Is.True);
                Assert.That(s.TryDepartIncarnation(IncarnationDeparture.KeepAppearance), Is.True);
                Assert.That(s.TryIncarnate(s.LifeLook.GetValueOrDefault()), Is.True);
                yield return null;
            }
            Assert.That(s.ProjectReady && !s.CanAdvanceEra, Is.True);
            var saved = JsonUtility.FromJson<MarketState>(JsonUtility.ToJson(s.Town.market));
            Assert.That(saved.Valid && saved.served, Is.True);
            Assert.That(saved.InterviewCount, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator EmptyWorldStartsAndRestoresThePlayerWithoutDemoResidentsJobsOrFacilities()
        {
            SelectAuthoredWorld();
            var game = CreateWorld(withContent: false);
            yield return null;
            AssertEmptyWorld(game);
            Vector3 destination = new Vector3(-3f, 0f, 3f);
            game.Worker.CommandMove(destination);
            yield return Until(() => game.Worker.InReach(destination, .25f), 5f);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            Assert.That(game.State.TryEquip(game.State.Inventory.Entries[0].Id), Is.True);
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Gold, 25), Is.True);
            Assert.That(game.SaveGame(true), Is.True);
            Assert.That(sceneWorld.HasSave, Is.True);
            Vector3 savedPosition = game.Worker.StandingPosition;

            Object.Destroy(worldRoot);
            yield return null;
            SelectAuthoredWorld();
            game = CreateWorld(withContent: false);
            yield return null;
            AssertEmptyWorld(game);
            Assert.That(game.Worker.InReach(savedPosition, .25f), Is.True);
            Assert.That(game.State.Equipment[EquipmentSlot.MainHand], Is.EqualTo(ItemIds.Axe));
            Assert.That(game.State.Gold, Is.EqualTo(25));
        }

        [UnityTest]
        public IEnumerator NewResidentJobRegionAndFacilityUseTheSameRuntimeWithoutTheDemoContent()
        {
            SelectAuthoredWorld();
            var game = CreateWorld(withContent: true);
            yield return null;
            var provider = game.Interactables.Single();
            Assert.That(provider.DisplayName, Is.EqualTo("새 작업자"));
            Assert.That(provider.Role, Is.EqualTo(VillageRole.Resident));
            Assert.That(game.CurrentArea.Name, Is.EqualTo("바람 언덕"));
            Assert.That(game.Hud.Jobs.Jobs.Single().Id, Is.EqualTo("hill_branch_delivery"));
            Assert.That(game.Hud.Jobs.Jobs.Single().Workplace, Is.SameAs(provider));
            Assert.That(game.FindInteraction(VillageRole.Farmer), Is.Null);
            Assert.That(game.State.IntroAccepted, Is.False);
            var plot = game.BuildPlots.Single();
            Assert.That(game.BuildFacility(plot, 0), Is.True);
            Assert.That(plot.InstalledFacility.Id, Is.EqualTo("hill_workshop"));
            var resident = provider.GetComponent<HarvestWorker>();
            var facility = plot.GetComponentInChildren<VillageFacility>();
            yield return Until(() => provider.Routine.Activity == NpcActivity.Working &&
                resident.InReach(facility.StandingPoint.position, .5f), 8f);

            provider.RequestInteraction(game.Worker);
            yield return Until(() => game.Hud.IsSpeakingWith(provider), 8f);
            var conversation = game.Hud.GetComponentInChildren<ConversationWindowView>();
            yield return Until(() => ButtonFor(conversation, "아르바이트") != null, 3f);
            ButtonFor(conversation, "아르바이트").onClick.Invoke();
            yield return Until(() => ButtonFor(conversation, "일을 맡는다") != null, 3f);
            ButtonFor(conversation, "일을 맡는다").onClick.Invoke();
            Assert.That(game.State.Job, Is.EqualTo(JobStatus.Active));
            Assert.That(game.State.JobRequirement, Is.EqualTo(3));
            Assert.That(game.State.CurrentJobRule.Id, Is.EqualTo("hill_branch_delivery"));
            Assert.That(game.State.Inventory.TryAdd(ItemIds.Branch, 3), Is.True);
            Assert.That(game.QuestTrackingTarget(VillageQuestPage.FarmJob), Is.SameAs(provider));
            game.Hud.CloseDialogue();
            provider.RequestInteraction(game.Worker);
            yield return Until(() => game.Hud.IsSpeakingWith(provider), 8f);
            conversation = game.Hud.GetComponentInChildren<ConversationWindowView>();
            yield return Until(() => ButtonFor(conversation, "아르바이트") != null, 3f);
            ButtonFor(conversation, "아르바이트").onClick.Invoke();
            yield return Until(() => ButtonFor(conversation, "납품한다") != null, 3f);
            ButtonFor(conversation, "납품한다").onClick.Invoke();
            Assert.That(game.State.Gold, Is.EqualTo(17));
            Assert.That(game.State.Job, Is.EqualTo(JobStatus.Completed));
            Assert.That(game.State.IntroAccepted, Is.False);
            Assert.That(game.SaveGame(true), Is.True);

            Object.Destroy(worldRoot);
            yield return null;
            SelectAuthoredWorld();
            game = CreateWorld(withContent: true);
            yield return null;
            Assert.That(game.CurrentArea.Name, Is.EqualTo("바람 언덕"));
            Assert.That(game.BuildPlots.Single().InstalledFacility.Id, Is.EqualTo("hill_workshop"));
            Assert.That(game.State.JobRecord("hill_branch_delivery").completions, Is.EqualTo(1));
            Assert.That(game.State.Gold, Is.EqualTo(17));
            Assert.That(game.Interactables.Single().GetComponent<HarvestWorker>().CharacterId, Is.EqualTo("hill_worker"));
        }

        [UnityTest]
        public IEnumerator SavedFacilityResidentIsBoundOnceWithItsPlotScopedIdentity()
        {
            const string residentId = "plot/hill_plot/hill_workshop/character/0";
            SelectAuthoredWorld();
            var game = CreateWorld(withContent: true, residentInFacility: true);
            yield return null;
            Assert.That(game.Interactables, Is.Empty);
            Assert.That(game.BuildFacility(game.BuildPlots.Single(), 0), Is.True);
            var resident = game.Interactables.Single().GetComponent<HarvestWorker>();
            Assert.That(resident.CharacterId, Is.EqualTo(residentId));
            Assert.That(resident.CharacterState.Inventory.TryAdd(ItemIds.Branch, 4), Is.True);
            Assert.That(game.SaveGame(true), Is.True);

            Object.Destroy(worldRoot);
            yield return null;
            SelectAuthoredWorld();
            game = CreateWorld(withContent: true, residentInFacility: true);
            yield return null;

            var provider = game.Interactables.Single();
            resident = provider.GetComponent<HarvestWorker>();
            Assert.That(game.BuildPlots.Single().InstalledFacility.Id, Is.EqualTo("hill_workshop"));
            Assert.That(resident.CharacterId, Is.EqualTo(residentId));
            Assert.That(game.FindCharacter(residentId), Is.SameAs(resident));
            Assert.That(game.FindCharacter("hill_worker"), Is.Null);
            Assert.That(resident.CharacterState.Inventory.Count(ItemIds.Branch), Is.EqualTo(4));
            Assert.That(provider.GetComponents<NpcRoutine>(), Has.Length.EqualTo(1));
            Assert.That(provider.Routine, Is.SameAs(provider.GetComponent<NpcRoutine>()));
            Assert.That(game.CaptureSave().characters.Single().characterId, Is.EqualTo(residentId));
        }

        [UnityTest]
        public IEnumerator RepeatedBindingReusesAnAuthoredRoutineAndPreservesAnInactiveResident()
        {
            var game = CreateWorld(withContent: true, preattachedRoutine: true);
            yield return null;
            var provider = game.Interactables.Single();
            var actor = provider.GetComponent<CharacterActor>();
            var resident = provider.GetComponent<HarvestWorker>();
            var routine = provider.Routine;
            var state = resident.CharacterState;
            Assert.That(routine, Is.Not.Null);
            Assert.That(provider.GetComponents<NpcRoutine>(), Has.Length.EqualTo(1));
            Assert.That(state.Inventory.TryAdd(ItemIds.Branch, 4), Is.True);

            game.BindNpcCharacter(actor, "another-discovery-path");
            actor.gameObject.SetActive(false);
            game.BindNpcCharacter(actor);
            actor.gameObject.SetActive(true);
            yield return null;

            Assert.That(resident.CharacterId, Is.EqualTo("hill_worker"));
            Assert.That(game.FindCharacter("hill_worker"), Is.SameAs(resident));
            Assert.That(game.FindCharacter("another-discovery-path"), Is.Null);
            Assert.That(resident.CharacterState, Is.SameAs(state));
            Assert.That(state.Inventory.Count(ItemIds.Branch), Is.EqualTo(4));
            Assert.That(provider.Routine, Is.SameAs(routine));
            Assert.That(provider.GetComponents<NpcRoutine>(), Has.Length.EqualTo(1));
            Assert.That(game.CaptureSave().characters, Has.Length.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator MealAndRestSchedulesHoldTheResidentUntilTheBreakEnds()
        {
            var game = CreateWorld(withContent: true, scheduledBreaks: true);
            yield return null;
            var resident = game.Interactables.Single().GetComponent<HarvestWorker>();
            yield return Until(() => resident.IsEating, 5f);
            yield return Until(() => !resident.IsEating && resident.Action == WorkerAction.Sitting, 8f);
            Assert.That(resident.CharacterState.Inventory.Count(ItemIds.Bread), Is.LessThan(3));
            Assert.That(game.State.Minute, Is.LessThan(510f));
            yield return new WaitForSecondsRealtime(2f);
            Assert.That(resident.Action, Is.EqualTo(WorkerAction.Sitting));

            game.State.AdvanceTime((511f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return Until(() => resident.Action == WorkerAction.Sitting && !resident.IsEating, 5f);
            yield return new WaitForSecondsRealtime(2f);
            Assert.That(resident.Action, Is.EqualTo(WorkerAction.Sitting));
            game.State.AdvanceTime((541f - game.State.Minute) / game.State.Rules.MinutesPerSecond);
            yield return Until(() => resident.Action != WorkerAction.Sitting, 5f);
        }

        [UnityTest]
        public IEnumerator SuccessfulGearChangesCancelMovementButFailedEquipDoesNot()
        {
            var game = CreateWorld(withContent: false);
            yield return null;
            var state = game.State;
            Assert.That(state.Inventory.TryAdd(ItemIds.Axe, 1), Is.True);
            int axe = state.Inventory.Entries.Single().Id;
            game.Worker.CommandMove(new Vector3(-5f, 0f, 5f));
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
            Assert.That(state.TryEquip(-1), Is.False);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
            Assert.That(state.TryEquip(axe), Is.True);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));
            game.Worker.CommandMove(new Vector3(4f, 0f, 4f));
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Moving));
            Assert.That(state.TryUnequip(EquipmentSlot.MainHand), Is.True);
            Assert.That(game.Worker.Action, Is.EqualTo(WorkerAction.Idle));
        }

        private void AssertEmptyWorld(VillagePrototype game)
        {
            Assert.That(game.State, Is.Not.Null);
            Assert.That(game.Worker, Is.Not.Null);
            Assert.That(game.InRebirthZone, Is.False);
            Assert.That(game.State.AwaitingIncarnation, Is.False);
            Assert.That(game.State.IsSkillLearned(SkillId.SoulGrowth), Is.True);
            Assert.That(game.Worker.GetComponent<UnityEngine.AI.NavMeshAgent>().isOnNavMesh, Is.True);
            Assert.That(game.Interactables, Is.Empty);
            Assert.That(game.Crops, Is.Empty);
            Assert.That(game.BuildPlots, Is.Empty);
            Assert.That(game.State.Rules.Jobs, Is.Empty);
            Assert.That(game.Hud.Jobs.Jobs, Is.Empty);
            var quests = new List<QuestProgress>();
            QuestProgress.Read(game.State, game.LegendPlayerId, "의뢰인", "시대 전환 장소", quests);
            Assert.That(quests, Is.Empty);
        }

        private void SelectAuthoredWorld()
        {
            // These scenarios author their scene in memory, so there is no build index to launch.
            CloseTestSession();
            sceneWorld ??= LocalWorld.New();
            sceneProfile ??= PortableCharacter.New();
            typeof(VillageSession).GetMethod("Select", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(VillageSession.Instance, new object[] { sceneWorld, sceneProfile });
        }

        private static void CloseTestSession()
        {
            if (VillageSession.Instance != null)
                typeof(VillageSession).GetMethod("Shutdown", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(VillageSession.Instance, new object[] { false });
        }

        private VillagePrototype CreateWorld(bool withContent, bool residentInFacility = false, bool preattachedRoutine = false,
            bool scheduledBreaks = false)
        {
            worldRoot = new GameObject("World shell");
            worldRoot.SetActive(false);
            var map = Child(worldRoot.transform, "Map");
            var terrainData = new TerrainData { heightmapResolution = 33, size = new Vector3(40f, 2f, 40f) };
            ownedAssets.Add(terrainData);
            var terrain = Terrain.CreateTerrainGameObject(terrainData).GetComponent<Terrain>();
            terrain.transform.SetParent(map, false);
            terrain.transform.localPosition = new Vector3(-20f, 0f, -20f);
            var navigation = worldRoot.AddComponent<VillageNavigation>();
            Set(navigation, "terrain", terrain);
            Set(navigation, "obstacleRoot", map);
            var settings = Object.Instantiate(Load<VillageSettings>("Data/VillageSettings.asset"));
            ownedAssets.Add(settings);
            Set(settings, "defaultJob", null);
            Set(settings, "introQuest", null);
            Set(settings, "expansionQuest", null);
            Set(settings, "farmFoundation", null);
            Set(settings, "woodcuttingLegend", null);
            Set(settings, "dialogueOffers", Array.Empty<DialogueOffer>());
            Set(settings, "npcConversations", Array.Empty<NpcConversation>());
            Set(settings, "plotFacilities", Array.Empty<PlotFacilityDefinition>());
            Set(settings, "startHour", 8);
            Set(settings, "minutesPerSecond", .1f);
            var camera = Child(worldRoot.transform, "Camera").gameObject.AddComponent<Camera>();
            var rig = camera.gameObject.AddComponent<VillageCameraRig>();
            var hud = Object.Instantiate(Load<GameObject>("Prefabs/UI/VillageHUD.prefab"), worldRoot.transform).GetComponent<VillageHud>();
            var region = Child(map, "Region").gameObject.AddComponent<VillageMapRegion>();
            Set(region, "width", 40f);
            Set(region, "depth", 40f);
            Set(region, "mapName", withContent ? "바람 언덕" : "빈 지역");
            Set(region, "mapDescription", withContent ? "새 작업소가 있는 언덕." : "");
            if (withContent)
                AddContent(settings, map, residentInFacility, preattachedRoutine, scheduledBreaks);

            var game = worldRoot.AddComponent<VillagePrototype>();
            Set(game, "settings", settings);
            Set(game, "mapRoot", map);
            Set(game, "navigation", navigation);
            Set(game, "worldCamera", camera);
            Set(game, "cameraRig", rig);
            Set(game, "hud", hud);
            Set(game, "mapRegion", region);
            Set(game, "spawnPoint", Child(worldRoot.transform, "Spawn"));
            Set(game, "restPoint", Child(worldRoot.transform, "Recovery"));
            Set(game, "droppedItems", Child(worldRoot.transform, "Drops"));
            Set(game, "groundPickupTemplate", Load<GameObject>("Prefabs/Items/GroundPickup.prefab").GetComponent<GroundPickup>());
            Set(game, "interiorsRoot", Child(worldRoot.transform, "Interiors"));
            worldRoot.SetActive(true);
            return game;
        }

        private void AddContent(VillageSettings settings, Transform map, bool residentInFacility, bool preattachedRoutine, bool scheduledBreaks)
        {
            var facilityType = Asset<VillageFacilityType>();
            var templateRoot = Child(worldRoot.transform, "Facility template storage");
            templateRoot.gameObject.SetActive(false);
            var template = Child(templateRoot, "New workshop");
            Set(template.gameObject.AddComponent<VillageFacility>(), "facilityType", facilityType);
            var facility = Asset<PlotFacilityDefinition>();
            Set(facility, "id", "hill_workshop");
            Set(facility, "title", "언덕 작업소");
            Set(facility, "prefab", template.gameObject);
            Set(settings, "plotFacilities", new[] { facility });
            var plot = Child(map, "Hill plot").gameObject.AddComponent<VillagePlot>();
            plot.transform.localPosition = new Vector3(5f, 0f, 3f);
            Set(plot, "plotId", "hill_plot");
            Set(plot, "sign", Child(plot.transform, "Plot sign").gameObject.AddComponent<VillagePlotSign>());

            var job = Asset<PartTimeJobDefinition>();
            Set(job, "id", "hill_branch_delivery");
            Set(job, "title", "나뭇가지 납품");
            Set(job, "item", settings.FindItem(ItemIds.Branch));
            Set(job, "tiers", new[] { new JobTierDefinition { quantity = 3, gold = 17, experience = 4 } });
            var dialogue = Asset<DialogueDefinition>();
            Set(dialogue, "topics", new[]
            {
                new DialogueTopicDefinition { action = DialogueAction.Greeting, text = "안녕하세요." },
                new DialogueTopicDefinition { action = DialogueAction.Job, keyword = "아르바이트", text = "나뭇가지를 모아 주세요." }
            });
            var resident = Asset<NpcDefinition>();
            Set(resident, "id", "hill_worker");
            Set(resident, "displayName", "새 작업자");
            Set(resident, "appearance", settings.Player);
            Set(resident, "job", job);
            Set(resident, "dialogue", dialogue);
            Set(resident, "startingFood", settings.FindItem(ItemIds.Bread));
            Set(resident, "startingFoodCount", 3);
            var schedule = new NpcScheduleEntry();
            Set(schedule, "activity", NpcActivity.Working);
            Set(schedule, "facility", facilityType);
            Set(schedule, "startMinute", scheduledBreaks ? 540 : 0);
            Set(schedule, "endMinute", 1440);
            if (scheduledBreaks)
            {
                var meal = new NpcScheduleEntry();
                Set(meal, "activity", NpcActivity.Eating);
                Set(meal, "startMinute", 0);
                Set(meal, "endMinute", 510);
                var rest = new NpcScheduleEntry();
                Set(rest, "activity", NpcActivity.Resting);
                Set(rest, "startMinute", 510);
                Set(rest, "endMinute", 540);
                Set(resident, "dailySchedule", new[] { meal, rest, schedule });
            }
            else
                Set(resident, "dailySchedule", new[] { schedule });
            var actor = Object.Instantiate(Load<GameObject>("Prefabs/Characters/Player.prefab"), residentInFacility ? template : map).GetComponent<CharacterActor>();
            actor.transform.localPosition = new Vector3(1.5f, 0f, 1f);
            Set(actor, "playerSettings", null);
            Set(actor, "npc", resident);
            var interaction = actor.gameObject.AddComponent<VillageInteractable>();
            Set(interaction, "definition", resident);
            interaction.AssignPersistentId("hill_worker");
            if (preattachedRoutine)
                actor.gameObject.AddComponent<NpcRoutine>();
        }

        private T Asset<T>() where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            ownedAssets.Add(asset);
            return asset;
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(AssetRoot + path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static void Set(object target, string name, object value)
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, name);
            field.SetValue(target, value);
        }

        private static Button ButtonFor(ConversationWindowView conversation, string text) =>
            conversation.GetComponentsInChildren<Button>().FirstOrDefault(button => button.interactable &&
                button.GetComponentInChildren<TMP_Text>()?.text == text);

        private static IEnumerator Until(Func<bool> condition, float seconds)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(condition(), Is.True, "The independent world did not reach the expected state.");
        }
    }
}
#endif
