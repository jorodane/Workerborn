using UnityEngine;

namespace Workerborn
{
    public sealed class CharacterPartInstance : MonoBehaviour
    {
        [SerializeField] private CharacterPartDefinition definition;
        public CharacterPartDefinition Definition => definition;
        public void Initialize(CharacterPartDefinition part) => definition = part;

        // Keep the vendor reel and packed tackle. The flexible blank and
        // line are authored in the same frame, including the grip socket.
        private Mesh blank;
        private Vector3[] straight, bent;
        private float bend;

        internal void PrepareRod()
        {
            if (definition.RodBlank == null || !TryGetComponent<MeshFilter>(out var filter)) return;
            filter.sharedMesh = definition.RodBlank;
            var cord = transform.Find("Fishing_Rod_Tier_1_Rope");
            if (definition.RodCord != null && cord != null && cord.TryGetComponent<MeshFilter>(out var rope))
            {
                cord.localPosition = Vector3.zero;
                rope.sharedMesh = definition.RodCord;
            }
        }

        private Vector3 Deform(Vector3 p)
        {
            var v = FishingTackle.RodPoint(new System.Numerics.Vector3(p.x, p.y, p.z), bend);
            return new Vector3(v.X, v.Y, v.Z);
        }

        internal Vector3 Guide(Vector3 local) => transform.TransformPoint(Deform(local));

        internal void Flex(float radians)
        {
            if (definition.RodBlank == null || Mathf.Approximately(radians, bend)) return;
            if (blank == null)
            {
                if (!TryGetComponent<MeshFilter>(out var filter)) return;
                blank = Instantiate(definition.RodBlank);
                blank.MarkDynamic();
                filter.sharedMesh = blank;
                straight = blank.vertices;
                bent = new Vector3[straight.Length];
            }
            bend = radians;
            for (int i = 0; i < bent.Length; i++) bent[i] = Deform(straight[i]);
            blank.vertices = bent;
            blank.RecalculateNormals();
            blank.RecalculateBounds();
        }

        private void OnDestroy()
        {
            if (blank == null) return;
            if (Application.isPlaying) Destroy(blank);
            else DestroyImmediate(blank);
        }
    }
}
