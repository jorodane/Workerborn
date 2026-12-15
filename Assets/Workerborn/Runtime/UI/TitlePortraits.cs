using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Workerborn
{
    // The atlas remains visible until a real portrait has rendered. Use one
    // short-lived rig at a time, only for rows that have scrolled into view.
    internal sealed class TitlePortraits : IDisposable
    {
        private readonly Dictionary<PortableCharacter, Texture2D> cache = new Dictionary<PortableCharacter, Texture2D>();
        private readonly Dictionary<PortableCharacter, RawImage> icons = new Dictionary<PortableCharacter, RawImage>();
        private readonly Vector3[] corners = new Vector3[4];
        private Camera camera;
        private RenderTexture frame;
        private GameObject model;
        private PortableCharacter pending;
        private bool rendered;
        private int started;
        private const int Size = 96;

        internal void BeginList()
        {
            Cancel();
            icons.Clear();
        }

        internal void EndList()
        {
            var removed = new List<PortableCharacter>();
            foreach (var pair in cache)
                if (!icons.ContainsKey(pair.Key))
                    removed.Add(pair.Key);
            foreach (var character in removed)
            {
                if (cache[character] != null)
                    Object.Destroy(cache[character]);
                cache.Remove(character);
            }
        }

        private void Clear()
        {
            Cancel();
            icons.Clear();
            foreach (var texture in cache.Values)
                if (texture != null)
                    Object.Destroy(texture);
            cache.Clear();
        }

        internal void Register(PortableCharacter entry, RawImage icon)
        {
            icons[entry] = icon;
            if (cache.TryGetValue(entry, out var existing) && existing != null)
            {
                icon.texture = existing;
                icon.uvRect = new Rect(0, 0, 1, 1);
                return;
            }
            var look = entry.look.Validated();
            AppearanceChoiceCell.ShowHair(icon, icon.texture, look.body, look.hair);
            icon.transform.parent.GetComponent<Image>().color = Color.Lerp(
                P09TintMaterials.TintColor(P09TintMaterials.HairTint(look, false)), Color.white, .47f);
        }

        internal void Tick(RectTransform viewport)
        {
            if (pending != null && CharacterCreationFlow.IsOpen)
                Cancel();
            if (Application.isBatchMode || CharacterCreationFlow.IsOpen || icons.Count == 0 ||
                (cache.Count == icons.Count && pending == null))
                return;
            if (pending != null)
            {
                if (rendered || Time.frameCount > started + 4)
                {
                    if (rendered)
                        SavePortrait();
                    Cancel();
                }
                return;
            }
            foreach (var pair in icons)
            {
                if (cache.ContainsKey(pair.Key) || pair.Value == null || pair.Value.canvasRenderer.cull)
                    continue;
                pair.Value.rectTransform.GetWorldCorners(corners);
                if (viewport.InverseTransformPoint(corners[0]).y > viewport.rect.yMax ||
                    viewport.InverseTransformPoint(corners[2]).y < viewport.rect.yMin)
                    continue;
                cache.Add(pair.Key, null);
                Start(pair.Key);
                return;
            }
        }

        private void Start(PortableCharacter character)
        {
            if (camera == null)
            {
                camera = new GameObject("Profile icon studio").AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.nearClipPlane = .02f;
                camera.farClipPlane = 1.6f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.34f, .46f, .45f);
                camera.allowHDR = camera.allowMSAA = false;
                frame = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32);
                camera.aspect = 1f;
                camera.targetTexture = frame;
            }

            var look = character.look.Validated();
            var player = VillageStartup.Load().PlayerSettings.Player;
            model = CharacterAssembler.Build(player, null, look);
            // Still portraits live for a single render. Never launch an
            // asynchronous cloth build for a rig about to be released.
#if !UNITY_SERVER
            if (model.TryGetComponent<P09ClothRig>(out var cloth))
                cloth.enabled = false;
#endif
            model.transform.position = new Vector3(0f, -60f, 0f);
            var rig = model.GetComponentInChildren<Animator>(true);
            var head = rig != null && rig.isHuman ? rig.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null)
            {
                Cancel();
                return;
            }
            float scale = CharacterProportions.HeightScale(look.bodyShape.height);
            camera.orthographicSize = .245f * scale;
            Vector3 focus = head.position + Vector3.up * (.061f * scale);
            var rotation = Quaternion.Euler(6f, 188f, 0f);
            camera.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * .87f, rotation);
            pending = character;
            started = Time.frameCount;
            rendered = false;
            RenderPipelineManager.endCameraRendering += Rendered;
            camera.enabled = true;
        }

        private void Rendered(ScriptableRenderContext context, Camera source)
        {
            if (source == camera)
                rendered = true;
        }

        private void SavePortrait()
        {
            var image = icons[pending];
            if (image == null || !frame.IsCreated())
                return;
            var saved = RenderTexture.active;
            var result = new Texture2D(Size, Size, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = frame;
                result.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
                // Some backends can submit a clear-only frame on first use.
                var pixels = result.GetPixels32();
                int different = 0;
                for (int i = 1; i < pixels.Length; i += 8)
                    if (pixels[i].r != pixels[0].r || pixels[i].b != pixels[0].b)
                        different++;
                if (different < 32)
                {
                    Object.Destroy(result);
                    return;
                }
                result.Apply(false, true);
                image.texture = cache[pending] = result;
                image.uvRect = new Rect(0, 0, 1, 1);
            }
            finally { RenderTexture.active = saved; }
        }

        internal void Cancel()
        {
            RenderPipelineManager.endCameraRendering -= Rendered;
            if (camera != null)
                camera.enabled = false;
            if (model != null)
            {
                model.SetActive(false);
                Object.Destroy(model);
            }
            if (pending != null && !rendered && Time.frameCount <= started + 4)
                cache.Remove(pending);
            pending = null;
        }

        public void Dispose()
        {
            Clear();
            if (camera != null)
            {
                camera.targetTexture = null;
                Object.Destroy(camera.gameObject);
            }
            if (frame != null)
            {
                frame.Release();
                Object.Destroy(frame);
            }
        }
    }
}
