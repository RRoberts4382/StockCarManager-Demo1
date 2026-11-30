using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

internal static class ContingencyStickers
{
    internal const string RendererName = "Contingency stickers";
    private const float SurfaceOffset = .0012f;
    private static readonly Dictionary<(string Visual, string Reference), Mesh[]> Meshes = new();
    private static readonly Material[] Materials = new Material[2];

    internal static void Apply(Transform car, GameObject model, string visualResource, string referenceModel)
    {
        var key = (model == null ? "" : visualResource ?? model.name, referenceModel);
        if (!Meshes.TryGetValue(key, out var meshes))
        {
            var renderers = (model == null ? car : model.transform).GetComponentsInChildren<MeshRenderer>();
            bool openWheel = visualResource?.StartsWith("TourModified", StringComparison.Ordinal) == true;
            meshes = new Mesh[2];
            for (int index = 0; index < meshes.Length; index++)
            {
                int side = index == 0 ? -1 : 1;
                if (!openWheel)
                    meshes[index] = Build(car, renderers, side);
                if (meshes[index] == null)
                {
                    var artwork = openWheel ? MaterialForSide(index)?.mainTexture : null;
                    float aspect = artwork == null ? 1f : (float)artwork.width / artwork.height;
                    meshes[index] = SponsorCarDecals.BuildContingencyFallback(car, renderers, side, openWheel, aspect);
                }
            }
            Meshes.Add(key, meshes);
        }

        for (int i = 0; i < meshes.Length; i++)
        {
            if (meshes[i] == null)
                continue;
            var material = MaterialForSide(i);
            if (material == null)
                continue;
            var decal = new GameObject(RendererName) { layer = model == null ? car.gameObject.layer : model.layer };
            decal.transform.SetParent(car, false);
            decal.AddComponent<MeshFilter>().sharedMesh = meshes[i];
            var renderer = decal.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }

    private static Material MaterialForSide(int index)
    {
        if (Materials[index] != null)
            return Materials[index];

        var shader = Resources.Load<Shader>("Startup/ContingencyDecal");
        var artwork = Resources.Load<Texture2D>(index == 0 ? "Startup/ContingencyLeft" : "Startup/ContingencyRight");
        if (shader == null || artwork == null)
            return null;

        var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, mainTexture = artwork };
        Materials[index] = material;
        return material;
    }

    private static Mesh Build(Transform car, MeshRenderer[] renderers, int side)
    {
        if (!TryFrontWheel(car, renderers, side, out var wheel))
            return null;

        // Fit each full sheet immediately behind the corresponding wheel opening.
        // The sheets have opposite layouts so the leading artwork follows each arch.
        float inner = Mathf.Max(.18f, Mathf.Abs(wheel.center.x) - .38f);
        if (!TryFenderHeight(car, renderers, side, wheel.min.z - .05f, inner, out float lower, out float upper))
            return null;

        float inset = (upper - lower) * .05f;
        float bottom = lower + inset;
        float top = upper - inset;
        float height = top - bottom;
        const float imageWidth = 1263f;
        const float imageHeight = 1246f;
        const float imageBottom = 1223f;
        const float imageTop = 43f;
        float imageLeft = side < 0 ? 109f : 210f;
        float imageRight = side < 0 ? 1024f : 1124f;
        float width = height * (imageRight - imageLeft) / (imageBottom - imageTop);
        float front = wheel.min.z + .005f;
        float rear = front - width;

        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        var uv = new List<Vector2>();
        var indices = new List<int>();
        var polygon = new Vector3[10];
        var working = new Vector3[10];
        foreach (var renderer in renderers)
        {
            if ((!IsExteriorPanel(renderer.name) && !renderer.name.StartsWith("Door Panel", StringComparison.Ordinal)) ||
                !renderer.TryGetComponent<MeshFilter>(out var filter) ||
                filter.sharedMesh == null || !filter.sharedMesh.isReadable)
                continue;

            var source = filter.sharedMesh;
            var toCar = car.worldToLocalMatrix * renderer.localToWorldMatrix;
            var vertices = source.vertices;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = toCar.MultiplyPoint3x4(vertices[i]);

            bool mirrored = toCar.determinant < 0f;
            var triangles = source.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 b = vertices[triangles[i + (mirrored ? 2 : 1)]];
                Vector3 c = vertices[triangles[i + (mirrored ? 1 : 2)]];
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                if (normal.x * side < .25f)
                    continue;

                polygon[0] = a;
                polygon[1] = b;
                polygon[2] = c;
                int count = Clip(polygon, working, 3, 0, inner, side);
                count = Clip(working, polygon, count, 1, bottom, 1);
                count = Clip(polygon, working, count, 1, top, -1);
                count = Clip(working, polygon, count, 2, rear, 1);
                count = Clip(polygon, working, count, 2, front, -1);
                if (count < 3)
                    continue;

                int start = points.Count;
                for (int corner = 0; corner < count; corner++)
                {
                    Vector3 point = working[corner];
                    points.Add(point + normal * SurfaceOffset);
                    normals.Add(normal);
                    float across = Mathf.InverseLerp(rear, front, point.z);
                    if (side < 0)
                        across = 1f - across;
                    float up = Mathf.InverseLerp(bottom, top, point.y);
                    uv.Add(new Vector2(Mathf.Lerp(imageLeft, imageRight, across) / imageWidth,
                        1f - Mathf.Lerp(imageBottom, imageTop, up) / imageHeight));
                }
                for (int corner = 1; corner < count - 1; corner++)
                {
                    indices.Add(start);
                    indices.Add(start + corner);
                    indices.Add(start + corner + 1);
                }
            }
        }

        if (indices.Count == 0)
            return null;
        var mesh = new Mesh { name = RendererName, hideFlags = HideFlags.HideAndDontSave };
        if (points.Count > ushort.MaxValue)
            mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(points);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(indices, 0);
        return mesh;
    }

    private static bool TryFenderHeight(Transform car, MeshRenderer[] renderers, int side, float section,
        float inner, out float lower, out float upper)
    {
        lower = float.PositiveInfinity;
        upper = float.NegativeInfinity;
        var triangle = new Vector3[3];
        foreach (var renderer in renderers)
        {
            if (!IsExteriorPanel(renderer.name) || !renderer.TryGetComponent<MeshFilter>(out var filter) ||
                filter.sharedMesh == null || !filter.sharedMesh.isReadable)
                continue;

            var mesh = filter.sharedMesh;
            var vertices = mesh.vertices;
            var toCar = car.worldToLocalMatrix * renderer.localToWorldMatrix;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = toCar.MultiplyPoint3x4(vertices[i]);

            var indices = mesh.triangles;
            float facing = toCar.determinant < 0f ? -side : side;
            for (int i = 0; i < indices.Length; i += 3)
            {
                for (int corner = 0; corner < 3; corner++)
                    triangle[corner] = vertices[indices[i + corner]];
                if (Vector3.Cross(triangle[1] - triangle[0], triangle[2] - triangle[0]).normalized.x * facing < .25f)
                    continue;

                for (int edge = 0; edge < 3; edge++)
                {
                    Vector3 start = triangle[edge];
                    Vector3 end = triangle[(edge + 1) % 3];
                    if ((start.z < section) == (end.z < section))
                        continue;
                    Vector3 point = Vector3.LerpUnclamped(start, end, (section - start.z) / (end.z - start.z));
                    if (point.x * side < inner)
                        continue;
                    lower = Mathf.Min(lower, point.y);
                    upper = Mathf.Max(upper, point.y);
                }
            }
        }
        return upper - lower > .01f;
    }

    private static int Clip(Vector3[] input, Vector3[] output, int count, int axis, float edge, int direction)
    {
        if (count == 0)
            return 0;
        int written = 0;
        Vector3 previous = input[count - 1];
        float previousDistance = (previous[axis] - edge) * direction;
        for (int i = 0; i < count; i++)
        {
            Vector3 current = input[i];
            float distance = (current[axis] - edge) * direction;
            if ((previousDistance >= 0f) != (distance >= 0f))
                output[written++] = Vector3.LerpUnclamped(previous, current, previousDistance / (previousDistance - distance));
            if (distance >= 0f)
                output[written++] = current;
            previous = current;
            previousDistance = distance;
        }
        return written;
    }

    private static bool TryFrontWheel(Transform car, MeshRenderer[] renderers, int side, out Bounds wheel)
    {
        foreach (var renderer in renderers)
        {
            if (!renderer.name.Contains(".Wheel.Ft.", StringComparison.Ordinal))
                continue;
            var bounds = renderer.localBounds;
            var toCar = car.worldToLocalMatrix * renderer.localToWorldMatrix;
            Vector3 center = toCar.MultiplyPoint3x4(bounds.center);
            if (center.x * side <= 0f)
                continue;
            wheel = new Bounds(center, Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                var vertex = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (corner & 2) == 0 ? bounds.min.y : bounds.max.y,
                    (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
                wheel.Encapsulate(toCar.MultiplyPoint3x4(vertex));
            }
            return wheel.size.y > .01f;
        }
        wheel = default;
        return false;
    }

    private static bool IsExteriorPanel(string name) =>
        name is "Body" or "BodyPaint" ||
        name.EndsWith(".Body", StringComparison.Ordinal) ||
        name.StartsWith("Fender", StringComparison.Ordinal);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        foreach (var pair in Meshes.Values)
            foreach (var mesh in pair)
                if (mesh != null)
                    Object.Destroy(mesh);
        Meshes.Clear();
        for (int i = 0; i < Materials.Length; i++)
        {
            if (Materials[i] != null)
                Object.Destroy(Materials[i]);
            Materials[i] = null;
        }
    }
}
