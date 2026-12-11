using UnityEngine;

namespace Workerborn
{
    [CreateAssetMenu(menuName = "Workerborn/Content/Plot Facility", fileName = "PlotFacility")]
    public sealed class PlotFacilityDefinition : ScriptableObject
    {
        [SerializeField] private string id;
        [SerializeField] private string title;
        [SerializeField] private MaterialRequirement[] constructionMaterials;
        internal MaterialRequirement[] ConstructionMaterials => constructionMaterials ?? System.Array.Empty<MaterialRequirement>();
        [SerializeField] private PlotGround ground;
        [SerializeField, Min(1)] private int width = 1;
        [SerializeField, Min(1)] private int depth = 1;
        [SerializeField, Tooltip("The prefab is placed at the center of the plot, or repeated in each cell for fields. Its local +Z faces the sign.")]
        private GameObject prefab;
        [SerializeField, HideInInspector]
        private HarvestableCrop fieldCrop;
        [SerializeField, Tooltip("Root of the crop prefab for a field that fills the plot.")]
        private GameObject fieldPlant;
        [SerializeField, Tooltip("Crop rules for the field's plants.")]
        private CropDefinition fieldDefinition;
        [SerializeField, Tooltip("Number of plants across and along each cell of a field.")]
        private Vector2Int plantsPerCell = new Vector2Int(2, 2);
        [SerializeField, Tooltip("Schedule facility type for the entire generated field. For other facilities, add Village Facility directly to the prefab.")]
        private VillageFacilityType fieldFacilityType;
        [SerializeField, Tooltip("The ground drawn on the map for this facility.")]
        private VillageMapSurface mapSurface;

        public string Id => id;
        public string Title => title;
        public GameObject Prefab => prefab;
        public HarvestableCrop FieldCrop => fieldPlant != null ? fieldPlant.GetComponent<HarvestableCrop>() : fieldCrop;
        internal CropDefinition FieldDefinition => fieldDefinition != null ? fieldDefinition : FieldCrop?.Definition;
        public bool FillsPlot => fieldPlant != null || fieldCrop != null || fieldDefinition != null;
        internal VillageMapSurface MapSurface => mapSurface;
        internal VillageFacilityType FieldFacilityType => fieldFacilityType;
        internal Vector2Int PlantsPerCell => new Vector2Int(Mathf.Clamp(plantsPerCell.x, 1, 4), Mathf.Clamp(plantsPerCell.y, 1, 4));
        internal PlotFootprint Footprint => new PlotFootprint(width, depth, ground);
        internal bool IsConfigured => ConfigurationError == null;

        internal string ConfigurationError
        {
            get
            {
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title))
                    return "assign an ID and title";
                if (prefab == null || !Footprint.IsValid)
                    return "assign a facility prefab and valid plot dimensions";
                if (!CampaignStoryRules.ValidMaterials(constructionMaterials, allowEmpty: true))
                    return "check the construction recipe";
                if (FillsPlot && (FieldCrop == null || FieldDefinition == null))
                    return "assign a crop prefab and its crop definition";
                return null;
            }
        }
    }
}
