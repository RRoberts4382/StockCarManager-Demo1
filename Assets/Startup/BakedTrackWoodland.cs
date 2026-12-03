using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class BakedWoodland
    {
        public WoodlandPlacement[] trees;
    }

    [Serializable]
    private sealed class WoodlandPlacement
    {
        public Vector3 position;
        public float radius, height, yaw;
        public int variant;
        public bool distant;
    }

    private void AddBakedWoodland(string placementResource, Vector3 origin, float planScale)
    {
        if (string.IsNullOrEmpty(placementResource))
            return;

        var asset = Resources.Load<TextAsset>(placementResource);
        var layout = asset == null ? null : JsonUtility.FromJson<BakedWoodland>(asset.text);
        var detailed = LoadWoodlandVariants("Startup/ScmWoodlandTrees", "Tree", "Near", 3);
        var distant = LoadWoodlandVariants("Startup/ScmDistantWoodlandTrees", "DistantTree", "", 4);
        if (layout?.trees == null || detailed == null || distant == null)
        {
            Debug.LogError($"{definition.name}: could not load the woodland placement data or shared models.", this);
            return;
        }

        foreach (var tree in layout.trees)
        {
            var variants = tree?.distant == true ? distant : detailed;
            if (tree == null || (uint)tree.variant >= variants.Length ||
                !float.IsFinite(tree.position.sqrMagnitude) || !float.IsFinite(tree.yaw) ||
                !float.IsFinite(tree.radius) || tree.radius <= 0f || !float.IsFinite(tree.height) || tree.height <= 0f)
            {
                Debug.LogError($"{definition.name}: woodland contains an invalid tree placement.", this);
                return;
            }
        }

        var woodland = CreateObject("Background woodland", transform).transform;
        woodland.localPosition = origin;
        woodland.localScale = new Vector3(planScale, 1f, planScale);
        var imported = new CGTraderWoodland(woodland);
        const float tileSize = 90f;
        var batches = new Dictionary<Vector2Int, WoodlandMeshBatch>();
        foreach (var tree in layout.trees)
        {
            var point = tree.position;
            var tile = new Vector2Int(Mathf.FloorToInt(point.x / tileSize), Mathf.FloorToInt(point.z / tileSize));
            var rotation = Quaternion.AngleAxis(tree.yaw, Vector3.up);
            if (!tree.distant && imported.TryReplace(tile, point, rotation, tree.radius, tree.height))
                continue;

            if (!batches.TryGetValue(tile, out var batch))
                batches.Add(tile, batch = new WoodlandMeshBatch());
            var variants = tree.distant ? distant : detailed;
            var scale = new Vector3(tree.radius, tree.height, tree.radius);
            batch.Add(point - TileOrigin(tile), rotation, scale, variants[tree.variant]);
        }

        var materials = MakeWoodlandMaterials();
        foreach (var pair in batches)
        {
            string name = $"Woodland {pair.Key.x}, {pair.Key.y}";
            var mesh = pair.Value.Build(name, materials.Length);
            mesh.UploadMeshData(true);
            roadMeshes.Add(mesh);
            var item = CreateObject(name, woodland);
            item.transform.localPosition = TileOrigin(pair.Key);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        Vector3 TileOrigin(Vector2Int tile) => new Vector3((tile.x + .5f) * tileSize, 0f, (tile.y + .5f) * tileSize);
    }

    private static WoodlandPart[][] LoadWoodlandVariants(string resource, string prefix, string suffix, int count)
    {
        var woodland = Resources.Load<GameObject>(resource);
        if (woodland == null)
            return null;
        var filters = IndexWoodlandParts(woodland);
        var variants = new WoodlandPart[count][];
        for (int i = 0; i < variants.Length; i++)
        {
            variants[i] = LoadWoodlandParts(woodland.transform, filters, $"{prefix}{i + 1}{suffix}", WoodlandColors.Length);
            if (variants[i] == null)
                return null;
        }
        return variants;
    }
}
