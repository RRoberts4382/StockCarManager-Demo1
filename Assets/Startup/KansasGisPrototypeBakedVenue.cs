using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string KansasGisBakedResource = "Startup/KansasGisPrototypeBaked";
    private const string KansasGisBakedVenueName = "Kansas GIS v2 prototype baked venue";
    private KansasGisPitRibbons kansasGisBakedPitRibbons;

    [Serializable]
    private sealed class KansasGisPitRibbons
    {
        public int columns, rows;
        public Vector3[] entry, road, exit;
        public KansasGisPitWallRange[] wallRanges;

        public Vector3[] ForSurface(string name) => name switch
        {
            "Pit entrance" => entry,
            "Pit road" => road,
            "Pit exit" => exit,
            _ => null,
        };
    }

    [Serializable]
    private sealed class KansasGisPitWallRange
    {
        public float start, end;
    }

    private bool AddKansasGisBakedVenue(Material grass)
    {
        var model = Resources.Load<GameObject>(KansasGisBakedResource);
        var layoutAsset = Resources.Load<TextAsset>(KansasGisBakedResource + "RenderData");
        var ribbonsAsset = Resources.Load<TextAsset>(KansasGisBakedResource + "PitRibbons");
        if (model == null && layoutAsset == null && ribbonsAsset == null)
            return false;
        if (model == null || layoutAsset == null || ribbonsAsset == null)
            throw new InvalidOperationException($"{KansasGisBakedVenueName} is missing a baked resource.");

        ValidateKansasGisBake(model, JsonUtility.FromJson<BakedOvalLayout>(layoutAsset.text));
        var ribbons = JsonUtility.FromJson<KansasGisPitRibbons>(ribbonsAsset.text);
        if (ribbons == null || ribbons.columns != PitConnectorStrips + 1 || ribbons.rows != PitRibbonSegments + 1 ||
            !ValidRibbon(ribbons.entry) || !ValidRibbon(ribbons.road) || !ValidRibbon(ribbons.exit) ||
            ribbons.wallRanges is not { Length: 6 } || !Array.TrueForAll(ribbons.wallRanges, range =>
                range != null && range.start >= 0f && range.end <= 1f && range.end > range.start))
            throw new InvalidOperationException($"{KansasGisBakedVenueName} has invalid pit ribbon or wall data.");

        if (!AddBakedOvalVenue(KansasGisBakedResource, KansasGisBakedVenueName, "Kansas GIS import orientation",
                grass, "Kansas Frontstretch Grandstands", configureRenderer: BindRenderer, createFinish: CreateFinish))
            throw new InvalidOperationException($"{KansasGisBakedVenueName} could not load its baked geometry.");

        kansasGisBakedPitRibbons = ribbons;
        RegisterKansasGisBakedAttendance();
        return true;

        Material CreateFinish(BakedOvalFinish finish) => finish.capturedSourceName == "Catch fence mesh"
            ? MakeTrackFenceMaterial("Daytona catch fence chain-link opacity")
            : CreateCharlotteBakedFinish(finish);

        void BindRenderer(MeshRenderer renderer, BakedOvalMesh mesh)
        {
            string source = mesh.unitySourceName;
            renderer.name = source;
            var slots = renderer.sharedMaterials;
            for (int slot = 0; slot < slots.Length; slot++)
            {
                if (slots[slot] == grass)
                    trackGrassSlots.Add((renderer, slot));
                if (mesh.category is "Driving surface" or "Pit road" or "Access and infield pavement")
                    RecordTrackGrassMesh(renderer, slot, source == "Racing surface", trackGrassPaving);
            }
        }

        static bool ValidRibbon(Vector3[] points) =>
            points is { Length: (PitRibbonSegments + 1) * (PitConnectorStrips + 1) } &&
            Array.TrueForAll(points, point => float.IsFinite(point.sqrMagnitude));
    }

    private static void ValidateKansasGisBake(GameObject model, BakedOvalLayout layout)
    {
        if (layout?.renderers is not { Length: > 0 } || layout.finishes is not { Length: > 0 })
            throw new InvalidOperationException($"{KansasGisBakedVenueName} has an empty render manifest.");

        var finishes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var finish in layout.finishes)
            if (string.IsNullOrEmpty(finish?.name) || !finishes.Add(finish.name) ||
                finish.color is not { Length: 4 } || finish.emission is not { Length: 4 })
                throw new InvalidOperationException($"{KansasGisBakedVenueName} has invalid baked finish data.");

        var entries = new Dictionary<string, BakedOvalMesh>(StringComparer.Ordinal);
        foreach (var entry in layout.renderers)
            if (string.IsNullOrEmpty(entry?.name) || string.IsNullOrEmpty(entry.unitySourceName) ||
                !entries.TryAdd(entry.name, entry) || !entry.useAuthoredMaterialSlots ||
                entry.materials is not { Length: > 0 } || !Array.TrueForAll(entry.materials, finishes.Contains))
                throw new InvalidOperationException($"{KansasGisBakedVenueName} has invalid baked renderer data.");

        var surfaces = new HashSet<string>(StringComparer.Ordinal);
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (!entries.Remove(renderer.name, out var entry) || mesh == null || !mesh.isReadable ||
                mesh.subMeshCount != entry.materials.Length)
                throw new InvalidOperationException(
                    $"{KansasGisBakedVenueName} has an unmapped mesh or incorrect finish slots at {renderer.name}.");
            surfaces.Add(entry.unitySourceName);
        }

        if (entries.Count > 0 || !surfaces.IsSupersetOf(new[]
            {
                "Racing surface", "Apron asphalt", "Pit entrance", "Pit road", "Pit exit", "Outside track wall",
                "Catch fence mesh", "Kansas outside banking tie-in", "Kansas pit garage access road",
            }))
            throw new InvalidOperationException($"{KansasGisBakedVenueName} is missing a captured surface.");
    }
}
