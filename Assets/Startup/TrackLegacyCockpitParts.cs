using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private enum LegacyCockpitModel { Cup, LateModel, Modified }

    private sealed class LegacyCockpitMesh
    {
        internal Mesh Filtered;
        internal HashSet<Vector3Int> RemovedPoints;
    }

    private readonly Dictionary<Mesh, LegacyCockpitMesh> legacyCockpitMeshes = new();

    private void RemoveLegacyCockpitParts(CarVisual visual)
    {
        string resource = visual.Resource;
        LegacyCockpitModel model;
        string combinedPart;
        if (resource.StartsWith("LateModel", System.StringComparison.Ordinal))
        {
            RemoveNamedPart("LateModel.SteeringWheel");
            model = LegacyCockpitModel.LateModel;
            combinedPart = "LateModel.Interior";
        }
        else if (resource.StartsWith("TourModified", System.StringComparison.Ordinal))
        {
            model = LegacyCockpitModel.Modified;
            combinedPart = "wheel";
        }
        else if (resource.StartsWith("ChevroletCupCamaro", System.StringComparison.Ordinal) ||
            resource.StartsWith("FordCupMustang", System.StringComparison.Ordinal) ||
            resource.StartsWith("ToyotaCupCamry", System.StringComparison.Ordinal))
        {
            model = LegacyCockpitModel.Cup;
            combinedPart = "Cockpit";
        }
        else
            return;

        Transform[] anchors = visual.Body.GetComponentsInChildren<Transform>(true);
        var front = System.Array.Find(anchors, item => item.name == "CarFront");
        var rear = System.Array.Find(anchors, item => item.name == "CarRear");
        if (front == null || rear == null)
            return;

        Matrix4x4 toBody = visual.Body.worldToLocalMatrix;
        Vector3 frontPoint = toBody.MultiplyPoint3x4(front.position);
        Vector3 rearPoint = toBody.MultiplyPoint3x4(rear.position);
        Vector3 origin = (frontPoint + rearPoint) * .5f;
        float span = model switch
        {
            LegacyCockpitModel.Cup => 4.7f,
            LegacyCockpitModel.LateModel => 5.104099f,
            _ => 2.88f
        };
        float scale = (frontPoint.z - rearPoint.z) / span;
        if (scale <= .001f)
            return;

        Vector3 authoredOrigin = model switch
        {
            LegacyCockpitModel.Cup => new Vector3(0f, 0f, .31f),
            LegacyCockpitModel.LateModel => new Vector3(0f, .1133565f, .28f),
            _ => new Vector3(0f, 0f, .2f)
        };

        foreach (var renderer in visual.Body.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (renderer.name != combinedPart || !renderer.TryGetComponent<MeshFilter>(out var filter))
                continue;

            LegacyCockpitMesh meshes = AddFilteredPart(filter, null);
            if (meshes == null)
                continue;
            // Cup liveries can redraw a submesh with the same positions on a child renderer.
            foreach (Transform child in filter.transform)
                if (child.name == "Team Paint" && child.TryGetComponent<MeshFilter>(out var paint))
                    AddFilteredPart(paint, meshes.RemovedPoints);
        }

        LegacyCockpitMesh AddFilteredPart(MeshFilter filter, HashSet<Vector3Int> hiddenPoints)
        {
            Mesh source = filter.sharedMesh;
            if (source == null || !source.isReadable || source.vertexCount == 0)
                return null;
            if (!legacyCockpitMeshes.TryGetValue(source, out var meshes))
            {
                Matrix4x4 toCar = toBody * filter.transform.localToWorldMatrix;
                Vector3[] points = source.vertices;
                for (int i = 0; i < points.Length; i++)
                {
                    Vector3 point = (toCar.MultiplyPoint3x4(points[i]) - origin) / scale;
                    // Imported models face Blender -Y with Z up. Bounds below use their authored axes.
                    points[i] = authoredOrigin + new Vector3(-point.x, -point.z, point.y);
                }

                meshes = CreateLegacyCockpitMesh(source, model, points, hiddenPoints);
                legacyCockpitMeshes.Add(source, meshes);
            }

            if (meshes != null)
                filter.sharedMesh = meshes.Filtered;
            return meshes;
        }

        void RemoveNamedPart(string name)
        {
            foreach (var renderer in visual.Body.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.name == name)
                {
                    renderer.gameObject.SetActive(false);
                    Destroy(renderer.gameObject);
                }
        }
    }

    private static readonly Bounds CupWheelRegion = BoundsFromCorners(.17f, -.075f, .55f, .564f, .101f, .938f);
    private static readonly Bounds CupDashRegion = BoundsFromCorners(-.735f, -.975f, .755f, .700f, -.231f, .929f);
    private static readonly Bounds CupControlsRegion = BoundsFromCorners(.145f, -.79f, .74f, .535f, -.615f, .925f);
    private static readonly Bounds LateModelControlsRegion = BoundsFromCorners(.235f, -.344f, .698f, .595f, -.293f, .788f);
    private static readonly Bounds ModifiedWheelRegion = BoundsFromCorners(.087f, -.136f, .284f, .314f, .140f, .509f);

    private static Bounds BoundsFromCorners(float x, float y, float z, float maxX, float maxY, float maxZ)
    {
        var min = new Vector3(x, y, z);
        var max = new Vector3(maxX, maxY, maxZ);
        return new Bounds((min + max) * .5f, max - min);
    }

    private static LegacyCockpitMesh CreateLegacyCockpitMesh(Mesh source, LegacyCockpitModel model, Vector3[] points,
        HashSet<Vector3Int> hiddenPoints)
    {
        bool[] remove = hiddenPoints != null ? MarkLegacyPaintFaces(points, hiddenPoints) :
            MarkLegacyCockpitComponents(source, model, points);
        Mesh filtered = null;
        var removed = hiddenPoints ?? new HashSet<Vector3Int>();
        for (int slot = 0; slot < source.subMeshCount; slot++)
        {
            if (source.GetTopology(slot) != MeshTopology.Triangles)
                continue;
            int[] triangles = source.GetTriangles(slot, applyBaseVertex: false);
            int baseVertex = (int)source.GetBaseVertex(slot);
            int count = 0;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                if (remove[a + baseVertex] && remove[b + baseVertex] && remove[c + baseVertex])
                {
                    if (hiddenPoints == null)
                    {
                        removed.Add(LegacyPointKey(points[a + baseVertex]));
                        removed.Add(LegacyPointKey(points[b + baseVertex]));
                        removed.Add(LegacyPointKey(points[c + baseVertex]));
                    }
                    continue;
                }
                triangles[count++] = a;
                triangles[count++] = b;
                triangles[count++] = c;
            }
            if (count == triangles.Length)
                continue;
            filtered ??= Instantiate(source);
            filtered.SetTriangles(triangles, 0, count, slot, false, baseVertex);
        }
        if (filtered == null)
            return null;
        filtered.name = source.name + " (updated cockpit)";
        return new LegacyCockpitMesh { Filtered = filtered, RemovedPoints = removed };
    }

    private static bool[] MarkLegacyPaintFaces(Vector3[] points, HashSet<Vector3Int> hiddenPoints)
    {
        var remove = new bool[points.Length];
        for (int i = 0; i < points.Length; i++)
            remove[i] = hiddenPoints.Contains(LegacyPointKey(points[i]));
        return remove;
    }

    private static Vector3Int LegacyPointKey(Vector3 point) => Vector3Int.RoundToInt(point * 10000f);

    private static bool[] MarkLegacyCockpitComponents(Mesh mesh, LegacyCockpitModel model, Vector3[] points)
    {
        // Weld only identification coordinates, so a shading or material seam cannot detach a cage face.
        var parents = new int[points.Length];
        var outside = new bool[points.Length];
        var pointsByPosition = new Dictionary<Vector3Int, int>();
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 point = points[i];
            bool candidate = model switch
            {
                LegacyCockpitModel.Cup => CupWheelRegion.Contains(point) || CupDashRegion.Contains(point),
                LegacyCockpitModel.LateModel => LateModelControlsRegion.Contains(point),
                _ => ModifiedWheelRegion.Contains(point)
            };
            if (!candidate)
            {
                parents[i] = -1;
                continue;
            }

            Vector3Int key = LegacyPointKey(point);
            if (!pointsByPosition.TryGetValue(key, out int parent))
            {
                parent = i;
                pointsByPosition.Add(key, i);
            }
            parents[i] = parent;
        }

        for (int slot = 0; slot < mesh.subMeshCount; slot++)
        {
            if (mesh.GetTopology(slot) != MeshTopology.Triangles)
                continue;
            int[] triangles = mesh.GetTriangles(slot);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                bool connectedOutside = parents[a] < 0 || parents[b] < 0 || parents[c] < 0;
                if (connectedOutside)
                {
                    outside[a] = outside[b] = outside[c] = true;
                    continue;
                }
                Join(a, b);
                Join(a, c);
            }
        }

        var bounds = new Dictionary<int, Bounds>();
        var attached = new HashSet<int>();
        for (int i = 0; i < points.Length; i++)
        {
            if (parents[i] < 0)
                continue;
            int root = Find(i);
            if (outside[i])
                attached.Add(root);
            if (bounds.TryGetValue(root, out var boundsOfPart))
                boundsOfPart.Encapsulate(points[i]);
            else
                boundsOfPart = new Bounds(points[i], Vector3.zero);
            bounds[root] = boundsOfPart;
        }

        var hidden = new HashSet<int>();
        foreach (var part in bounds)
        {
            if (attached.Contains(part.Key))
                continue;
            Bounds box = part.Value;
            if (model != LegacyCockpitModel.Cup || ContainsBounds(CupWheelRegion, box) ||
                ContainsBounds(CupControlsRegion, box) ||
                (box.size.x > 1.2f && ContainsBounds(CupDashRegion, box)))
                hidden.Add(part.Key);
        }

        var remove = new bool[points.Length];
        for (int i = 0; i < points.Length; i++)
            remove[i] = parents[i] >= 0 && hidden.Contains(Find(i));
        return remove;

        int Find(int index)
        {
            while (parents[index] != index)
            {
                parents[index] = parents[parents[index]];
                index = parents[index];
            }
            return index;
        }

        void Join(int a, int b)
        {
            int root = Find(a);
            int other = Find(b);
            if (root != other)
                parents[other] = root;
        }
    }

    private static bool ContainsBounds(Bounds outer, Bounds inner) => outer.Contains(inner.min) && outer.Contains(inner.max);

    private void DestroyLegacyCockpitMeshes()
    {
        foreach (var meshes in legacyCockpitMeshes.Values)
            if (meshes?.Filtered != null)
                Destroy(meshes.Filtered);
        legacyCockpitMeshes.Clear();
    }
}
