using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string MartinsvilleGisVenueResource = "Startup/MartinsvilleGisGrandstandsAndLighting";

    [Serializable]
    private sealed class MartinsvilleGisVenueData
    {
        public int trackId;
        public MartinsvilleGisVenueLandmark[] landmarks;
        public BakedOvalMesh[] renderers;
        public BakedOvalFinish[] finishes;
    }

    [Serializable]
    private sealed class MartinsvilleGisVenueLandmark
    {
        public string name;
        public Vector3 source;
    }

    private bool AddMartinsvilleGisVenueScenery()
    {
        if (!UsesMartinsvilleGisPrototype || customLayout == null)
            return false;

        var model = Resources.Load<GameObject>(MartinsvilleGisVenueResource);
        var manifest = Resources.Load<TextAsset>(MartinsvilleGisVenueResource + "RenderData");
        if (model == null && manifest == null)
            return false;
        var layout = manifest == null ? null : JsonUtility.FromJson<MartinsvilleGisVenueData>(manifest.text);
        if (model == null || layout?.trackId != MartinsvilleGisPrototypeTrackId ||
            layout.landmarks is not { Length: >= 4 } ||
            layout.renderers is not { Length: > 0 } ||
            layout.finishes is not { Length: > 0 })
            throw new InvalidDataException("Martinsville GIS venue scenery is missing its approved FBX or render data.");

        Vector3 axisSigns = MartinsvilleGisVenueAxisSigns(model, layout.landmarks);
        var entries = new Dictionary<string, BakedOvalMesh>(StringComparer.Ordinal);
        foreach (var entry in layout.renderers)
            if (string.IsNullOrEmpty(entry?.name) || !entries.TryAdd(entry.name, entry) ||
                entry.category is not ("Grandstands" or "P6 fixtures"))
                throw new InvalidDataException("Martinsville GIS venue scenery has invalid renderer data.");

        var finishes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var finish in layout.finishes)
            if (string.IsNullOrEmpty(finish?.name) || !finishes.Add(finish.name) ||
                finish.color is not { Length: 4 } || !Array.TrueForAll(finish.color, float.IsFinite) ||
                !float.IsFinite(finish.roughness) || !float.IsFinite(finish.metallic))
                throw new InvalidDataException("Martinsville GIS venue scenery has invalid material data.");

        var importedNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (!entries.TryGetValue(renderer.name, out var entry) || !importedNames.Add(renderer.name) ||
                mesh == null || entry.materials == null || mesh.subMeshCount != entry.materials.Length ||
                !Array.TrueForAll(entry.materials, finishes.Contains))
                throw new InvalidDataException($"Martinsville GIS venue scenery has an unmapped mesh or finish at {renderer.name}.");
        }
        if (importedNames.Count != entries.Count)
            throw new InvalidDataException("Martinsville GIS venue scenery is missing approved renderer objects.");

        var palette = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var finish in layout.finishes)
        {
            var color = finish.color;
            var material = MakeMaterial(new Color(color[0], color[1], color[2], color[3]).gamma);
            material.name = finish.name;
            material.SetFloat("_Smoothness", 1f - finish.roughness);
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", finish.metallic);
            palette.Add(finish.name, material);
        }

        var root = CreateObject("Martinsville GIS venue scenery", transform).transform;
        Vector3 origin = customLayout.ToTrackSpace(Vector3.zero);
        float xScale = customLayout.ToTrackSpace(Vector3.right).x - origin.x;
        float zScale = customLayout.ToTrackSpace(Vector3.forward).z - origin.z;
        root.localPosition = origin;
        root.localScale = new Vector3(axisSigns.x * xScale, 1f, axisSigns.z * zScale);

        var venue = Instantiate(model, root, false);
        venue.name = "Martinsville GIS venue model";
        venue.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        venue.transform.localScale = Vector3.one;
        foreach (var child in venue.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = PreviewLayer;

        grandstandScenery = CreateObject("Martinsville GIS grandstands", venue.transform);
        var lightGeometry = CreateObject("Martinsville GIS P6 geometry", venue.transform);
        foreach (var renderer in venue.GetComponentsInChildren<MeshRenderer>(true))
        {
            var entry = entries[renderer.name];
            BindAuthoredBakedMaterials("Martinsville GIS venue scenery", renderer, entry, palette);
            var group = entry.category == "Grandstands" ? grandstandScenery : lightGeometry;
            renderer.transform.SetParent(group.transform, true);
        }

        AddMartinsvilleGisVenueLights(lightGeometry.transform);
        return true;
    }

    private static Vector3 MartinsvilleGisVenueAxisSigns(GameObject model, MartinsvilleGisVenueLandmark[] landmarks)
    {
        var nodes = new Dictionary<string, Transform>(StringComparer.Ordinal);
        foreach (var child in model.GetComponentsInChildren<Transform>(true))
            nodes.TryAdd(child.name, child);

        var first = landmarks[0];
        if (first == null || string.IsNullOrEmpty(first.name) || !nodes.TryGetValue(first.name, out var node))
            throw new InvalidDataException("Martinsville GIS venue FBX lacks its first surveyed pole landmark.");
        Vector3 reference = model.transform.InverseTransformPoint(node.position);
        Vector3 signs = new Vector3(Mathf.Sign(reference.x * first.source.x), 1f,
            Mathf.Sign(reference.z * first.source.z));
        foreach (var landmark in landmarks)
        {
            if (landmark == null || string.IsNullOrEmpty(landmark.name) || !nodes.TryGetValue(landmark.name, out node))
                throw new InvalidDataException("Martinsville GIS venue FBX lacks a surveyed pole or projector landmark.");
            Vector3 measured = model.transform.InverseTransformPoint(node.position);
            if (Vector3.Distance(Vector3.Scale(landmark.source, signs), measured) > .015f)
                throw new InvalidDataException($"Martinsville GIS venue FBX has invalid axes or scale at {landmark.name}.");
        }
        return signs;
    }
}
