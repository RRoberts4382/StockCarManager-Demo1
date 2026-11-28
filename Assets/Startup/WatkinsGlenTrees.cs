using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class WatkinsTreePlan
    {
        public WatkinsTree[] trees;
    }

    [Serializable]
    private sealed class WatkinsTree
    {
        public float x, z, height, radius;
        public int variant;
    }

    private void DrawWatkinsTrees(Func<Vector2, float, bool> hasClearance, Func<Vector2, Vector3> ground)
    {
        var source = Resources.Load<TextAsset>("Startup/WatkinsGlenTrees");
        if (source == null)
            return;
        var plan = JsonUtility.FromJson<WatkinsTreePlan>(source.text);
        if (plan?.trees == null)
            return;

        Color32[] colors =
        {
            new Color32(88, 72, 55, 255),
            new Color32(46, 78, 45, 255),
            new Color32(56, 93, 51, 255),
            new Color32(64, 103, 59, 255),
            new Color32(72, 111, 61, 255)
        };
        var materials = new Material[colors.Length];
        for (int i = 0; i < materials.Length; i++)
        {
            materials[i] = MakeMaterial(colors[i]);
            materials[i].SetFloat("_Smoothness", .04f);
        }

        // Spatial batches keep the trees around the whole venue easy to cull.
        const float tileSize = 110f;
        var batches = new Dictionary<Vector2Int, WatkinsTreeBatch>();
        foreach (var tree in plan.trees)
        {
            if (tree == null || tree.height <= 0f || tree.radius <= 0f)
                continue;
            float margin = tree.radius * 1.22f;
            bool onGradedTerrain = tree.x >= watkinsTerrainX && tree.z >= watkinsTerrainZ &&
                tree.x <= watkinsTerrainX + watkinsTerrainStep * (watkinsTerrainWidth - 1) &&
                tree.z <= watkinsTerrainZ + watkinsTerrainStep * (watkinsTerrainDepth - 1);
            var point = customLayout.ToTrackSpace(new Vector3(tree.x, 0f, tree.z));
            var flat = new Vector2(point.x, point.z);
            if (!hasClearance(flat, margin))
                continue;

            if (onGradedTerrain)
                point = ground(flat);
            else if (grassGround != null &&
                Mathf.Abs(point.x - grassGround.localPosition.x) + margin < grassGround.localScale.x * .5f &&
                Mathf.Abs(point.z - grassGround.localPosition.z) + margin < grassGround.localScale.z * .5f)
                point.y = watkinsTerrainBase - .005f;
            else
                continue;
            var tile = new Vector2Int(Mathf.FloorToInt(point.x / tileSize), Mathf.FloorToInt(point.z / tileSize));
            if (!batches.TryGetValue(tile, out var batch))
                batches.Add(tile, batch = new WatkinsTreeBatch());
            batch.Add(point, tree, materials.Length - 1);
        }

        foreach (var pair in batches)
        {
            var name = $"Watkins Glen trees {pair.Key.x}, {pair.Key.y}";
            var mesh = pair.Value.Build(name, materials.Length);
            roadMeshes.Add(mesh);
            var group = CreateObject(name, transform);
            group.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = group.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private sealed class WatkinsTreeBatch
    {
        private readonly List<Vector3> vertices = new();
        private readonly List<int>[] triangles = { new(), new(), new(), new(), new() };
        private static readonly float[] TrunkLevels = { -.035f, .51f };
        private static readonly float[] TrunkWidths = { .021f, .011f };
        private static readonly float[] CrownLevels = { .01f, .26f, .54f, .80f, 1f };
        private static readonly float[] CrownWidths = { .16f, .78f, 1f, .68f, .12f };

        internal void Add(Vector3 ground, WatkinsTree tree, int greens)
        {
            float heading = tree.variant * 2.399963f;
            AddRings(ground, tree.height, tree.height, heading, 5, TrunkLevels, TrunkWidths, 0, false);
            int color = 1 + tree.variant % greens;
            AddRings(ground + Vector3.up * (tree.height * .31f), tree.radius * .87f, tree.height * .69f,
                heading, 7, CrownLevels, CrownWidths, color, true);
            Vector3 side = new Vector3(Mathf.Cos(heading), 0f, Mathf.Sin(heading)) * (tree.radius * .40f);
            AddRings(ground + side + Vector3.up * (tree.height * .37f), tree.radius * .62f, tree.height * .43f,
                heading + .49f, 7, CrownLevels, CrownWidths, Mathf.Min(color + 1, greens), true);
            AddRings(ground - side * .8f + Vector3.up * (tree.height * .33f), tree.radius * .64f, tree.height * .48f,
                heading - .33f, 7, CrownLevels, CrownWidths, Mathf.Max(1, color - 1), true);
        }

        private void AddRings(Vector3 origin, float radius, float height, float angle, int sides,
            float[] levels, float[] widths, int submesh, bool irregular)
        {
            int start = vertices.Count;
            for (int ring = 0; ring < levels.Length; ring++)
            for (int side = 0; side < sides; side++)
            {
                float phase = angle + side * 2f * Mathf.PI / sides + (irregular ? ring * .14f : 0f);
                float size = radius * widths[ring] *
                    (irregular ? 1f + .15f * Mathf.Sin(side * 2.1f + ring * 3.4f + angle) : 1f);
                vertices.Add(origin + new Vector3(Mathf.Cos(phase) * size, height * levels[ring],
                    Mathf.Sin(phase) * size));
            }

            var faces = triangles[submesh];
            for (int ring = 0; ring < levels.Length - 1; ring++)
            for (int side = 0; side < sides; side++)
            {
                int a = start + ring * sides + side;
                int b = start + ring * sides + (side + 1) % sides;
                faces.Add(a); faces.Add(a + sides); faces.Add(b + sides);
                faces.Add(a); faces.Add(b + sides); faces.Add(b);
            }

            int last = start + (levels.Length - 1) * sides;
            int top = vertices.Count;
            vertices.Add(origin + Vector3.up * (height * levels[levels.Length - 1]));
            for (int side = 0; side < sides; side++)
            {
                faces.Add(last + side); faces.Add(top); faces.Add(last + (side + 1) % sides);
            }
        }

        internal Mesh Build(string name, int materials)
        {
            var mesh = new Mesh
            {
                name = name,
                indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16,
                subMeshCount = materials
            };
            mesh.SetVertices(vertices);
            for (int i = 0; i < materials; i++)
                mesh.SetTriangles(triangles[i], i);
            mesh.RecalculateNormals();
            return mesh;
        }
    }
}
