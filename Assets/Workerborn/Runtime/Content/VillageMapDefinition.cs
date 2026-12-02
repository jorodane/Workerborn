using System;
using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Content/Map", fileName = "VillageMap")]
    public sealed class VillageMapDefinition : ScriptableObject
    {
        [SerializeField, Tooltip("Permanent map ID stored in world saves.")]
        private string id;
        [SerializeField] private string displayName;
        [SerializeField, Tooltip("Each scene is the layout beginning in its first era. It remains in use until a later layout is registered.")]
        private MapEraScene[] layouts = Array.Empty<MapEraScene>();

        public string Id => id;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public IReadOnlyList<MapEraScene> Layouts => layouts ?? Array.Empty<MapEraScene>();
        public bool IsConfigured => !string.IsNullOrWhiteSpace(id) && MapEraScene.IsValid(Layouts);
        public MapEraScene LayoutFor(int era) => IsConfigured ? MapEraScene.Select(Layouts, era) : null;
    }
}
