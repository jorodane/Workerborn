using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    [Serializable]
    public struct EraObjectPose
    {
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 scale;

        public static EraObjectPose Capture(Transform target) => new EraObjectPose
        {
            position = target.localPosition, rotation = target.localRotation, scale = target.localScale
        };

        internal bool Apply(Transform target)
        {
            bool changed = target.localPosition != position || target.localRotation != rotation || target.localScale != scale;
            if (changed)
            {
                target.SetLocalPositionAndRotation(position, rotation);
                target.localScale = scale;
            }
            return changed;
        }
    }

    [Serializable]
    public sealed class EraObjectChange
    {
        [Min(1)] public int era = 2;
        public bool changePose;
        public EraObjectPose pose;
        public bool changePresence;
        public bool present = true;
    }

    [Serializable]
    public sealed class EraObjectTrack
    {
        public Transform target;
        public EraObjectPose initialPose;
        public bool initiallyPresent = true;
        public List<EraObjectChange> changes = new List<EraObjectChange>();

        // A plot's identity, dimensions and lifetime are independent of its pose.
        // Standing trees may be cleared for development, but their anchor must stay
        // put so stumps, detached parts and saved log source geometry remain valid.
        private bool ContainsMovingActors => target != null && (target.GetComponentInChildren<CharacterActor>(true) != null ||
            target.GetComponentInChildren<VillageMount>(true) != null || target.GetComponentInChildren<GroundPickup>(true) != null ||
            target.GetComponentInChildren<MonsterInteractable>(true) != null || target.GetComponentInParent<CharacterActor>(true) != null ||
            target.GetComponentInParent<VillageMount>(true) != null || target.GetComponentInParent<GroundPickup>(true) != null ||
            target.GetComponentInParent<MonsterInteractable>(true) != null);
        public bool CanChangePose => target != null && (target.TryGetComponent<VillagePlot>(out _) ||
            target.GetComponentInChildren<LoggingTree>(true) == null && target.GetComponentInChildren<VillagePlot>(true) == null &&
            target.GetComponentInParent<LoggingTree>(true) == null && target.GetComponentInParent<VillagePlot>(true) == null &&
            target.GetComponentInChildren<Terrain>(true) == null && !ContainsMovingActors);
        public bool CanChangePresence => target != null && target.GetComponentInChildren<VillagePlot>(true) == null &&
            target.GetComponentInParent<VillagePlot>(true) == null &&
            (target.GetComponentInParent<LoggingTree>(true) == null || target.GetComponent<LoggingTree>() != null) &&
            target.GetComponent<VillageWorldStage>() == null && target.GetComponentInChildren<Terrain>(true) == null && !ContainsMovingActors;

        public EraObjectPose PoseAt(int era) => EraTimeline.LastChange(changes, 0, era, c => c.era, c => c.changePose)?.pose ?? initialPose;
        public bool PresentAt(int era) => EraTimeline.LastChange(changes, 0, era, c => c.era, c => c.changePresence)?.present ?? initiallyPresent;

        public EraObjectChange ChangeFor(int era)
        {
            foreach (var change in changes)
                if (change != null && change.era == era)
                    return change;
            var created = new EraObjectChange { era = era, pose = PoseAt(era), present = PresentAt(era) };
            changes.Add(created);
            return created;
        }

        internal bool Apply(int afterEra, int era)
        {
            if (target == null)
                return false;
            bool changed = false;
            var pose = EraTimeline.LastChange(changes, afterEra, era, c => c.era, c => c.changePose);
            if (CanChangePose && (afterEra == 0 || pose != null))
            {
                var placement = pose?.pose ?? initialPose;
                if (target.TryGetComponent<VillagePlot>(out _))
                    placement.scale = initialPose.scale;
                changed |= placement.Apply(target);
            }
            var presence = EraTimeline.LastChange(changes, afterEra, era, c => c.era, c => c.changePresence);
            if (CanChangePresence && (afterEra == 0 || presence != null))
            {
                bool present = presence?.present ?? initiallyPresent;
                if (target.gameObject.activeSelf != present)
                {
                    target.gameObject.SetActive(present);
                    changed = true;
                }
            }
            return changed;
        }
    }

    [Serializable]
    public sealed class EraTerrainChange
    {
        [Min(1)] public int era = 2;
        public TerrainData data;
    }

    [Serializable]
    public sealed class EraTerrainTrack
    {
        public Terrain terrain;
        public TerrainData initialData;
        public List<EraTerrainChange> changes = new List<EraTerrainChange>();

        // Variants are authored landscape assets, never a snapshot of runtime actors.
        // Keep world bounds and coordinates stable so later eras cannot replace a map.
        public bool IsCompatible(TerrainData data) => data != null && initialData != null && data.size == initialData.size;
        public TerrainData DataAt(int era) => EraTimeline.LastChange(changes, 0, era, c => c.era, c => IsCompatible(c.data))?.data ?? initialData;
        internal bool Apply(int afterEra, int era)
        {
            if (terrain == null)
                return false;
            var change = EraTimeline.LastChange(changes, afterEra, era, c => c.era, c => IsCompatible(c.data));
            if (afterEra != 0 && change == null)
                return false;
            var data = change?.data ?? initialData;
            if (data == null)
                return false;
            bool changed = terrain.terrainData != data;
            if (changed)
                terrain.terrainData = data;
            if (terrain.TryGetComponent<TerrainCollider>(out var collider) && collider.terrainData != data)
            {
                collider.terrainData = data;
                changed = true;
            }
            return changed;
        }
    }

    // Lives in the shared map scene. Tracks store only authored changes; runtime save
    // records, facilities and harvested resources never belong to an era variant.
    [DisallowMultipleComponent]
    public sealed class VillageEraLayout : MonoBehaviour
    {
        [SerializeField] private List<EraObjectTrack> objects = new List<EraObjectTrack>();
        [SerializeField] private List<EraTerrainTrack> terrains = new List<EraTerrainTrack>();
        public IReadOnlyList<EraObjectTrack> Objects => objects;
        public IReadOnlyList<EraTerrainTrack> Terrains => terrains;
        public bool HasTracks => objects.Count > 0 || terrains.Count > 0;

        public EraObjectTrack ObjectTrack(Transform target) => objects.Find(track => track != null && track.target == target);
        public EraTerrainTrack TerrainTrack(Terrain target) => terrains.Find(track => track != null && track.terrain == target);
        public EraObjectTrack TrackObject(Transform target)
        {
            var track = ObjectTrack(target);
            if (track != null)
                return track;
            if (target == null || target == transform || !target.IsChildOf(transform))
                throw new ArgumentException("Choose an object inside the map.");
            track = new EraObjectTrack { target = target, initialPose = EraObjectPose.Capture(target), initiallyPresent = target.gameObject.activeSelf };
            objects.Add(track);
            return track;
        }

        public EraTerrainTrack TrackTerrain(Terrain terrain)
        {
            var track = TerrainTrack(terrain);
            if (track != null)
                return track;
            if (terrain == null || terrain.terrainData == null || terrain.gameObject.scene != gameObject.scene)
                throw new ArgumentException("Choose an authored map terrain.");
            track = new EraTerrainTrack { terrain = terrain, initialData = terrain.terrainData };
            terrains.Add(track);
            return track;
        }

        public bool Apply(int afterEra, int era)
        {
            if (era < 1 || era <= afterEra)
                return false;
            bool changed = false;
            foreach (var track in terrains)
                if (track != null)
                    changed |= track.Apply(afterEra, era);
            foreach (var track in objects)
                if (track != null && track.target != null && track.target != transform && track.target.IsChildOf(transform))
                    changed |= track.Apply(afterEra, era);
            return changed;
        }
    }
}
