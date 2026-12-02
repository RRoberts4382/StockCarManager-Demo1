using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string TrackGrassMaskFolder = "Startup/TrackGrassMasks/";
    private readonly List<(Vector3[] Vertices, int[] Triangles, bool Racing)> trackGrassPaving = new();
    private readonly List<(Renderer Renderer, int Slot)> trackGrassSlots = new();
    private readonly List<(Vector3[] Vertices, int[] Triangles, bool Racing)> bakedTrackGrassPaving = new();
    private readonly List<(MeshRenderer Renderer, int Slot)> bakedTrackGrassSlots = new();
    private Texture2D generatedTrackGrassMask;
    private Texture2D bakedInfieldGrassMask;
    private bool collectTrackGrass;

    [Serializable]
    private sealed class TrackGrassLayouts
    {
        public TrackGrassLayout[] entries;
    }

    [Serializable]
    private sealed class TrackGrassLayout
    {
        public int id;
        public float minX, minZ, sizeX, sizeZ, signX, signZ;
    }

    private void RecordTrackGrassPavement(string surface, Vector3[] vertices, int[] triangles)
    {
        if (!collectTrackGrass)
            return;

        bool racing = surface == "Road surface";
        if (racing || surface is "Flat apron" or "Pit road" or "Pit entrance" or "Pit exit" or
            "Bristol Turn 4 entry" or "Bristol Turn 3 exit" or "Emergency vehicle paved bays" or
            DaytonaInfieldAsphalt or DaytonaInfieldAsphaltPads ||
            surface.StartsWith(TalladegaInfieldAsphalt, StringComparison.Ordinal) ||
            surface.EndsWith(" garage motor court", StringComparison.Ordinal) ||
            surface.EndsWith(" garage entry road", StringComparison.Ordinal) ||
            surface.EndsWith(" garage exit road", StringComparison.Ordinal) ||
            surface.EndsWith(" garage access road", StringComparison.Ordinal) ||
            surface.EndsWith(" concrete threshold", StringComparison.Ordinal) ||
            surface.Contains("pit work pad", StringComparison.OrdinalIgnoreCase) ||
            surface.Contains("pit walkway", StringComparison.OrdinalIgnoreCase))
            trackGrassPaving.Add((vertices, triangles, racing));
    }

    private void RecordTrackGrassScenery(Renderer renderer, int slot, Material source, bool includePavement)
    {
        if (!collectTrackGrass)
            return;

        if (source.name.EndsWith(" grass", StringComparison.OrdinalIgnoreCase))
            trackGrassSlots.Add((renderer, slot));

        if (!includePavement || (!source.name.EndsWith(" asphalt", StringComparison.OrdinalIgnoreCase) &&
            source.name is not ("Pit and service pavement" or "Racing concrete" or "Concrete pits" or "North Wilkesboro paved infield")))
            return;

        RecordTrackGrassMesh(renderer, slot, false, trackGrassPaving);
    }

    private void RecordBakedOvalGrass(MeshRenderer renderer, int slot, BakedOvalMesh entry, string finish)
    {
        if (definition.id == TalladegaPracticeTrackId)
        {
            if (finish == "Grass" && entry.category == "Terrain")
                bakedTrackGrassSlots.Add((renderer, slot));
            else if (IsTalladegaBakedAsphalt(entry.unitySourceName))
                RecordTrackGrassMesh(renderer, slot, entry.unitySourceName == "Road surface", bakedTrackGrassPaving);
            return;
        }
        if (definition.id == DaytonaTrackId)
        {
            if (finish == "Grass" && entry.category == "Terrain")
                bakedTrackGrassSlots.Add((renderer, slot));
            else if (IsDaytonaBakedAsphalt(entry.unitySourceName))
                RecordTrackGrassMesh(renderer, slot, entry.unitySourceName == "Road surface", bakedTrackGrassPaving);
            return;
        }
        if (entry.category == "Terrain" && finish == "Grass")
        {
            bakedTrackGrassSlots.Add((renderer, slot));
            return;
        }

        bool racing = entry.category == "Driving surface" && entry.unitySourceName == "Racing surface";
        if (racing || finish == "Racing surface" ||
            finish.EndsWith(" asphalt", StringComparison.OrdinalIgnoreCase) ||
            finish.EndsWith(" concrete", StringComparison.OrdinalIgnoreCase))
            RecordTrackGrassMesh(renderer, slot, racing, bakedTrackGrassPaving);
    }

    private void RecordTrackGrassMesh(Renderer renderer, int slot, bool racing,
        List<(Vector3[] Vertices, int[] Triangles, bool Racing)> paving)
    {
        var mesh = renderer is MeshRenderer && renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
        if (mesh == null || !mesh.isReadable || slot >= mesh.subMeshCount || mesh.GetTopology(slot) != MeshTopology.Triangles)
            return;

        Matrix4x4 sceneryToTrack = transform.worldToLocalMatrix * renderer.localToWorldMatrix;
        var points = mesh.vertices;
        for (int i = 0; i < points.Length; i++)
            points[i] = sceneryToTrack.MultiplyPoint3x4(points[i]);
        paving.Add((points, mesh.GetTriangles(slot), racing));
    }

    private void FinishTrackGrass(Material originalGrass)
    {
        if (!collectTrackGrass)
            return;

        collectTrackGrass = false;
        try
        {
            var shader = Resources.Load<Shader>("Startup/LasVegasGrass");
            if (shader == null || !shader.isSupported)
                return;

            var worldToTrack = transform.worldToLocalMatrix;
            var worldToSource = worldToTrack;
            var finish = TrackPoint(definition.StartFinishFraction * lapLength, 0f, out var forward, out _);
            var finishPosition = new Vector2(finish.x, finish.z);
            var finishForward = new Vector2(forward.x, forward.z);
            ApplyBakedInfieldGrass(shader, originalGrass, worldToTrack, finishPosition, finishForward);
            generatedTrackGrassMask = TrackGrassLayoutMask.Build(trackGrassPaving, definition.majorStyle == "Oval",
                finishPosition, finishForward, out Vector4 generatedBounds);

            Texture2D mask = generatedTrackGrassMask;
            Vector4 bounds = generatedBounds;
            var layout = importedTrackGeometry ? FindImportedGrassLayout() : null;
            if (layout != null)
            {
                var imported = Resources.Load<Texture2D>(TrackGrassMaskFolder + definition.id);
                if (imported != null)
                {
                    Vector3 origin = customLayout.ToSourceSpace(Vector3.zero);
                    float scale = (customLayout.ToSourceSpace(Vector3.right) - origin).x;
                    var mirror = new Vector3(layout.signX, 1f, layout.signZ);
                    worldToSource = Matrix4x4.TRS(Vector3.Scale(origin, mirror), Quaternion.identity,
                        new Vector3(scale * mirror.x, 1f, scale * mirror.z)) * worldToTrack;
                    bounds = new Vector4(layout.minX, layout.minZ, 1f / layout.sizeX, 1f / layout.sizeZ);
                    mask = imported;
                }
            }

            if (mask == null)
                return;

            var material = new Material(shader) { name = definition.name + " turf" };
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetFloat("_UseLayoutMask", 1f);
            if (UsesWatkinsGlenGeometry)
                material.SetVector("_TurfTint", new Vector4(.61f, .80f, .65f, 1f));
            material.SetMatrix("_WorldToTrackSource", worldToSource);
            material.SetTexture("_GroundMask", mask);
            material.SetVector("_GroundMaskBounds", bounds);
            if (mask != generatedTrackGrassMask && generatedTrackGrassMask != null)
            {
                material.SetFloat("_UseExtraWear", 1f);
                material.SetMatrix("_WorldToTrackGrass", worldToTrack);
                material.SetTexture("_ExtraWearMask", generatedTrackGrassMask);
                material.SetVector("_ExtraWearBounds", generatedBounds);
            }
            materials.Add(material);

            foreach (Transform child in transform)
            {
                if (child.TryGetComponent<MeshRenderer>(out var renderer) && renderer.sharedMaterial == originalGrass)
                    renderer.sharedMaterial = material;
            }
            foreach (var (renderer, slot) in trackGrassSlots)
            {
                var slots = renderer.sharedMaterials;
                slots[slot] = material;
                renderer.sharedMaterials = slots;
            }
        }
        finally
        {
            trackGrassPaving.Clear();
            trackGrassSlots.Clear();
            bakedTrackGrassPaving.Clear();
            bakedTrackGrassSlots.Clear();
        }
    }

    private void ApplyBakedInfieldGrass(Shader shader, Material originalGrass, Matrix4x4 worldToTrack,
        Vector2 finishPosition, Vector2 finishForward)
    {
        if (bakedTrackGrassSlots.Count == 0)
            return;
        bakedInfieldGrassMask = TrackGrassLayoutMask.Build(bakedTrackGrassPaving, true, finishPosition,
            finishForward, out Vector4 bounds, infieldOnly: true,
            specialMowing: definition.id == DaytonaTrackId ? DaytonaTriOvalMowing(finishPosition) : null);
        if (bakedInfieldGrassMask == null)
        {
            Debug.LogWarning($"{definition.name}: the baked racing surface did not enclose an infield for the grass detail.", this);
            return;
        }

        var material = new Material(shader) { name = definition.name + " infield turf" };
        material.SetFloat("_UseLayoutMask", 1f);
        material.SetFloat("_InfieldOnly", 1f);
        material.SetColor("_BaseColor", originalGrass.color);
        material.SetFloat("_Smoothness", originalGrass.GetFloat("_Smoothness"));
        material.SetMatrix("_WorldToTrackSource", worldToTrack);
        material.SetTexture("_GroundMask", bakedInfieldGrassMask);
        material.SetVector("_GroundMaskBounds", bounds);
        materials.Add(material);

        // The graded strips sit on the procedural base plane, which also covers
        // exposed infield interior. Use one infield-only mask on both surfaces.
        if (UsesTalladegaBakedVenue && grassGround.TryGetComponent<MeshRenderer>(out var baseRenderer))
            baseRenderer.sharedMaterial = material;

        foreach (var (renderer, slot) in bakedTrackGrassSlots)
        {
            var slots = renderer.sharedMaterials;
            slots[slot] = material;
            renderer.sharedMaterials = slots;
        }
    }

    [Serializable]
    private sealed class DaytonaMowingLayout
    {
        public float widthMetres;
        public Vector3[] strips;
    }

    private Func<Vector2, float?> DaytonaTriOvalMowing(Vector2 finish)
    {
        var asset = Resources.Load<TextAsset>("Startup/DaytonaTriOvalMowing");
        var layout = asset == null ? null : JsonUtility.FromJson<DaytonaMowingLayout>(asset.text);
        if (layout?.strips is not { Length: >= 2 } strips || !(layout.widthMetres > 0f))
            return null;
        Vector3 sourceOrigin = customLayout.ToSourceSpace(Vector3.zero);
        float sourceScale = customLayout.ToSourceSpace(Vector3.right).x - sourceOrigin.x;
        float frequency = Mathf.PI * .70710678f / layout.widthMetres;

        return trackPoint =>
        {
            float x = sourceOrigin.x + trackPoint.x * sourceScale;
            if (x < strips[0].x || x > strips[^1].x)
                return null;
            float z = sourceOrigin.z + trackPoint.y * sourceScale;
            int index = Mathf.Clamp(Mathf.FloorToInt(x - strips[0].x), 0, strips.Length - 2);
            float t = Mathf.InverseLerp(strips[index].x, strips[index + 1].x, x);
            float lower = Mathf.Lerp(strips[index].y, strips[index + 1].y, t);
            float upper = Mathf.Lerp(strips[index].z, strips[index + 1].z, t);
            if (z < lower || z > upper)
                return null;

            Vector2 delta = trackPoint - finish;
            float rising = MowerPass((delta.x + delta.y) * frequency);
            float falling = MowerPass((delta.x - delta.y) * frequency);
            return .5f + .43f * rising * falling + .024f * (rising + falling);
        };

        static float MowerPass(float phase) =>
            Mathf.SmoothStep(-1f, 1f, Mathf.InverseLerp(-.36f, .36f, Mathf.Cos(phase)));
    }

    private TrackGrassLayout FindImportedGrassLayout()
    {
        var data = Resources.Load<TextAsset>(TrackGrassMaskFolder + "Layouts");
        var layouts = data == null ? null : JsonUtility.FromJson<TrackGrassLayouts>(data.text)?.entries;
        if (layouts != null)
        {
            foreach (var entry in layouts)
            {
                if (entry.id == definition.id && entry.sizeX > 0f && entry.sizeZ > 0f)
                    return entry;
            }
        }
        return null;
    }
}
