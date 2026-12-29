using UnityEngine;
using UnityEngine.AI;

namespace Workerborn
{
    public sealed partial class VillagePrototype
    {
        private void BuildShore()
        {
            lakeside = Node(mapRoot, "얼어붙은 물가", new Vector3(273, 16.16f, -252));
            var ice = new Color(.31f, .63f, .76f);
            var rim = new Color(.72f, .86f, .9f);
            Piece(lakeside, Vector3.down * .05f, new Vector3(16, .1f, 11), ice, 0, PrimitiveType.Cylinder);
            var water = lakeside.gameObject.AddComponent<NavMeshObstacle>();
            water.shape = NavMeshObstacleShape.Box;
            water.size = new Vector3(14, 5, 9);
            water.carving = true;
            // Snow banks close the old downhill fork along the two exposed
            // banks. The approach from the west stays open in both directions.
            for (int i = 0; i < 9; i++)
            {
                float a = (i - 4) * Mathf.PI / 7;
                float x = 273 + 8.3f * Mathf.Cos(a);
                float z = -252 + 6.55f * Mathf.Sin(a);
                var bank = Node(lakeside, "눈 쌓인 둑", SurfacePosition(x, z));
                float height = 2.4f + .6f * Mathf.Sin(i * 4);
                Piece(bank, Vector3.up * .45f, new Vector3(4.7f, height, 4.9f),
                    new Color(.33f, .36f, .39f), i * 17, PrimitiveType.Sphere);
                Piece(bank, Vector3.up * (.55f + height * .23f), new Vector3(4.8f, height * .67f, 5),
                    new Color(.86f, .9f, .94f), 0, PrimitiveType.Sphere);
                var edgeBlock = bank.gameObject.AddComponent<NavMeshObstacle>();
                edgeBlock.radius = 2.12f;
                edgeBlock.height = height + 1;
                edgeBlock.carving = true;
            }
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI / 12;
                var edge = new Vector3(7.35f * Mathf.Cos(a), 0, 5 * Mathf.Sin(a));
                Piece(lakeside, edge, new Vector3(1.5f, .08f, 1.6f), rim, 0, PrimitiveType.Cylinder);
                if (i % 3 != 0) continue;
                var end = edge * .56f;
                var line = Piece(lakeside, (edge + end) * .5f, new Vector3(.036f, .02f, (edge - end).magnitude), rim);
                line.localRotation = Quaternion.LookRotation(edge - end);
                Piece(lakeside, end, new Vector3(.89f, .06f, .72f), rim, 0, PrimitiveType.Cylinder);
            }
        }
    }
}
