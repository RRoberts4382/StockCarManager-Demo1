using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private DaytonaDetailSite[] michiganSupplierSites;
    private readonly Material[] michiganAwningCanvas = new Material[3];
    private string michiganSupplierSeries;
    private Transform michiganSuppliers;

    private static readonly string[] MichiganSupplierBrands =
        { "sunspoke-wheels", "cedar-crest-fuel", "gritbeak-tools", "trailcap-supply" };

    private void AddMichiganSupportHaulers(string seriesId)
    {
        if (michiganSupplierSites is not { Length: > 0 })
            return;
        string series = string.IsNullOrWhiteSpace(seriesId) ? "nascar-cup" : seriesId;
        if (michiganSuppliers != null && michiganSupplierSeries == series)
            return;
        if (michiganSuppliers != null)
        {
            michiganSuppliers.gameObject.SetActive(false);
            Destroy(michiganSuppliers.gameObject);
        }
        michiganSupplierSeries = series;
        michiganSuppliers = CreateObject("Michigan series and supplier transporters", transform).transform;
        AddOvalSupportHaulers(michiganSupplierSites, "Michigan", series, MichiganSupplierBrands, michiganSuppliers);
    }

    private void AddMichiganHaulerPavement(Material asphalt)
    {
        var data = Resources.Load<TextAsset>("Startup/MichiganGisV2HaulerPavement");
        var lot = data == null ? null : JsonUtility.FromJson<MichiganPavement>(data.text);
        if (lot?.points == null || lot.triangles == null)
            throw new System.InvalidOperationException("Michigan is missing its hauler parking asphalt.");
        var vertices = System.Array.ConvertAll(lot.points,
            point => customLayout.ToTrackSpace(new Vector3(point.x, LevelOvalGroundElevation, point.z)));
        AddRoadMesh(lot.name, asphalt, vertices, lot.triangles, castShadows: false);
    }

    private void FitMichiganRv(Transform rv, IowaRvMesh campsite, Material deckMaterial, int seed,
        bool allowPlatform, bool furnishGround)
    {
        var lod = rv.GetComponent<LODGroup>();
        if (lod == null || lod.GetLODs().Length == 0)
            return;
        Bounds body = default;
        Bounds roof = default;
        bool started = false;
        float roofArea = 0f;
        foreach (var renderer in lod.GetLODs()[0].renderers)
        {
            var bounds = HaulerBounds(renderer, rv);
            if (started)
                body.Encapsulate(bounds);
            else
            {
                body = bounds;
                started = true;
            }
            float area = bounds.size.x * bounds.size.z;
            if (bounds.max.y > 2.45f && bounds.size.x >= 1.75f && area > roofArea)
            {
                roof = bounds;
                roofArea = area;
            }
        }
        rv.localPosition += Vector3.up * -body.min.y;
        Vector3 position = rv.localPosition;
        Quaternion heading = rv.localRotation;
        AddTrackFacingRvBanner("Michigan", new IowaParkingSpace(position, heading, body.extents.x, -body.min.z),
            new Bounds(new Vector3(body.center.x, body.center.y, body.min.z - .025f),
                new Vector3(body.size.x * .88f, body.size.y * .63f, .02f)), seed);

        if (furnishGround)
        {
            float side = seed % 2 == 0 ? 1f : -1f;
            Vector3 sideSpace = position + heading * new Vector3(side * 1.90f, 0f, -.70f);
            sideSpace.y = LevelOvalGroundElevation;
            Quaternion seatHeading = heading * Quaternion.Euler(0f, side * -70f, 0f);
            if (seed % 4 != 0)
                campsite.AddLawnChair(sideSpace, seatHeading, 4 + seed % 4);
            if (seed % 4 == 1)
                campsite.AddGrill(sideSpace + heading * Vector3.forward * 1.45f, heading, seed % 3 == 1);
            if (seed % 11 == 0)
                QueueIowaStandingFan(sideSpace + heading * Vector3.forward * 1.8f,
                    heading * Vector3.forward, seed + 17700);
            if (seed % 7 == 0)
            {
                int tint = seed % 3;
                if (michiganAwningCanvas[tint] == null)
                    michiganAwningCanvas[tint] = MakeMaterial(tint switch
                    {
                        0 => new Color32(44, 92, 139, 255),
                        1 => new Color32(171, 112, 54, 255),
                        _ => new Color32(93, 119, 99, 255)
                    });
                float canopyHeight = Mathf.Clamp(body.max.y - .44f, 1.94f, 2.56f);
                float canopyX = side * 1.94f;
                Box("RV canvas awning", rv, new Vector3(canopyX, body.min.y + canopyHeight, -.08f),
                    new Vector3(1.36f, .055f, 3.40f), michiganAwningCanvas[tint]);
                for (int end = -1; end <= 1; end += 2)
                    Box("Awning support", rv,
                        new Vector3(canopyX + side * .63f, body.min.y + canopyHeight * .5f, -.08f + end * 1.61f),
                        new Vector3(.055f, canopyHeight, .055f), deckMaterial);
            }
        }

        if (!allowPlatform || roofArea == 0f)
            return;

        float trackStation = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, position);
        Vector3 trackward = Vector3.ProjectOnPlane(customLayout.Sample(trackStation, out _, out _) - position, Vector3.up).normalized;
        float viewingEnd = Vector3.Dot(heading * Vector3.back, trackward) >= 0f ? -1f : 1f;
        Vector3 localDeck = new Vector3(roof.center.x, roof.max.y + .08f,
            roof.center.z + viewingEnd * Mathf.Max(0f, roof.extents.z - 1.28f));
        Vector3 deck = position + heading * localDeck;
        Box("Michigan RV spectator platform", rv, localDeck, new Vector3(2f, .16f, 2.1f), deckMaterial);
        var guardrail = new IowaPitWorkMesh();
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 Rail(float z) => localDeck + new Vector3(side * .94f, .82f, z);
            for (int z = -1; z <= 1; z += 2)
                guardrail.Cylinder(Rail(z) - Vector3.up * .74f, Rail(z), .025f, .025f, IowaPitWorkMesh.Part.Metal);
            guardrail.Cylinder(Rail(-1f), Rail(1f), .025f, .025f, IowaPitWorkMesh.Part.Metal);
        }
        IowaFlagStandMesh("Michigan RV platform railings", rv, guardrail, deckMaterial);

        Vector3 top = deck + Vector3.up * .08f;
        Vector3 chair = top + heading * new Vector3(-.48f, 0f, -.08f);
        Vector3 standing = top + heading * new Vector3(.47f, 0f, .10f);
        campsite.AddLawnChair(chair, Quaternion.LookRotation(trackward), 4 + seed % 4);
        QueueIowaStandingFan(chair, trackward, seed + 15500, seatHeight: .44f, rooftop: true);
        QueueIowaStandingFan(standing, trackward, seed + 16500, rooftop: true);

        if (seed % 2 != 0)
            return;
        Quaternion flagHeading = Quaternion.LookRotation(-trackward, Vector3.up);
        Vector3 flagRight = flagHeading * Vector3.right;
        Vector3 foot = top + heading * new Vector3(.84f, 0f, -.71f);
        Box("Michigan team flagpole", rv, Quaternion.Inverse(heading) * (foot - position) + Vector3.up * .60f,
            new Vector3(.036f, 1.2f, .036f), deckMaterial);
        var space = new IowaParkingSpace(foot - flagRight * .39f, flagHeading, .40f, .04f);
        var panel = new Bounds(new Vector3(0f, .94f, 0f), new Vector3(.85f, .52f, .04f));
        int favorite = new System.Random(50027 + seed).Next(0, 400);
        AddTrackFacingRvBanner("Michigan", space, panel, favorite, "Michigan RV rooftop team flag");
    }

    private Mesh michiganPitLaneDashes;

    private void UpdateMichiganPitLaneDashes()
    {
        float? divider = pitTraffic.PitTravelLaneDivider;
        if (divider == null)
        {
            if (michiganPitLaneDashes != null)
                michiganPitLaneDashes.Clear();
            return;
        }

        if (michiganPitLaneDashes == null)
        {
            michiganPitLaneDashes = new Mesh { name = "Michigan pit travel-lane dashes" };
            roadMeshes.Add(michiganPitLaneDashes);
            var paint = CreateObject(michiganPitLaneDashes.name, transform);
            paint.AddComponent<MeshFilter>().sharedMesh = michiganPitLaneDashes;
            var renderer = paint.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = MakeMaterial(new Color32(238, 237, 226, 255));
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        const float pitch = 7.62f;
        const float length = 2.44f;
        const float halfWidth = .052f;
        var vertices = new List<Vector3>();
        var faces = new List<int>();
        for (float station = pitTraffic.RoadStart + 2.2f; station + length < pitTraffic.RoadEnd - 2.2f; station += pitch)
        {
            if (!MichiganPitDashHasCrossStripeClearance(station, length))
                continue;
            int i = vertices.Count;
            vertices.Add(At(station, -halfWidth));
            vertices.Add(At(station, halfWidth));
            vertices.Add(At(station + length, -halfWidth));
            vertices.Add(At(station + length, halfWidth));
            AddIndianapolisPavingFace(vertices, faces, i, i + 2, i + 1);
            AddIndianapolisPavingFace(vertices, faces, i + 1, i + 2, i + 3);
        }
        michiganPitLaneDashes.Clear();
        michiganPitLaneDashes.SetVertices(vertices);
        michiganPitLaneDashes.SetTriangles(faces, 0);
        michiganPitLaneDashes.RecalculateNormals();

        Vector3 At(float station, float offset) =>
            SamplePacePitPoint(station, divider.Value + offset) + Vector3.up * .020f;
    }
}
