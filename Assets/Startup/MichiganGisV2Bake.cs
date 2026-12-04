using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string MichiganBakeResource = "Startup/MichiganGisV2Baked";
    private MichiganBakedPits michiganBakedPits;

    [Serializable]
    private sealed class MichiganBakedPits
    {
        public int columns, rows;
        public Vector3[] entry, road, exit;
        public KansasGisPitWallRange[] wallRanges;

        public Vector3[] ForSurface(string name) => name switch
        {
            "Pit entrance" => entry,
            "Pit road" => road,
            "Pit exit" => exit,
            _ => null
        };
    }

    [Serializable]
    private sealed class MichiganDetailData
    {
        public MichiganDetailSite[] sites;
    }

    [Serializable]
    private sealed class MichiganDetailSite
    {
        public string kind, name;
        public int stall, heightFeet, variant, row;
        public float widthFeet, lengthFeet;
        public TrackPitPoint position, forward, aim;
        public float[] lapRange;
    }

    private bool AddMichiganBakedVenue(Material grass)
    {
        var asset = Resources.Load<TextAsset>(MichiganBakeResource + "PitRibbons");
        if (asset == null)
            return false;
        var ribbons = JsonUtility.FromJson<MichiganBakedPits>(asset.text);
        int required = (PitConnectorStrips + 1) * (PitRibbonSegments + 1);
        if (ribbons?.entry?.Length != required || ribbons.road?.Length != required ||
            ribbons.exit?.Length != required || ribbons.wallRanges?.Length != 3)
            throw new InvalidOperationException("Michigan baked pit ribbons are incomplete.");
        bool loaded = AddBakedOvalVenue(MichiganBakeResource, "Michigan GIS V2 baked venue",
            "Michigan GIS import orientation", grass, "Michigan grandstands", configureRenderer: Bind,
            createFinish: finish => finish.capturedSourceName?.EndsWith(" turf", StringComparison.Ordinal) == true
                ? grass : finish.capturedSourceName == "Catch fence mesh"
                ? MakeTrackFenceMaterial("Michigan catch fence chain-link opacity") : CreateCharlotteBakedFinish(finish));
        if (loaded)
            michiganBakedPits = ribbons;
        return loaded;

        void Bind(MeshRenderer renderer, BakedOvalMesh mesh)
        {
            renderer.name = mesh.unitySourceName;
            if (mesh.unitySourceName == "Outside banking tie-in" ||
                mesh.unitySourceName.StartsWith("Start finish checker ", StringComparison.Ordinal))
            {
                renderer.gameObject.SetActive(false);
                return;
            }
            if (mesh.unitySourceName == "Inside edge paint" || mesh.unitySourceName.StartsWith("Restart zone ", StringComparison.Ordinal))
            {
                bool seam = mesh.unitySourceName == "Inside edge paint";
                renderer.sharedMaterial = MakeMaterial(seam ? new Color32(237, 185, 34, 255) : new Color32(52, 160, 85, 255));
            }
            foreach (var (slot, index) in Enumerate(renderer.sharedMaterials))
            {
                if (slot == grass)
                    trackGrassSlots.Add((renderer, index));
                if (mesh.category is "Driving surface" or "Pit road" or "Access and infield pavement")
                    RecordTrackGrassMesh(renderer, index, mesh.unitySourceName == "Racing surface", trackGrassPaving);
            }
        }

        static IEnumerable<(Material Material, int Index)> Enumerate(Material[] slots)
        {
            for (int i = 0; i < slots.Length; i++)
                yield return (slots[i], i);
        }
    }

    private void AddMichiganBakedDetails(Material asphalt, Material grass)
    {
        var asset = Resources.Load<TextAsset>("Startup/MichiganGisV2Details");
        var sites = asset == null ? null : JsonUtility.FromJson<MichiganDetailData>(asset.text)?.sites;
        if (sites == null)
            throw new InvalidOperationException("Michigan is missing its venue placements.");

        AddMichiganTrackSidePitWall();
        var root = CreateObject("Michigan fitted venue details", transform).transform;
        var materials = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        var furnishings = new IowaPitWorkMesh();
        var staff = new List<(MichiganDetailSite Site, Vector3 Position, Quaternion Heading)>();
        var attendance = grandstandScenery.AddComponent<GrandstandAttendance>();
        attendance.DetailedSpectatorCamera = raceCamera;
        var practiceSeats = new List<(Vector3 Seat, Vector3 Facing, int Seed)>();
        var cars = new IowaRvMesh();
        var carts = new IowaRvMesh();
        var campsite = new IowaRvMesh();
        var boards = MakeMaterial(new Color32(72, 76, 82, 255));
        var roofFinish = MakeMaterial(new Color32(136, 139, 144, 255));
        var suppliers = new List<DaytonaDetailSite>();
        var camping = Resources.Load<TextAsset>("Startup/MichiganGisV2FenceCamping");
        var fittedCamps = camping == null ? null : JsonUtility.FromJson<MichiganDetailData>(camping.text)?.sites;
        if (fittedCamps == null)
            throw new InvalidOperationException("Michigan's fitted fence camping data is missing.");
        var backstretch = Resources.Load<TextAsset>("Startup/MichiganGisV2BackstretchCamping");
        var backstretchCamps = backstretch == null ? null : JsonUtility.FromJson<MichiganDetailData>(backstretch.text)?.sites;
        if (backstretchCamps is not { Length: > 0 })
            throw new InvalidOperationException("Michigan's backstretch wall camping data is missing.");
        var existingSites = new List<MichiganDetailSite>(sites.Length + fittedCamps.Length + backstretchCamps.Length);
        foreach (var site in sites)
            if (site.kind is not ("infieldRV" or "southInfieldRV" or "promenadeAmenity" or "canopy"))
                existingSites.Add(site);
        existingSites.AddRange(fittedCamps);
        existingSites.AddRange(backstretchCamps);
        AddMichiganPitPromenade(root, sites);
        AddMichiganContinuousStand(sites, attendance, practiceSeats, grass);

        int index = 0;
        foreach (var site in existingSites)
        {
            int key = index++;
            if (site.kind == "billboard")
                continue;
            if (site.kind == "standRun")
                continue;
            if (site.position == null || site.forward == null)
                continue;
            Vector3 position = Source(site.position);
            Vector3 forward = new Vector3(site.forward.x, 0, site.forward.z).normalized;
            Quaternion heading = Quaternion.LookRotation(forward, Vector3.up);
            switch (site.kind)
            {
                case "supportHauler":
                    suppliers.Add(new DaytonaDetailSite
                    {
                        x = site.position.x, z = site.position.z,
                        heading = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, up = Vector3.up
                    });
                    break;
                case "exteriorRV": case "fenceRV":
                    int modelIndex = site.kind == "fenceRV" ? site.variant : key % 3;
                    string model = modelIndex switch
                    {
                        0 => "RV_1",
                        1 => "RV_2_Motorhome",
                        _ => "RV_3_Camper_Van"
                    };
                    var rv = Prop("Startup/CGTraderIowa/" + model, site, position, heading);
                    if (rv != null)
                        FitMichiganRv(rv.transform, campsite, roofFinish, key,
                            allowPlatform: modelIndex != 2 && key % 5 == 0, furnishGround: site.kind == "fenceRV");
                    break;
                case "parkedCar": cars.AddParkedCar(position, heading, key % 4, 2.2f, key % 8); break;
                case "pickup": cars.AddParkedCar(position, heading, 3, 2.55f, key % 8); break;
                case "golfCart": carts.AddGolfCart(position, heading, key % 8); break;
                case "rvTent": campsite.AddTent(position, heading, 4 + key % 4); break;
                case "grill": campsite.AddGrill(position, heading, key % 2 == 0); break;
                case "concession": Prop("Startup/ConcessionStand", site, position, heading); break;
                case "toilet": Prop("Startup/Portable_Toilet", site, position, heading); break;
                case "trashBarrel": AddIowaTrashBarrel(furnishings, position); break;
                case "pitWorkGroup":
                    // The imported model opens toward its local back. Crew keep facing the stalls.
                    var pitBox = Prop("Startup/TeamPitBox", site, position, Quaternion.LookRotation(-forward, Vector3.up),
                        preserveImportRotation: true);
                    if (pitBox != null)
                        AddMichiganPitWork(site.stall, pitBox, position, heading);
                    break;
                case "spectatorGroup": QueueIowaStandingFan(position, forward, key); break;
                case "venueStaff": staff.Add((site, position, heading)); break;
                case "venueSign":
                case "wayfinding":
                    var wayfinding = CreateObject(site.name, root).transform;
                    wayfinding.SetLocalPositionAndRotation(position + Vector3.up * 2.25f, Quaternion.LookRotation(-forward));
                    Box("Wayfinding board", wayfinding, Vector3.zero, new Vector3(2.3f, .55f, .12f), boards);
                    var signFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    AddBillboardText(wayfinding, site.name, site.name, Vector3.back * .08f, .42f, Color.white, signFont);
                    break;
                case "flagBank":
                    var flagBank = CreateObject(site.name, root).transform;
                    flagBank.SetLocalPositionAndRotation(position, heading);
                    for (int flag = 0; flag < 3; flag++)
                    {
                        float offset = (flag-1)*1.05f;
                        Box("Flag mast", flagBank, new Vector3(offset, 2.65f, 0f), new Vector3(.07f, 5.3f, .07f), boards);
                        Box("Venue flag", flagBank, new Vector3(offset+.36f, 4.87f, 0f), new Vector3(.65f, .40f, .015f),
                            MakeMaterial(flag == 1 ? new Color32(0,155,221,255) : Color.white));
                    }
                    break;
                case "flagstand":
                    var finishEdge = SampleOutsideEdge(definition.StartFinishFraction * lapLength);
                    Vector3 standPosition = finishEdge.Position + finishEdge.Outward * 2.1336f;
                    standPosition.y = LevelOvalGroundElevation;
                    BuildIowaFlagArmRig(AddIowaFlagStandScenery(authoredPlacement: (standPosition, finishEdge.Outward),
                        authoredFootings: (LevelOvalGroundElevation, LevelOvalGroundElevation, LevelOvalGroundElevation)));
                    break;
                case "woodland":
                    Prop($"Startup/CGTraderTrees/Tree_{key % 25 + 1:00}", site, position, heading);
                    break;
                case "scoringPylon": BuildScoringPylon(position, forward, positions: 20, timedLapsOnly: true,
                    displayName: "Michigan International Speedway"); break;
                case "videoScreen":
                    AddTrackVideoScreen(new CharlotteVideoSite
                    {
                        name = "Michigan leader video screen", position = new Vector3(site.position.x, 12f, site.position.z),
                        outward = -forward, width = site.widthFeet * .3048f, height = site.widthFeet * .3048f * 9f / 16f
                    }, "Michigan", 640, 360);
                    break;


            }
        }
        AddMichiganInfieldBuildings(root);
        Vector3 woodlandOrigin = customLayout.ToTrackSpace(Vector3.zero);
        AddBakedWoodland("Startup/MichiganGisV2WoodlandExpansion", woodlandOrigin,
            customLayout.ToTrackSpace(Vector3.right).x - woodlandOrigin.x);
        michiganSupplierSites = suppliers.ToArray();
        AddMichiganHaulerPavement(asphalt);
        AddMichiganPitWorkPavement();
        AddMichiganRecovery();
        AddIowaSafetyLightFixtures(Array.ConvertAll(new[] { .035f, .115f, .195f, .275f, .355f, .435f,
            .515f, .595f, .675f, .755f, .835f, .915f }, station => ($"Michigan warning {station:F2}", station)),
            SampleOutsideEdge, .87f);
        var paint = Array.ConvertAll(new[] { 0xc9cbca, 0xa5a6a0, 0xe3e5e3, 0xd9cba8, 0x607d8b, 0x82664f,
            0x596079, 0x6d4940, 0x293640, 0x2b2b2b, 0xaaaaaa, 0x923426 },
            rgb => MakeMaterial(new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255)));
        AddIowaVehicleMesh("Michigan guest parking", cars, paint);
        AddIowaVehicleMesh("Michigan golf carts", carts, paint);
        AddIowaVehicleMesh("Michigan tents and grills", campsite, paint);
        AddIowaFanFurnishings(furnishings, "Michigan promenade fixtures");
        BuildIowaFans(root, "Michigan", compactStanding: true);
        foreach (var member in staff)
            AddMichiganVenueStaff(root, member.Site.name, member.Position, member.Heading);
        if (!soloTestSession)
        {
            michiganPracticeSpectators = CreateObject("Michigan practice seated spectators", grandstandScenery.transform);
            foreach (var fan in practiceSeats)
                QueueIowaStandingFan(fan.Seat, fan.Facing, fan.Seed, seatHeight: .41f);
            BuildIowaFans(michiganPracticeSpectators.transform, "Michigan practice seating", compactStanding: true);
        }

        Vector3 Source(TrackPitPoint point) => customLayout.ToTrackSpace(new Vector3(point.x, 0f, point.z));

        GameObject Prop(string path, MichiganDetailSite site, Vector3 position, Quaternion rotation,
            bool preserveImportRotation = false)
        {
            if (!materials.TryGetValue(path, out var model))
                materials[path] = model = Resources.Load<GameObject>(path);
            if (model == null)
                return null;
            GameObject prop = Instantiate(model, root, false);
            prop.name = site.name;
            prop.transform.SetLocalPositionAndRotation(position,
                preserveImportRotation ? rotation * model.transform.localRotation : rotation);
            foreach (var child in prop.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = PreviewLayer;
            return prop;
        }

    }

    private void AddMichiganTrackSidePitWall()
    {
        var road = pitRoute[1];
        float width = definition.pitRoad.widthMeters;
        DrawPitWall(road, width, pitHeights[1], pitHeights[2],
            MichiganFirstWallStation, MichiganLastWallStation, trackSideDivider: true);

        var forward = Vector3.ProjectOnPlane(
            PitTangent(road, MichiganFirstWallStation, pitHeights[1], pitHeights[2]), Vector3.up).normalized;
        var trackSide = Vector3.Cross(Vector3.up, forward) * -pitWallSide;
        var edge = SamplePitRibbon(michiganBakedPits.road, MichiganFirstWallStation, -pitWallSide * width * .5f);
        // Offset the stack onto the grass side of the divider's nose so the pit lane keeps its full width.
        AddImpactBarrels("Michigan Turn 4 pit divider", edge, forward, trackSide,
            centerInset: 1.01f, baseHeight: _ => LevelOvalGroundElevation);
    }
}
