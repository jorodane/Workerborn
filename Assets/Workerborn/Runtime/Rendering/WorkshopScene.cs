using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // Owned by the site. The material, tools and actor share a transform space, even
    // when the camera is closed. An idle site retains its last committed workpiece.
    internal sealed class WorkshopScene : MonoBehaviour
    {
        private Mesh surface;
        private Material material;
        private Transform root => transform;
        private readonly BenchDrawing drawing = new();
        private readonly List<Vector3> vertices = new(48000);
        private readonly List<Color32> colours = new(48000);
        private readonly List<int> indices = new(48000);
        private readonly Dictionary<BenchProp, Transform> props = new();
        private VillageSettings settings;
        internal float Unit => transform.localScale.x;

        internal static WorkshopScene Place(Transform parent, VillageSettings settings, float unit)
        {
            var obj = new GameObject("작업물", typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.transform.localScale = Vector3.one * unit;
            var result = obj.AddComponent<WorkshopScene>();
            result.settings = settings;
            result.Build();
            return result;
        }

        private void Build()
        {
            surface = new Mesh { name = "Working stock", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            surface.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = surface;
            material = new Material(Resources.Load<Shader>("BenchSurface"));
            GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        internal Vector3 Point(float x, float y, float h) => root.TransformPoint(Position(x,y,h));
        internal void Center(float x,float y,float h,Vector3 point) =>
            root.localPosition = point - root.localRotation * Position(x,y,h) * Unit;

        internal static Vector3 Position(float x, float y, float h) => new(x-640, h, (360-y-h*.42261826f)/.90630779f);

        private Transform Create(BenchProp key)
        {
            var pivot = new GameObject(key.ToString()).transform;
            // Measure before parenting: the root's miniature scale must not affect the bounds.
            var model = Instantiate(settings.benchModels[(int)key], pivot, false);
            foreach (var node in model.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = gameObject.layer;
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

        internal Vector3 Grip(Handwork task)
        {
            if (task.Weaving)
            {
                if (task.Step is TextileStep.Beat or TextileStep.Beating or TextileStep.Return or TextileStep.Returning)
                    return Point(535,task.ReedY,145);
                return Point(task.ShuttleX,task.WeftY,122);
            }
            if (task.Cutting)
            {
                var p = Garment.Panel(Mathf.Max(0,task.LastPart));
                float f = Mathf.Clamp01((float)((task.Elapsed-task.SuccessAt)/task.StrokeTime));
                return Point(p.x + 56 + p.w*Mathf.Clamp(2-Mathf.Abs(f*8-3),-1,1),
                    p.y + p.h*Mathf.Clamp(2-Mathf.Abs(f*8-5),-1,1),112);
            }
            if (task.Stitching)
            {
                if (task.Step is TextileStep.Thread or TextileStep.Threading) return Point(388,305,124);
                if (task.Step is TextileStep.Knot or TextileStep.Tying) return Point(280,326,124);
                var eye = BenchDrawing.NeedleEye(task);
                return Point(eye.x,eye.y,eye.h+24);
            }
            if (task.Honing) return Point(448+350*(float)task.Stone,task.Edge((float)task.Stone)+25,455);
            float strike = Mathf.Clamp01((float)((task.Elapsed-task.LastBlow)/task.StrokeTime));
            if (strike<1) return Point(task.BlowX+55,task.BlowY+70-strike*60,525+strike*120);
            var mark = task.StrikePoint(Mathf.Min(task.StrikeLimit-1,task.Done));
            return Point(mark.x+70,mark.y+24,601);
        }

        internal void Draw(Handwork task)
        {
            if (!drawing.Draw(task)) return;
            Upload(!task.Stitching && !task.Cutting && !task.Weaving ? drawing.WoodVertices : 0);
        }

        private (bool tap,int fill,Color32 color)? mould;

        internal void Cast(bool tap, float fill, Color32 color)
        {
            var state = (tap,Mathf.RoundToInt(Mathf.Clamp01(fill)*128),color);
            if (mould.HasValue && mould.Value.Equals(state)) return;
            mould = state;
            drawing.DrawMould(tap,state.Item2/128f,(uint)(color.r<<16|color.g<<8|color.b));
            Upload(0);
        }

        internal void Cool(Handwork stock)
        {
            drawing.LooseBlade(stock);
            Upload(0);
        }

        internal void Tap()
        {
            drawing.FinishedTap();
            Upload(0);
        }

        private void Upload(int start)
        {
            int used = 0;
            foreach (var p in drawing.Models)
            {
                if (!props.TryGetValue(p.model, out var obj)) obj = Create(p.model);
                used |= 1 << (int)p.model;
                obj.localPosition = Position(p.x,p.y,p.h);
                obj.localRotation = Quaternion.AngleAxis(-p.tilt,Vector3.forward) * Quaternion.Euler(0,p.yaw,0);
                obj.localScale = new Vector3(1,p.squash,1) * p.size;
            }
            foreach (var entry in props)
            {
                bool active = (used & (1 << (int)entry.Key)) != 0;
                if (entry.Value.gameObject.activeSelf != active) entry.Value.gameObject.SetActive(active);
            }
            vertices.Clear();
            colours.Clear();
            for (int i=start; i<drawing.Points.Count; i++)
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

        private void OnDestroy()
        {
            if (surface != null) Destroy(surface);
            if (material != null) Destroy(material);
        }
    }
}
