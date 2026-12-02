using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string CharlottePrototypeBakedResource = "Startup/CharlottePrototypeBaked";
    private const string CharlottePrototypeBakedName = "Charlotte GIS prototype baked venue";

    [Serializable]
    private sealed class CharlotteBakedPitRibbons
    {
        public Vector3[] entry, road, exit;
        public CharlotteBakedPitWallRange[] wallRanges;
    }

    [Serializable]
    private sealed class CharlotteBakedPitWallRange
    {
        public float start, end;
    }

    [Serializable]
    private sealed class CharlotteBakedAttendance
    {
        public CharlotteBakedSeatingSection[] sections;
    }

    [Serializable]
    private sealed class CharlotteBakedSeatingSection
    {
        public string name;
        public CharlotteBakedSeatStrip[] strips;
    }

    [Serializable]
    private sealed class CharlotteBakedSeatStrip
    {
        public Vector3 start, end, outwardStart, outwardEnd, first;
        public int count;
        public float spacing, frontage;
    }

    private CharlotteBakedPitRibbons charlotteBakedPitRibbons;

    private bool AddCharlottePrototypeBakedVenue(Material grass)
    {
        var model = Resources.Load<GameObject>(CharlottePrototypeBakedResource);
        var manifest = Resources.Load<TextAsset>(CharlottePrototypeBakedResource + "RenderData");
        var pitRibbons = Resources.Load<TextAsset>(CharlottePrototypeBakedResource + "PitRibbons");
        var attendance = Resources.Load<TextAsset>(CharlottePrototypeBakedResource + "Attendance");
        if (model == null && manifest == null && pitRibbons == null && attendance == null)
            return false;
        if (model == null || manifest == null || pitRibbons == null || attendance == null)
            throw new InvalidOperationException($"{CharlottePrototypeBakedName} is missing a baked resource.");

        var layout = JsonUtility.FromJson<BakedOvalLayout>(manifest.text);
        ValidateCharlotteBakedManifest(model, layout);
        var ribbons = JsonUtility.FromJson<CharlotteBakedPitRibbons>(pitRibbons.text);
        const int ribbonSamples = (PitRibbonSegments + 1) * (PitConnectorStrips + 1);
        if (ribbons == null || !ValidRibbon(ribbons.entry) || !ValidRibbon(ribbons.road) || !ValidRibbon(ribbons.exit) ||
            ribbons.wallRanges is not { Length: > 0 } || !Array.TrueForAll(ribbons.wallRanges, range =>
                range != null && range.start >= 0f && range.end <= 1f && range.start < range.end))
            throw new InvalidOperationException($"{CharlottePrototypeBakedName} has invalid pit ribbon or wall data.");

        var seating = JsonUtility.FromJson<CharlotteBakedAttendance>(attendance.text);
        if (seating?.sections is not { Length: > 0 } || !Array.TrueForAll(seating.sections, section =>
            !string.IsNullOrEmpty(section?.name) && section.strips is { Length: > 0 } &&
            Array.TrueForAll(section.strips, ValidSeatStrip)))
            throw new InvalidOperationException($"{CharlottePrototypeBakedName} has invalid grandstand seat data.");

        Transform infieldBuildings = null;
        Transform spectatorBuildings = null;
        if (!AddBakedOvalVenue(CharlottePrototypeBakedResource, CharlottePrototypeBakedName,
                "Charlotte Prototype import orientation", grass, "Charlotte Frontstretch Grandstands",
                configureRenderer: BindRenderer, createFinish: CreateCharlotteBakedFinish))
            throw new InvalidOperationException($"{CharlottePrototypeBakedName} could not load its baked geometry.");

        charlotteBakedPitRibbons = ribbons;
        var grandstandAttendance = grandstandScenery.AddComponent<GrandstandAttendance>();
        foreach (var section in seating.sections)
        foreach (var strip in section.strips)
            grandstandAttendance.Register(section.name, new GrandstandMeshBuilder.SeatStrip(strip.first, strip.count, strip.spacing),
                strip.start, strip.end, strip.outwardStart, strip.outwardEnd, strip.frontage);
        return true;

        void BindRenderer(MeshRenderer renderer, BakedOvalMesh entry)
        {
            // Preserve the original scene names for pit, paint and scenery detail selectors.
            renderer.name = entry.unitySourceName;
            if (entry.unitySourceHierarchy != null)
            {
                if (Array.IndexOf(entry.unitySourceHierarchy, "Charlotte infield buildings") >= 0)
                {
                    infieldBuildings ??= CreateObject("Charlotte infield buildings", transform).transform;
                    renderer.transform.SetParent(infieldBuildings, true);
                }
                else if (Array.IndexOf(entry.unitySourceHierarchy, "Charlotte spectator buildings") >= 0)
                {
                    spectatorBuildings ??= CreateObject("Charlotte spectator buildings", transform).transform;
                    renderer.transform.SetParent(spectatorBuildings, true);
                }
            }

            // Use the same stock turf mask as the procedural venue, from the visible pit paving.
            var slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == grass)
                    trackGrassSlots.Add((renderer, i));
                if (entry.unitySourceName is "Pit road" or "Pit entrance" or "Pit exit")
                    RecordTrackGrassMesh(renderer, i, false, trackGrassPaving);
            }
        }

        static bool ValidRibbon(Vector3[] points) => points is { Length: ribbonSamples } &&
            Array.TrueForAll(points, point => float.IsFinite(point.sqrMagnitude));

        static bool ValidSeatStrip(CharlotteBakedSeatStrip strip) =>
            strip != null && strip.count > 0 && float.IsFinite(strip.frontage) && strip.frontage > 0f &&
            float.IsFinite(strip.spacing) && strip.spacing > 0f &&
            float.IsFinite(strip.start.sqrMagnitude) && float.IsFinite(strip.end.sqrMagnitude) &&
            float.IsFinite(strip.outwardStart.sqrMagnitude) && float.IsFinite(strip.outwardEnd.sqrMagnitude) &&
            float.IsFinite(strip.first.sqrMagnitude);
    }

    private static void ValidateCharlotteBakedManifest(GameObject model, BakedOvalLayout layout)
    {
        if (layout?.renderers is not { Length: > 0 } || layout.finishes is not { Length: > 0 })
            throw new InvalidOperationException($"{CharlottePrototypeBakedName} has an empty render manifest.");

        var finishes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var finish in layout.finishes)
            if (string.IsNullOrEmpty(finish?.name) || !finishes.Add(finish.name) ||
                finish.color is not { Length: 4 } || finish.emission is not { Length: 4 })
                throw new InvalidOperationException($"{CharlottePrototypeBakedName} has an invalid finish in its manifest.");

        var entries = new Dictionary<string, BakedOvalMesh>(StringComparer.Ordinal);
        foreach (var entry in layout.renderers)
            if (string.IsNullOrEmpty(entry?.name) || string.IsNullOrEmpty(entry.unitySourceName) ||
                !entries.TryAdd(entry.name, entry) || !entry.useAuthoredMaterialSlots ||
                entry.materials is not { Length: > 0 } || !Array.TrueForAll(entry.materials, finishes.Contains))
                throw new InvalidOperationException($"{CharlottePrototypeBakedName} has invalid renderer data.");

        var sourceNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (!entries.Remove(renderer.name, out var entry) || mesh == null || !mesh.isReadable ||
                mesh.subMeshCount != entry.materials.Length)
                throw new InvalidOperationException($"{CharlottePrototypeBakedName} has an unmapped mesh or incorrect finish slots at {renderer.name}.");
            sourceNames.Add(entry.unitySourceName);
        }
        if (entries.Count > 0 || !sourceNames.IsSupersetOf(new[] { "Racing surface", "Apron asphalt", "Pit road",
                "Pit entrance", "Pit exit", "Outside track wall", "Charlotte prototype terrain",
                "Charlotte infield asphalt", "Charlotte grandstand treads", "Charlotte continuous press box" }))
            throw new InvalidOperationException($"{CharlottePrototypeBakedName} is missing a captured surface.");
    }

    private Material CreateCharlotteBakedFinish(BakedOvalFinish finish)
    {
        var color = new Color(finish.color[0], finish.color[1], finish.color[2], finish.color[3]).gamma;
        if (finish.shader == "StockCarManager/Track Lane Paint")
        {
            var shader = Resources.Load<Shader>("Startup/TrackLanePaint");
            if (shader == null)
                throw new InvalidOperationException($"{CharlottePrototypeBakedName} is missing the lane paint shader.");
            var paint = new Material(shader) { color = color };
            paint.SetFloat("_MarkingAaSamples", markingAaSamples);
            if (finish.distanceFilterScale != Vector4.zero)
                paint.SetVector("_DistanceFilterScale", finish.distanceFilterScale);
            dashedLaneMarkingMaterial = paint;
            materials.Add(paint);
            return paint;
        }

        string sourceName = finish.capturedSourceName ?? finish.name;
        bool generatedConcrete = sourceName is "Charlotte paddock concrete" or "Charlotte walkway concrete"
            or "Charlotte original condo walkway concrete";
        if (!generatedConcrete && string.IsNullOrEmpty(finish.capturedAssetPath))
            return null;

        Texture2D texture;
        if (generatedConcrete)
        {
            texture = BristolPavementTexture(true);
        }
        else
        {
            const string resources = "/Resources/";
            int resource = finish.capturedAssetPath.IndexOf(resources, StringComparison.Ordinal);
            string texturePath = resource < 0 ? null :
                Path.ChangeExtension(finish.capturedAssetPath[(resource + resources.Length)..], null);
            texture = texturePath == null ? null : Resources.Load<Texture2D>(texturePath);
            if (texture == null)
                throw new InvalidOperationException($"{CharlottePrototypeBakedName} is missing a captured texture for {sourceName}.");
        }

        var material = MakeMaterial(color);
        material.SetTexture("_BaseMap", texture);
        material.SetTextureScale("_BaseMap", finish.capturedTextureScale == Vector2.zero ? Vector2.one : finish.capturedTextureScale);
        material.SetTextureOffset("_BaseMap", finish.capturedTextureOffset);
        return material;
    }
}
