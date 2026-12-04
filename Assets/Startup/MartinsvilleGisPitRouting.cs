using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float MartinsvilleApronHoldMeters = 11f;
    private const float MartinsvilleApronMergeMeters = 42f;
    private const float MartinsvillePreferredLineRejoinMeters = 130f;
    private const float MartinsvilleApronSpeed = 40f * TrackDefinition.MetersPerMile / 3600f;

    private MartinsvillePitPath martinsvillePitPath;
    private MartinsvillePitShoulder martinsvillePitShoulder;

    private float PrototypeApronSpeedLimit =>
        UsesMartinsvilleGisPrototype ? MartinsvilleApronSpeed : PrototypeApronSpeed;

    private bool TrySampleMartinsvillePitDrivingPosition(TrackPitSpline spline, float fraction, float lane,
        Vector3[] ribbon, out Vector3 position)
    {
        position = default;
        if (fraction <= 0f || fraction >= 1f || pitRoute is not { Length: 3 } || pitLengths is not { Length: 3 })
            return false;

        int section = System.Array.IndexOf(pitRoute, spline);
        if (section < 0) return false;
        if (martinsvillePitPath?.Route != pitRoute)
        {
            var ribbons = new Vector3[pitRoute.Length][];
            for (int i = 0; i < pitRoute.Length; i++)
            {
                if (pitLengths[i] <= 0f || !prototypePitRibbons.TryGetValue(pitRoute[i], out ribbons[i]))
                    return false;
            }
            martinsvillePitPath = new MartinsvillePitPath(pitRoute, pitLengths, ribbons);
        }

        float row = fraction * PitRibbonSegments;
        int lower = Mathf.Min((int)row, PitRibbonSegments - 1);
        float column = .5f + lane / definition.pitRoad.widthMeters;
        float t = row - lower;
        if (section == 1 && column < 0f && martinsvillePitShoulder != null)
        {
            // Continue the same pit-road spline into the paved stall shoulder.
            // Only accept off-ribbon points supported by the imported asphalt.
            Vector2 shoulder = martinsvillePitPath.Sample(section, lower, t, column);
            if (martinsvillePitShoulder.TryGetHeight(shoulder, out float shoulderHeight))
            {
                position = new Vector3(shoulder.x, shoulderHeight, shoulder.y);
                return true;
            }
        }

        float across = Mathf.Clamp01(column);
        Vector2 plan = martinsvillePitPath.Sample(section, lower, t, across);
        int strip = Mathf.Min((int)(across * PitConnectorStrips), PitConnectorStrips - 1);
        if (!TryMartinsvillePitRibbonHeight(ribbon, plan, lower, strip, out float height))
            return false;

        position = new Vector3(plan.x, height, plan.y);
        return true;
    }

    private static bool TryMartinsvillePitRibbonHeight(Vector3[] ribbon, Vector2 plan,
        int row, int strip, out float height)
    {
        // The continuous path can cross into neighboring triangles. Project onto the
        // actual pavement so its bank and grade still set the car's height.
        if (TryCell(row, strip, out height)) return true;
        for (int nearRow = Mathf.Max(0, row - 1); nearRow <= Mathf.Min(PitRibbonSegments - 1, row + 1); nearRow++)
        {
            for (int nearStrip = 0; nearStrip < PitConnectorStrips; nearStrip++)
            {
                if (TryCell(nearRow, nearStrip, out height)) return true;
            }
        }
        return false;

        bool TryCell(int cellRow, int cellStrip, out float grade)
        {
            const int stride = PitConnectorStrips + 1;
            int index = cellRow * stride + cellStrip;
            Vector3 a = ribbon[index];
            Vector3 b = ribbon[index + stride];
            Vector3 c = ribbon[index + 1];
            Vector3 d = ribbon[index + stride + 1];
            return TryMartinsvillePitTriangleHeight(plan, a, b, c, out grade) ||
                TryMartinsvillePitTriangleHeight(plan, d, c, b, out grade);
        }
    }

    private static bool TryMartinsvillePitTriangleHeight(Vector2 plan, Vector3 a, Vector3 b, Vector3 c, out float height)
    {
        height = 0f;
        Vector3 ab = b - a;
        Vector3 ac = c - a;
        float determinant = ab.x * ac.z - ab.z * ac.x;
        if (Mathf.Abs(determinant) < .00000001f) return false;

        float x = plan.x - a.x;
        float z = plan.y - a.z;
        float u = (x * ac.z - z * ac.x) / determinant;
        float v = (ab.x * z - ab.z * x) / determinant;
        const float tolerance = .0001f;
        if (u < -tolerance || v < -tolerance || u + v > 1f + tolerance) return false;

        height = a.y + u * ab.y + v * ac.y;
        return true;
    }

    private sealed class MartinsvillePitShoulder
    {
        private const float CellSize = 4f;
        private readonly List<(Vector3 A, Vector3 B, Vector3 C)> triangles = new();
        private readonly Dictionary<Vector2Int, List<int>> cells = new();

        internal void Add(MeshRenderer renderer, Transform track)
        {
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            Matrix4x4 toTrack = track.worldToLocalMatrix * renderer.localToWorldMatrix;
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = toTrack.MultiplyPoint3x4(vertices[i]);

            var indices = mesh.triangles;
            for (int i = 0; i < indices.Length; i += 3)
            {
                Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
                int minX = Cell(Mathf.Min(a.x, b.x, c.x)), maxX = Cell(Mathf.Max(a.x, b.x, c.x));
                int minZ = Cell(Mathf.Min(a.z, b.z, c.z)), maxZ = Cell(Mathf.Max(a.z, b.z, c.z));
                int triangleIndex = triangles.Count;
                triangles.Add((a, b, c));
                for (int x = minX; x <= maxX; x++)
                {
                    for (int z = minZ; z <= maxZ; z++)
                    {
                        var cell = new Vector2Int(x, z);
                        if (!cells.TryGetValue(cell, out var members))
                        {
                            members = new List<int>();
                            cells.Add(cell, members);
                        }
                        members.Add(triangleIndex);
                    }
                }
            }
        }

        internal bool TryGetHeight(Vector2 plan, out float height)
        {
            height = float.NegativeInfinity;
            var cell = new Vector2Int(Cell(plan.x), Cell(plan.y));
            if (!cells.TryGetValue(cell, out var members))
                return false;

            foreach (int index in members)
            {
                var (a, b, c) = triangles[index];
                if (TryMartinsvillePitTriangleHeight(plan, a, b, c, out float grade))
                    height = Mathf.Max(height, grade);
            }
            return float.IsFinite(height);
        }

        private static int Cell(float position) => Mathf.FloorToInt(position / CellSize);
    }

    private sealed class MartinsvillePitPath
    {
        private readonly float[] spans;
        private readonly Vector2[] left, right, leftSecond, rightSecond;

        internal TrackPitSpline[] Route { get; }

        internal MartinsvillePitPath(TrackPitSpline[] route, float[] lengths, Vector3[][] ribbons)
        {
            Route = route;
            spans = new float[route.Length * PitRibbonSegments];
            left = new Vector2[spans.Length + 1];
            right = new Vector2[left.Length];
            const int stride = PitConnectorStrips + 1;
            for (int section = 0; section < route.Length; section++)
            {
                // The speed-limit stripes share knots with the neighboring sections.
                // Fit in physical meters so their different row spacing does not bend the joins.
                for (int row = 0; row <= PitRibbonSegments; row++)
                {
                    int index = section * PitRibbonSegments + row;
                    if (row < PitRibbonSegments) spans[index] = lengths[section] / PitRibbonSegments;
                    Vector3 first = ribbons[section][row * stride];
                    Vector3 last = ribbons[section][row * stride + PitConnectorStrips];
                    left[index] = new Vector2(first.x, first.z);
                    right[index] = new Vector2(last.x, last.z);
                }
            }
            leftSecond = NaturalSecondDerivatives(left);
            rightSecond = NaturalSecondDerivatives(right);
        }

        internal Vector2 Sample(int section, int row, float t, float across)
        {
            int index = section * PitRibbonSegments + row;
            float a = 1f - t;
            float spanSquaredOverSix = spans[index] * spans[index] / 6f;
            float leftWeight = (a * a * a - a) * spanSquaredOverSix;
            float rightWeight = (t * t * t - t) * spanSquaredOverSix;
            return Vector2.LerpUnclamped(Edge(left, leftSecond), Edge(right, rightSecond), across);

            Vector2 Edge(Vector2[] knots, Vector2[] second) =>
                a * knots[index] + t * knots[index + 1] + leftWeight * second[index] + rightWeight * second[index + 1];
        }

        private Vector2[] NaturalSecondDerivatives(Vector2[] knots)
        {
            // Solve the tridiagonal cubic-spline system once per ribbon edge with
            // zero second derivative at the open apron tips.
            var upper = new float[knots.Length];
            var second = new Vector2[knots.Length];
            for (int i = 1; i < knots.Length - 1; i++)
            {
                float previousSpan = spans[i - 1];
                float nextSpan = spans[i];
                float diagonal = 2f * (previousSpan + nextSpan) - previousSpan * upper[i - 1];
                Vector2 previousSlope = (knots[i] - knots[i - 1]) / previousSpan;
                Vector2 nextSlope = (knots[i + 1] - knots[i]) / nextSpan;
                upper[i] = nextSpan / diagonal;
                second[i] = (6f * (nextSlope - previousSlope) - previousSpan * second[i - 1]) / diagonal;
            }
            for (int i = knots.Length - 2; i > 0; i--)
                second[i] -= upper[i] * second[i + 1];
            return second;
        }
    }

    private float MartinsvilleApronExitTarget(int index, float distance, TrackPitTraffic.Car car)
    {
        // Hold the handoff lane while waiting for a gap in the lowest racing lane.
        float departure = pitExitTrackLane;
        if (!car.ApronMergeGranted)
        {
            float end = distance + MartinsvilleApronMergeMeters;
            float speed = Mathf.Max(7f, SessionRun.CurrentSpeed(index));
            float gapHorizon = MartinsvilleApronMergeMeters / speed + .75f;
            if (distance < car.ApronMergeStart || end > car.ApronMergeEnd ||
                !ApronGapClear(index, distance, gapHorizon))
                return departure;

            car.ApronMergeStart = distance;
            car.ApronMergeEnd = end;
            car.ApronMergeGranted = true;
        }

        float blend = QuinticPitBlend((distance - car.ApronMergeStart) / MartinsvilleApronMergeMeters);
        return Mathf.Lerp(departure, LowestLane(distance), blend);
    }

    private float MartinsvillePreferredLineRejoinLane(float distance, TrackPitTraffic.Car car, float lane)
    {
        // Fade the traffic controller's target from the receiving lane. The
        // usual traffic and swept checks still decide how far the car may move.
        float t = (distance - car.ApronMergeEnd) / MartinsvillePreferredLineRejoinMeters;
        return Mathf.Lerp(LowestLane(distance), lane, QuinticPitBlend(t));
    }

    private static float QuinticPitBlend(float progress)
    {
        float t = Mathf.Clamp01(progress);
        return t * t * t * (10f + t * (-15f + 6f * t));
    }
}
