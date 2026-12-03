using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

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
        }

        [TearDown]
        public void TearDown()
        {
            VillageSaveStore.DirectoryOverride = previousDirectory;
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }

        [TestCase(null)]
        [TestCase("solbaram_village")]
        public void DifferentlyLocatedDirectPlayKeepsBothLegacyFiles(string savedMapId)
        {
            const string legacyMap = "solbaram_village";
            const string campMap = "refugee_camp";
            var legacy = new VillageState(new VillageRules { MapId = legacyMap }).Export();
            legacy.mapId = savedMapId;
            Assert.That(VillageSaveStore.TrySave(legacy, out _), Is.True);
            legacy.day++;
            Assert.That(VillageSaveStore.TrySave(legacy, out _), Is.True);
            string shared = VillageSaveStore.SavePath;
            byte[] original = File.ReadAllBytes(shared);
            byte[] backup = File.ReadAllBytes(shared + ".bak");

            Assert.That(VillageSession.DirectPlaySavePath(legacyMap), Is.EqualTo(shared));
            string camp = VillageSession.DirectPlaySavePath(campMap);
            Assert.That(camp, Is.Not.EqualTo(shared));
            Assert.That(VillageSaveStore.HasSaveAt(camp), Is.False);
            var rules = new VillageRules { MapId = campMap };
            var state = new VillageState(rules);
            Assert.That(state.Inventory.TryAdd(ItemIds.Gold, 21), Is.True);
            Assert.That(VillageSaveStore.TrySaveAt(camp, state.Export(), out _), Is.True);
            Assert.That(VillageSession.DirectPlaySavePath(campMap), Is.EqualTo(camp));
            Assert.That(VillageSaveStore.TryLoadAt(camp, out var restored, out var record, out _, rules), Is.True);
            Assert.That(restored.Gold, Is.EqualTo(21));
            Assert.That(record.mapId, Is.EqualTo(campMap));
            Assert.That(File.ReadAllBytes(shared), Is.EqualTo(original));
            Assert.That(File.ReadAllBytes(shared + ".bak"), Is.EqualTo(backup));
        }

        [Test]
        public void ExistingSharedCampRecordCanStillBeContinuedWithoutAffectingOtherMaps()
        {
            var save = new VillageState(new VillageRules { MapId = "refugee_camp" }).Export();
            Assert.That(VillageSaveStore.TrySave(save, out _), Is.True);
            Assert.That(VillageSession.DirectPlaySavePath("refugee_camp"), Is.EqualTo(VillageSaveStore.SavePath));
            Assert.That(VillageSession.DirectPlaySavePath("solbaram_village"), Is.Not.EqualTo(VillageSaveStore.SavePath));
        }

        [Test]
        public void ABackupWithoutAMapIdCannotBeRestoredIntoTheNewCamp()
        {
            var legacy = new VillageState().Export();
            legacy.mapId = null;
            Assert.That(VillageSaveStore.TrySave(legacy, out _), Is.True);
            string shared = VillageSaveStore.SavePath;
            File.Move(shared, shared + ".bak");
            Assert.That(VillageSession.DirectPlaySavePath("solbaram_village"), Is.EqualTo(shared));
            Assert.That(VillageSession.DirectPlaySavePath("refugee_camp"), Is.Not.EqualTo(shared));
            LogAssert.Expect(LogType.Warning, "Workerborn could not read a village save: The save belongs to the legacy map.");
            Assert.That(VillageSaveStore.TryLoadAt(shared, out _, out _, out _,
                new VillageRules { MapId = "refugee_camp" }), Is.False);
            Assert.That(File.Exists(shared + ".bak"), Is.True);
        }
    }
}
