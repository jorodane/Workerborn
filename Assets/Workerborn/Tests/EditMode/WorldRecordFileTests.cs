using System;
using System.IO;
using NUnit.Framework;

namespace Workerborn.Tests
{
    public sealed class WorldRecordFileTests
    {
        private string folder, path;

        [SetUp]
        public void SetUp()
        {
            folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            path = Path.Combine(folder, "world.json");
        }

        [TearDown]
        public void TearDown() => Directory.Delete(folder, true);

        [Test]
        public void MissingPrimaryCreatesANewRecordWithoutRotatingTheSurvivingBackup()
        {
            WorldRecordFile.Write(path, "one", false);
            WorldRecordFile.Write(path, "two", false);
            File.Delete(path);
            WorldRecordFile.Write(path, "live", false, () => Assert.That(File.ReadAllText(path), Is.EqualTo("live")));
            Assert.That(File.ReadAllText(path + ".bak"), Is.EqualTo("one"));
            WorldRecordFile.Write(path, "next", false, () => { });
            Assert.That(File.ReadAllText(path + ".bak"), Is.EqualTo("live"));
            Assert.That(File.ReadAllText(path), Is.EqualTo("next"));
        }

        [Test]
        public void SavingAfterFallbackRetainsTheReadableBackupAndQuarantinesTheUnreadableRecord()
        {
            File.WriteAllText(path, "bad");
            File.WriteAllText(path + ".bak", "good");
            WorldRecordFile.Write(path, "live", true);
            Assert.That(File.ReadAllText(path + ".bak"), Is.EqualTo("good"));
            Assert.That(File.ReadAllText(path), Is.EqualTo("live"));
            Assert.That(File.ReadAllText(Directory.GetFiles(folder, "*.corrupt-*")[0]), Is.EqualTo("bad"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CatalogFailureDoesNotPublishANewSlotOrLoseAnExistingSave(bool existing)
        {
            if (existing)
            {
                File.WriteAllText(path, "original");
                File.WriteAllText(path + ".bak", "backup");
            }
            Assert.Throws<IOException>(() => WorldRecordFile.Write(path, "changed", false,
                () => throw new IOException("Catalog unavailable")));
            Assert.That(Directory.GetFiles(folder).Length, Is.EqualTo(existing ? 2 : 0));
            if (!existing) return;
            Assert.That(File.ReadAllText(path), Is.EqualTo("original"));
            Assert.That(File.ReadAllText(path + ".bak"), Is.EqualTo("backup"));
        }
    }
}
