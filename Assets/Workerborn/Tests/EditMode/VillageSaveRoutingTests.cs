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
