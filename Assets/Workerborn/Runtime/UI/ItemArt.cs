using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Workerborn
{
    // Keep the original inventory drawing for ordinary items. Individual dye
    // finishes use the exact same UV masks and materials as the worn garment.
    internal sealed class ItemArt : MonoBehaviour
    {
        private ItemDefinition definition;
        private EquipmentCondition condition;
        private bool femaleCut;
        private RawImage picture;
        private RenderTexture texture;
        private Sprite source;

        internal static Color Tint(ItemRarity rarity) => rarity switch
        {
            ItemRarity.Fine => new Color32(119, 234, 162, 255),
            ItemRarity.Rare => new Color32(126, 201, 255, 255),
            ItemRarity.Epic => new Color32(219, 161, 255, 255),
            ItemRarity.Legendary => new Color32(255, 196, 81, 255),
            _ => new Color32(241, 233, 212, 255)
        };

        internal static string Grade(ItemRarity rarity) => Locale.English ? rarity.ToString() : rarity switch
        {
            ItemRarity.Fine => "고급", ItemRarity.Rare => "희귀", ItemRarity.Epic => "영웅",
            ItemRarity.Legendary => "전설", _ => "일반"
        };

        internal static void Frame(Image frame, ItemDefinition item)
        {
            frame.sprite = TrailArt.Get((item?.Rarity ?? ItemRarity.Common).ToString());
            frame.type = Image.Type.Sliced;
            frame.color = Color.white;
        }

        internal static void Show(Image icon, ItemDefinition item, EquipmentCondition finish, bool female, bool grid = false)
        {
            var sprite = item?.IconFor(female, grid);
            icon.sprite = sprite;
            icon.preserveAspect = true;
            icon.enabled = sprite != null;
            var art = icon.GetComponent<ItemArt>();
            if (sprite == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
                (finish.dyes is not { Length: > 0 } && item.Id is not ("traveler_coat" or "traveler_belt")))
            {
                if (art != null) art.Clear();
                return;
            }
            if (art == null) art = icon.gameObject.AddComponent<ItemArt>();
            if (art.texture != null && !art.texture.IsCreated() || art.source != sprite || art.definition != item || art.femaleCut != female || !art.condition.SameDyes(finish))
            {
                art.Clear();
                art.source = sprite;
                art.definition = item;
                art.condition = finish;
                art.femaleCut = female;
                art.Project();
            }
            if (art.texture == null) return;
            icon.enabled = false;
            art.picture.color = icon.color;
        }

        private void Project()
        {
            var shader = Resources.Load<Shader>("GarmentIcon");
            if (shader == null || !shader.isSupported) return;
            var mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                if (condition.dyes is { Length: > 0 }) DrawGarment(mat);
                else
                {
                    // On the refugee drawings only the blue cloth changes. Keep
                    // the original shading, lacing, leather and line work.
                    var rect = source.rect;
                    var atlas = source.texture;
                    var pixel = new Vector2(1f / atlas.width, 1f / atlas.height);
                    mat.SetVector("_Crop", new Vector4(rect.x * pixel.x, rect.y * pixel.y, rect.width * pixel.x, rect.height * pixel.y));
                    mat.SetColor("_Cloth", definition.Id == "traveler_coat" ?
                        new Color32(240, 231, 218, 255) : new Color32(94, 61, 71, 255));
                    texture = new RenderTexture((int)rect.width, (int)rect.height, 0, RenderTextureFormat.ARGB32);
                    var old = RenderTexture.active;
                    try { Graphics.Blit(atlas, texture, mat, 0); }
                    finally { RenderTexture.active = old; }
                }
                if (texture == null) return;
                if (picture == null)
                {
                    picture = VillageUiElements.AddGraphic<RawImage>(VillageUiElements.Rect("Garment", transform, 0, 0, 1, 1));
                    picture.raycastTarget = false;
                    picture.rectTransform.pivot = Vector2.one * .5f;
                    var fit = picture.gameObject.AddComponent<AspectRatioFitter>();
                    fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                }
                picture.GetComponent<AspectRatioFitter>().aspectRatio = (float)texture.width / texture.height;
                picture.texture = texture;
                picture.gameObject.SetActive(true);
            }
            finally { Destroy(mat); }
        }

        private void DrawGarment(Material mat)
        {
            var part = definition.EquipmentPart;
            var filter = definition.WorldPrefab?.GetComponentInChildren<MeshFilter>(true);
            if (filter == null || part == null || !filter.TryGetComponent<MeshRenderer>(out var original)) return;
            var mesh = part.Tailored ? part.Pattern(!femaleCut) : filter.sharedMesh;
            if (mesh == null) return;
            var proxy = new GameObject("Dye sample", typeof(MeshRenderer));
            proxy.SetActive(false);
            try
            {
                var sample = proxy.GetComponent<MeshRenderer>();
                sample.sharedMaterials = original.sharedMaterials;
                using var dyes = new ItemDyeVisuals();
                dyes.Add(new[] { sample }, definition, condition);
                dyes.Apply();
                var surfaces = sample.sharedMaterials;
                // Native P09 drops lie on their backs. Tailor patterns are upright.
                var up = part.Tailored ? Vector3.up : Vector3.back;
                var facing = Vector3.Cross(Vector3.right, up);
                var bounds = mesh.bounds;
                float scale = .92f / Mathf.Max(.001f, bounds.extents.x, Mathf.Abs(Vector3.Dot(bounds.extents, up)));
                mat.SetVector("_Centre", bounds.center);
                mat.SetVector("_Up", up * scale);
                mat.SetVector("_Face", facing * (.4f / Mathf.Max(.001f, bounds.extents.magnitude)));
                mat.SetFloat("_Scale", scale);
                texture = new RenderTexture(192, 192, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                using var buffer = new CommandBuffer { name = "Equipment icon" };
                buffer.SetRenderTarget(texture);
                buffer.ClearRenderTarget(true, true, Color.clear);
                for (int i = 0; i < mesh.subMeshCount && i < surfaces.Length; i++)
                {
                    var surface = surfaces[i];
                    if (surface == null) continue;
                    var props = new MaterialPropertyBlock();
                    props.SetTexture("_MainTex", surface.mainTexture ?? Texture2D.whiteTexture);
                    props.SetColor("_Cloth", surface.HasProperty("_BaseColor") ? surface.GetColor("_BaseColor") : Color.white);
                    buffer.DrawMesh(mesh, Matrix4x4.identity, mat, i, 1, props);
                }
                Graphics.ExecuteCommandBuffer(buffer);
            }
            finally { Destroy(proxy); }
        }

        internal void SetOpacity(Color color) { if (picture != null) picture.color = color; }

        internal void Clear()
        {
            if (picture != null) { picture.texture = null; picture.gameObject.SetActive(false); }
            if (texture != null) Destroy(texture);
            texture = null;
            source = null;
        }
        private void OnDestroy() => Clear();
    }
}
