using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private readonly GameObject[] teamTrailerModels = new GameObject[3];
    private readonly Dictionary<Material, Material> teamCabMaterials = new();
    private readonly Dictionary<string, Material> teamTrailerMaterials = new();
    private TeamHaulerLibrary teamHaulerLibrary;
    private Shader teamCabShader;
    private static readonly float[] TractorHitchDistance = { 2.3115f, 2.2405f, 2.479f };
    private static readonly float[] TractorHitchHeight = { 1.142f, 1.051f, 1.053f };
    private static readonly float[] TrailerLodSizes = { .15f, .065f, .012f };

    private Transform CreateTeamHauler(Transform parent, int tractorVariant, bool liftRaised = true)
    {
        teamHaulerLibrary ??= Resources.Load<TeamHaulerLibrary>("Startup/TeamHaulerLibrary");
        var tractorModel = teamHaulerLibrary != null ? teamHaulerLibrary.Tractor(tractorVariant) : null;
        teamCabShader ??= Resources.Load<Shader>("Startup/TeamHaulerCabPaint");
        if (tractorModel == null || teamCabShader == null)
            return null;
        for (int lod = 0; lod < teamTrailerModels.Length; lod++)
        {
            teamTrailerModels[lod] ??= Resources.Load<GameObject>($"Startup/TeamHaulerTrailer_LOD{lod}");
            if (teamTrailerModels[lod] == null)
                return null;
        }

        var root = CreateObject("Team hauler", parent);
        var hauler = root.AddComponent<TeamHauler>();
        hauler.TractorVariant = tractorVariant;
        hauler.LiftRaised = liftRaised;
        var cab = Instantiate(tractorModel, root.transform, false).transform;
        cab.name = "Team tractor";
        hauler.Cab = cab;
        var cabRenderers = cab.GetComponentsInChildren<Renderer>(true);
        Bounds cabBounds = TeamHaulerBounds(cab, cabRenderers);
        var tireStations = TractorWheelRenderers(cab)
            .Select(wheel => HaulerBounds(wheel, cab).center.z).OrderBy(station => station).ToArray();
        if (tireStations.Length != 6)
        {
            Destroy(root);
            Debug.LogError($"Team tractor {tractorVariant + 1} needs six wheel positions for its hitch orientation.", this);
            return null;
        }
        // The steer axle is isolated from the two closely spaced drive axles.
        // The painted sleeper mesh can extend across either side of the model origin.
        float middleAxle = (tireStations[2] + tireStations[3]) * .5f;
        if (middleAxle - tireStations[0] > tireStations[^1] - middleAxle)
            cab.localRotation = Quaternion.Euler(0f, 180f, 0f);
        cab.localPosition = new Vector3(0f, -cabBounds.min.y,
            TeamHauler.BayOriginBehindTrailerNose - 1.20f + TractorHitchDistance[tractorVariant]);
        SetUpTractorPaint(hauler, cabRenderers);
        var cabLods = cab.GetComponent<LODGroup>();
        if (cabLods != null)
        {
            var lods = cabLods.GetLODs();
            lods[^1].screenRelativeTransitionHeight = .010f;
            cabLods.SetLODs(lods);
        }

        var trailer = CreateObject("Team trailer", root.transform).transform;
        trailer.SetLocalPositionAndRotation(new Vector3(0, 0, TeamHauler.BayOriginBehindTrailerNose),
            Quaternion.Euler(0, 180, 0));
        hauler.Trailer = trailer;
        var lodGroup = trailer.gameObject.AddComponent<LODGroup>();
        var trailerLods = new LOD[teamTrailerModels.Length];
        float hitchHeight = TractorHitchHeight[tractorVariant] - cabBounds.min.y;
        for (int lod = 0; lod < teamTrailerModels.Length; lod++)
        {
            var model = Instantiate(teamTrailerModels[lod], trailer, false).transform;
            var nodes = model.GetComponentsInChildren<Transform>(true);
            var rearFace = Array.Find(nodes, node => node.name == "Trailer rear face");
            if (rearFace != null && trailer.InverseTransformPoint(rearFace.position).z < 0)
                model.localRotation = Quaternion.Euler(0f, 180f, 0f);
            OffsetTrailerPart(nodes, "Trailer hitch", hitchHeight - 1.06f);
            OffsetTrailerPart(nodes, "Trailer gooseneck floor", Mathf.Max(0, hitchHeight + .026f - 1.083f));
            SetPlatformActive(nodes, "Raised platform", liftRaised);
            SetPlatformActive(nodes, "Folded platform", !liftRaised);
            var renderers = model.GetComponentsInChildren<Renderer>();
            foreach (var renderer in renderers)
            {
                var slots = renderer.sharedMaterials;
                for (int slot = 0; slot < slots.Length; slot++)
                {
                    string name = slots[slot] != null ? slots[slot].name : "";
                    slots[slot] = GetTeamTrailerFinish(name);
                    if (name is "Trailer livery base" or "Trailer livery trim")
                        hauler.TrailerPaint.Add((renderer, slot, name == "Trailer livery trim"));
                }
                renderer.sharedMaterials = slots;
                if (lod == teamTrailerModels.Length - 1)
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            trailerLods[lod] = new LOD(TrailerLodSizes[lod], renderers);
        }
        lodGroup.SetLODs(trailerLods);
        lodGroup.RecalculateBounds();

        if (liftRaised)
        {
            var lift = CreateObject("Raised lift", trailer).transform;
            lift.localPosition = new Vector3(0, 2.256f, 18.90f);
            hauler.LiftCarPoint = root.transform.InverseTransformPoint(lift.position);
        }
        SetTeamHaulerPreviewLayer(root.transform);
        return root.transform;
    }

    private static bool IsTractorBody(Renderer renderer) =>
        renderer.name.StartsWith("SCM_truck_body_", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<Renderer> TractorWheelRenderers(Transform cab) =>
        cab.GetComponent<LODGroup>().GetLODs()[0].renderers.Where(renderer => renderer != null &&
            renderer.name.StartsWith("SCM_wheel_", StringComparison.OrdinalIgnoreCase));

    private static void OffsetTrailerPart(Transform[] nodes, string name, float up)
    {
        var item = Array.Find(nodes, node => node.name == name);
        if (item != null)
            item.localPosition += item.parent.InverseTransformVector(item.root.up * up);
    }

    private static void SetPlatformActive(Transform[] nodes, string name, bool active)
    {
        var platform = Array.Find(nodes, node => node.name == name);
        if (platform != null)
            platform.gameObject.SetActive(active);
    }

    private void SetUpTractorPaint(TeamHauler hauler, Renderer[] renderers)
    {
        foreach (var renderer in renderers)
        {
            if (!IsTractorBody(renderer))
                continue;
            var slots = renderer.sharedMaterials;
            for (int slot = 0; slot < slots.Length; slot++)
            {
                var original = slots[slot];
                if (original == null || !original.HasProperty("_BaseMap") ||
                    original.GetTexture("_BaseMap") == null)
                    continue;
                if (!teamCabMaterials.TryGetValue(original, out var paint))
                {
                    paint = new Material(teamCabShader) { name = original.name + " team paint" };
                    paint.SetTexture("_BaseMap", original.GetTexture("_BaseMap"));
                    materials.Add(paint);
                    teamCabMaterials.Add(original, paint);
                }
                slots[slot] = paint;
                hauler.CabPaint.Add((renderer, slot));
            }
            renderer.sharedMaterials = slots;
        }
    }

    private Material GetTeamTrailerFinish(string name)
    {
        if (teamTrailerMaterials.TryGetValue(name, out var material))
            return material;
        (Color32 color, float metal, float gloss) = name switch
        {
            "Trailer livery base" or "Trailer livery trim" => (new Color32(52, 60, 69, 255), .16f, .43f),
            "Lift brushed stainless steel" => (new Color32(198, 207, 217, 255), .72f, .64f),
            "Satin trailer aluminum" => (new Color32(173, 186, 201, 255), .62f, .49f),
            "Silver reflector tape" or "Upper deck strip lights" => (new Color32(223, 227, 236, 255), .22f, .52f),
            "Red marker lenses" => (new Color32(210, 25, 23, 255), .15f, .54f),
            "Amber marker lenses" or "Lift interlock yellow" => (new Color32(247, 170, 15, 255), .15f, .53f),
            "Workshop powder-coated panels" => (new Color32(119, 128, 140, 255), .16f, .46f),
            "Tire sidewall rubber" or "Tire tread rubber" => (new Color32(28, 31, 34, 255), 0f, .20f),
            _ => (new Color32(47, 52, 60, 255), .19f, .38f),
        };
        material = MakeMaterial(color);
        material.name = "Team hauler " + name;
        material.SetFloat("_Metallic", metal);
        material.SetFloat("_Smoothness", gloss);
        teamTrailerMaterials.Add(name, material);
        return material;
    }

    private void SetTeamHaulerAppearance(Transform root, SessionCarResult entry, SponsorBrand sponsor,
        (Color32 HoodAndTrunk, Color32 RoofAndSides) colors, int layout, bool loadLift)
    {
        var hauler = root.GetComponent<TeamHauler>();
        hauler.ClearAppearance();
        hauler.CarNumber = entry?.DisplayCarNumber;
        hauler.SponsorName = sponsor?.Name;
        hauler.GraphicsLayout = layout;
        Color primary = colors.RoofAndSides;
        Color secondary = colors.HoodAndTrunk;
        if ((primary - secondary).maxColorComponent < .12f && (secondary - primary).maxColorComponent < .12f)
            secondary = sponsor != null ? (Color)sponsor.Secondary : Color.Lerp(primary, Color.black, .28f);
        Color trim = entry?.car?.PaintStyle is CarPaintStyle style && style.HasTrim ? style.Trim
            : sponsor != null ? (Color)sponsor.Trim : Color.Lerp(secondary, Color.white, .46f);
        var block = new MaterialPropertyBlock();
        foreach (var paint in hauler.TrailerPaint)
        {
            block.SetColor("_BaseColor", paint.Trim ? trim : primary);
            block.SetColor("_Color", paint.Trim ? trim : primary);
            paint.Renderer.SetPropertyBlock(block, paint.Slot);
        }
        block.Clear();
        block.SetColor("_Primary", primary);
        block.SetColor("_Secondary", secondary);
        block.SetColor("_Accent", trim);
        block.SetFloat("_Variant", hauler.TractorVariant);
        block.SetMatrix("_WorldToCab", hauler.Cab.worldToLocalMatrix);
        foreach (var paint in hauler.CabPaint)
            paint.Renderer.SetPropertyBlock(block, paint.Slot);
        if (entry == null)
            return;

        if (loadLift && hauler.LiftRaised && entry.car != null)
            BuildTeamLiftCar(hauler, entry, sponsor, colors);
        BuildTeamHaulerGraphics(hauler, entry, sponsor, primary, secondary, trim);
    }

    private void BuildTeamLiftCar(TeamHauler hauler, SessionCarResult entry, SponsorBrand sponsor,
        (Color32 HoodAndTrunk, Color32 RoofAndSides) colors)
    {
        var car = CreateObject($"Lift car No. {entry.DisplayCarNumber}", hauler.transform).transform;
        string carType = entry.car.modelResource;
        string lowest = definition.CarModelForTrack(carType, TeamHauler.LiftCarLod);
        BuildCar(car, entry.carNumber, Paint(colors.HoodAndTrunk), Paint(colors.RoofAndSides),
            Paint(new Color32(35, 49, 63, 255)), Paint(new Color32(27, 28, 33, 255)),
            sponsor == null ? null : new[] { sponsor.Id }, entry.car.PaintStyle,
            texture => hauler.LiftCarResources.Add(texture), carType, carLodLevel: TeamHauler.LiftCarLod,
            visualModelResource: lowest, numberText: entry.DisplayCarNumber,
            referenceModel: definition.CarModelForTrack(carType));
        var renderers = car.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = TeamHaulerBounds(car, renderers);
        float scale = Mathf.Min(5f / Mathf.Max(bounds.size.z, .01f), 2.17f / Mathf.Max(bounds.size.x, .01f),
            1.68f / Mathf.Max(bounds.size.y, .01f));
        car.localScale = Vector3.one * scale;
        car.localPosition = hauler.LiftCarPoint - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
        SetTeamHaulerPreviewLayer(car);
        var lod = car.gameObject.AddComponent<LODGroup>();
        if (UsesMartinsvilleGisPrototype)
        {
            // Keep the low-detail car visible for the full range of its lift platform.
            var trailerLod = hauler.Trailer.GetComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(TrailerLodSizes[^1], renderers) });
            lod.localReferencePoint = car.InverseTransformPoint(
                hauler.Trailer.TransformPoint(trailerLod.localReferencePoint));
            lod.size = trailerLod.size / scale;
        }
        else
        {
            lod.SetLODs(new[] { new LOD(.029f, renderers) });
            lod.RecalculateBounds();
        }
        hauler.LiftCar = car;
        hauler.LiftCarModel = lowest;

        Material Paint(Color color)
        {
            var material = new Material(surfaceMaterial) { color = color };
            material.SetFloat("_Metallic", .21f);
            material.SetFloat("_Smoothness", .48f);
            hauler.LiftCarResources.Add(material);
            return material;
        }
    }

    private static Bounds TeamHaulerBounds(Transform root, Renderer[] renderers)
    {
        var bounds = HaulerBounds(renderers[0], root);
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(HaulerBounds(renderers[i], root));
        return bounds;
    }

    private static void SetTeamHaulerPreviewLayer(Transform root)
    {
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = PreviewLayer;
    }
}
