using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string RichmondGisBakedResource = "Startup/RichmondGisPrototypeBaked";
    private const string RichmondGisBakedVenueName = "Richmond GIS v2 prototype baked venue";
    private RichmondGisBakedPitData richmondGisBakedPitData;

    [Serializable]
    private sealed class RichmondGisBakedPitData
    {
        public int columns, rows;
        public Vector3[] entry, road, exit;
        public KansasGisPitWallRange[] wallRanges;
        public float dividerStart, dividerEnd;
        public RichmondGisDividerKey[] dividerKeys;

        public Vector3[] ForSurface(string name) => name switch
        {
            "Pit entrance" => entry,
            "Pit road" => road,
            "Pit exit" => exit,
            _ => null,
        };
    }

    [Serializable]
    private sealed class RichmondGisDividerKey
    {
        public float time, value, inTangent, outTangent;
    }

    private bool AddRichmondGisBakedVenue(Material grass)
    {
        var model = Resources.Load<GameObject>(RichmondGisBakedResource);
        var layoutAsset = Resources.Load<TextAsset>(RichmondGisBakedResource + "RenderData");
        var pitAsset = Resources.Load<TextAsset>(RichmondGisBakedResource + "PitRibbons");
        if (model == null && layoutAsset == null && pitAsset == null)
            return false;
        if (model == null || layoutAsset == null || pitAsset == null)
            throw new InvalidOperationException($"{RichmondGisBakedVenueName} is missing a baked resource.");

        ValidateRichmondGisBake(model, JsonUtility.FromJson<BakedOvalLayout>(layoutAsset.text));
        var pit = JsonUtility.FromJson<RichmondGisBakedPitData>(pitAsset.text);
        if (pit == null || pit.columns != PitConnectorStrips + 1 || pit.rows != PitRibbonSegments + 1 ||
            !ValidRibbon(pit.entry) || !ValidRibbon(pit.road) || !ValidRibbon(pit.exit) ||
            pit.wallRanges is not { Length: 1 } || !Array.TrueForAll(pit.wallRanges, range =>
                range != null && range.start >= 0f && range.end <= 1f && range.end > range.start) ||
            !ValidDivider(pit))
            throw new InvalidOperationException($"{RichmondGisBakedVenueName} has invalid pit ribbon or divider data.");

        if (!AddBakedOvalVenue(RichmondGisBakedResource, RichmondGisBakedVenueName, "Richmond GIS import orientation",
                grass, "Richmond GIS grandstands", configureRenderer: BindRenderer, createFinish: CreateFinish))
            throw new InvalidOperationException($"{RichmondGisBakedVenueName} could not load its baked geometry.");

        richmondGisBakedPitData = pit;
        richmondDividerStart = pit.dividerStart;
        richmondDividerEnd = pit.dividerEnd;
        richmondDividerInset = new AnimationCurve(Array.ConvertAll(pit.dividerKeys,
            key => new Keyframe(key.time, key.value, key.inTangent, key.outTangent)));
        return true;

        Material CreateFinish(BakedOvalFinish finish)
        {
            string source = finish.capturedSourceName ?? string.Empty;
            bool fenceFabric = source == "Catch fence mesh" ||
                source.StartsWith("Richmond infield catch fence ", StringComparison.Ordinal) &&
                source.EndsWith(" mesh", StringComparison.Ordinal);
            return fenceFabric ? MakeTrackFenceMaterial("Daytona catch fence chain-link opacity")
                : CreateCharlotteBakedFinish(finish);
        }

        void BindRenderer(MeshRenderer renderer, BakedOvalMesh mesh)
        {
            renderer.name = mesh.unitySourceName;
            var slots = renderer.sharedMaterials;
            for (int slot = 0; slot < slots.Length; slot++)
            {
                if (slots[slot] == grass)
                    trackGrassSlots.Add((renderer, slot));
                if (mesh.category is "Driving surface" or "Pit road" or "Access and infield pavement")
                    RecordTrackGrassMesh(renderer, slot, mesh.unitySourceName == "Racing surface", trackGrassPaving);
            }
        }

        static bool ValidRibbon(Vector3[] points) =>
            points is { Length: (PitRibbonSegments + 1) * (PitConnectorStrips + 1) } &&
            Array.TrueForAll(points, point => float.IsFinite(point.sqrMagnitude));

        bool ValidDivider(RichmondGisBakedPitData data)
        {
            var keys = data.dividerKeys;
            if (keys is not { Length: > 1 } || !(data.dividerStart >= 0f &&
                data.dividerEnd > data.dividerStart && data.dividerEnd < lapLength))
                return false;
            float last = float.NegativeInfinity;
            foreach (var key in keys)
            {
                if (key == null || !(key.time > last) || !float.IsFinite(key.time) || !float.IsFinite(key.value) ||
                    !float.IsFinite(key.inTangent) || !float.IsFinite(key.outTangent))
                    return false;
                last = key.time;
            }
            return Mathf.Abs(keys[0].time - data.dividerStart) <= .01f &&
                Mathf.Abs(keys[^1].time - data.dividerEnd) <= .01f;
        }
    }

    private static void ValidateRichmondGisBake(GameObject model, BakedOvalLayout layout)
    {
        if (layout?.renderers is not { Length: > 0 } || layout.finishes is not { Length: > 0 })
            throw new InvalidOperationException($"{RichmondGisBakedVenueName} has an empty render manifest.");

        var finishes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var finish in layout.finishes)
            if (string.IsNullOrEmpty(finish?.name) || !finishes.Add(finish.name) ||
                finish.color is not { Length: 4 } || finish.emission is not { Length: 4 })
                throw new InvalidOperationException($"{RichmondGisBakedVenueName} has invalid baked finish data.");

        var entries = new Dictionary<string, BakedOvalMesh>(StringComparer.Ordinal);
        foreach (var entry in layout.renderers)
            if (string.IsNullOrEmpty(entry?.name) || string.IsNullOrEmpty(entry.unitySourceName) ||
                !entries.TryAdd(entry.name, entry) || !entry.useAuthoredMaterialSlots ||
                entry.materials is not { Length: > 0 } || !Array.TrueForAll(entry.materials, finishes.Contains))
                throw new InvalidOperationException($"{RichmondGisBakedVenueName} has invalid baked renderer data.");

        var surfaces = new HashSet<string>(StringComparer.Ordinal);
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (!entries.Remove(renderer.name, out var entry) || mesh == null || !mesh.isReadable ||
                mesh.subMeshCount != entry.materials.Length)
                throw new InvalidOperationException($"{RichmondGisBakedVenueName} has an unmapped mesh or incorrect finish slots at {renderer.name}.");
            surfaces.Add(entry.unitySourceName);
        }

        if (entries.Count > 0 || !surfaces.IsSupersetOf(new[]
            {
                "Racing surface", "Apron asphalt", "Pit entrance", "Pit road", "Pit exit", "Outside track wall",
                "Catch fence mesh", "Richmond graded exterior", "Concrete pit wall", "Pit road apron divider",
                "Richmond Turn 4 pit divider extension", "Richmond Turn 4 pit divider black barrel lids",
                "Richmond Turn 4 black barrel lids", "Start finish checker 0", "Start finish checker 1",
                "White rectangular pit stall outlines", "Pit speed-limit start", "Pit speed-limit end",
            }))
            throw new InvalidOperationException($"{RichmondGisBakedVenueName} is missing a captured surface.");
    }
}
