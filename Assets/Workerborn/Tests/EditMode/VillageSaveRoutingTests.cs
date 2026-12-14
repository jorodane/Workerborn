using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Workerborn.Tests
{
    public sealed class VillageSaveRoutingTests
    {
        private string directory;
        private string previousDirectory;

        [SetUp]
        public void SetUp()
        {
            previousDirectory = VillageSaveStore.DirectoryOverride;
            directory = Path.Combine(Application.temporaryCachePath, "workerborn-save-routing-" + Guid.NewGuid().ToString("N"));
            VillageSaveStore.DirectoryOverride = directory;
            Directory.CreateDirectory(directory);
        }

        [TearDown]
        public void TearDown()
        {
            VillageSaveStore.DirectoryOverride = previousDirectory;
            Directory.Delete(directory, recursive: true);
        }

        [Test]
        public void TitleCatalogStartsFreshAndKeepsSeparateWorlds()
        {
            string oldCatalog = Path.Combine(directory, "workerborn-launch-v1.json");
            File.WriteAllText(oldCatalog, "{\"worlds\":[{\"id\":\"legacy-solo\"}],\"characters\":[]}");
            byte[] original = File.ReadAllBytes(oldCatalog);
            var catalog = LaunchDirectory.Load();
            Assert.That(catalog.worlds, Is.Empty);
            Assert.That(catalog.characters, Is.Empty);
            var character = PortableCharacter.New();
            var first = LocalWorld.New();
            var second = LocalWorld.New();
            Assert.That(catalog.Store(first, character, out _), Is.True);
            Assert.That(catalog.Store(second, character, out _), Is.True);
            var loaded = LaunchDirectory.Load();
            Assert.That(loaded.worlds.ConvertAll(world => world.id), Is.EqualTo(new[] { first.id, second.id }));
            Assert.That(loaded.characters.Count, Is.EqualTo(1));
            Assert.That(loaded.characters[0].id, Is.EqualTo(character.id));
            Assert.That(first.FilePath, Is.Not.EqualTo(second.FilePath));
            Assert.That(File.ReadAllBytes(oldCatalog), Is.EqualTo(original));
        }

        [Test]
        public void IndividualCreationsAndVisitsRememberSoloAndWorldChoicesIndependently()
        {
            var catalog = LaunchDirectory.Load();
            Assert.That(catalog.PreferredCharacter("unseen"), Is.Null);
            var first = PortableCharacter.New();
            var solo = PortableCharacter.New();
            var guest = PortableCharacter.New();
            var home = LocalWorld.New();
            var shared = LocalWorld.New();
            Assert.That(catalog.Store(shared, null, out _), Is.True);
            Assert.That(catalog.Store(null, first, out _), Is.True);
            Assert.That(catalog.Store(home, solo, out _, selectSolo: true), Is.True);
            Assert.That(catalog.Store(shared, guest, out _, visitedWorld: shared.Key), Is.True);
            string remote = "steam:" + Guid.NewGuid().ToString("N");
            Assert.That(catalog.Store(null, guest, out _, visitedWorld: remote), Is.True);

            var loaded = LaunchDirectory.Load();
            Assert.That(loaded.SoloWorld.id, Is.EqualTo(home.id));
            Assert.That(loaded.PreferredCharacter().id, Is.EqualTo(solo.id));
            Assert.That(loaded.PreferredCharacter(shared.Key).id, Is.EqualTo(guest.id));
            Assert.That(loaded.PreferredCharacter(remote).id, Is.EqualTo(guest.id));
            Assert.That(loaded.PreferredCharacter("new").id, Is.EqualTo(solo.id));
            Assert.That(loaded.Store(null, first, out _, visitedWorld: remote), Is.True);
            loaded = LaunchDirectory.Load();
            Assert.That(loaded.PreferredCharacter(remote).id, Is.EqualTo(first.id));
            loaded.characters.RemoveAll(c => c.id == guest.id);
            Assert.That(loaded.PreferredCharacter(shared.Key).id, Is.EqualTo(solo.id));
            loaded.characters.RemoveAll(c => c.id == solo.id);
            Assert.That(loaded.PreferredCharacter(shared.Key).id, Is.EqualTo(first.id));
            loaded.characters.Clear();
            Assert.That(loaded.PreferredCharacter(shared.Key), Is.Null);
        }

        [Test]
        public void FractionalMinuteNutritionSurvivesUnityJsonRoundTrips()
        {
            var rules = new VillageRules { MapId = "refugee_camp" };
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 0, 0);
            Assert.That(campaign.Connect("local", "일꾼", out _), Is.True);
            var record = campaign.Export();
            record.world.day = 8;
            foreach (float time in new[] { 780.1234f, 1259.9998f, 1260f, 1439.9998f, .0001f })
            {
                record.world.minute = time;
                record.profiles[0].character.nutritionAt = record.world.Clock;
                var disk = JsonUtility.FromJson<CampaignRecord>(JsonUtility.ToJson(record));
                var restored = new VillageCampaign(rules, sites, 0, 0, disk);
                Assert.That(restored.Profile("local").id, Is.EqualTo(record.profiles[0].id));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReopeningACampaignCancelsUnconfirmedAppearanceEdits(bool rebirth)
        {
            var rules = PrototypeTestContent.Rules();
            var state = VillageState.BeforeFirstLife(rules);
            var original = new CharacterLook { body = 1, hair = 3, face = 2, outfit = 7 };
            if (rebirth)
            {
                Assert.That(state.TryIncarnate(original), Is.True);
                state.RebirthPersonalLife();
            }
            Assert.That(state.TryDepartIncarnation(IncarnationDeparture.EditAppearance), Is.True);
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 0f, 0f);
            Assert.That(campaign.Connect("local", "일꾼", out var profile), Is.True);
            var live = state.Export();
            campaign.StoreSolo("local", state.ExportWorld(), live);

            string json = JsonUtility.ToJson(campaign.Export());
            var disk = JsonUtility.FromJson<CampaignRecord>(json);
            Assert.That(disk.profiles[0].character.incarnationDeparture, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(live.incarnationDeparture, Is.EqualTo(IncarnationDeparture.EditAppearance));
            campaign = new VillageCampaign(rules, sites, 0f, 0f, disk);
            Assert.That(campaign.Connect("local", "일꾼", out profile), Is.True);
            var restored = VillageState.Restore(profile.character, rules);
            Assert.That(restored.Departure, Is.EqualTo(IncarnationDeparture.None));
            Assert.That(restored.AwaitingIncarnation, Is.True);
            Assert.That(restored.Life, Is.EqualTo(rebirth ? 2 : 1));
            Assert.That(restored.LifeLook, Is.EqualTo(state.LifeLook));
            Assert.That(restored.TryDepartIncarnation(IncarnationDeparture.EditAppearance), Is.True);
        }

        [Test]
        public void CampaignRejectsOutdatedHeadersAndCharacterRecords()
        {
            var rules = new VillageRules { MapId = "refugee_camp" };
            var sites = new Dictionary<string, string>();
            var campaign = new VillageCampaign(rules, sites, 0f, 0f);
            Assert.That(campaign.Connect("local", "일꾼", out _), Is.True);
            var saved = campaign.Export();
            saved.schema = 0;
            Assert.Throws<ArgumentException>(() => new VillageCampaign(rules, sites, 0f, 0f, saved));
            saved.schema = CampaignRecord.CurrentSchema;
            saved.profiles[0].character.schema--;
            Assert.Throws<ArgumentException>(() => new VillageCampaign(rules, sites, 0f, 0f, saved));
        }
    }
}
