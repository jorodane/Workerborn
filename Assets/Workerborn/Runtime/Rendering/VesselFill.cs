using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    // The Regular Potion Liquid graph exposes color, rim and opacity. Fill is
    // geometric. Vessel profiles are specified in the unscaled prefab frame.
    internal sealed class VesselFill : MonoBehaviour
    {
        private const int Sides = 32;
        private Mesh surfaceMesh;
        private MeshRenderer liquid;
        private Material hidden;
        private Vector4 profile;
        private float fullHeight;
        private readonly Vector3[] vertices = new Vector3[Sides + 1];
        private MaterialPropertyBlock colors;
        private string materialId;
        private float level = -1;
        private int colorProperty, opacityProperty;

        internal Vector3 Surface => transform.TransformPoint(Vector3.up * Mathf.Lerp(profile.x, fullHeight, level));
        internal Vector3 Rim => transform.TransformPoint(Vector3.up * profile.y);

        internal static VesselFill Attach(GameObject model, ItemDefinition item, Material material)
        {
            if (model == null || item == null || item.VesselProfile.y <= 0 || material == null) return null;
            var node = new GameObject("Vessel contents") { layer = model.layer };
            node.transform.SetParent(model.transform, false);
            node.transform.localPosition = new Vector3(item.VesselCenter.x, 0, item.VesselCenter.y);
            var fill = node.AddComponent<VesselFill>();
            fill.profile = item.VesselProfile;
            fill.fullHeight = Mathf.Max(fill.profile.x, fill.profile.y - item.VesselFreeboard);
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
            surfaceMesh = new Mesh { name = "Vessel surface" };
            surfaceMesh.MarkDynamic();
            // Only the free surface is visible inside an opaque vessel. A
            // cylindrical skirt can poke through a tapered or uneven wooden wall.
            var triangles = new int[Sides * 3];
            var uv = new Vector2[Sides + 1];
            uv[Sides] = new Vector2(.5f, .5f);
            for (int i = 0; i < Sides; i++)
            {
                triangles[i * 3] = Sides;
                triangles[i * 3 + 1] = (i + 1) % Sides;
                triangles[i * 3 + 2] = i;
                float arc = 2 * Mathf.PI * i / Sides;
                uv[i] = uv[Sides] + new Vector2(Mathf.Cos(arc), Mathf.Sin(arc)) * .5f;
            }
            surfaceMesh.vertices = vertices;
            surfaceMesh.uv = uv;
            surfaceMesh.triangles = triangles;
            gameObject.AddComponent<MeshFilter>().sharedMesh = surfaceMesh;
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
            float height = Mathf.Lerp(profile.x, fullHeight, ratio);
            float radius = Mathf.Lerp(profile.z, profile.w, ratio);
            for (int i = 0; i < Sides; i++)
            {
                float arc = 2 * Mathf.PI * i / Sides;
                var radial = new Vector3(Mathf.Cos(arc), 0, Mathf.Sin(arc));
                vertices[i] = radial * radius + Vector3.up * height;
            }
            vertices[Sides] = Vector3.up * height;
            surfaceMesh.vertices = vertices;
            surfaceMesh.RecalculateNormals();
            surfaceMesh.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (surfaceMesh != null) Destroy(surfaceMesh);
            if (hidden != null) Destroy(hidden);
        }
    }
}
