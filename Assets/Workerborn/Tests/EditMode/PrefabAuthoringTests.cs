using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using TMPro;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Workerborn.Tests
{
    public sealed class PrefabAuthoringTests
    {
        [Test]
        public void WorkshopSheetsAndAuthoredIconsAreResolvedByTheImporter()
        {
            foreach (string sheet in new[] { "Equipment", "Workshop", "Talents", "Provisions", "TrailIcons" })
            {
                var sprites = Resources.LoadAll<Sprite>(sheet);
                Assert.That(sprites.Length, Is.EqualTo(25), sheet);
                Assert.That(sprites.Select(s => s.name).Distinct().Count(), Is.EqualTo(25), sheet);
                foreach (var sprite in sprites)
                {
                    Assert.That(sprite.rect.width, Is.GreaterThan(50), sprite.name);
                    Assert.That(sprite.rect.height, Is.GreaterThan(50), sprite.name);
                }
            }
            foreach (var skill in AssetDatabase.FindAssets("t:SkillDefinition", new[] { "Assets/Workerborn/Data/Skills" }))
            {
                var def = AssetDatabase.LoadAssetAtPath<SkillDefinition>(AssetDatabase.GUIDToAssetPath(skill));
                Assert.That(def.Icon, Is.Not.Null, def.name);
                Assert.That(def.Icon.name, Is.EqualTo(def.name));
            }
            foreach (var item in AssetDatabase.FindAssets("t:ItemDefinition", new[] { "Assets/Workerborn/Data/Items" }))
            {
                var def = AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(item));
                Assert.That(def.Icon, Is.Not.Null, def.name);
                var spec = def.ToSpec();
                if (spec.Width == 1 && spec.Height == 1 && def.Id != "field_cap") continue;
                Assert.That(def.InventoryIcon, Is.Not.SameAs(def.Icon), def.Id);
                Assert.That(def.InventoryIcon.name, Is.EqualTo(def.Id));
                Assert.That(def.Icon.name, Is.EqualTo(def.Id));
                Assert.That(def.InventoryIcon.rect.size, Is.EqualTo(new Vector2(spec.Width * 52 - 6, spec.Height * 52 - 6) * 3), def.Id);
                Assert.That(def.Icon.rect.size, Is.EqualTo(new Vector2(138, 138)), def.Id);
            }
            foreach (var order in Enumerable.Range(1, 6).SelectMany(SettlementStory.Chapter).Concat(SettlementStory.Jobs)
                .Append(SettlementStory.WeaveStrap).Append(SettlementStory.MendStrap))
                Assert.That(WorkshopIcons.Get(order.Icon), Is.Not.Null, order.Title);
        }

        [Test]
        public void EveryItemTierHasASlicedFrameAndTheNoticesHaveTheirOwnArtwork()
        {
            var emblems = Resources.LoadAll<Sprite>("TrailEmblems").ToDictionary(s => s.name);
            foreach (ItemRarity tier in System.Enum.GetValues(typeof(ItemRarity)))
            {
                var sprite = emblems[tier.ToString()];
                Assert.That(sprite.border.x, Is.GreaterThan(0), tier.ToString());
                Assert.That(sprite.border.x + sprite.border.z, Is.LessThan(sprite.rect.width));
                Assert.That(sprite.border.y + sprite.border.w, Is.LessThan(sprite.rect.height));
            }
            Assert.That(emblems.Keys, Is.SupersetOf(new[] { "Accepted", "Completed", "Level", "Cooking" }));
            Assert.That(Resources.Load<Texture2D>("DressingStudio"), Is.Not.Null);
            Assert.That(Resources.Load<Shader>("GarmentIcon"), Is.Not.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<ItemDefinition>("Assets/Workerborn/Data/Items/legend_axe.asset").Rarity,
                Is.EqualTo(ItemRarity.Legendary));
        }

        [TestCase("field_coat", "traveler_coat")]
        [TestCase("field_belt", "traveler_belt")]
        [TestCase("field_gloves", "traveler_gloves")]
        [TestCase("field_boots", "traveler_boots")]
        [TestCase("woodcutting_axe", "legend_axe")]
        public void DifferentEquipmentHasDifferentWornAndGroundModels(string id, string otherId)
        {
            ItemDefinition Load(string file) => AssetDatabase.LoadAssetAtPath<ItemDefinition>($"Assets/Workerborn/Data/Items/{file}.asset");
            var a = Load(id);
            var b = Load(otherId);
            var drops = a.GroundPrefab.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).ToArray();
            var others = b.GroundPrefab.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).ToArray();
            Assert.That(drops, Is.Not.Empty);
            Assert.That(others, Is.Not.Empty);
            Assert.That(drops.Intersect(others), Is.Empty);
            Assert.That(a.EquipmentPart, Is.Not.SameAs(b.EquipmentPart));
            if (id == "woodcutting_axe")
            {
                Assert.That(a.EquipmentPart.Prefab, Is.Not.SameAs(b.EquipmentPart.Prefab));
                Assert.That(a.ToSpec().Height, Is.EqualTo(3));
                Assert.That(b.ToSpec().Height, Is.EqualTo(3));
                Assert.That(Load("hunting_dagger").ToSpec().Height, Is.EqualTo(2));
            }
            else
            {
                Assert.That(a.EquipmentPart.P09ArmorSet, Is.Not.EqualTo(b.EquipmentPart.P09ArmorSet));
            }
        }

        [Test]
        public void CampaignPricesAndPublicWorksUseTheSameSmallCoin()
        {
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/RefugeeCampSettings.asset");
            var coin = settings.FindItem(ItemIds.Gold).ToSpec();
            Assert.That(coin.Price, Is.EqualTo(1));
            Assert.That(coin.MaxStack, Is.EqualTo(100000));
            Assert.That(settings.FindItem(ItemIds.Bread).ToSpec().Price, Is.EqualTo(1000));
            Assert.That(settings.FindItem(ItemIds.Timber).ToSpec().Price, Is.EqualTo(300));
            var story = AssetDatabase.LoadAssetAtPath<CampaignStoryDefinition>("Assets/Workerborn/Data/Quests/RefugeeJourney.asset");
            var goals = story.Rules.eraGoals.Where(goal => goal.Commission).ToArray();
            Assert.That(goals.Select(g => g.Cost(1)), Is.EqualTo(new[] { 8000, 24000 }));
            Assert.That(goals.Select(g => g.Site), Is.EqualTo(new[] { WorkSite.Trail, WorkSite.HarbourYard }));
            Assert.That(goals.All(g => g.IsConfigured && g.managerId == "campcook"), Is.True);
        }

        [Test]
        public void WorkbenchHasAnImportedModelAtEverySlot()
        {
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/RefugeeCampSettings.asset");
            Assert.That(settings.marketStalls.Length, Is.EqualTo(MarketState.Clerks.Length));
            Assert.That(settings.marketStalls.Distinct().Count(), Is.EqualTo(MarketState.Clerks.Length));
            foreach (var stall in settings.marketStalls) Assert.That(stall, Is.Not.Null);
            foreach (var id in MarketState.Items) Assert.That(settings.FindItem(id).WorldPrefab, Is.Not.Null, id);
            Assert.That(settings.benchModels.Length, Is.EqualTo(System.Enum.GetValues(typeof(BenchProp)).Length));
            foreach (var prop in settings.benchModels)
            {
                Assert.That(prop, Is.Not.Null);
                Assert.That(prop.GetComponentsInChildren<Renderer>(true), Is.Not.Empty, prop.name);
            }
            var shader = Resources.Load<Shader>("BenchSurface");
            Assert.That(shader, Is.Not.Null);
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, shader.name);
            Assert.That(shader.isSupported, Is.True);
        }

        [Test]
        public void ConfiguredEntrySceneCanBeLoadedByBothClientAndServer()
        {
            var startup = VillageStartup.Load();
            Assert.That(startup, Is.Not.Null);
            Assert.That(startup.BuildIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(startup.EntryMap, Is.Not.Null);
            Assert.That(startup.EntryMap.IsConfigured, Is.True);
            Assert.That(startup.TryResolve(startup.EntryMap.Id, out var map, out string path), Is.True);
            Assert.That(map, Is.SameAs(startup.EntryMap));
            Assert.That(path, Is.EqualTo(startup.ScenePath));
            Assert.That(startup.TryFindScene(path, out var owner), Is.True);
            Assert.That(owner, Is.SameAs(map));
        }

        [Test]
        public void CalendarAssetsRepeatFestivalsAndResidentSchedulesUseFortnightDays()
        {
            var calendar = new SeasonalCalendarRules();
            var seasons = new (VillageSeason Season, string Title)[]
            {
                (VillageSeason.Samhain, "사윈 축제"), (VillageSeason.Imbolc, "이몰륵 축제"),
                (VillageSeason.Beltane, "발타너 축제"), (VillageSeason.Lughnasadh, "루너서 축제")
            };
            foreach (string map in new[] { "RefugeeCampSettings", "VillageSettings" })
            {
                var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>($"Assets/Workerborn/Data/{map}.asset");
                Assert.That(settings, Is.Not.Null);
                foreach (var (season, title) in seasons)
                {
                    var festival = settings.CalendarEvents.Single(entry => entry.Title == title);
                    int start = calendar.SeasonStart(1, season);
                    Assert.That(festival.OccursOn(start, calendar), Is.True);
                    Assert.That(festival.OccursOn(start + 2, calendar), Is.True);
                    Assert.That(festival.OccursOn(start + 3, calendar), Is.False);
                    Assert.That(festival.OccursOn(start + calendar.DaysPerYear, calendar), Is.True);
                }
                Assert.That(new SerializedObject(settings).FindProperty("startHour").intValue * 60,
                    Is.EqualTo(VillageCalendar.DayStartMinute));
            }

            var npc = AssetDatabase.LoadAssetAtPath<NpcDefinition>("Assets/Workerborn/Data/NPCs/Noah.asset");
            var state = new VillageState(new VillageRules { InitialMinute = 750 });
            var world = state.ExportWorld();
            foreach (int day in new[] { 10, 11, 16, 26, 59, 60 })
            {
                world.day = day;
                state.ApplyWorld(world);
                var entry = NpcScheduleEntry.Resolve(npc.DailySchedule, state, npc.Job);
                Assert.That(entry.Activity, Is.EqualTo(state.Date.DayOfFortnight <= 10 ? NpcActivity.Resting : NpcActivity.Working));
            }
        }

        [Test]
        public void OnlySevereForecastsLimitOutdoorVisibility()
        {
            var weather = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Workerborn/Prefabs/World/VillageWeather.prefab")
                .GetComponentInChildren<VillageWeather>(true);
            var seen = new System.Collections.Generic.HashSet<string>();
            for (int day = 1; day <= 500; day++)
            {
                var profile = weather.ProfileForDay(day);
                if (!seen.Add(profile.name))
                    continue;
                var visibility = weather.VisibilityFor(profile);
                Assert.That(visibility.Snow, Is.EqualTo(profile.name == "VillageSnow"));
                Assert.That(visibility.Range > 0f, Is.EqualTo(profile.name is "VillageSnow" or "Heavy Rain"));
            }
            Assert.That(seen, Does.Contain("VillageSnow"));
            Assert.That(seen, Does.Contain("Heavy Rain"));
            Assert.That(seen, Does.Contain("Light Rain"));
        }

        [Test]
        public void EachResidentHasAnAuthoredLookIndependentOfThePlayerAndPrototype()
        {
            const string root = "Assets/Workerborn/Data/";
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>(root + "RefugeeCampSettings.asset");
            var companions = new[] { "CampCook", "CampWoodcutter", "CampHunter" };
            var looks = new System.Collections.Generic.HashSet<CharacterDefinition>();
            var styles = new System.Collections.Generic.HashSet<int>();
            var details = new System.Collections.Generic.HashSet<Texture2D>();
            var garments = new System.Collections.Generic.HashSet<(int body, int outfit)>();
            for (int who = 0; who < NeighbourNote.Count; who++)
            {
                string name = NeighbourNote.Name(who);
                var definition = who < NeighbourNote.FirstCompanion ? settings.LookForResident(name) :
                    AssetDatabase.LoadAssetAtPath<NpcDefinition>(root + "NPCs/" + companions[who - NeighbourNote.FirstCompanion] + ".asset").Appearance;
                Assert.That(definition != null && definition != settings.Player && looks.Add(definition), Is.True, name);
                Assert.That(definition.BasePrefab != null && definition.UsesP09 && !definition.EquipmentOnlyClothing, Is.True, name);
                var look = definition.DefaultLook;
                Assert.That(look.hairTint > 0 && look.eyeTint > 0 && look.browTint > 0, Is.True, name);
                Assert.That(styles.Add(look.hair), Is.True, name);
                Assert.That(definition.FaceDetail != null && details.Add(definition.FaceDetail), Is.True, name);
                Assert.That(look.outfit > 0 && garments.Add((look.body, look.outfit)), Is.True, name);
                Assert.That(look.faceShape, Is.Not.EqualTo(default(CharacterFaceShape)), name);
                Assert.That(look.bodyShape, Is.Not.EqualTo(default(CharacterBodyShape)), name);
            }
            foreach (string old in new[] { "Mira", "Noah", "Lena", "FateGuide" })
                Assert.That(looks.Contains(AssetDatabase.LoadAssetAtPath<CharacterDefinition>(root + "Characters/" + old + ".asset")), Is.False);
        }

        [Test]
        public void ResidentsHaveIndividualVoicesAndExplicitConversationPartners()
        {
            const string root = "Assets/Workerborn/Data/";
            var lines = new System.Collections.Generic.HashSet<string>();
            var books = new System.Collections.Generic.HashSet<DialogueDefinition>();
            void Check(string line)
            {
                Assert.That(string.IsNullOrWhiteSpace(line), Is.False);
                Assert.That(lines.Add(line), Is.True, line);
            }

            foreach (string id in new[] { "CampCook", "CampHunter", "CampWoodcutter", "Noah",
                "Mira", "Lena", "PlotMerchant", "PlotInnkeeper" })
            {
                var npc = AssetDatabase.LoadAssetAtPath<NpcDefinition>(root + "NPCs/" + id + ".asset");
                Assert.That(books.Add(npc.Dialogue), Is.True, id);
                foreach (var topic in npc.Dialogue.Topics) Check(topic.text);
                var s = npc.Speech;
                foreach (var line in new[] { s.eat, s.hungry, s.gather, s.rest, s.seekSupply, s.noFood, s.contribute,
                    s.cold, s.hot, s.askToTrade, s.examine, s.thank, s.leave, s.offer, s.ride, s.walk,
                    npc.WakeRemark, npc.CombatStart, npc.CombatRetreat, npc.CombatEnd }) Check(line);
            }
            foreach (string scene in new[] { "VillageSettings", "RefugeeCampSettings" })
            {
                var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>(root + scene + ".asset");
                var topics = settings.NpcConversations;
                foreach (var t in topics)
                {
                    Assert.That(t.Speaker != t.Partner, Is.True, "A missing actor denotes the player only.");
                    if (t.Speaker == null || t.Partner == null) Assert.That(t.SmallTalk, Is.Not.EqualTo(SmallTalkTopic.None));
                    foreach (var line in t.Lines) Check(line.Text);
                }
                var residents = topics.SelectMany(t => new[] { t.Speaker, t.Partner }).Where(n => n != null).Distinct();
                foreach (var resident in residents)
                    foreach (var kind in new[] { SmallTalkTopic.Wellbeing, SmallTalkTopic.Rumors })
                        Assert.That(topics.Any(t => t.SmallTalk == kind &&
                            (t.Speaker == resident && t.Partner == null || t.Partner == resident && t.Speaker == null)),
                            Is.True, resident.DisplayName);
            }
        }

        [Test]
        public void RefugeeCampHasVariedContextualConversationsAndBatchWork()
        {
            var settings = AssetDatabase.LoadAssetAtPath<VillageSettings>("Assets/Workerborn/Data/RefugeeCampSettings.asset");
            var topics = settings.NpcConversations;
            Assert.That(topics.Length, Is.GreaterThanOrEqualTo(30));
            Assert.That(topics.All(topic => topic.Lines.Length >= 2), Is.True);
            Assert.That(topics.SelectMany(topic => topic.Lines).Select(line => line.Text).Distinct().Count(),
                Is.EqualTo(topics.Sum(topic => topic.Lines.Length)));
            foreach (string resident in new[] { "CampHunter", "CampWoodcutter" })
            {
                var definition = AssetDatabase.LoadAssetAtPath<NpcDefinition>($"Assets/Workerborn/Data/NPCs/{resident}.asset");
                var work = definition.DailySchedule.Single(entry =>
                    entry.Production is NpcProductionMode.HarvestInput or NpcProductionMode.HuntInput);
                Assert.That(work.SupplyBatchSize, Is.EqualTo(4));
            }
        }

        [Test]
        public void RefugeesHaveDistinctPersonalitiesAndNightRoutines()
        {
            NpcDefinition Load(string name) => AssetDatabase.LoadAssetAtPath<NpcDefinition>("Assets/Workerborn/Data/NPCs/" + name + ".asset");
            var cook = Load("CampCook");
            var hunter = Load("CampHunter");
            var woodcutter = Load("CampWoodcutter");
            Assert.That(cook.Personality.Sociability, Is.GreaterThan(hunter.Personality.Sociability));
            Assert.That(hunter.Personality.PreferredRestDistance, Is.GreaterThan(woodcutter.Personality.PreferredRestDistance));
            Assert.That(woodcutter.Personality.StandDuringBreaks, Is.True);
            Assert.That(cook.Personality.StandDuringBreaks || hunter.Personality.StandDuringBreaks, Is.False);
            var evening = new VillageState(new VillageRules { InitialMinute = 1205 });
            Assert.That(NpcScheduleEntry.Resolve(hunter.DailySchedule, evening, null).Activity, Is.EqualTo(NpcActivity.Sleeping));
            Assert.That(NpcScheduleEntry.Resolve(cook.DailySchedule, evening, null).Production, Is.EqualTo(NpcProductionMode.OperateFacility));
            Assert.That(NpcScheduleEntry.Resolve(woodcutter.DailySchedule, evening, null).Activity, Is.EqualTo(NpcActivity.Resting));
            var night = new VillageState(new VillageRules { InitialMinute = 0 });
            foreach (var resident in new[] { cook, hunter, woodcutter })
                Assert.That(NpcScheduleEntry.Resolve(resident.DailySchedule, night, null).Activity, Is.EqualTo(NpcActivity.Sleeping));
        }

        [Test]
        public void CampForestAndFurnitureUseTheSharedInteractionContracts()
        {
            foreach (string terrain in new[] { "RefugeeHighlands", "TerrainMeadows" })
            {
                var data = AssetDatabase.LoadAssetAtPath<TerrainData>($"Assets/Workerborn/Terrains/{terrain}.asset");
                Assert.That(data.treeInstanceCount, Is.Zero, "Visible trees need individual harvestable actors.");
            }
            foreach (string name in new[] { "ForestPine", "ForestBirch" })
            {
                var tree = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Workerborn/Prefabs/World/{name}.prefab");
                Assert.That(tree.GetComponent<LoggingTree>(), Is.Not.Null);
            }
            foreach (string name in new[] { "Benchsquare", "Benchnorth" })
            {
                var bench = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Workerborn/Prefabs/World/{name}.prefab");
                Assert.That(bench.GetComponent<SeatInteractable>(), Is.Not.Null);
                Assert.That(bench.GetComponentsInChildren<SeatSlot>(true), Is.Not.Empty);
            }
            var tent = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Workerborn/Prefabs/Camp/RefugeeTentInterior.prefab");
            var beds = tent.GetComponentsInChildren<VillageBed>(true);
            Assert.That(beds.Length, Is.EqualTo(4));
            Assert.That(beds.Select(bed => bed.HomeSlot).Distinct().Count(), Is.EqualTo(4));
            Assert.That(beds.Count(bed => bed.AssignAutomatically), Is.EqualTo(1));
            Assert.That(beds.Count(bed => !string.IsNullOrEmpty(bed.DefaultResidentOwner)), Is.EqualTo(3));
            Assert.That(beds.All(bed => bed.Approach != null && bed.Pose != null && bed.SeatEdge != null), Is.True);
        }

        [Test]
        public void HeldTargetDoesNotSearchAgainEvenWhenTheOriginalTargetDisappears()
        {
            var first = new GameObject("Initial target");
            var second = new GameObject("Closer target");
            try
            {
                var a = first.AddComponent<SeatInteractable>();
                var b = second.AddComponent<SeatInteractable>();
                var held = new HeldWorldTarget();
                held.TryAcquire(null);
                Assert.That(held.Acquired, Is.False);
                held.TryAcquire(a);
                held.TryAcquire(b);
                Assert.That(held.Target, Is.SameAs(a));
                first.SetActive(false);
                Assert.That(held.Target, Is.Null);
                held.TryAcquire(b);
                Assert.That(held.Acquired, Is.True);
                Assert.That(held.Target, Is.Null);
                held.Release();
                held.TryAcquire(b);
                Assert.That(held.Target, Is.SameAs(b));
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void DestroyedHoveredUiBecomesARealNullBeforeAnyFurtherComponentLookup()
        {
            var root = new GameObject("Picking");
            var target = new GameObject("Temporary UI");
            try
            {
                var picking = root.AddComponent<PointerTargeting>();
                typeof(PointerTargeting).GetField("hoveredUi", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(picking, target);
                Object.DestroyImmediate(target);
                Assert.That(ReferenceEquals(picking.HoveredUi, null), Is.True);
            }
            finally
            {
                if (target != null) Object.DestroyImmediate(target);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void CharacterCreationHasARegisteredUiOnlyScene()
        {
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(CharacterCreationFlow.ScenePath), Is.Not.Null);
            Assert.That(UnityEngine.SceneManagement.SceneUtility.GetBuildIndexByScenePath(CharacterCreationFlow.ScenePath), Is.GreaterThanOrEqualTo(0));
            Assert.That(AssetDatabase.LoadAssetAtPath<RenderTexture>("Assets/Workerborn/UI/CharacterCreationPortrait.rendertexture"), Is.Null);
        }

        [Test]
        public void CharacterCreationImportsEveryNativeBindingBeforePlayIncludingInactiveConfirmation()
        {
            // Opening the actual Unity scene tests the native importer, not
            // merely whether a general-purpose YAML parser can read the file.
            var scene = EditorSceneManager.OpenPreviewScene(CharacterCreationFlow.ScenePath);
            try
            {
                var roots = scene.GetRootGameObjects();
                var view = roots.SelectMany(root => root.GetComponentsInChildren<CharacterCreationView>(true)).Single();
                Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<Component>(true)).All(component => component != null),
                    Is.True, "A scene component failed to import.");
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;

                void AssertLocalReference(Object value, string name)
                {
                    Assert.That(value != null, Is.True, $"Missing native reference: {name}");
                    var owner = value as GameObject ?? ((Component)value).gameObject;
                    Assert.That(owner.scene, Is.EqualTo(scene), name);
                }

                foreach (var field in typeof(CharacterCreationView).GetFields(fields)
                    .Where(field => field.IsDefined(typeof(SerializeField), false) &&
                        typeof(Object).IsAssignableFrom(field.FieldType)))
                    AssertLocalReference((Object)field.GetValue(view), field.Name);

                var selectors = (System.Array)typeof(CharacterCreationView).GetField("selectors", fields).GetValue(view);
                Assert.That(selectors, Is.Not.Null);
                Assert.That(selectors.Length, Is.EqualTo(8));
                foreach (var row in selectors)
                {
                    Assert.That(row, Is.Not.Null);
                    foreach (string name in new[] { "bubble", "value", "previous", "next" })
                        AssertLocalReference((Object)row.GetType().GetField(name).GetValue(row), "selector." + name);
                }

                foreach (var (field, length, members) in new[]
                {
                    ("morphSelectors", 18, new[] { "bubble", "value", "slider" }),
                    ("pages", 3, new[] { "page", "button", "left", "right" })
                })
                {
                    var rows = (System.Array)typeof(CharacterCreationView).GetField(field, fields).GetValue(view);
                    Assert.That(rows.Length, Is.EqualTo(length));
                    foreach (var row in rows)
                        foreach (string member in members)
                            AssertLocalReference((Object)row.GetType().GetField(member).GetValue(row), field + "." + member);
                }
                foreach (var slider in view.GetComponentsInChildren<Slider>(true))
                {
                    Assert.That(slider.onValueChanged, Is.Not.Null, slider.name);
                    Assert.That(slider.handleRect != null && slider.fillRect != null && slider.targetGraphic != null, Is.True, slider.name);
                    Assert.That(slider.wholeNumbers, Is.True);
                }

                foreach (var button in view.GetComponentsInChildren<Button>(true))
                {
                    Assert.That(button.onClick, Is.Not.Null, button.name + ".onClick");
                    Assert.That(button.targetGraphic != null, Is.True, button.name + ".targetGraphic");
                }
                var modal = (GameObject)typeof(CharacterCreationView).GetField("arrivalConfirmation", fields).GetValue(view);
                Assert.That(modal.activeSelf, Is.False);
                foreach (string name in new[] { "confirmArrival", "keepEditing" })
                {
                    var button = (Button)typeof(CharacterCreationView).GetField(name, fields).GetValue(view);
                    Assert.That(button.transform.IsChildOf(modal.transform), Is.True, name);
                    Assert.That(button.onClick, Is.Not.Null, name + ".onClick");
                }

                var input = view.GetComponentInChildren<TMP_InputField>(true);
                Assert.That(input.textComponent != null && input.textViewport != null && input.targetGraphic != null, Is.True);
                var cloud = (RectTransform)typeof(CharacterCreationView).GetField("cloudPanel", fields).GetValue(view);
                Assert.That(cloud.gameObject.activeSelf, Is.False);
                Assert.That(cloud.GetComponent<Graphic>(), Is.Null);
                Assert.That(view.GetComponentsInChildren<RawImage>(true), Is.Empty);
                var camera = roots.SelectMany(root => root.GetComponentsInChildren<Camera>(true)).Single();
                Assert.That(camera.gameObject.activeSelf, Is.False);
                Assert.That(camera.targetTexture, Is.Null);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void RefugeeCampHasItsOwnRegisteredTerrainResidentsAndConstructiblePlotFacilities()
        {
            const string root = "Assets/Workerborn/";
            var startup = VillageStartup.Load();
            Assert.That(startup.EntryMap.Id, Is.EqualTo("refugee_camp"));
            Assert.That(startup.TryResolve("solbaram_village", out _, out var previous), Is.True);
            Assert.That(previous, Is.EqualTo(root + "Scenes/VillagePrototype.unity"));
            Assert.That(startup.TryResolve("refugee_camp", out _, out var current), Is.True);
            Assert.That(current, Is.EqualTo(root + "Scenes/RefugeeCamp.unity"));
            var terrain = AssetDatabase.LoadAssetAtPath<TerrainData>(root + "Terrains/RefugeeHighlands.asset");
            Assert.That(terrain, Is.Not.Null);
            Assert.That(terrain, Is.Not.SameAs(AssetDatabase.LoadAssetAtPath<TerrainData>(root + "Terrains/TerrainMeadows.asset")));
            var opening = AssetDatabase.LoadAssetAtPath<QuestDefinition>(root + "Data/Quests/FindCampClearing.asset")
                .WalkAndTalk.CheckpointAt(0);
            Assert.That(opening.Greeting.Text, Is.EqualTo("저기 온다!"));
            Assert.That(opening.Approach.Last(), Is.EqualTo(opening.Trail.First()));
            Assert.That(Vector2.Distance(opening.Approach.First(), opening.Approach.Last()), Is.GreaterThan(60f));
            Assert.That(opening.Rescues.Length, Is.EqualTo(2));
            Assert.That(opening.Rescues[0].fall, Is.Not.Null);
            Assert.That(opening.Rescues[0].trailStop, Is.LessThan(opening.Rescues[1].trailStop));
            int previousLine = 0;
            foreach (var cue in opening.Rescues)
            {
                Assert.That(cue.trailStop, Is.InRange(1, opening.Trail.Length - 2));
                Assert.That(cue.collapseOnLine, Is.GreaterThan(previousLine + 4));
                Assert.That(opening.Lines[cue.collapseOnLine - 1].SpeakerId, Is.EqualTo(cue.passenger));
                Assert.That(opening.Lines[cue.afterLines].PartnerSpeaks, Is.True);
                previousLine = cue.afterLines;
            }
            // Check each straight path request as well as the flanks used by the two companions.
            foreach (var points in new[] { opening.Approach, opening.Trail })
                for (int i = 1; i < points.Length; i++)
                {
                    Vector2 direction = points[i] - points[i - 1];
                    Vector2 across = Vector2.Perpendicular(direction.normalized);
                    int samples = Mathf.CeilToInt(direction.magnitude * 2);
                    for (int j = 0; j <= samples; j++)
                        for (int side = -1; side <= 1; side++)
                        {
                            Vector2 p = Vector2.Lerp(points[i - 1], points[i], (float)j / samples) + across * (side * 2f);
                            float u = .5f + p.x / terrain.size.x, v = .5f + p.y / terrain.size.z;
                            Assert.That(terrain.GetInterpolatedHeight(u, v), Is.GreaterThan(3f));
                            Assert.That(terrain.GetSteepness(u, v), Is.LessThan(35f), $"Trail at {p}");
                        }
                }

            var tent = AssetDatabase.LoadAssetAtPath<PlotFacilityDefinition>(root + "Data/Plots/RefugeeTent.asset");
            var dining = AssetDatabase.LoadAssetAtPath<PlotFacilityDefinition>(root + "Data/Plots/CampDining.asset");
            Assert.That(tent.IsConfigured && dining.IsConfigured, Is.True);
            Assert.That(tent.ConstructionMaterials.Single().quantity, Is.EqualTo(10));
            Assert.That(dining.ConstructionMaterials.Single().quantity, Is.EqualTo(6));
            Assert.That((tent.Footprint.Width, tent.Footprint.Depth), Is.EqualTo((3, 5)));
            Assert.That((dining.Footprint.Width, dining.Footprint.Depth), Is.EqualTo((2, 3)));
            Assert.That(tent.Prefab.GetComponentInChildren<VillageBuildingDoor>().InteriorPrefab.Bed, Is.Not.Null);
            var station = dining.Prefab.GetComponentInChildren<VillageFacilityStock>();
            Assert.That(station, Is.Not.Null);
            Assert.That(station.OutputItem, Is.EqualTo("camp_rabbit_stew"));
            Assert.That(dining.Prefab.GetComponentsInChildren<SeatSlot>(true).Length, Is.GreaterThanOrEqualTo(3));

            foreach (var (name, mode) in new[] { ("CampHunter", NpcProductionMode.HuntInput),
                ("CampWoodcutter", NpcProductionMode.HarvestInput), ("CampCook", NpcProductionMode.OperateFacility) })
            {
                var npc = AssetDatabase.LoadAssetAtPath<NpcDefinition>(root + "Data/NPCs/" + name + ".asset");
                Assert.That(npc.DailySchedule.Any(entry => entry.Production == mode), Is.True, name);
                Assert.That(npc.DailySchedule.Count(entry => entry.Activity == NpcActivity.Eating), Is.EqualTo(3), name);
            }
        }

        [Test]
        public void StockPrefabDefinesIndependentMaterialCapacitiesAndQuestMarksUseSpriteAssets()
        {
            var crate = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Workerborn/Prefabs/World/Farmcrate.prefab");
            var stock = crate.GetComponent<VillageFacilityStock>();
            Assert.That(stock, Is.Not.Null);
            Assert.That(stock.Capacity(ItemIds.Potato), Is.EqualTo(40));
            Assert.That(stock.Capacity(ItemIds.Branch), Is.EqualTo(60));
            Assert.That(stock.Capacity(ItemIds.Timber), Is.EqualTo(40));
            Assert.That(stock.Capacity(ItemIds.Bread), Is.Zero);

            var nameplate = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Workerborn/Prefabs/UI/WorldNameplate.prefab");
            Assert.That(nameplate.transform.Find("Quest symbol").GetComponent<UnityEngine.UI.Image>().sprite.name, Is.EqualTo("QuestOffer"));
            Assert.That(nameplate.transform.Find("Job clock").GetComponent<UnityEngine.UI.Image>().sprite.name, Is.EqualTo("JobClock"));
        }

        [Test]
        public void MountTypesCanUseABoxColliderAndOptOutOfCombat()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Workerborn/Prefabs/Interaction/ChestnutHorse.prefab");
            Assert.That(prefab, Is.Not.Null);
            var horse = prefab.GetComponent<VillageMount>();
            Assert.That(horse.Definition, Is.Not.Null);
            Assert.That(horse.Speed(walk: true), Is.EqualTo(2.4f));
            Assert.That(horse.Speed(walk: false), Is.EqualTo(7.2f));
            Assert.That(horse.AttackDamage, Is.EqualTo(12));

            var profile = ScriptableObject.CreateInstance<MountDefinition>();
            var root = new GameObject("Passive mount test");
            try
            {
                JsonUtility.FromJsonOverwrite("{\"runSpeed\":5.5,\"boardingReach\":3}", profile);
                var box = root.AddComponent<BoxCollider>();
                var mount = root.AddComponent<VillageMount>();
                using var serialized = new SerializedObject(mount);
                serialized.FindProperty("definition").objectReferenceValue = profile;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                Assert.That(mount.GetComponents<Collider>(), Is.EqualTo(new Collider[] { box }));
                Assert.That(mount.Speed(walk: false), Is.EqualTo(5.5f));
                Assert.That(mount.InteractionDistance, Is.EqualTo(3f));
                Assert.That(mount.CanAttack, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void CameraVisibilityCanBeConstructedWithoutAllocatingNativeObjectsInItsConstructor()
        {
            var root = new GameObject("Camera visibility construction test");
            try
            {
                root.AddComponent<CameraVisibility>();
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [TestCase("PC")]
        [TestCase("Mobile")]
        public void PipelineLoadsItsAuthoredDefaultRenderer(string platform)
        {
            var path = "Assets/Workerborn/Rendering/";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path + platform + "_Pipeline.asset");
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path + platform + "_Renderer.asset");
            Assert.That(pipeline, Is.Not.Null);
            Assert.That(renderer, Is.Not.Null);
            var serialized = new SerializedObject(pipeline);
            int index = serialized.FindProperty("m_DefaultRendererIndex").intValue;
            var list = serialized.FindProperty("m_RendererDataList");
            Assert.That(index, Is.InRange(0, list.arraySize - 1));
            Assert.That(list.GetArrayElementAtIndex(index).objectReferenceValue, Is.SameAs(renderer));
            Assert.That(renderer.rendererFeatures.All(feature => feature != null), Is.True, platform + " has a missing renderer feature");
            Assert.That(renderer.rendererFeatures.OfType<ColorVisionFeature>().Count(), Is.EqualTo(1), platform);
            Assert.That(pipeline.GetRenderer(-1), Is.Not.Null);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void EveryWindowHasAnEditableLayoutBeforePlay()
        {
            var library = AssetDatabase.LoadAssetAtPath<VillageUiLibrary>("Assets/Workerborn/Data/VillageUI.asset");
            foreach (string id in new[]
            {
                "inventory",
                "skills",
                "quests",
                "questdetail",
                "character",
                "map",
                "shop",
                "quantity",
                "conversation",
                "system",
                "tooltip",
                "itemcontext"
            }

            )
            {
                var window = library.Find(id);
                Assert.That(window, Is.Not.Null, id);
                Assert.That(window.GetComponentsInChildren<RectTransform>(true).Length, Is.GreaterThan(5), id);
                Assert.That(window.GetComponentsInChildren<Component>(true).All(c => c != null), Is.True, "Missing script in " + id);
            }

            var bag = library.Find("inventory");
            var slots = bag.GetComponentsInChildren<EquipmentSlotPointer>(true).Select(pointer => pointer.Slot);
            var expectedSlots = System.Enum.GetValues(typeof(EquipmentSlot)).Cast<EquipmentSlot>().Where(slot => slot != EquipmentSlot.None);
            Assert.That(slots, Is.EquivalentTo(expectedSlots));
            Assert.That(library.Find("worldcontext"), Is.TypeOf<WorldContextView>());
        }

        [Test]
        public void InteractivePrefabsContainTheirVisualsCollidersAndSharedInteractionContract()
        {
            foreach (string file in new[]
            {
                "Characters/Mira",
                "Characters/Noah",
                "Characters/Lena",
                "Interaction/Board",
                "Interaction/Shrine",
                "Interaction/Monster",
                "Crops/Potato",
                "Items/potato",
                "Items/bread",
                "Items/hoe",
                "Items/bag",
                "Items/gold"
            }

            )
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Workerborn/Prefabs/" + file + ".prefab");
                Assert.That(prefab, Is.Not.Null, file);
                Assert.That(prefab.GetComponent<WorldInteractable>(), Is.Not.Null, file);
                Assert.That(prefab.GetComponentsInChildren<Renderer>(true).Length, Is.GreaterThan(0), file);
                Assert.That(prefab.GetComponent<Collider>(), Is.Not.Null, file);
            }
        }

        [Test]
        public void FelledPineKeepsNeedlesUntilTheTrunkIsSplit()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Workerborn/Prefabs/Gathering/TimberPine.prefab");
            var instance = Object.Instantiate(prefab);
            TimberGeometry geometry = null;
            try
            {
                var tree = instance.GetComponent<LoggingTree>();
                var site = tree.Site();
                var cutSurface = AssetDatabase.LoadAssetAtPath<Material>("Assets/Workerborn/Materials/Forest/TimberCutSurface.mat");
                var renderer = instance.GetComponentInChildren<LODGroup>().GetLODs()[0].renderers[0];
                var filter = renderer.GetComponent<MeshFilter>();
                Assert.That(filter.sharedMesh.isReadable, Is.True);
                var materials = renderer.sharedMaterials;
                Assert.That(materials[0], Is.Not.SameAs(materials[1]));
                geometry = tree.CutGeometry(cutSurface);
                Assert.That(geometry, Is.Not.Null);

                var trunk = geometry.Slice(site.Section(TimberPart.Trunk));
                Assert.That(geometry.MaterialsFor(barkOnly: false), Is.EqualTo(materials.Append(cutSurface).ToArray()));
                Assert.That(trunk.subMeshCount, Is.EqualTo(3));
                Assert.That(trunk.GetIndexCount(0), Is.GreaterThan(0));
                Assert.That(trunk.GetIndexCount(1), Is.GreaterThan(0));
                Assert.That(trunk.GetIndexCount(2), Is.GreaterThan(0));

                Assert.That(geometry.MaterialsFor(barkOnly: true), Is.EqualTo(new[] { materials[0], cutSurface }));

                foreach (var part in new[] { TimberPart.Lower, TimberPart.Upper })
                {
                    var range = site.TrimCutFaces(site.Section(part));
                    var mesh = geometry.Slice(range, barkOnly: true);
                    Assert.That(mesh.subMeshCount, Is.EqualTo(2));
                    Assert.That(mesh.GetIndexCount(0), Is.GreaterThan(0));
                    Assert.That(mesh.GetIndexCount(1), Is.GreaterThan(0));
                    Assert.That(mesh.uv.Length, Is.EqualTo(mesh.vertexCount));
                    Assert.That(mesh.uv.Distinct().Count(), Is.GreaterThan(3));
                    Assert.That(mesh.bounds.min.y, Is.EqualTo(-range.Length * .5f).Within(.001f));
                    Assert.That(mesh.bounds.max.y, Is.LessThanOrEqualTo(range.Length * .5f + .001f));
                }
            }
            finally
            {
                geometry?.Dispose();
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void AuthoredUiUsesTmpWithTheKoreanFontAndOutlinedNameMaterial()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Workerborn/Fonts/WorkerbornKorean-SDF.asset");
            Assert.That(font, Is.Not.Null);
            Assert.That(font.sourceFontFile, Is.Not.Null);
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Workerborn/Prefabs/UI" }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                foreach (var component in prefab.GetComponentsInChildren<Component>(true))
                    Assert.That(component == null || component.GetType().FullName != "UnityEngine.UI.Text", Is.True, prefab.name);
                foreach (var text in prefab.GetComponentsInChildren<TMP_Text>(true))
                {
                    Assert.That(text.font, Is.SameAs(font), prefab.name);
                    Assert.That(text.fontSharedMaterial, Is.Not.Null, prefab.name);
                }
            }

            var library = AssetDatabase.LoadAssetAtPath<VillageUiLibrary>("Assets/Workerborn/Data/VillageUI.asset");
            Assert.That(library.Nameplate.GetComponentInChildren<TMP_Text>().fontSharedMaterial.GetFloat("_OutlineWidth"),
                Is.GreaterThan(0));
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(library.PlayerOverhead.Nameplate),
                Is.SameAs(library.Nameplate));
        }

        [Test]
        public void KeyOverridesPersistPerBindingWithoutChangingTheAssetOrTheUiMap()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Workerborn/Input/Workerborn.inputactions");
            var edit = Object.Instantiate(asset);
            var restored = Object.Instantiate(asset);
            string key = GameplayBindings.Key;
            bool hadKey = PlayerPrefs.HasKey(key);
            string previous = PlayerPrefs.GetString(key);
            try
            {
                var gameplay = edit.FindActionMap("Gameplay", true);
                var movement = gameplay.FindAction("Move", true);
                var inventory = gameplay.FindAction("Inventory", true);
                int forward = GameplayBindings.Keys(gameplay).Single(pair =>
                    pair.action == movement && movement.bindings[pair.index].name == "up").index;
                Assert.That(GameplayBindings.Assign(movement, forward, "<Keyboard>/escape", out string occupied), Is.False);
                Assert.That(occupied, Is.Not.Empty);
                Assert.That(GameplayBindings.Assign(movement, forward, "<Keyboard>/t", out _), Is.True);
                Assert.That(GameplayBindings.Assign(inventory, 1, "<Keyboard>/t", out _), Is.False);
                Assert.That(GameplayBindings.Assign(inventory, 1, "<Keyboard>/y", out _), Is.True);
                Assert.That(GameplayBindings.Assign(gameplay.FindAction("Walk", true), 0, "<Keyboard>/leftShift", out _), Is.True);
                PlayerPrefs.SetString(key, gameplay.SaveBindingOverridesAsJson());
                GameplayBindings.Restore(restored);
                Assert.That(restored.FindAction("Gameplay/Move").bindings[forward].effectivePath, Is.EqualTo("<Keyboard>/t"));
                Assert.That(restored.FindAction("Gameplay/Inventory").bindings[0].effectivePath, Is.EqualTo("<Keyboard>/tab"));
                Assert.That(restored.FindAction("Gameplay/Inventory").bindings[1].effectivePath, Is.EqualTo("<Keyboard>/y"));
                Assert.That(asset.FindAction("Gameplay/Move").bindings[forward].effectivePath, Is.EqualTo("<Keyboard>/w"));
                Assert.That(restored.FindActionMap("UI").bindings.All(b => b.overridePath == null), Is.True);
            }
            finally
            {
                if (hadKey) PlayerPrefs.SetString(key, previous);
                else PlayerPrefs.DeleteKey(key);
                Object.DestroyImmediate(edit);
                Object.DestroyImmediate(restored);
            }
        }

        [Test]
        public void CountrySelectsADefaultLanguageWithoutChangingClockOrTemperature()
        {
            string languageKey = TitleSettingsView.Prefix + "Language";
            string previous = PlayerPrefs.GetString(languageKey, "");
            int country = PlayerPrefs.GetInt(Locale.CountryKey, -1);
            bool clock = SettingsWindowView.Use24HourClock;
            string temperature = TitleSettingsView.Temperature(10f);
            try
            {
                PlayerPrefs.SetInt(Locale.CountryKey, 1);
                Locale.UseCountry();
                Assert.That(Locale.Region, Is.EqualTo("US"));
                Assert.That(Locale.Text("환경설정"), Is.EqualTo("Settings"));
                Locale.SetLanguage(0);
                Assert.That(Locale.Region, Is.EqualTo("US"));
                Assert.That(Locale.Text("환경설정"), Is.EqualTo("환경설정"));
                Assert.That(SettingsWindowView.Use24HourClock, Is.EqualTo(clock));
                Assert.That(TitleSettingsView.Temperature(10f), Is.EqualTo(temperature));
            }
            finally
            {
                if (country < 0) PlayerPrefs.DeleteKey(Locale.CountryKey);
                else PlayerPrefs.SetInt(Locale.CountryKey, country);
                if (previous.Length == 0) PlayerPrefs.DeleteKey(languageKey);
                else PlayerPrefs.SetString(languageKey, previous);
            }
        }

        [Test]
        public void InputAssetContainsCameraGameplayAndUiBindings()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Workerborn/Input/Workerborn.inputactions");
            foreach (string name in new[]
            {
                "Gameplay/Interact",
                "Gameplay/Target",
                "Gameplay/Names",
                "Gameplay/Sit",
                "Camera/OrbitMiddle",
                "Camera/OrbitRight",
                "Camera/OrbitLeft",
                "Camera/Zoom",
                "UI/Click",
                "UI/Point"
            }

            )
                Assert.That(asset.FindAction(name, true).bindings.Count, Is.GreaterThan(0), name);
            Assert.That(asset.FindAction("Gameplay/Sit", true).bindings.Select(binding => binding.path),
                Is.EqualTo(new[] { "<Keyboard>/space" }));
            Assert.That(asset.FindAction("Gameplay/Jump", false), Is.Null);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void CameraContainmentUsesTheCapsuleAxisRotationAndScale(int direction)
        {
            var root = new GameObject("Capsule containment test");
            try
            {
                var capsule = root.AddComponent<CapsuleCollider>();
                capsule.direction = direction;
                capsule.radius = .5f;
                capsule.height = 4;
                capsule.center = new Vector3(1, 2, 3);
                root.transform.SetPositionAndRotation(new Vector3(4, 2, 1), Quaternion.Euler(20, 35, 10));
                root.transform.localScale = new Vector3(2, 3, 4);
                Vector3 center = root.transform.TransformPoint(capsule.center);
                Assert.That(CameraVisibility.Contains(capsule, center), Is.True);
                Vector3 axis = root.transform.rotation * (direction == 0 ? Vector3.right : direction == 1 ? Vector3.up : Vector3.forward);
                Vector3 scale = root.transform.lossyScale;
                float radius = capsule.radius * Mathf.Max(scale[(direction + 1) % 3], scale[(direction + 2) % 3]);
                float end = Mathf.Max(capsule.height * scale[direction] * .5f, radius);
                Assert.That(CameraVisibility.Contains(capsule, center + axis * (end - .01f)), Is.True);
                Assert.That(CameraVisibility.Contains(capsule, center + axis * (end + .01f)), Is.False);
                Assert.That(CameraVisibility.Contains(capsule, center + Vector3.one * 100), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ForestTerrainUsesSuppliedGroundAssetsAndKeepsTheFarmAtItsAuthoredHeight()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Workerborn/Prefabs/World/ForestTerrain.prefab");
            var terrain = prefab.GetComponent<Terrain>();
            Assert.That(terrain.terrainData.size, Is.EqualTo(new Vector3(120, 18, 100)));
            Assert.That(terrain.terrainData.GetInterpolatedHeight(50f / 120f, 52.5f / 100f), Is.EqualTo(.55f).Within(.02f));
            Assert.That(AssetDatabase.GetAssetPath(terrain.materialTemplate), Does.StartWith("Assets/FlatKit/"));
            foreach (var layer in terrain.terrainData.terrainLayers)
                Assert.That(AssetDatabase.GetAssetPath(layer), Does.StartWith("Assets/FarmCrops/Terrain/"));
        }

        [Test]
        public void SkillBalloonContainsOnlyItsEditableIconAndClockwiseRadialProgress()
        {
            var view = AssetDatabase.LoadAssetAtPath<SkillBalloonView>("Assets/Workerborn/Prefabs/UI/SkillBalloon.prefab");
            Assert.That(view.Icon.sprite, Is.Not.Null);
            Assert.That(view.GetComponentsInChildren<TMP_Text>(true), Is.Empty);
            Assert.That(view.Progress.fillMethod, Is.EqualTo(UnityEngine.UI.Image.FillMethod.Radial360));
            Assert.That(view.Progress.fillClockwise, Is.True);
            Assert.That(view.Progress.fillOrigin, Is.EqualTo((int)UnityEngine.UI.Image.Origin360.Top));
        }
    }
}
