using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private const string IndianapolisBakedResource = "Startup/IndianapolisRacewayParkBaked";

    [Serializable]
    private sealed class BakedOvalLayout
    {
        public BakedOvalMesh[] renderers;
        public BakedOvalFinish[] finishes;
        public IndianapolisBakedBuilding[] buildings;
        public BakedPitWorkStall[] pitWork;
        public BakedDetailResources detailProps;
        public string spectators;
        public string woodland;
    }

    [Serializable]
    private sealed class BakedDetailResources
    {
        public string models, placements;
    }

    [Serializable]
    private sealed class BakedOvalMesh
    {
        public string name, unitySourceName, category;
        public string[] materials, unitySourceHierarchy;
        public bool castsShadow, useAuthoredMaterialSlots;
    }

    [Serializable]
    private sealed class BakedOvalFinish
    {
        public string name;
        public string artworkResource, materialResource;
        public string shader, capturedSourceName, capturedAssetPath;
        public float[] color, emission;
        public float metallic, roughness;
        public Vector2 capturedTextureScale, capturedTextureOffset;
        public Vector4 distanceFilterScale;
    }

    [Serializable]
    private sealed class IndianapolisBakedBuilding
    {
        public string name;
        public Vector3 footing;
    }

    [Serializable]
    private sealed class BakedPitWorkStall
    {
        public int index;
        public float poleX, poleY, poleZ, stallY, heightOffset;
        public float forwardX, forwardZ;
    }

    private BakedPitWorkStall[] bakedPitWork;
    private string bakedPitWorkPrefix;
    private Dictionary<string, Material> bakedPitWorkPalette;
    private Color[][] bakedPitWorkDefaults;
    private GameObject bakedPitNumbers;

    private void ApplyBakedPitWork(CarSimulationContext context)
    {
        if (bakedPitWork == null || practiceStallPositions == null ||
            practiceStallDistances == null || renderedCarPaint == null || definition.pitRoad.stalls == null)
            return;

        ClearBakedPitNumbers();
        bakedPitNumbers = CreateObject(bakedPitWorkPrefix + " assigned pit stall numbers", transform);
        bool usesMartinsvillePitWork = definition.id == MartinsvilleGisPrototypeTrackId;
        bool usesAssignedNumberFill = definition.id == CharlottePrototypeTrackId || usesMartinsvillePitWork;
        int count = Mathf.Min(context.Cars.Count, practiceStallPositions.Length, renderedCarPaint.Length);
        var boxesByTeam = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < bakedPitWork.Length; i++)
        {
            var work = bakedPitWork[i];
            int slot = work.index - 1;
            if ((uint)slot >= (uint)definition.pitRoad.stalls.Length)
                continue;
            var source = TrackPitSpline.Position(definition.pitRoad.stalls[slot]);
            var stall = customLayout.ToTrackSpace(source);
            int car = -1;
            for (int j = 0; j < count; j++)
            {
                Vector3 offset = practiceStallPositions[j] - stall;
                offset.y = 0f;
                if (offset.sqrMagnitude < .0625f)
                {
                    car = j;
                    break;
                }
            }

            var defaults = bakedPitWorkDefaults[i];
            Color primary = car < 0 ? defaults[0] : renderedCarPaint[car].RoofAndSides;
            Color accent = car < 0 ? defaults[1] : renderedCarPaint[car].HoodAndTrunk;
            Material[] finishes = BakedPitWorkFinishes(work.index);
            finishes[0].color = primary;
            finishes[1].color = accent;

            bool reverseBoxColors = false;
            string team = car < 0 ? null : context.Cars[car].teamName;
            if (!string.IsNullOrWhiteSpace(team))
            {
                string teamKey = team.Trim();
                boxesByTeam.TryGetValue(teamKey, out int priorBoxes);
                reverseBoxColors = (priorBoxes & 1) != 0;
                boxesByTeam[teamKey] = priorBoxes + 1;
            }

            Material body = finishes[3];
            if (body != null)
                body.color = car < 0 ? defaults[3] : (reverseBoxColors ? accent : primary);
            finishes[2].color = car < 0 ? defaults[2] : (body != null && reverseBoxColors ? primary : accent);
            if (car < 0 && !usesMartinsvillePitWork)
                continue;

            Vector3 travel;
            if (usesMartinsvillePitWork)
            {
                // The number support was fitted independently of the box in this exact stall frame.
                travel = new Vector3(work.forwardX, 0f, work.forwardZ);
            }
            else
            {
                float progress = Mathf.Clamp01((practiceStallDistances[car] - pitLengths[0]) / pitLengths[1]);
                travel = PitTangent(pitRoute[1], progress, pitHeights[1], pitHeights[2]);
            }

            var pole = customLayout.ToTrackSpace(new Vector3(work.poleX, work.poleY, work.poleZ));
            stall.y = work.stallY + .02f;
            if (car < 0)
            {
                // Prefix vacant stalls so their physical numbers stay distinct from car numbers.
                string stallNumber = "S" + work.index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                AddIowaPitStallSign(bakedPitNumbers.transform, stallNumber, stall, stall,
                    travel, pole - stall, primary, accent, null, pole, heightOffset: work.heightOffset);
                continue;
            }

            var entry = context.Cars[car];
            var paint = entry.car?.PaintStyle;
            // The roof number is built before either side number and supplies the
            // rendered fallback when the paint scheme has no explicit outline.
            var number = cars[car].GetComponentInChildren<CarNumberEffects>(true);
            Color32 fill = paint?.NumberColor ?? (Color32)CarNumberFonts.ContrastColor(primary);
            if (usesAssignedNumberFill && number != null && number.TryGetComponent<TextMesh>(out var numberFace))
                fill = numberFace.color;
            Color32 outline = number != null ? number.ResolvedOutlineColor :
                (paint?.NumberOutlineColor ?? (Color32)CarNumberFonts.ContrastColor(fill));
            AddIowaPitStallSign(bakedPitNumbers.transform, entry.DisplayCarNumber, stall, stall,
                travel, pole - stall, usesAssignedNumberFill ? (Color)fill : primary, accent, paint, pole,
                outline, work.heightOffset);
        }
    }

    private Material[] BakedPitWorkFinishes(int stall)
    {
        string suffix = stall.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        bakedPitWorkPalette.TryGetValue(bakedPitWorkPrefix + " pit box body " + suffix, out var body);
        return new[] { bakedPitWorkPalette[bakedPitWorkPrefix + " pit primary " + suffix],
            bakedPitWorkPalette[bakedPitWorkPrefix + " pit accent " + suffix],
            bakedPitWorkPalette[bakedPitWorkPrefix + " pit accent metal " + suffix], body };
    }

    private void ClearBakedPitNumbers()
    {
        if (bakedPitNumbers == null)
            return;

        bakedPitNumbers.SetActive(false);
        foreach (Transform sign in bakedPitNumbers.transform)
        {
            var mesh = sign.GetComponent<MeshFilter>().sharedMesh;
            var material = sign.GetComponent<MeshRenderer>().sharedMaterial;
            var palette = (Texture2D)material.GetTexture("_BaseMap");
            roadMeshes.Remove(mesh);
            materials.Remove(material);
            carPaintTextures.Remove(palette);
            Destroy(mesh);
            Destroy(material);
            Destroy(palette);
        }
        Destroy(bakedPitNumbers);
    }

    private bool AddIndianapolisBakedVenue(Material grass) => AddBakedOvalVenue(IndianapolisBakedResource,
        "Indianapolis Raceway Park baked venue", "Indianapolis import orientation", grass,
        "IRP Grandstands", AddIndianapolisBakedBuildings);

    private bool AddAceSpeedwayBakedVenue(Material grass) => AddBakedOvalVenue("Startup/AceSpeedwayBaked",
        "Ace Speedway baked venue", "Ace Speedway import orientation", grass, "Ace grandstands");

    private bool AddBakedOvalVenue(string resource, string venueName, string orientationName, Material grass,
        string grandstandName = null, Action<IndianapolisBakedBuilding[]> addBuildings = null,
        Action<MeshRenderer, BakedOvalMesh> configureRenderer = null,
        Func<BakedOvalFinish, Material> createFinish = null)
    {
        var model = Resources.Load<GameObject>(resource);
        var manifest = Resources.Load<TextAsset>(resource + "RenderData");
        var layout = manifest == null ? null : JsonUtility.FromJson<BakedOvalLayout>(manifest.text);
        if (model == null || layout?.renderers == null || layout.finishes == null ||
            addBuildings != null && layout.buildings == null)
        {
            Debug.LogError($"{venueName} is missing the FBX or its render and placement data.", this);
            return false;
        }

        var axisMarker = Array.Find(model.GetComponentsInChildren<Transform>(true),
            child => child.name == orientationName);
        Vector3 axes = axisMarker == null ? Vector3.zero : model.transform.InverseTransformPoint(axisMarker.position);
        // The one-metre source axes may be reflected by the FBX import. The asymmetric marker
        // also verifies that the importer kept the source scale and put elevation on Unity Y.
        if (Mathf.Abs(Mathf.Abs(axes.x) - 1f) > .01f || Mathf.Abs(axes.y - 3f) > .01f ||
            Mathf.Abs(Mathf.Abs(axes.z) - 2f) > .01f)
        {
            Debug.LogError($"{venueName} has an invalid FBX orientation marker ({axes}).", this);
            return false;
        }

        var palette = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var finish in layout.finishes)
        {
            if (finish.name == "Grass")
            {
                palette.Add(finish.name, grass);
                continue;
            }

            if (!string.IsNullOrEmpty(finish.materialResource))
            {
                var authored = Resources.Load<Material>(finish.materialResource);
                if (authored != null)
                {
                    palette.Add(finish.name, authored);
                    continue;
                }
                Debug.LogError($"{venueName} could not load the authored finish {finish.materialResource}.", this);
            }

            if (!string.IsNullOrEmpty(finish.artworkResource))
            {
                var texture = Resources.Load<Texture2D>(finish.artworkResource);
                sponsorBillboardShader ??= Resources.Load<Shader>("Startup/ContingencyDecal");
                if (texture == null || sponsorBillboardShader == null)
                {
                    Debug.LogError($"{venueName} could not load sponsor artwork {finish.artworkResource} or its shader.", this);
                    return false;
                }

                if (!sponsorBillboardArtMaterials.TryGetValue(texture, out var artwork) || artwork == null)
                {
                    artwork = new Material(sponsorBillboardShader) { name = finish.name, mainTexture = texture };
                    materials.Add(artwork);
                    sponsorBillboardArtMaterials[texture] = artwork;
                }
                palette.Add(finish.name, artwork);
                continue;
            }

            var color = finish.color;
            var paint = createFinish?.Invoke(finish)
                ?? MakeMaterial(new Color(color[0], color[1], color[2], color[3]).gamma);
            paint.name = finish.name;
            if (paint.HasProperty("_Metallic"))
                paint.SetFloat("_Metallic", finish.metallic);
            paint.SetFloat("_Smoothness", 1f - finish.roughness);
            var emission = finish.emission;
            if (emission[0] > 0f || emission[1] > 0f || emission[2] > 0f)
            {
                paint.SetColor("_EmissionColor", new Color(emission[0], emission[1], emission[2], emission[3]));
                paint.EnableKeyword("_EMISSION");
            }
            palette.Add(finish.name, paint);
        }

        // JsonUtility can leave an empty object for an omitted inline section.
        var detailResources = layout.detailProps;
        bool hasDetailModels = !string.IsNullOrWhiteSpace(detailResources?.models);
        bool hasDetailPlacements = !string.IsNullOrWhiteSpace(detailResources?.placements);
        if (hasDetailModels != hasDetailPlacements)
        {
            Debug.LogError($"{venueName} must specify both a track detail model library and a placement asset.", this);
            return false;
        }

        BakedTrackDetailPlacement detailPlacement = null;
        if (hasDetailModels)
        {
            var bakedNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in layout.renderers)
                bakedNames.Add(entry.name);
            try
            {
                detailPlacement = BakedTrackDetailPlacement.Read(
                    Resources.Load<TextAsset>(detailResources.models),
                    Resources.Load<TextAsset>(detailResources.placements), palette, bakedNames);
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException)
            {
                Debug.LogError($"{venueName} could not load its track detail placements. {ex.Message}", this);
                return false;
            }
        }

        var venue = Instantiate(model, transform, false);
        venue.name = venueName;
        Vector3 origin = customLayout.ToTrackSpace(Vector3.zero);
        float planScale = customLayout.ToTrackSpace(Vector3.right).x - origin.x;
        venue.transform.localPosition = origin;
        venue.transform.localScale = new Vector3(Mathf.Sign(axes.x) * planScale, 1f, Mathf.Sign(axes.z) * planScale);
        foreach (var child in venue.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = PreviewLayer;

        var meshes = new Dictionary<string, BakedOvalMesh>(StringComparer.Ordinal);
        foreach (var entry in layout.renderers)
            meshes.Add(entry.name, entry);

        if (grandstandName != null)
            grandstandScenery = CreateObject(grandstandName, transform);
        foreach (var renderer in venue.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!meshes.TryGetValue(renderer.name, out var mesh))
            {
                Debug.LogError($"{venueName} mesh {renderer.name} is missing its render data.", this);
                continue;
            }
            // The preview already has the same background grass. Keep only the surveyed terrain here.
            if (mesh.unitySourceName == "Grass")
            {
                renderer.gameObject.SetActive(false);
                continue;
            }
            if (grandstandName != null && mesh.category == "Grandstands")
                renderer.transform.SetParent(grandstandScenery.transform, true);
            if (!mesh.castsShadow)
                renderer.shadowCastingMode = ShadowCastingMode.Off;

            if (mesh.useAuthoredMaterialSlots)
            {
                BindAuthoredBakedMaterials(venueName, renderer, mesh, palette);
            }
            else
            {
                var slots = renderer.sharedMaterials;
                for (int index = 0; index < slots.Length; index++)
                {
                    var slot = slots[index];
                    if (slot != null && palette.TryGetValue(slot.name, out var finish))
                    {
                        RecordBakedOvalGrass(renderer, index, mesh, slot.name);
                        slots[index] = finish;
                    }
                    else
                        Debug.LogError($"{venueName} mesh {renderer.name} has an unmapped finish {slot?.name}.", this);
                }
                renderer.sharedMaterials = slots;
            }
            configureRenderer?.Invoke(renderer, mesh);
        }


        detailPlacement?.Place(transform, origin, planScale, PreviewLayer, roadMeshes);
        AddBakedWoodland(layout.woodland, origin, planScale);
        string pitWorkPrefix = resource switch
        {
            IndianapolisBakedResource => "IRP",
            CharlottePrototypeBakedResource => "Charlotte",
            MartinsvilleGisBakedResource => "Martinsville",
            _ => null
        };
        if (pitWorkPrefix != null && layout.pitWork is { Length: > 0 })
        {
            bakedPitWorkPrefix = pitWorkPrefix;
            bakedPitWork = layout.pitWork;
            bakedPitWorkPalette = palette;
            bakedPitWorkDefaults = new Color[bakedPitWork.Length][];
            for (int i = 0; i < bakedPitWork.Length; i++)
            {
                var finishes = BakedPitWorkFinishes(bakedPitWork[i].index);
                bakedPitWorkDefaults[i] = new[] { finishes[0].color, finishes[1].color,
                    finishes[2].color, finishes[3] != null ? finishes[3].color : finishes[0].color };
            }
        }
        ReadBakedTrackSpectators(layout.spectators);
        addBuildings?.Invoke(layout.buildings);
        return true;
    }

    private void BindAuthoredBakedMaterials(string venueName, MeshRenderer renderer, BakedOvalMesh entry,
        Dictionary<string, Material> palette)
    {
        var authored = entry.materials;
        var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
        if (mesh == null || authored == null || mesh.subMeshCount != authored.Length ||
            !Array.TrueForAll(authored, name => !string.IsNullOrEmpty(name) && palette.ContainsKey(name)))
        {
            Debug.LogError($"{venueName} mesh {entry.name} has invalid authored material slots.", this);
            return;
        }

        // Preserve the importer's slot order when it retained every material name.
        // Use the exported FBX connection order when Unity substitutes fallback names.
        var imported = Array.ConvertAll(renderer.sharedMaterials, slot => slot != null ? slot.name : null);
        var names = imported.Length == authored.Length && new HashSet<string>(authored, StringComparer.Ordinal).SetEquals(imported)
            ? imported : authored;
        renderer.sharedMaterials = Array.ConvertAll(names, name => palette[name]);
    }

    private void AddIndianapolisBakedBuildings(IndianapolisBakedBuilding[] buildings)
    {
        var asset = Resources.Load<TextAsset>("Startup/IndianapolisRacewayScenery");
        var scenery = asset == null ? null : JsonUtility.FromJson<IndianapolisSceneryLayout>(asset.text);
        if (scenery?.features == null || scenery.modelFinishes == null)
        {
            Debug.LogError("Indianapolis baked venue is missing the building placement controls.", this);
            return;
        }

        var venue = CreateObject("Indianapolis Raceway Park measured scenery", transform).transform;
        var finishes = new Dictionary<string, IndianapolisBuildingFinish>(StringComparer.Ordinal);
        foreach (var finish in scenery.modelFinishes)
            finishes.Add(finish.name, finish);
        var palette = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var building in buildings)
        {
            var feature = Array.Find(scenery.features, item => "IRP " + item.name == building.name);
            if (string.IsNullOrEmpty(feature?.model?.resource))
            {
                Debug.LogError($"Indianapolis baked building {building.name} is missing its model controls.", this);
                continue;
            }
            AddIndianapolisBuildingModel(feature, venue, null, finishes, palette,
                new Vector3(building.footing.x, building.footing.z, building.footing.y));
        }
    }
}
