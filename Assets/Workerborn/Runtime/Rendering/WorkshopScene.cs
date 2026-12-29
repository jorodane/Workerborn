using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Workerborn
{
    // One off-screen bench, composited behind its matching 1280×720 interaction space.
    // The player's camera, weather and world physics never enter the close-up.
    internal sealed class WorkshopScene : IDisposable
    {
        private readonly Transform root;
        private readonly Camera camera;
        private readonly RenderTexture texture;
        private readonly Mesh surface;
        private readonly Material material;
        private readonly BenchDrawing drawing = new();
        private readonly List<Vector3> vertices = new(48000);
        private readonly List<Color32> colours = new(48000);
        private readonly List<int> indices = new(48000);
        private readonly Dictionary<BenchProp, Transform> props = new();
        private readonly VillageSettings settings;
        private const int Layer = 14;
        private const float Unit = .002f;

        internal WorkshopScene(RectTransform stage, VillageSettings settings)
        {
            this.settings = settings;
            root = new GameObject("Work surface").transform;
            root.position = new Vector3(0, -1000, 0);
            root.localScale = Vector3.one * Unit;
            camera = new GameObject("Work camera",typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root,false);
            camera.transform.localRotation = Quaternion.Euler(65,0,0);
            camera.transform.localPosition = -camera.transform.forward * 2300;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.11f,.08f,.1f);
            camera.orthographic = true;
            camera.orthographicSize = Unit * 360;
            camera.nearClipPlane = .02f;
            camera.farClipPlane = 7;
            camera.cullingMask = 1 << Layer;
            camera.useOcclusionCulling = false;
            camera.allowHDR = false;
            camera.depth = -10;
            int height = Mathf.Clamp(Screen.height, 720, 1440);
            texture = new RenderTexture(Mathf.RoundToInt(height * 16f/9), height, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = texture;
            var image = new GameObject("Workpiece", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.rectTransform.SetParent(stage, false);
            image.rectTransform.sizeDelta = new Vector2(1280,720);
            image.raycastTarget = false;
            image.texture = texture;

            var mesh = new GameObject("Material", typeof(MeshFilter), typeof(MeshRenderer)) { layer = Layer };
            mesh.transform.SetParent(root,false);
            surface = new Mesh { name = "Working stock", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            surface.MarkDynamic();
            mesh.GetComponent<MeshFilter>().sharedMesh = surface;
            material = new Material(Resources.Load<Shader>("BenchSurface"));
            mesh.GetComponent<MeshRenderer>().sharedMaterial = material;
            var light = new GameObject("Work light",typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(root,false);
            light.transform.localPosition = new Vector3(-340,1100,-450);
            light.type = LightType.Point;
            light.cullingMask = camera.cullingMask;
            light.range = 4;
            light.intensity = 4;
            light.color = new Color(1,.87f,.74f);
        }

        private static Vector3 Position(float x, float y, float h) => new(x-640, h, (360-y-h*.42261826f)/.90630779f);

        private Transform Create(BenchProp key)
        {
            var pivot = new GameObject(key.ToString()).transform;
            // Measure before parenting: the root's miniature scale must not affect the bounds.
            var model = Object.Instantiate(settings.benchModels[(int)key], pivot, false);
            foreach (var node in model.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = Layer;
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            var renderers = model.GetComponentsInChildren<Renderer>();
            var box = renderers[0].bounds;
            foreach (var renderer in renderers) box.Encapsulate(renderer.bounds);
            model.transform.position -= box.center;
            float ratio = 1 / Mathf.Max(.001f,box.size.x,box.size.y,box.size.z);
            model.transform.localScale *= ratio;
            model.transform.localPosition *= ratio;
            pivot.SetParent(root,false);
            props.Add(key,pivot);
            return pivot;
        }

        internal void Draw(Handwork task)
        {
            if (!drawing.Draw(task)) return;
            foreach (var p in drawing.Models)
            {
                if (!props.TryGetValue(p.model, out var obj)) obj = Create(p.model);
                obj.localPosition = Position(p.x,p.y,p.h);
                obj.localRotation = Quaternion.AngleAxis(-p.tilt,Vector3.forward) * Quaternion.Euler(0,p.yaw,0);
                obj.localScale = new Vector3(1,p.squash,1) * p.size;
            }
            vertices.Clear();
            colours.Clear();
            for (int i=0; i<drawing.Points.Count; i++)
            {
                var p = drawing.Points[i];
                vertices.Add(Position(p.x,p.y,p.h));
                uint c = drawing.Colours[i/3];
                colours.Add(new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,255));
            }
            while (indices.Count < vertices.Count) indices.Add(indices.Count);
            surface.Clear(false);
            surface.SetVertices(vertices);
            surface.SetColors(colours);
            surface.SetTriangles(indices, 0, vertices.Count, 0);
        }

        public void Dispose()
        {
            camera.enabled = false;
            camera.targetTexture = null;
            root.gameObject.SetActive(false);
            texture.Release();
            Object.Destroy(texture);
            Object.Destroy(root.gameObject);
            Object.Destroy(surface);
            Object.Destroy(material);
        }
    }
}
