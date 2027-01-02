using System.Collections.Generic;
using UnityEngine;

namespace Workerborn
{
    // Sections share the same right-to-left coordinate as the knife. Only
    // the uncut remainder is split again; older pieces keep their own mesh.
    internal sealed class BoardSlices : MonoBehaviour
    {
        private bool venison;
        private Material outside, inside;
        private readonly List<Mesh> generated = new();
        private readonly Stack<(int start, GameObject piece)> pieces = new();
        private GameObject remainder;
        private int boundary;

        internal void Begin(bool meat, Material surface, Material flesh)
        {
            venison = meat;
            outside = surface;
            inside = flesh;
            remainder = Portion(0, 100);
        }

        internal void Cut(int percent)
        {
            if (percent - boundary < 5 || percent > 95) return;
            Discard(remainder);
            var piece = Portion(100 - percent, 100 - boundary);
            pieces.Push((boundary, piece));
            piece.transform.localPosition = new Vector3(.004f, 0, .008f * Mathf.Sin(percent));
            boundary = percent;
            remainder = Portion(0, 100 - percent);
        }

        internal void Undo()
        {
            if (pieces.Count == 0) return;
            var last = pieces.Pop();
            Discard(remainder);
            Discard(last.piece);
            boundary = last.start;
            remainder = Portion(0, 100 - boundary);
        }

        private void Discard(GameObject piece)
        {
            var mesh = piece.GetComponent<MeshFilter>().sharedMesh;
            generated.Remove(mesh);
            Destroy(mesh);
            Destroy(piece);
        }

        private GameObject Portion(int start, int end)
        {
            int bands = Mathf.Max(2, Mathf.CeilToInt((end - start) / 3f));
            const int sides = 20;
            var vertices = new Vector3[(bands + 1) * sides + 2];
            var shell = new List<int>(bands * sides * 6);
            var flesh = new List<int>(sides * 6);
            for (int j = 0; j <= bands; j++)
            {
                float u = Mathf.Lerp(start + .25f, end - .25f, (float)j / bands) / 100;
                float x = (u - .5f) * .72f;
                float edge = Mathf.Sqrt(Mathf.Max(0, 1 - (u * 2 - 1) * (u * 2 - 1)));
                float width = venison ? .167f * edge * (1 + .12f * Mathf.Sin(10 * u)) :
                    u < .59f ? .208f * Mathf.Sqrt(Mathf.Max(.11f, 1 - Mathf.Pow(1 - u / .52f, 2))) :
                    .068f * (1 + .23f * Mathf.Sin(u * 9));
                float h = venison ? .075f * Mathf.Pow(edge, .42f) : Mathf.Min(.09f, width * .87f);
                float z = .024f * Mathf.Sin(u * 6);
                if (j == 0 || j == bands) vertices[vertices.Length - (j == 0 ? 2 : 1)] = new Vector3(x, h, z);
                for (int i = 0; i < sides; i++)
                {
                    int a = j * sides + i, b = j * sides + (i + 1) % sides;
                    float theta = i * Mathf.PI * 2 / sides;
                    vertices[a] = new Vector3(x, h * (1 + Mathf.Sin(theta)), z + Mathf.Cos(theta) * width);
                    if (j > 0)
                    {
                        var triangles = !venison && u > .59f ? flesh : shell;
                        triangles.Add(a - sides); triangles.Add(a); triangles.Add(b);
                        triangles.Add(a - sides); triangles.Add(b); triangles.Add(b - sides);
                    }
                    if (j == 0) { flesh.Add(vertices.Length - 2); flesh.Add(a); flesh.Add(b); }
                    if (j == bands) { flesh.Add(vertices.Length - 1); flesh.Add(b); flesh.Add(a); }
                }
            }
            var mesh = new Mesh { name = "도마 위 조각", vertices = vertices, subMeshCount = 2 };
            mesh.SetTriangles(shell, 0);
            mesh.SetTriangles(flesh, 1);
            mesh.RecalculateNormals();
            generated.Add(mesh);
            var part = new GameObject((end - start) + "%");
            part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = new[] { outside, inside };
            return part;
        }

        private Transform[] portions;

        internal void LoadTray(CutIngredient cut)
        {
            Discard(remainder);
            portions = new Transform[cut.percentages.Length];
            int edge = 100;
            for (int i = 0; i < portions.Length; i++)
            {
                int left = edge - cut.percentages[i];
                portions[i] = Portion(left, edge).transform;
                edge = left;
            }
        }

        internal void Slide(CutIngredient cut, float percent, float drop, Vector3 surface)
        {
            for (int i = 0; i < portions.Length; i++)
            {
                var part = portions[i];
                part.gameObject.SetActive(i >= cut.next);
                if (i < cut.next) continue;
                float x = .0072f * percent;
                var position = Vector3.right * x;
                if (i == cut.next && drop > 0)
                {
                    float centre = (.5f - (cut.Offset + cut.percentages[i] * .5f) * .01f) * .72f;
                    var end = transform.InverseTransformPoint(surface);
                    position += new Vector3((end.x - centre - x) * drop,
                        end.y * drop * drop + .13f * drop * (1 - drop), end.z * drop);
                }
                part.localPosition = position;
            }
        }

        private void OnDestroy()
        {
            foreach (var mesh in generated) Destroy(mesh);
        }
    }
}
