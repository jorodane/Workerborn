using NUnit.Framework;
using UnityEngine;

namespace Workerborn.Tests
{
    public sealed class EraLayoutAuthoringTests
    {
        [Test]
        public void SamePlotMovesWithItsFacilityAndCannotBeRetiredByAnEraChange()
        {
            var map = new GameObject("Map");
            try
            {
                var layout = map.AddComponent<VillageEraLayout>();
                var plotObject = new GameObject("Slot");
                plotObject.transform.SetParent(map.transform, false);
                var plot = plotObject.AddComponent<VillagePlot>();
                var installed = new GameObject("Existing facility");
                installed.transform.SetParent(plot.transform, false);
                installed.transform.localPosition = new Vector3(1, 0, 0);
                var track = layout.TrackObject(plot.transform);
                var move = track.ChangeFor(2);
                move.changePose = true;
                move.pose.position = new Vector3(15, 0, 5);
                move.changePresence = true;
                move.present = false;
                var invalidChildChange = layout.TrackObject(installed.transform).ChangeFor(2);
                invalidChildChange.changePresence = true;
                invalidChildChange.present = false;
                Assert.That(layout.Apply(0, 1), Is.False);
                Assert.That(layout.Apply(1, 2), Is.True);
                Assert.That(plotObject.activeSelf, Is.True);
                Assert.That(plot.transform.position, Is.EqualTo(new Vector3(15, 0, 5)));
                Assert.That(installed.transform.parent, Is.SameAs(plot.transform));
                Assert.That(installed.activeSelf, Is.True);
                Assert.That(installed.transform.position, Is.EqualTo(new Vector3(16, 0, 5)));
                Assert.That(layout.Apply(2, 3), Is.False);
                Assert.That(installed.transform.position, Is.EqualTo(new Vector3(16, 0, 5)));
                Assert.That(layout.Apply(0, 1), Is.True);
                Assert.That(installed.transform.position, Is.EqualTo(new Vector3(1, 0, 0)));
            }
            finally { Object.DestroyImmediate(map); }
        }

        [Test]
        public void NewlyIntroducedPlotsStayAvailableInAllFollowingEras()
        {
            var root = new GameObject("Future slot");
            try
            {
                var plot = root.AddComponent<VillagePlot>();
                JsonUtility.FromJsonOverwrite("{\"firstEra\":3}", plot);
                Assert.That(plot.ApplyEraAvailability(0, 1), Is.True);
                Assert.That(root.activeSelf, Is.False);
                Assert.That(plot.ApplyEraAvailability(1, 2), Is.False);
                Assert.That(plot.ApplyEraAvailability(2, 3), Is.True);
                Assert.That(root.activeSelf, Is.True);
                Assert.That(plot.ApplyEraAvailability(3, 4), Is.False);
                Assert.That(root.activeSelf, Is.True);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void TerrainVariantsUseTheSameTerrainAndDoNotResetUnchangedSceneObjects()
        {
            var map = new GameObject("Map");
            var baseData = new TerrainData { heightmapResolution = 33, size = new Vector3(20, 2, 20) };
            var laterData = Object.Instantiate(baseData);
            GameObject terrainObject = Terrain.CreateTerrainGameObject(baseData);
            try
            {
                var layout = map.AddComponent<VillageEraLayout>();
                var terrain = terrainObject.GetComponent<Terrain>();
                var collider = terrainObject.GetComponent<TerrainCollider>();
                layout.TrackTerrain(terrain).changes.Add(new EraTerrainChange { era = 2, data = laterData });
                var tree = new GameObject("Persisted tree");
                tree.transform.SetParent(map.transform, false);
                tree.SetActive(false); // A runtime state that has no authored era change.
                Assert.That(layout.Apply(1, 2), Is.True);
                Assert.That(terrainObject.GetComponent<Terrain>(), Is.SameAs(terrain));
                Assert.That(terrain.terrainData, Is.SameAs(laterData));
                Assert.That(collider.terrainData, Is.SameAs(laterData));
                Assert.That(tree.activeSelf, Is.False);
                Assert.That(layout.Apply(2, 3), Is.False);
                Assert.That(layout.Apply(0, 1), Is.True);
                Assert.That(terrain.terrainData, Is.SameAs(baseData));
                Assert.That(tree.activeSelf, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(map);
                Object.DestroyImmediate(terrainObject);
                Object.DestroyImmediate(laterData);
                Object.DestroyImmediate(baseData);
            }
        }
    }
}
