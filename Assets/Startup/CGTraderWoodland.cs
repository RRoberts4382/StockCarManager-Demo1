using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private sealed class CGTraderWoodland
    {
        private const int ModelCount = 25;
        private const int MaximumWoodlandDetails = 32;

        private readonly Transform parent;
        private readonly Dictionary<int, TreeModel> models = new();
        private readonly HashSet<Vector2Int> populatedTiles = new();
        private Transform group;

        private readonly struct TreeModel
        {
            internal readonly GameObject Prefab;
            internal readonly float Ground, Height, Radius;

            internal TreeModel(GameObject prefab, Bounds bounds)
            {
                Prefab = prefab;
                Ground = bounds.min.y;
                Height = bounds.size.y;
                Radius = Mathf.Max(Mathf.Abs(bounds.min.x), Mathf.Abs(bounds.max.x),
                    Mathf.Abs(bounds.min.z), Mathf.Abs(bounds.max.z));
            }
        }

        internal CGTraderWoodland(Transform parent) => this.parent = parent;

        internal bool TryReplace(Vector2Int tile, Vector3 position, Quaternion rotation, float radius, float height)
        {
            // Keep dense woods batched. Only one placement per tile uses an individual prefab.
            if (populatedTiles.Count >= MaximumWoodlandDetails || populatedTiles.Contains(tile))
                return false;

            int seed = unchecked(tile.x * 73856093 ^ tile.y * 19349663);
            int variant = (seed & int.MaxValue) % ModelCount + 1;
            if (!Place(variant, position, rotation, radius, height))
                return false;

            populatedTiles.Add(tile);
            return true;
        }

        internal bool Place(int variant, Vector3 position, Quaternion rotation, float radius, float height)
        {
            if (!models.TryGetValue(variant, out var model))
            {
                model = Load(variant);
                models.Add(variant, model);
            }
            if (model.Prefab == null)
                return false;

            if (group == null)
                group = CreateObject("Detailed woodland trees", parent).transform;

            float horizontal = radius / model.Radius;
            float vertical = height / model.Height;
            var tree = Instantiate(model.Prefab, group, false);
            tree.name = model.Prefab.name;
            tree.transform.SetLocalPositionAndRotation(position - Vector3.up * (model.Ground * vertical), rotation);
            tree.transform.localScale = new Vector3(horizontal, vertical, horizontal);
            foreach (var renderer in tree.GetComponentsInChildren<Renderer>(true))
            {
                renderer.gameObject.layer = PreviewLayer;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            return true;
        }

        private static TreeModel Load(int variant)
        {
            var asset = Resources.Load<GameObject>($"Startup/CGTraderTrees/Tree_{variant:00}");
            if (asset == null || !asset.TryGetComponent<LODGroup>(out var group) || group.lodCount < 2)
                return default;

            // Measure the solid tree in prefab coordinates. The billboard cards have a different footprint.
            Bounds bounds = default;
            bool measured = false;
            foreach (var renderer in group.GetLODs()[0].renderers)
            {
                if (renderer == null || !renderer.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null)
                    continue;

                var local = filter.sharedMesh.bounds;
                var toTree = asset.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = toTree.MultiplyPoint3x4(new Vector3(
                        (corner & 1) == 0 ? local.min.x : local.max.x,
                        (corner & 2) == 0 ? local.min.y : local.max.y,
                        (corner & 4) == 0 ? local.min.z : local.max.z));
                    if (measured)
                        bounds.Encapsulate(point);
                    else
                        bounds = new Bounds(point, Vector3.zero);
                    measured = true;
                }
            }
            var model = new TreeModel(asset, bounds);
            return measured && model.Height > 0f && model.Radius > 0f ? model : default;
        }
    }

    private void AddIowaWoodland()
    {
        if (grassGround == null)
            return;

        float ground = grassGround.localPosition.y + grassGround.localScale.y * .5f;
        var trees = new CGTraderWoodland(transform);
        AddTree(.494f, 116f, 7, 4.2f, 9.5f, 21f);
        AddTree(.506f, 125f, 16, 5.1f, 11.8f, 72f);
        AddTree(.521f, 113f, 2, 3.7f, 8.9f, 131f);
        AddTree(.709f, 122f, 23, 4.0f, 9.9f, 58f);
        AddTree(.723f, 112f, 11, 4.8f, 11.1f, 8f);
        AddTree(.735f, 129f, 19, 4.3f, 10.3f, 112f);

        void AddTree(float lapFraction, float setback, int variant, float radius, float height, float yaw)
        {
            var edge = SampleOutsideEdge(lapLength * lapFraction);
            Vector3 point = edge.Position + Vector3.ProjectOnPlane(edge.Outward, Vector3.up).normalized * setback;
            point.y = ground;
            trees.Place(variant, point, Quaternion.Euler(0f, yaw, 0f), radius, height);
        }
    }
}
