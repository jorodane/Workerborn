using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Workerborn
{
    // Pose snapshots, not another live character/Animator/cloth setup.
    // Reuse the game's existing transparent loot-light shader and pool
    // both objects and baked meshes. No new shader or render pipeline.
    internal sealed class LuckyAfterimages : IDisposable
    {
        private const int MaximumSnapshots = 24;
        private const float Lifetime = .38f;
        private static readonly int Tint = Shader.PropertyToID("_Tint");
        private readonly Transform parent;
        private readonly Material material;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly List<Snapshot> active = new List<Snapshot>();
        private readonly Stack<Snapshot> available = new Stack<Snapshot>();

        private sealed class Part
        {
            internal readonly Transform Transform;
            internal readonly MeshFilter Filter;
            internal readonly MeshRenderer Renderer;
            internal Mesh Baked;

            internal Part(Transform parent)
            {
                var go = new GameObject("Pose surface", typeof(MeshFilter), typeof(MeshRenderer));
                Transform = go.transform;
                Transform.SetParent(parent, false);
                Renderer = go.GetComponent<MeshRenderer>();
                Filter = go.GetComponent<MeshFilter>();
                Renderer.shadowCastingMode = ShadowCastingMode.Off;
                Renderer.receiveShadows = false;
                Renderer.lightProbeUsage = LightProbeUsage.Off;
            }
        }

        private sealed class Snapshot
        {
            internal readonly GameObject Root;
            internal readonly List<Part> Parts = new List<Part>();
            internal float Age;
            internal int Count;

            internal Snapshot(Transform parent)
            {
                Root = new GameObject("Lucky work afterimage");
                Root.transform.SetParent(parent, false);
            }

            internal void Dispose()
            {
                foreach (var part in Parts)
                    if (part.Baked != null)
                        Object.Destroy(part.Baked);
                Object.Destroy(Root);
            }
        }

        internal LuckyAfterimages(Transform parent, Material material)
        {
            this.parent = parent;
            this.material = material;
        }

        internal void Capture(Transform model)
        {
            if (model == null || material == null)
                return;
            Snapshot snapshot;
            if (available.Count > 0)
                snapshot = available.Pop();
            else if (active.Count >= MaximumSnapshots)
            {
                snapshot = active[0];
                active.RemoveAt(0);
            }
            else
                snapshot = new Snapshot(parent);

            snapshot.Root.SetActive(false);
            snapshot.Age = 0f;
            snapshot.Count = 0;
            foreach (var source in model.GetComponentsInChildren<Renderer>())
            {
                if (!source.enabled || !source.gameObject.activeInHierarchy ||
                    source is not SkinnedMeshRenderer && source is not MeshRenderer)
                    continue;
                Mesh shared = source is SkinnedMeshRenderer skin ? skin.sharedMesh :
                    source.GetComponent<MeshFilter>()?.sharedMesh;
                if (shared == null || shared.vertexCount == 0)
                    continue;
                int index = snapshot.Count++;
                if (snapshot.Parts.Count <= index)
                    snapshot.Parts.Add(new Part(snapshot.Root.transform));
                var part = snapshot.Parts[index];
                if (source is SkinnedMeshRenderer skinned)
                {
                    if (part.Baked == null)
                        part.Baked = new Mesh { name = "Lucky work pose", hideFlags = HideFlags.DontSave };
                    skinned.BakeMesh(part.Baked, useScale: false);
                    shared = part.Baked;
                }
                part.Filter.sharedMesh = shared;
                var materials = new Material[shared.subMeshCount];
                Array.Fill(materials, material);
                part.Renderer.sharedMaterials = materials;
                part.Transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                part.Transform.localScale = source.transform.lossyScale;
                part.Transform.gameObject.SetActive(true);
            }
            for (int i = snapshot.Count; i < snapshot.Parts.Count; i++)
                snapshot.Parts[i].Transform.gameObject.SetActive(false);
            ApplyFade(snapshot, 1f);
            snapshot.Root.SetActive(true);
            active.Add(snapshot);
        }

        private void ApplyFade(Snapshot snapshot, float alpha)
        {
            block.Clear();
            var color = material.GetColor(Tint);
            color.a *= alpha;
            block.SetColor(Tint, color);
            for (int i = 0; i < snapshot.Count; i++)
                snapshot.Parts[i].Renderer.SetPropertyBlock(block);
        }

        internal void Advance(float delta)
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var ghost = active[i];
                ghost.Age += delta;
                float left = 1f - ghost.Age / Lifetime;
                if (left <= 0f)
                {
                    Return(ghost);
                    active.RemoveAt(i);
                }
                else
                    ApplyFade(ghost, left * left);
            }
        }

        private void Return(Snapshot ghost)
        {
            ghost.Root.SetActive(false);
            available.Push(ghost);
        }

        internal void Clear()
        {
            foreach (var ghost in active)
                Return(ghost);
            active.Clear();
        }

        public void Dispose()
        {
            Clear();
            foreach (var ghost in available)
                ghost.Dispose();
            available.Clear();
        }
    }
}
