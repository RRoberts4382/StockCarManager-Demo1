using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string MichiganRecoveryResource = "Startup/MichiganGisV2Recovery";
    private const float MichiganRecoveryPitTransition = 32f;
    private bool UsesMichiganGisRecovery => michiganBakedPits != null;
    private float MichiganRecoveryGate => pitLengths[0] + .74f * pitLengths[1];

    [Serializable]
    private sealed class MichiganRecoveryData
    {
        public MichiganRecoveryBay[] routes;
        public Vector3[] pavement;
    }

    [Serializable]
    private sealed class MichiganRecoveryBay
    {
        public string name;
        public bool ambulance;
        public Vector3[] outbound, homebound;
    }

    private void AddMichiganRecovery()
    {
        var asset = Resources.Load<TextAsset>(MichiganRecoveryResource);
        var layout = asset == null ? null : JsonUtility.FromJson<MichiganRecoveryData>(asset.text);
        if (layout?.routes is not { Length: 23 } || layout.pavement is not { Length: > 0 } ||
            layout.pavement.Length % 3 != 0)
            throw new InvalidOperationException("Michigan requires twenty-two fitted tow bays and one ambulance bay.");

        Vector3[] vertices = Array.ConvertAll(layout.pavement, customLayout.ToTrackSpace);
        var triangles = new List<int>(vertices.Length);
        for (int i = 0; i < vertices.Length; i += 3)
            AddIndianapolisPavingFace(vertices, triangles, i, i + 1, i + 2);
        AddRoadMesh("Michigan recovery staging pavement", MakeMaterial(new Color32(73, 74, 77, 255)),
            vertices, triangles.ToArray());

        foreach (var bay in layout.routes)
        {
            if (bay == null || !ValidKansasRecoveryPath(bay.outbound) || !ValidKansasRecoveryPath(bay.homebound) ||
                (bay.outbound[0] - bay.homebound[^1]).sqrMagnitude > .0001f)
                throw new InvalidOperationException("A Michigan recovery bay is missing its fitted return path.");

            Vector3[] outbound = Array.ConvertAll(bay.outbound, customLayout.ToTrackSpace);
            Vector3[] homebound = Array.ConvertAll(bay.homebound, customLayout.ToTrackSpace);
            Vector3 direction = outbound[1] - outbound[0];
            bool parkedAmbulance = bay.ambulance && !AmbulanceResponseEnabled;
            var vehicle = CreateResponseVehicle(bay.name, outbound[0], Quaternion.LookRotation(direction, Vector3.up),
                bay.ambulance, parkedAmbulance);
            if (parkedAmbulance)
                continue;

            var access = new IowaTowPolyline();
            foreach (var point in outbound)
                access.Add(point, Vector3.up);
            float gateExit = MichiganRecoveryGate + 15f;
            Vector3 pit = SamplePacePitPoint(gateExit, 0f);
            access.Join(pit, (outbound[^1] - outbound[^2]).normalized * 16f, MichiganPitHeading(gateExit) * 21f);
            AppendMichiganRecoveryPit(access, gateExit, pitTraffic.RouteLength);
            AppendRecoveryPitTransition(access, pitTraffic.ExitDistance, MichiganRecoveryPitTransition, entering: false);
            var driven = access.Trip(null).Route;
            float apron = Mathf.Repeat(pitTraffic.ExitDistance + MichiganRecoveryPitTransition, lapLength);
            iowaResponseUnits.Add(new IowaResponseUnit(vehicle, 1, bay.ambulance, driven, apron, homebound));
        }
    }

    private float AppendMichiganResponseHome(IowaTowPolyline route, IowaResponseUnit unit, float start, float lane)
    {
        float entry = pitTraffic.EntryDistance;
        AppendIowaTowCourse(route, start, entry - MichiganRecoveryPitTransition, lane, KansasRecoveryRoadOffset);
        float arrival = route.Length;
        AppendRecoveryPitTransition(route, entry, MichiganRecoveryPitTransition, entering: true);
        float gateStart = MichiganRecoveryGate - 12f;
        AppendMichiganRecoveryPit(route, 0f, gateStart);
        Vector3[] road = unit.ReturnRoad;
        route.Join(road[0], MichiganPitHeading(gateStart) * 20f, (road[1] - road[0]).normalized * 14f);
        for (int i = 1; i < road.Length; i++)
            route.Add(road[i], Vector3.up);
        return arrival;
    }

    private void AppendMichiganRecoveryPit(IowaTowPolyline route, float start, float end)
    {
        int samples = Mathf.Max(1, Mathf.CeilToInt((end - start) / .75f));
        for (int i = 1; i <= samples; i++)
            route.Add(SamplePacePitPoint(Mathf.Lerp(start, end, i / (float)samples), 0f), Vector3.up);
    }

    private Vector3 MichiganPitHeading(float distance) =>
        (SamplePacePitPoint(distance + .5f, 0f) - SamplePacePitPoint(distance - .5f, 0f)).normalized;
}
