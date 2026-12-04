using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class RichmondGisAttendanceLayout
    {
        public float seatHeight;
        public KansasGisImportedSeatStrip[] strips;
        public BakedStandingSpectator[] standing;
        public BakedWalkingSpectator[] walking;
    }

    private TalladegaPaving richmondGisDetailGround;

    private float RichmondGisGroundHeight(Vector3 point) =>
        richmondGisDetailGround?.SurfaceHeight(point, LevelOvalGroundElevation - RichmondGisGrassSurfaceClearance)
        ?? LevelOvalGroundElevation - RichmondGisGrassSurfaceClearance;

    private void AddRichmondGisGrounds()
    {
        var venue = transform.Find(RichmondGisBakedVenueName);
        var outdoors = Resources.Load<TextAsset>("Startup/RichmondGisGrounds");
        var stands = Resources.Load<TextAsset>("Startup/RichmondGisGrandstandAttendance");
        if (venue == null || outdoors == null || stands == null || grandstandScenery == null)
        {
            Debug.LogError("Richmond's combined grounds require the baked venue and fitted placement assets.", this);
            return;
        }

        richmondGisDetailGround = new TalladegaPaving();
        foreach (var filter in venue.GetComponentsInChildren<MeshFilter>())
        {
            string name = filter.name;
            if (name is "Richmond graded exterior" or "Richmond team parking hardstand" or
                "Richmond garage and FanGrounds hardstand" or "Richmond utility hardstand" ||
                name.StartsWith("Richmond infield asphalt ", StringComparison.Ordinal) ||
                name.EndsWith(" walkway", StringComparison.Ordinal))
                richmondGisDetailGround.Add(filter.sharedMesh, transform.worldToLocalMatrix * filter.transform.localToWorldMatrix);
        }

        var placement = JsonUtility.FromJson<DaytonaDetailLayout>(outdoors.text);
        var seating = JsonUtility.FromJson<RichmondGisAttendanceLayout>(stands.text);
        if (placement?.campers is not { Length: > 0 } || seating?.strips is not { Length: > 0 })
        {
            Debug.LogError("Richmond's fitted camping or grandstand placements are missing.", this);
            return;
        }

        var attendance = grandstandScenery.AddComponent<GrandstandAttendance>();
        attendance.DetailedSpectatorCamera = raceCamera;
        attendance.RegisterImportedSeats = () =>
        {
            foreach (var strip in seating.strips)
            {
                Vector3 start = customLayout.ToTrackSpace(strip.start);
                Vector3 end = customLayout.ToTrackSpace(strip.end);
                float length = (end - start).magnitude;
                float spacing = length / (strip.count - 1);
                var seats = new GrandstandMeshBuilder.SeatStrip(
                    new Vector3(-.5f * length, seating.seatHeight, 0f), strip.count, spacing);
                attendance.Register($"Richmond grandstand section {strip.section:00}", seats, start, end,
                    -strip.forwardStart, -strip.forwardEnd, length);
            }
        };
        QueueBakedFans(seating.standing, seating.walking);
        BuildIowaFans(grandstandScenery.transform, "Richmond grandstand");
        AddOvalOutdoorDetails(placement, RichmondGisGroundHeight, "Richmond", 49049, rearRvBanners: true);
    }
}
