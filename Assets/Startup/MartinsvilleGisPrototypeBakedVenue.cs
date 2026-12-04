using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string MartinsvilleGisBakedResource = "Startup/MartinsvilleGisPrototypeBaked";
    private const string MartinsvilleGisBakedVenueName = "Martinsville GIS v2 prototype baked venue";

    private bool AddMartinsvilleGisBakedVenue(Material grass)
    {
        var model = Resources.Load<GameObject>(MartinsvilleGisBakedResource);
        var renderData = Resources.Load<TextAsset>(MartinsvilleGisBakedResource + "RenderData");
        if (model == null && renderData == null)
            return false;
        if (model == null || renderData == null)
            throw new InvalidOperationException($"{MartinsvilleGisBakedVenueName} is missing its FBX or render manifest.");

        ValidateMartinsvilleGisBake(model, JsonUtility.FromJson<BakedOvalLayout>(renderData.text));
        martinsvillePitShoulder = new MartinsvillePitShoulder();
        if (!AddBakedOvalVenue(MartinsvilleGisBakedResource, MartinsvilleGisBakedVenueName,
                "Martinsville GIS import orientation", grass, configureRenderer: BindRenderer,
                createFinish: CreateMartinsvilleGisBakedFinish))
            throw new InvalidOperationException($"{MartinsvilleGisBakedVenueName} could not load its baked geometry.");

        return true;

        void BindRenderer(MeshRenderer renderer, BakedOvalMesh entry)
        {
            string source = entry.unitySourceName;
            if (source is "Pit road" or "Pit wall and stall asphalt")
                martinsvillePitShoulder.Add(renderer, transform);
            bool masksGrass = entry.category is "Driving surface" or "Pit road" or "Access and infield pavement" ||
                source == "Turns 3 and 4 yellow pavement";
            var slots = renderer.sharedMaterials;
            for (int slot = 0; slot < slots.Length; slot++)
            {
                if (slots[slot] == grass)
                    trackGrassSlots.Add((renderer, slot));
                if (masksGrass)
                    RecordTrackGrassMesh(renderer, slot, source == "Racing surface", trackGrassPaving);
            }
        }
    }

    private Material CreateMartinsvilleGisBakedFinish(BakedOvalFinish finish)
    {
        if (finish.capturedSourceName == "Daytona catch fence mesh")
            return MakeTrackFenceMaterial("Daytona catch fence chain-link opacity");

        bool asphalt = finish.capturedSourceName == "Martinsville racing asphalt";
        bool concrete = finish.capturedSourceName == "Martinsville racing concrete";
        if (!asphalt && !concrete)
            return CreateCharlotteBakedFinish(finish);

        var color = finish.color;
        var material = MakeMaterial(new Color(color[0], color[1], color[2], color[3]).gamma);
        material.SetTexture("_BaseMap", BristolPavementTexture(concrete));
        material.SetTextureScale("_BaseMap", finish.capturedTextureScale == Vector2.zero ? Vector2.one : finish.capturedTextureScale);
        material.SetTextureOffset("_BaseMap", finish.capturedTextureOffset);
        return material;
    }

    private static void ValidateMartinsvilleGisBake(GameObject model, BakedOvalLayout layout)
    {
        if (layout?.renderers is not { Length: > 0 } || layout.finishes is not { Length: > 0 })
            throw new InvalidOperationException($"{MartinsvilleGisBakedVenueName} has an empty render manifest.");

        var finishes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var finish in layout.finishes)
        {
            if (string.IsNullOrEmpty(finish?.name) || !finishes.Add(finish.name) ||
                finish.color is not { Length: 4 } || !Array.TrueForAll(finish.color, float.IsFinite) ||
                finish.emission is not { Length: 4 } || !Array.TrueForAll(finish.emission, float.IsFinite) ||
                !float.IsFinite(finish.roughness) || !float.IsFinite(finish.metallic))
                throw new InvalidOperationException($"{MartinsvilleGisBakedVenueName} has invalid baked finish data.");
        }

        var entries = new Dictionary<string, BakedOvalMesh>(StringComparer.Ordinal);
        foreach (var entry in layout.renderers)
        {
            if (string.IsNullOrEmpty(entry?.name) || string.IsNullOrEmpty(entry.unitySourceName) ||
                !entries.TryAdd(entry.name, entry) || !entry.useAuthoredMaterialSlots ||
                entry.materials is not { Length: > 0 } || !Array.TrueForAll(entry.materials, finishes.Contains))
                throw new InvalidOperationException($"{MartinsvilleGisBakedVenueName} has invalid baked renderer data.");
        }

        var surfaces = new HashSet<string>(StringComparer.Ordinal);
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (!entries.Remove(renderer.name, out var entry) || mesh == null || !mesh.isReadable ||
                mesh.subMeshCount != entry.materials.Length)
                throw new InvalidOperationException(
                    $"{MartinsvilleGisBakedVenueName} has an unmapped mesh or incorrect finish slots at {renderer.name}.");
            surfaces.Add(entry.unitySourceName);
        }

        if (entries.Count > 0 || !surfaces.IsSupersetOf(new[]
            {
                "Racing surface", "Apron asphalt", "Pit entrance", "Pit road", "Pit exit",
                "Outside SAFER wall", "Backstretch infield wall", "Stall-side infield wall",
                "White rectangular pit stall outlines", "Backstretch garage", "Infield media center",
                "Turn 1–2 service building",
            }))
            throw new InvalidOperationException($"{MartinsvilleGisBakedVenueName} is missing approved surfaces.");
    }
}
