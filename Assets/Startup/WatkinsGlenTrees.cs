using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private static readonly Color32[] WoodlandColors =
    {
        new Color32(88, 72, 55, 255),
        new Color32(46, 78, 45, 255),
        new Color32(56, 93, 51, 255),
        new Color32(64, 103, 59, 255),
        new Color32(72, 111, 61, 255)
    };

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

        var woodland = Resources.Load<GameObject>("Startup/ScmWoodlandTrees");
        if (woodland == null)
        {
            Debug.LogWarning("Watkins Glen needs the woodland tree models.", this);
            return;
        }

        var filters = IndexWoodlandParts(woodland);
        const int modelCount = 3;
        var nearModels = new WoodlandPart[modelCount][];
        var farModels = new WoodlandPart[modelCount][];
        for (int i = 0; i < modelCount; i++)
        {
            nearModels[i] = LoadWoodlandParts(woodland.transform, filters, $"Tree{i + 1}Near", WoodlandColors.Length);
            farModels[i] = LoadWoodlandParts(woodland.transform, filters, $"Tree{i + 1}Far", WoodlandColors.Length);
            if (nearModels[i] == null || farModels[i] == null)
            {
                Debug.LogWarning($"Watkins Glen is missing part of woodland tree model {i + 1}.", this);
                return;
            }
        }
        var materials = MakeWoodlandMaterials();

        // Spatial batches keep the trees around the whole venue easy to cull.
        const float tileSize = 110f;
        var batches = new Dictionary<Vector2Int, (WoodlandMeshBatch Near, WoodlandMeshBatch Far)>();
        var imported = new CGTraderWoodland(transform);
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
            Quaternion rotation = Quaternion.AngleAxis(tree.variant * 137.50776f, Vector3.up);
            if (imported.TryReplace(tile, point, rotation, tree.radius, tree.height))
                continue;

            if (!batches.TryGetValue(tile, out var batch))
                batches.Add(tile, batch = (new WoodlandMeshBatch(), new WoodlandMeshBatch()));
            int model = tree.variant % modelCount;
            Vector3 scale = new Vector3(tree.radius, tree.height, tree.radius);
            Vector3 position = point - TileOrigin(tile);
            batch.Near.Add(position, rotation, scale, nearModels[model]);
            batch.Far.Add(position, rotation, scale, farModels[model]);
        }

        foreach (var pair in batches)
        {
            var name = $"Watkins Glen trees {pair.Key.x}, {pair.Key.y}";
            var group = CreateObject(name, transform);
            group.transform.localPosition = TileOrigin(pair.Key);
            var near = AddDetail("Near", pair.Value.Near);
            var far = AddDetail("Far", pair.Value.Far);
            var lodGroup = group.AddComponent<LODGroup>();
            lodGroup.SetLODs(new[] { new LOD(.38f, new Renderer[] { near }), new LOD(.012f, new Renderer[] { far }) });
            lodGroup.RecalculateBounds();

            MeshRenderer AddDetail(string label, WoodlandMeshBatch batch)
            {
                var mesh = batch.Build($"{name} {label}", materials.Length);
                roadMeshes.Add(mesh);
                var item = CreateObject(label, group.transform);
                item.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = item.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                return renderer;
            }
        }

        Vector3 TileOrigin(Vector2Int tile) => new Vector3((tile.x + .5f) * tileSize, 0f, (tile.y + .5f) * tileSize);
    }

    private Material[] MakeWoodlandMaterials()
    {
        var materials = new Material[WoodlandColors.Length];
        for (int i = 0; i < materials.Length; i++)
        {
            materials[i] = MakeMaterial(WoodlandColors[i]);
            materials[i].SetFloat("_Smoothness", .04f);
        }
        return materials;
    }

    private static Dictionary<string, MeshFilter> IndexWoodlandParts(GameObject woodland)
    {
        var filters = new Dictionary<string, MeshFilter>();
        foreach (var filter in woodland.GetComponentsInChildren<MeshFilter>(true))
            filters.Add(filter.name, filter);
        return filters;
    }

    private static WoodlandPart[] LoadWoodlandParts(Transform root, Dictionary<string, MeshFilter> filters,
        string prefix, int materialCount)
    {
        var parts = new List<WoodlandPart>(materialCount);
        for (int material = 0; material < materialCount; material++)
        {
            string name = material == 0 ? prefix + "_Bark" : $"{prefix}_Leaves{material}";
            if (!filters.TryGetValue(name, out var filter) || filter.sharedMesh == null || !filter.sharedMesh.isReadable)
            {
                if (material == 0)
                    return null;
                continue;
            }
            parts.Add(new WoodlandPart(root, filter, material));
        }
        return parts.Count > 1 ? parts.ToArray() : null;
    }

    private sealed class WoodlandPart
    {
        internal readonly Vector3[] Points, Normals;
        internal readonly int[] Triangles;
        internal readonly int Material;

        internal WoodlandPart(Transform root, MeshFilter filter, int material)
        {
            var mesh = filter.sharedMesh;
            Points = mesh.vertices;
            Normals = mesh.normals;
            Triangles = mesh.triangles;
            Material = material;

            var toModel = root.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var toModelNormal = toModel.inverse.transpose;
            for (int i = 0; i < Points.Length; i++)
            {
                Points[i] = toModel.MultiplyPoint3x4(Points[i]);
                Normals[i] = toModelNormal.MultiplyVector(Normals[i]).normalized;
            }
            if (toModel.determinant < 0f)
                for (int i = 0; i < Triangles.Length; i += 3)
                    (Triangles[i + 1], Triangles[i + 2]) = (Triangles[i + 2], Triangles[i + 1]);
        }
    }

    private sealed class WoodlandMeshBatch
    {
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector3> normals = new();
        private readonly List<int>[] triangles = { new(), new(), new(), new(), new() };

        internal void Add(Vector3 position, Quaternion rotation, Vector3 scale, WoodlandPart[] parts)
        {
            var normalScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            foreach (var part in parts)
            {
                int start = vertices.Count;
                for (int i = 0; i < part.Points.Length; i++)
                {
                    vertices.Add(position + rotation * Vector3.Scale(part.Points[i], scale));
                    normals.Add(rotation * Vector3.Scale(part.Normals[i], normalScale).normalized);
                }
                var faces = triangles[part.Material];
                foreach (int offset in part.Triangles)
                    faces.Add(start + offset);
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
            mesh.SetNormals(normals);
            for (int i = 0; i < materials; i++)
                mesh.SetTriangles(triangles[i], i);
            return mesh;
        }
    }
}
