using UnityEngine;
using UnityEngine.Rendering;

namespace Workerborn
{
    // The Regular Potion Liquid graph exposes color, rim and opacity. Fill is
    // geometric. Vessel profiles are specified in the unscaled prefab frame.
    internal sealed partial class VesselFill : MonoBehaviour
    {
        private const int Sides = 32;
        private Mesh surfaceMesh;
        private MeshRenderer liquid;
        private Material hidden;
        private Vector4 profile;
        private float fullHeight;
        private readonly Vector3[] vertices = new Vector3[Sides + 1];
        private MaterialPropertyBlock colors;
        private Color currentTint, targetTint;
        private float targetLevel, boiling, nextBubble;
        private ParticleSystem bubbles;
        private Material bubbleMaterial;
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

        internal void Show(string id, int amount, int capacity, string becoming = null, float progress = 0)
        {
            ClearSolids();
            SetLiquid(id, amount, capacity, becoming, progress);
        }

        private void SetLiquid(string id, float amount, int capacity, string becoming = null, float progress = 0)
        {
            targetLevel = capacity > 0 ? Mathf.Clamp01(amount / capacity) : 0;
            if (targetLevel > 0) targetTint = Color.Lerp(Tint(id), Tint(becoming ?? id), progress);
            if (level <= 0) currentTint = targetTint;
            if (level < 0 || !isActiveAndEnabled) Draw(targetLevel);

            static Color Tint(string material)
            {
                Color color = VesselGauge.Tint(material);
                color.a = material == VesselContents.Water ? .68f : .96f;
                return color;
            }
        }

        // Use the same liquid shader as the stream. Below a simmer there are
        // occasional small bubbles near the rim. At a boil the middle stirs too.
        internal void Simmer(float heat) => boiling = Mathf.InverseLerp(.7f, 1, heat);

        private void Bubble()
        {
            if (bubbles == null)
            {
                var shader = Resources.Load<Shader>("VesselStream");
                if (shader == null) return;
                var node = new GameObject("Simmer") { layer = gameObject.layer };
                node.transform.SetParent(transform, false);
                bubbles = node.AddComponent<ParticleSystem>();
                bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = bubbles.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Shape;
                main.maxParticles = 16;
                var emission = bubbles.emission;
                emission.enabled = false;
                var shape = bubbles.shape;
                shape.enabled = false;
                bubbleMaterial = new Material(shader);
                node.GetComponent<ParticleSystemRenderer>().sharedMaterial = bubbleMaterial;
                bubbles.Play();
            }
            nextBubble = Time.time + 1 / (2 + 18 * boiling);
            float angle = Time.time * 83;
            float radius = Mathf.Lerp(profile.z, profile.w, level) * (.8f - .6f * boiling * Mathf.PingPong(Time.time * 2.3f, 1));
            var offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
            bubbles.Emit(new ParticleSystem.EmitParams
            {
                position = Surface + transform.TransformVector(offset),
                velocity = Vector3.up * (.025f + .055f * boiling),
                startColor = new Color(1, .95f, .86f, .48f),
                startSize = .009f + .014f * boiling, startLifetime = .19f
            }, 1);
        }

        private void Update()
        {
            if (boiling > 0 && level > 0 && Time.time >= nextBubble && !TitleSettingsView.ReducedMotion) Bubble();
            if (level < 0 || level == targetLevel && currentTint == targetTint) return;
            currentTint = Color.Lerp(currentTint, targetTint, 1 - Mathf.Exp(-6 * Time.deltaTime));
            Draw(Mathf.MoveTowards(level, targetLevel, Time.deltaTime * 1.8f));
        }

        private void Draw(float ratio)
        {
            bool moved = level != ratio;
            level = ratio;
            if (moved)
                for (int i = 0; i < solidCount; i++) FloatSolid(solids[i].transform);
            liquid.enabled = ratio > 0;
            if (!liquid.enabled) return;
            Color tint = currentTint;
            tint.a = 1;
            colors.SetColor(colorProperty, tint);
            colors.SetFloat(opacityProperty, currentTint.a);
            liquid.SetPropertyBlock(colors);
            if (!moved) return;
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
            if (solidMaterial != null) Destroy(solidMaterial);
            if (solidMesh != null) Destroy(solidMesh);
            if (bubbleMaterial != null) Destroy(bubbleMaterial);
            if (surfaceMesh != null) Destroy(surfaceMesh);
            if (hidden != null) Destroy(hidden);
        }
    }
}
