using System;
using System.IO;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float AceApronHandoffTaper = 8f;
    private const float AcePitExitBlendLength = 40f;
    private const float AceApronMergeLength = 46f;
    private const float AceApronStraightRun = 9f;
    private (float StartFraction, Vector3 Start, Vector3 StartTangent, Vector3 Across,
        Vector3 AcrossChange, Vector3 End, Vector3 EndTangent) acePitExitBlend;
    private AceApprovedLayout aceApprovedLayout;
    private bool UsesAceApprovedLayout => definition.id == AceSpeedwayTrackId && !importedTrackGeometry;

    [Serializable]
    private sealed class AceApprovedLayout
    {
        public AceWallPath[] walls;
        public TrackPitPoint[] gate;
        public AceInfieldPavementMesh[] pavementMeshes;
    }

    [Serializable]
    private sealed class AceWallPath
    {
        public string name;
        public TrackPitPoint[] points;
    }

    private AceApprovedLayout GetAceApprovedLayout()
    {
        if (aceApprovedLayout != null)
            return aceApprovedLayout;
        var asset = Resources.Load<TextAsset>("Startup/AceSpeedwayApprovedLayout");
        var layout = asset == null ? null : JsonUtility.FromJson<AceApprovedLayout>(asset.text);
        if (layout?.gate?.Length != 2 || layout.walls is not { Length: > 0 } ||
            layout.pavementMeshes is not { Length: > 0 })
            throw new InvalidDataException("Ace Speedway is missing its approved infield layout.");
        return aceApprovedLayout = layout;
    }

    private float AuthoredPitLaneScale(TrackPitSpline spline, float fan) =>
        Mathf.SmoothStep(0f, 1f, UsesAceSpeedwayLayout ? fan * spline.Length / AceApronHandoffTaper : fan);

    private void ConfigureAcePitExitBlend(TrackPitSpline spline, float exitStation, float startHeight, float endHeight)
    {
        float span = Mathf.Min(1f, AcePitExitBlendLength / pitLengths[2]);
        float start = 1f - span;
        const float probe = .002f;
        Vector3 center = Center(start, 0f);
        Vector3 tangent = Tangent(0f);
        pitExitTrackLane = ApronLane(exitStation);
        Vector3 apron = TrackPoint(exitStation, pitExitTrackLane, out _, out _);
        Vector3 apronTangent = (TrackPoint(exitStation + .25f, ApronLane(exitStation + .25f), out _, out _) -
            TrackPoint(exitStation - .25f, ApronLane(exitStation - .25f), out _, out _)).normalized * (span * pitLengths[2]);
        acePitExitBlend = (start, center, tangent, Center(start, 1f) - center,
            Tangent(1f) - tangent, apron, apronTangent);

        Vector3 Center(float fraction, float lane) => RawPitDrivingPosition(spline, fraction, lane, startHeight, endHeight);
        Vector3 Tangent(float lane) => (Center(start + probe, lane) - Center(start - probe, lane)) * (span / (2f * probe));
    }

    private Vector3 AcePitExitPosition(TrackPitSpline spline, float fraction, float lane, float startHeight, float endHeight)
    {
        var blend = acePitExitBlend;
        if (fraction <= blend.StartFraction)
            return RawPitDrivingPosition(spline, fraction, lane, startHeight, endHeight);

        return PitHermite(blend.Start + blend.Across * lane, blend.End,
            blend.StartTangent + blend.AcrossChange * lane, blend.EndTangent,
            Mathf.InverseLerp(blend.StartFraction, 1f, fraction));
    }

    private float AceApronExitTarget(int index, float distance, TrackPitTraffic.Car car)
    {
        if (!car.ApronMergeGranted)
        {
            if (distance > car.ApronMergeEnd - AceApronMergeLength)
                FindApronStraight(car, car.ApronMergeEnd + 5f);

            float mergeEnd = distance + AceApronMergeLength;
            float seconds = AceApronMergeLength / Mathf.Max(1f, SessionRun.CurrentSpeed(index)) + .5f;
            if (distance >= Mathf.Max(car.LastExit + AceApronStraightRun, car.ApronMergeStart) &&
                mergeEnd <= car.ApronMergeEnd && ApronGapClear(index, distance, seconds))
            {
                car.ApronMergeStart = distance;
                car.ApronMergeEnd = mergeEnd;
                car.ApronMergeGranted = true;
            }
        }
        return AceApronExitLane(distance, car);
    }

    private float AceApronExitLane(float distance, TrackPitTraffic.Car car)
    {
        float departure = ApronLane(distance);
        if (!car.ApronMergeGranted) return departure;
        float t = Mathf.InverseLerp(car.ApronMergeStart, car.ApronMergeEnd, distance);
        float blend = t * t * t * (10f + t * (-15f + 6f * t));
        return Mathf.LerpUnclamped(departure, LowestLane(distance), blend);
    }

    private void AddAceApprovedWallsAndGate(IndianapolisTerrainGrid terrain)
    {
        var layout = GetAceApprovedLayout();
        var concrete = MakeMaterial(new Color32(222, 223, 218, 255));
        const float halfWall = .14f;
        foreach (var path in layout.walls)
        {
            var line = Array.ConvertAll(path.points, AtGrade);
            var normals = new Vector3[line.Length];
            for (int i = 0; i < line.Length; i++)
            {
                Vector3 tangent = line[Mathf.Min(i + 1, line.Length - 1)] - line[Mathf.Max(0, i - 1)];
                normals[i] = Vector3.Cross(Vector3.up, tangent).normalized;
            }
            for (int i = 0; i < line.Length; i++)
                line[i] -= normals[i] * halfWall;
            AddIndianapolisWall(path.name, concrete, line, normals, 2f * halfWall, -.09f, .82f, loop: false);
        }

        AddAceServiceGate("Ace inner backstretch gate", AtGrade(layout.gate[0]), AtGrade(layout.gate[1]));

        Vector3 AtGrade(TrackPitPoint point) => customLayout.ToTrackSpace(
            new Vector3(point.x, terrain.HeightAt(point.x, point.z), point.z));
    }

    private void AddAceServiceGate(string name, Vector3 start, Vector3 end)
    {
        var steel = MakeMaterial(new Color32(136, 141, 139, 255));
        Vector3 direction = Vector3.ProjectOnPlane(end - start, Vector3.up).normalized;
        Vector3 across = Vector3.Cross(Vector3.up, direction);
        Vector3[] sides = { across, across };
        for (int leaf = 0; leaf < 2; leaf++)
        {
            float first = leaf == 0 ? .015f : .502f;
            float last = leaf == 0 ? .498f : .985f;
            Vector3 a = Vector3.Lerp(start, end, first) - across * .025f;
            Vector3 b = Vector3.Lerp(start, end, last) - across * .025f;
            for (int rail = 0; rail < 3; rail++)
            {
                float height = .28f + rail * .34f;
                AddIndianapolisWall($"{name} leaf {leaf + 1} rail {rail + 1}",
                    steel, new[] { a, b }, sides, .05f, height, height + .06f, loop: false);
            }
            for (int bar = 0; bar < 6; bar++)
                AddPost($"{name} leaf {leaf + 1} bar {bar + 1}", Vector3.Lerp(a, b, bar / 5f), .05f, .27f, 1.02f);
        }
        AddPost($"{name} first post", start, .15f, -.08f, 1.15f);
        AddPost($"{name} second post", end, .15f, -.08f, 1.15f);

        void AddPost(string postName, Vector3 center, float width, float bottom, float top)
        {
            float half = width * .5f;
            Vector3 edge = center - across * half;
            AddIndianapolisWall(postName, steel, new[] { edge - direction * half, edge + direction * half },
                sides, width, bottom, top, loop: false);
        }
    }
}
