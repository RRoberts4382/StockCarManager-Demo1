using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

// The asset coordinates are already converted from the authoring axes to
// Unity's right/up/forward convention. Transforms are in metre-scale venue space.
internal sealed class BakedTrackDetailPlacement
{
    private const int ModelHeader = 0x314d4353;
    private const int PlacementHeader = 0x31504353;
    private const float QuantizationStep = .0001f;

    private sealed class Model
    {
        internal Vector3[] vertices, normals;
        internal Vector2[] uv;
        internal int[][] subMeshes;

        internal Bounds LocalBounds(Adjustment[] adjustments)
        {
            var positions = vertices;
            if (adjustments.Length != 0)
            {
                positions = (Vector3[])vertices.Clone();
                foreach (var adjust in adjustments)
                    positions[adjust.vertex] += adjust.position;
            }
            var bounds = new Bounds(positions[0], Vector3.zero);
            foreach (var vertex in positions)
                bounds.Encapsulate(vertex);
            return bounds;
        }

        internal Mesh CreateMesh(string name, Adjustment[] adjustments)
        {
            var positions = vertices;
            var shading = normals;
            if (adjustments.Length != 0)
            {
                positions = (Vector3[])vertices.Clone();
                shading = (Vector3[])normals.Clone();
                foreach (var edit in adjustments)
                {
                    positions[edit.vertex] += edit.position;
                    shading[edit.vertex] = (shading[edit.vertex] + edit.normal).normalized;
                }
            }

            // The packaged corners retain exact painted seams and shading.
            // Weld equal corners when building the Unity mesh for this pose.
            var lookup = new Dictionary<(Vector3, Vector3, Vector2), int>();
            var uniquePositions = new List<Vector3>();
            var uniqueNormals = new List<Vector3>();
            var uniqueUv = uv != null ? new List<Vector2>() : null;
            var remap = new int[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                var key = (positions[i], shading[i], uv != null ? uv[i] : Vector2.zero);
                if (!lookup.TryGetValue(key, out int index))
                {
                    index = uniquePositions.Count;
                    lookup.Add(key, index);
                    uniquePositions.Add(key.Item1);
                    uniqueNormals.Add(key.Item2);
                    uniqueUv?.Add(key.Item3);
                }
                remap[i] = index;
            }

            var mesh = new Mesh
            {
                name = name,
                indexFormat = uniquePositions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(uniquePositions);
            mesh.SetNormals(uniqueNormals);
            if (uniqueUv != null)
                mesh.SetUVs(0, uniqueUv);
            mesh.subMeshCount = subMeshes.Length;
            for (int i = 0; i < subMeshes.Length; i++)
            {
                var indices = subMeshes[i];
                var triangles = new int[indices.Length];
                for (int j = 0; j < indices.Length; j++)
                    triangles[j] = remap[indices[j]];
                mesh.SetTriangles(triangles, i, false);
            }
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }

    private struct Adjustment
    {
        internal int vertex;
        internal Vector3 position, normal;
    }

    private sealed class Instance
    {
        internal string name, group;
        internal int model;
        internal Vector3 position, forward;
        internal bool castsShadow;
        internal Material[] materials;
        internal Adjustment[] adjustments;
    }

    private readonly Model[] models;
    private readonly Instance[] instances;

    private BakedTrackDetailPlacement(Model[] models, Instance[] instances)
    {
        this.models = models;
        this.instances = instances;
    }

    internal static BakedTrackDetailPlacement Read(TextAsset modelAsset, TextAsset placementAsset,
        Dictionary<string, Material> palette, HashSet<string> bakedObjects)
    {
        if (modelAsset == null || placementAsset == null)
            throw new InvalidDataException("A shared model library or placement asset is missing.");

        Model[] models;
        using (var reader = Open(modelAsset, ModelHeader))
        {
            models = new Model[ReadCount(reader, 16384)];
            for (int i = 0; i < models.Length; i++)
            {
                int size = ReadCount(reader, 1000000);
                if (size == 0)
                    throw new InvalidDataException("A detail model has no vertices.");
                bool hasUv = reader.ReadBoolean();
                int slotCount = reader.ReadUInt16();
                if (slotCount == 0)
                    throw new InvalidDataException("A detail model has no material slots.");

                var model = new Model
                {
                    vertices = new Vector3[size],
                    normals = new Vector3[size],
                    uv = hasUv ? new Vector2[size] : null,
                    subMeshes = new int[slotCount][]
                };
                for (int v = 0; v < size; v++)
                {
                    model.vertices[v] = ReadVector(reader);
                    model.normals[v] = ReadVector(reader);
                }
                if (hasUv)
                {
                    for (int v = 0; v < size; v++)
                        model.uv[v] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                }
                for (int slot = 0; slot < slotCount; slot++)
                {
                    var faces = new int[ReadCount(reader, 3000000)];
                    if (faces.Length % 3 != 0)
                        throw new InvalidDataException("A detail model has non-triangular faces.");
                    for (int j = 0; j < faces.Length; j++)
                        faces[j] = ReadIndex(reader, size);
                    model.subMeshes[slot] = faces;
                }
                models[i] = model;
            }
            RequireEnd(reader);
        }

        using (var reader = Open(placementAsset, PlacementHeader))
        {
            var finishes = new Material[ReadCount(reader, 65536)];
            for (int i = 0; i < finishes.Length; i++)
            {
                string name = ReadName(reader);
                if (!palette.TryGetValue(name, out finishes[i]))
                    throw new InvalidDataException($"Detail finish {name} is missing from the venue palette.");
            }
            var instances = new Instance[ReadCount(reader, 100000)];
            var names = new HashSet<string>(bakedObjects, StringComparer.Ordinal);
            for (int i = 0; i < instances.Length; i++)
            {
                var item = new Instance
                {
                    name = ReadName(reader),
                    group = ReadName(reader),
                    model = ReadIndex(reader, models.Length),
                    position = ReadVector(reader),
                    forward = new Vector3(reader.ReadSingle(), 0f, reader.ReadSingle()),
                    castsShadow = reader.ReadBoolean()
                };
                if (!names.Add(item.name))
                    throw new InvalidDataException($"Detail {item.name} is placed more than once.");
                if (!float.IsFinite(item.forward.sqrMagnitude) || item.forward.sqrMagnitude < .5f)
                    throw new InvalidDataException($"Detail {item.name} has an invalid heading.");

                var model = models[item.model];
                item.materials = new Material[model.subMeshes.Length];
                for (int slot = 0; slot < item.materials.Length; slot++)
                {
                    int finish = reader.ReadUInt16();
                    if (finish >= finishes.Length)
                        throw new InvalidDataException($"Detail {item.name} has an invalid finish index.");
                    item.materials[slot] = finishes[finish];
                }
                int count = ReadCount(reader, model.vertices.Length);
                item.adjustments = count == 0 ? Array.Empty<Adjustment>() : new Adjustment[count];
                for (int j = 0; j < count; j++)
                {
                    item.adjustments[j] = new Adjustment
                    {
                        vertex = ReadIndex(reader, model.vertices.Length),
                        position = ReadAdjustment(reader),
                        normal = ReadAdjustment(reader)
                    };
                }
                instances[i] = item;
            }
            RequireEnd(reader);
            return new BakedTrackDetailPlacement(models, instances);
        }
    }

    internal void Place(Transform parent, Vector3 origin, float planScale, int layer, List<Mesh> ownedMeshes)
    {
        var details = new GameObject("Placed track details") { layer = layer };
        details.transform.SetParent(parent, false);
        details.transform.localPosition = origin;
        details.transform.localScale = new Vector3(planScale, 1f, planScale);
        var groups = new Dictionary<string, Transform>(StringComparer.Ordinal);
        var shared = new Mesh[models.Length];
        foreach (var item in instances)
        {
            if (!groups.TryGetValue(item.group, out var group))
            {
                group = new GameObject(item.group) { layer = layer }.transform;
                group.SetParent(details.transform, false);
                groups.Add(item.group, group);
            }
            Quaternion facing = Quaternion.LookRotation(item.forward, Vector3.up);
            if (TryPlacePortableToilet(item, group, facing, layer))
                continue;

            var prop = new GameObject(item.name) { layer = layer };
            prop.transform.SetParent(group, false);
            prop.transform.SetLocalPositionAndRotation(item.position, facing);
            bool reusable = item.adjustments.Length == 0;
            var mesh = reusable ? shared[item.model] : null;
            if (mesh == null)
            {
                mesh = models[item.model].CreateMesh(item.name, item.adjustments);
                ownedMeshes.Add(mesh);
                if (reusable)
                    shared[item.model] = mesh;
            }
            prop.AddComponent<MeshFilter>().sharedMesh = mesh;
            var render = prop.AddComponent<MeshRenderer>();
            render.sharedMaterials = item.materials;
            if (!item.castsShadow)
                render.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private bool TryPlacePortableToilet(Instance item, Transform group, Quaternion facing, int layer)
    {
        bool portableToilet = item.name.StartsWith("IRP pit toilet ", StringComparison.Ordinal)
            || item.name.StartsWith("Ace pit-area portable restroom ", StringComparison.Ordinal)
            || item.name.StartsWith("Ace exterior portable restroom ", StringComparison.Ordinal)
            || item.group == "Charlotte fan fixtures" && item.name.Contains(" toilet ", StringComparison.Ordinal);
        if (!portableToilet)
            return false;

        // The baked props are roof-anchored. The separate foundation meshes stay in the venue.
        var bounds = models[item.model].LocalBounds(item.adjustments);
        var floor = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        return TrackPortableToilet.TryPlace(group, item.name, item.position + facing * floor, facing,
            bounds.size, layer, item.castsShadow);
    }

    private static BinaryReader Open(TextAsset asset, int header)
    {
        using var compressed = new MemoryStream(asset.bytes, false);
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        var data = new MemoryStream();
        try
        {
            gzip.CopyTo(data);
            data.Position = 0;
            var reader = new BinaryReader(data, Encoding.UTF8);
            if (reader.ReadInt32() != header)
                throw new InvalidDataException($"Unsupported track detail format in {asset.name}.");
            return reader;
        }
        catch
        {
            data.Dispose();
            throw;
        }
    }

    private static void RequireEnd(BinaryReader reader)
    {
        if (reader.BaseStream.Position != reader.BaseStream.Length)
            throw new InvalidDataException("The track detail asset has unexpected trailing data.");
    }

    private static int ReadCount(BinaryReader reader, int maximum)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > maximum)
            throw new InvalidDataException("Invalid track detail data count.");
        return count;
    }

    private static int ReadIndex(BinaryReader reader, int count)
    {
        int index = reader.ReadInt32();
        if ((uint)index >= (uint)count)
            throw new InvalidDataException("Invalid track detail model or vertex index.");
        return index;
    }

    private static string ReadName(BinaryReader reader)
    {
        int length = reader.ReadUInt16();
        byte[] bytes = reader.ReadBytes(length);
        if (length == 0 || bytes.Length != length)
            throw new InvalidDataException("Invalid track detail name.");
        return Encoding.UTF8.GetString(bytes);
    }

    private static Vector3 ReadVector(BinaryReader reader) =>
        new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    private static Vector3 ReadAdjustment(BinaryReader reader) =>
        new Vector3(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()) * QuantizationStep;
}
