using System;
using UnityEngine;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Content/Map", fileName = "VillageMap")]
    public sealed class VillageMapDefinition : ScriptableObject
    {
        [SerializeField, Tooltip("Permanent map ID stored in world saves.")]
        private string id;
        [SerializeField] private string displayName;
        [SerializeField, Tooltip("One persistent scene for the map. Era development is authored inside this scene.")]
        private string scenePath;
        // Retain the previous scene-variant configuration for projects that already used it.
        // Only its earliest scene is used as the map; the editor explains how to migrate.
        [SerializeField, HideInInspector] private MapEraScene[] layouts = Array.Empty<MapEraScene>();

        public string Id => id;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public string ScenePath
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(scenePath))
                    return scenePath;
                MapEraScene first = null;
                foreach (var layout in layouts ?? Array.Empty<MapEraScene>())
                    if (layout != null && layout.firstEra >= 1 && !string.IsNullOrWhiteSpace(layout.scenePath) &&
                        (first == null || layout.firstEra < first.firstEra))
                        first = layout;
                return first?.scenePath;
            }
        }
        public bool HasLegacyVariants => layouts is { Length: > 1 };
        public bool IsConfigured => !string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(ScenePath);
    }
}
