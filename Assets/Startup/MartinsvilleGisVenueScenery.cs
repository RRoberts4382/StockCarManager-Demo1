using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string MartinsvilleGisVenueResource = "Startup/MartinsvilleGisGrandstandsAndLighting";
    private const string MartinsvilleGisSpectatorResource = "Startup/MartinsvilleGisSpectators";
    private const string MartinsvilleGisFanFixturesResource = "Startup/MartinsvilleGisFanFixturesRenderData";
    private Transform martinsvilleFanFixtures;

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

    [Serializable]
    private sealed class MartinsvilleGisFanFixtureData
    {
        public int trackId;
        public BakedDetailResources detailProps;
        public BakedOvalFinish[] finishes;
        public MartinsvilleGisPortableToilet portableToilet;
    }

    [Serializable]
    private sealed class MartinsvilleGisPortableToilet
    {
        public Vector3 sourcePosition, forward, size;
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
            palette.Add(finish.name, MakeMartinsvilleGisVenueFinish(finish));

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

        grandstandScenery = CreateObject("Martinsville GIS grandstands", transform);
        var grandstandGeometry = CreateObject("Martinsville GIS grandstand geometry", venue.transform);
        var lightGeometry = CreateObject("Martinsville GIS P6 geometry", venue.transform);
        foreach (var renderer in venue.GetComponentsInChildren<MeshRenderer>(true))
        {
            var entry = entries[renderer.name];
            BindAuthoredBakedMaterials("Martinsville GIS venue scenery", renderer, entry, palette);
            var group = entry.category == "Grandstands" ? grandstandGeometry : lightGeometry;
            renderer.transform.SetParent(group.transform, true);
        }

        // Crowd placements use track space. Preserve the original import transform on the geometry alone.
        grandstandGeometry.transform.SetParent(grandstandScenery.transform, true);
        AddMartinsvilleGisVenueLights(lightGeometry.transform);
        ReadBakedTrackSpectators(MartinsvilleGisSpectatorResource);
        AddMartinsvilleGisFanFixtures(origin, xScale);
        return true;
    }

    private void AddMartinsvilleGisFanFixtures(Vector3 origin, float planScale)
    {
        var manifest = Resources.Load<TextAsset>(MartinsvilleGisFanFixturesResource);
        try
        {
            var layout = manifest != null ? JsonUtility.FromJson<MartinsvilleGisFanFixtureData>(manifest.text) : null;
            if (layout?.trackId != MartinsvilleGisPrototypeTrackId ||
                string.IsNullOrWhiteSpace(layout.detailProps?.models) || string.IsNullOrWhiteSpace(layout.detailProps.placements) ||
                layout.finishes is not { Length: > 0 })
                throw new InvalidDataException("The model, placement, or finish data is missing.");

            var palette = new Dictionary<string, Material>(StringComparer.Ordinal);
            foreach (var finish in layout.finishes)
            {
                if (string.IsNullOrWhiteSpace(finish?.name) || palette.ContainsKey(finish.name) ||
                    finish.color is not { Length: 4 } || !Array.TrueForAll(finish.color, float.IsFinite) ||
                    !float.IsFinite(finish.roughness) || !float.IsFinite(finish.metallic))
                    throw new InvalidDataException("A fan fixture has an invalid finish.");
                palette.Add(finish.name, MakeMartinsvilleGisFanFixtureFinish(finish));
            }

            var detail = BakedTrackDetailPlacement.Read(Resources.Load<TextAsset>(layout.detailProps.models),
                Resources.Load<TextAsset>(layout.detailProps.placements), palette, new HashSet<string>(StringComparer.Ordinal));
            var fixtures = CreateObject("Martinsville Turn 4 fan area", transform).transform;
            detail.Place(fixtures, origin, planScale, PreviewLayer, roadMeshes);
            martinsvilleFanFixtures = fixtures;

            var toilet = layout.portableToilet;
            if (toilet == null || !float.IsFinite(toilet.forward.sqrMagnitude) || toilet.forward.sqrMagnitude < .5f ||
                !float.IsFinite(toilet.sourcePosition.sqrMagnitude) || !float.IsFinite(toilet.size.sqrMagnitude) ||
                toilet.size.x <= 0f || toilet.size.y <= 0f || toilet.size.z <= 0f ||
                !TrackPortableToilet.TryPlace(martinsvilleFanFixtures, "Martinsville Turn 4 portable restroom",
                    customLayout.ToTrackSpace(toilet.sourcePosition), Quaternion.LookRotation(toilet.forward, Vector3.up),
                    toilet.size, PreviewLayer))
                Debug.LogError("Martinsville could not place the Turn 4 portable restroom.", this);
        }
        catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ArgumentException)
        {
            Debug.LogError($"Martinsville could not load the Turn 4 fan fixtures. {ex.Message}", this);
        }
    }

    private Material MakeMartinsvilleGisFanFixtureFinish(BakedOvalFinish finish)
    {
        if (!string.IsNullOrEmpty(finish.artworkResource))
        {
            var texture = Resources.Load<Texture2D>(finish.artworkResource);
            sponsorBillboardShader ??= Resources.Load<Shader>("Startup/ContingencyDecal");
            if (texture == null || sponsorBillboardShader == null)
                throw new InvalidDataException($"The fan fixture artwork could not load at {finish.artworkResource}.");
            if (!sponsorBillboardArtMaterials.TryGetValue(texture, out var artwork) || artwork == null)
            {
                artwork = new Material(sponsorBillboardShader) { name = finish.name, mainTexture = texture };
                materials.Add(artwork);
                sponsorBillboardArtMaterials[texture] = artwork;
            }
            return artwork;
        }

        return MakeMartinsvilleGisVenueFinish(finish);
    }

    private Material MakeMartinsvilleGisVenueFinish(BakedOvalFinish finish)
    {
        var color = finish.color;
        var material = MakeMaterial(new Color(color[0], color[1], color[2], color[3]).gamma);
        material.name = finish.name;
        material.SetFloat("_Smoothness", 1f - finish.roughness);
        if (material.HasProperty("_Metallic"))
            material.SetFloat("_Metallic", finish.metallic);
        return material;
    }

    private void AddMartinsvilleGisVenueStaff(BakedSpectators layout)
    {
        AddStaff("usher", grandstandScenery.transform, "Martinsville grandstand ushers",
            new Color32(220, 208, 83, 255), new Color32(216, 223, 201, 255), 1.76f);
        if (martinsvilleFanFixtures == null)
            return;

        AddStaff("concession", martinsvilleFanFixtures, "Martinsville Turn 4 concession attendant",
            new Color32(45, 68, 98, 255), new Color32(55, 79, 111, 255), 1.56f);
        QueueBakedFans(layout.martinsvilleFanAreaStanding, null);
        BuildIowaFans(martinsvilleFanFixtures, "Martinsville Turn 4 patrons");

        void AddStaff(string role, Transform parent, string name, Color32 shirt, Color32 trim, float height)
        {
            if (layout.martinsvilleStaff == null)
                return;
            foreach (var staff in layout.martinsvilleStaff)
            {
                if (staff?.role != role)
                    continue;
                Vector3 position = customLayout.ToTrackSpace(staff.position);
                Vector3 facing = staff.facing;
                facing.y = 0f;
                if (!float.IsFinite(position.sqrMagnitude) || !float.IsFinite(facing.sqrMagnitude) ||
                    facing.sqrMagnitude < .5f)
                    continue;

                // Ushers and the concession attendant are working in Test Practice as well.
                iowaFanRequests ??= new List<IowaFanRequest>();
                iowaFanRequests.Add(new IowaFanRequest(position, position, facing, staff.seed, -1, false));
            }
            BuildIowaFans(parent, name, compactStanding: true, uniform: (shirt, trim, height));
        }
    }

    private static bool MartinsvilleGisStandingModelFits(GameObject model)
    {
        if (!model.TryGetComponent<LODGroup>(out var group) || group.lodCount == 0)
            return false;

        // Every standing site has this much room in any direction. Match the foot pivot used by the batch.
        const float radius = .46f;
        const float groundTolerance = .025f;
        float ground = float.PositiveInfinity;
        foreach (var renderer in group.GetLODs()[0].renderers)
        {
            if (renderer == null)
                return false;
            Matrix4x4 intoRoot = Matrix4x4.Scale(model.transform.localScale) *
                (model.transform.worldToLocalMatrix * renderer.localToWorldMatrix);
            Bounds bounds = renderer.localBounds;
            Vector3 center = intoRoot.MultiplyPoint3x4(bounds.center);
            Vector3 extent = bounds.extents;
            float x = Mathf.Abs(center.x) + Mathf.Abs(intoRoot.m00) * extent.x +
                Mathf.Abs(intoRoot.m01) * extent.y + Mathf.Abs(intoRoot.m02) * extent.z;
            float z = Mathf.Abs(center.z) + Mathf.Abs(intoRoot.m20) * extent.x +
                Mathf.Abs(intoRoot.m21) * extent.y + Mathf.Abs(intoRoot.m22) * extent.z;
            if (x * x + z * z > radius * radius)
                return false;
            ground = Mathf.Min(ground, center.y - Mathf.Abs(intoRoot.m10) * extent.x -
                Mathf.Abs(intoRoot.m11) * extent.y - Mathf.Abs(intoRoot.m12) * extent.z);
        }
        return Mathf.Abs(ground) <= groundTolerance;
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
