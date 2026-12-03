using UnityEngine;
using UnityEngine.Rendering;

namespace PillarsAbove
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PillarGridGenerator))]
    public sealed class IslandFauna : MonoBehaviour
    {
        private const int FlockSize = 8;
        private readonly Glider[] gliders = new Glider[FlockSize + 1];

        private sealed class Glider
        {
            public Transform Body;
            public Transform Left;
            public Transform Right;
        }

        private PillarGridGenerator grid;
        private Material flockMaterial;
        private Material keeperMaterial;
        private Mesh bodyMesh;
        private Mesh wingMesh;
        private float clock;

        private void Start()
        {
            grid = GetComponent<PillarGridGenerator>();
            var shader = Shader.Find("Standard");
            if (shader == null) return;
            flockMaterial = new Material(shader) { color = new Color(0.83f, 0.88f, 0.87f), name = "Shore gliders" };
            keeperMaterial = new Material(shader) { color = new Color(0.18f, 0.36f, 0.43f), name = "Reef kite" };
            bodyMesh = MakeBody();
            wingMesh = MakeWing();
            for (var index = 0; index < gliders.Length; index++)
            {
                var large = index == FlockSize;
                var material = large ? keeperMaterial : flockMaterial;
                var root = new GameObject(large ? "Reef kite" : "Shore glider").transform;
                root.SetParent(transform, false);
                root.localScale = Vector3.one * (large ? 1.3f : 0.27f + index * 0.018f);
                var body = Part("Body", root, bodyMesh, material);
                var left = Part("Left wing", root, wingMesh, material);
                left.localPosition = new Vector3(0.12f, 0f, 0f);
                var right = Part("Right wing", root, wingMesh, material);
                right.localPosition = new Vector3(-0.12f, 0f, 0f);
                right.localScale = new Vector3(-1f, 1f, 1f);
                if (large)
                {
                    body.localScale = new Vector3(1.4f, 0.85f, 1.3f);
                    left.localScale = new Vector3(1.85f, 1f, 1.5f);
                    right.localScale = new Vector3(-1.85f, 1f, 1.5f);
                }
                gliders[index] = new Glider { Body = root, Left = left, Right = right };
            }
        }

        private void Update()
        {
            if (gliders[0] == null) return;
            clock += Time.deltaTime;
            var origin = grid.transform.position;
            for (var index = 0; index < gliders.Length; index++)
            {
                var large = index == FlockSize;
                var radius = grid.PillarRadius * (large ? 1.75f : 1.1f + 0.06f * (index % 4));
                var angle = clock * (large ? -0.20f : 0.37f) + index * 0.48f;
                var rise = large ? 2.8f : 5.8f + 0.24f * (index % 3);
                var position = origin + new Vector3(Mathf.Cos(angle) * radius,
                    grid.WaterHeight + rise + Mathf.Sin(angle * 2f + index) * 0.58f,
                    Mathf.Sin(angle) * radius);
                var forward = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * (large ? -1f : 1f);
                gliders[index].Body.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
                var flap = Mathf.Sin(clock * (large ? 2.1f : 7.6f) + index) * (large ? 12f : 29f);
                gliders[index].Left.localRotation = Quaternion.Euler(0f, 0f, flap);
                gliders[index].Right.localRotation = Quaternion.Euler(0f, 0f, -flap);
            }
        }

        private static Transform Part(string label, Transform parent, Mesh mesh, Material material)
        {
            var piece = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            piece.transform.SetParent(parent, false);
            piece.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return piece.transform;
        }

        private static Mesh MakeBody() => MakeMesh("Glider body",
            new[]
            {
                new Vector3(0f, 0.01f, 0.47f), new Vector3(0.14f, 0f, -0.04f),
                new Vector3(0f, 0.12f, -0.05f), new Vector3(-0.14f, 0f, -0.04f),
                new Vector3(0f, -0.10f, -0.05f), new Vector3(0f, 0f, -0.54f)
            },
            new[] { 0,2,1, 0,3,2, 0,4,3, 0,1,4, 5,1,2, 5,2,3, 5,3,4, 5,4,1 });

        private static Mesh MakeWing() => MakeMesh("Glider wing",
            new[]
            {
                new Vector3(0f, 0f, 0.29f), new Vector3(0.45f, 0.055f, 0.08f),
                new Vector3(1.0f, 0f, -0.28f), new Vector3(0.36f, 0f, -0.29f),
                new Vector3(0f, -.035f, -0.23f), new Vector3(0.39f, -.035f, -.09f)
            },
            new[] { 0,1,4, 1,2,3, 1,3,4, 0,5,1, 5,2,1, 5,3,2, 5,4,3, 0,4,5 });

        private static Mesh MakeMesh(string label, Vector3[] vertices, int[] triangles)
        {
            var mesh = new Mesh { name = label, vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void OnDestroy()
        {
            PillarGridGenerator.DestroyRuntimeObject(flockMaterial);
            PillarGridGenerator.DestroyRuntimeObject(keeperMaterial);
            PillarGridGenerator.DestroyRuntimeObject(bodyMesh);
            PillarGridGenerator.DestroyRuntimeObject(wingMesh);
        }
    }
}
