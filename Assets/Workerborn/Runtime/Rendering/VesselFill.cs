using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    // The Regular Potion Liquid graph exposes color, rim and opacity. Fill is
    // geometric. Vessel profiles are specified in the unscaled prefab frame.
    internal sealed class VesselFill : MonoBehaviour
    {
        private const int Sides = 32;
        private Mesh volume;
        private MeshRenderer liquid;
        private Material hidden;
        private Vector4 profile;
        private readonly Vector3[] vertices = new Vector3[2 * Sides + 1];
        private MaterialPropertyBlock colors;
        private string materialId;
        private float level = -1;
        private int colorProperty, opacityProperty;

        internal Vector3 Surface => transform.TransformPoint(Vector3.up * Mathf.Lerp(profile.x, profile.y, level));
        internal Vector3 Rim => transform.TransformPoint(Vector3.up * profile.y);

        internal static VesselFill Attach(GameObject model, ItemDefinition item, Material material)
        {
            if (model == null || item == null || item.VesselProfile.y <= 0 || material == null) return null;
            var node = new GameObject("Vessel contents") { layer = model.layer };
            node.transform.SetParent(model.transform, false);
            node.transform.localPosition = new Vector3(item.VesselCenter.x, 0, item.VesselCenter.y);
            var fill = node.AddComponent<VesselFill>();
            fill.profile = item.VesselProfile;
            if (item.FixedFoodSlot >= 0 && model.TryGetComponent<MeshRenderer>(out var pot))
            {
                var parts = pot.sharedMaterials;
                var shader = Resources.Load<Shader>("VesselEmpty");
                if (shader != null && item.FixedFoodSlot < parts.Length)
                {
                    fill.hidden = new Material(shader);
                    parts[item.FixedFoodSlot] = fill.hidden;
                    pot.sharedMaterials = parts;
                }
            }
            fill.Initialize(material);
            return fill;
        }

        private void Initialize(Material material)
        {
            // Attach can be followed by Show before an inactive model receives Awake.
            colors = new MaterialPropertyBlock();
            volume = new Mesh { name = "Vessel fill" };
            volume.MarkDynamic();
            var triangles = new int[Sides * 9];
            for (int i = 0; i < Sides; i++)
            {
                int next = (i + 1) % Sides, index = i * 9;
                triangles[index] = 2 * Sides;
                triangles[index + 1] = next;
                triangles[index + 2] = i;
                triangles[index + 3] = i;
                triangles[index + 4] = next;
                triangles[index + 5] = i + Sides;
                triangles[index + 6] = i + Sides;
                triangles[index + 7] = next;
                triangles[index + 8] = next + Sides;
            }
            volume.vertices = vertices;
            volume.triangles = triangles;
            gameObject.AddComponent<MeshFilter>().sharedMesh = volume;
            liquid = gameObject.AddComponent<MeshRenderer>();
            liquid.enabled = false;
            liquid.shadowCastingMode = ShadowCastingMode.Off;
            liquid.sharedMaterial = material;
            // Older imported Shader Graph versions use generated property IDs.
            var shader = material.shader;
            colorProperty = Shader.PropertyToID("_Color");
            opacityProperty = Shader.PropertyToID("_Opacity");
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                if (shader.GetPropertyDescription(i) == "Color") colorProperty = shader.GetPropertyNameId(i);
                if (shader.GetPropertyDescription(i) == "Opacity") opacityProperty = shader.GetPropertyNameId(i);
            }
        }

        internal void Show(string id, int amount, int capacity)
        {
            float ratio = capacity > 0 ? Mathf.Clamp01((float)amount / capacity) : 0;
            if (level == ratio && materialId == id) return;
            materialId = id;
            level = ratio;
            liquid.enabled = ratio > 0;
            if (!liquid.enabled) return;
            Color tint = VesselGauge.Tint(id);
            colors.SetColor(colorProperty, tint);
            colors.SetFloat(opacityProperty, id == VesselContents.Water ? .68f : .96f);
            liquid.SetPropertyBlock(colors);
            float height = Mathf.Lerp(profile.x, profile.y, ratio);
            float radius = Mathf.Lerp(profile.z, profile.w, ratio);
            for (int i = 0; i < Sides; i++)
            {
                float arc = 2 * Mathf.PI * i / Sides;
                var radial = new Vector3(Mathf.Cos(arc), 0, Mathf.Sin(arc));
                vertices[i] = radial * radius + Vector3.up * height;
                vertices[i + Sides] = radial * profile.z + Vector3.up * profile.x;
            }
            vertices[2 * Sides] = Vector3.up * height;
            volume.vertices = vertices;
            volume.RecalculateNormals();
            volume.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (volume != null) Destroy(volume);
            if (hidden != null) Destroy(hidden);
        }
    }
}
