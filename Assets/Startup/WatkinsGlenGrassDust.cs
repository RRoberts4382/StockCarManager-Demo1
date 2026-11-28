using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float WatkinsDustCellSize = 12f;
    private Dictionary<Vector2Int, List<WatkinsDustTriangle>> watkinsDustPavement;
    private ParticleSystem watkinsGrassDust;

    private void EmitWatkinsGrassDust(int index, TrackPitTraffic.Car traffic)
    {
        if (!UsesWatkinsGlenGeometry || traffic?.InPit == true || traffic?.ApronEntryActive == true ||
            traffic?.ApronExitActive == true || traffic?.InGarage == true || (raceStart != null && !raceReleased))
            return;

        float speed = SessionRun.CurrentSpeed(index);
        if (crashes[index].Active)
            speed = new Vector2(crashes[index].ForwardSpeed, crashes[index].SideSpeed).magnitude;
        if (speed < 4f)
            return;

        float station = traffic?.TrackDistance ?? sessionDistances[index];
        float lane = crashes[index].Active ? crashes[index].Lane : drivingLanes[index];
        // Only near-edge cars need the exact tire footprint query. The paved
        // lookup includes kerbs and runoff that are outside the nominal width.
        if (Mathf.Abs(lane) < RoadWidths(station).x * .5f - 2.1f)
            return;

        watkinsDustPavement ??= BuildWatkinsDustPavement();
        if (watkinsDustPavement.Count == 0)
            return;
        var car = cars[index];
        for (int side = -1; side <= 1; side += 2)
        {
            var contact = raceWheels[index]?.TireContact(false, side) ??
                new Vector3(side * FormationHalfWheelTrack, 0f, -RearAxleHeading.CenterToRearAxle);
            Vector3 point = transform.InverseTransformPoint(car.TransformPoint(contact));
            Vector2 plan = new Vector2(point.x, point.z);
            if (watkinsDustPavement.TryGetValue(WatkinsDustCell(plan), out var triangles) &&
                triangles.Exists(triangle => triangle.Contains(plan)))
                continue;

            point.y = WatkinsInfieldTerrainHeight(point) + .08f;
            float load = Mathf.InverseLerp(4f, 50f, speed);
            Vector3 drift = Vector3.up * Mathf.Lerp(.8f, 1.9f, load) -
                car.forward * Mathf.Lerp(.8f, 2.5f, load) + car.right * (side * .34f);
            EmitTrackSmoke(ref watkinsGrassDust, "Watkins Glen grass dust", transform.TransformPoint(point), drift,
                new Color(.68f, .56f, .38f, Mathf.Lerp(.23f, .46f, load)), false,
                Mathf.Lerp(.70f, 1.32f, load));
        }
    }

    private Dictionary<Vector2Int, List<WatkinsDustTriangle>> BuildWatkinsDustPavement()
    {
        var result = new Dictionary<Vector2Int, List<WatkinsDustTriangle>>();
        foreach (var filter in GetComponentsInChildren<MeshFilter>())
        {
            string label = filter.name;
            if (label is not ("Road surface" or "Flat apron" or "Pit road" or "Pit entrance" or "Pit exit" or
                "Paved pit entry gap" or "Watkins Glen infield asphalt" or "Alternate course asphalt" or
                "Watkins Glen red kerbs" or "Watkins Glen blue kerbs" or "Watkins Glen yellow kerbs") &&
                !label.StartsWith("Watkins Glen asphalt runoff ", StringComparison.Ordinal) &&
                !label.StartsWith("Inner Loop bypass asphalt", StringComparison.Ordinal))
                continue;
            var mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable)
                continue;

            Matrix4x4 toLocal = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var vertices = mesh.vertices;
            var projected = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var point = toLocal.MultiplyPoint3x4(vertices[i]);
                projected[i] = new Vector2(point.x, point.z);
            }
            var faces = mesh.triangles;
            for (int i = 0; i < faces.Length; i += 3)
            {
                Vector2 a = projected[faces[i]], b = projected[faces[i + 1]], c = projected[faces[i + 2]];
                if (Mathf.Abs(WatkinsDustTriangle.Cross(b - a, c - a)) < .0001f)
                    continue;
                var from = WatkinsDustCell(Vector2.Min(a, Vector2.Min(b, c)));
                var to = WatkinsDustCell(Vector2.Max(a, Vector2.Max(b, c)));
                var triangle = new WatkinsDustTriangle(a, b, c);
                for (int x = from.x; x <= to.x; x++)
                for (int z = from.y; z <= to.y; z++)
                {
                    var cell = new Vector2Int(x, z);
                    if (!result.TryGetValue(cell, out var bucket))
                        result.Add(cell, bucket = new List<WatkinsDustTriangle>());
                    bucket.Add(triangle);
                }
            }
        }
        return result;
    }

    private static Vector2Int WatkinsDustCell(Vector2 point) =>
        new(Mathf.FloorToInt(point.x / WatkinsDustCellSize), Mathf.FloorToInt(point.y / WatkinsDustCellSize));

    private readonly struct WatkinsDustTriangle
    {
        private readonly Vector2 a, b, c;

        public WatkinsDustTriangle(Vector2 a, Vector2 b, Vector2 c) => (this.a, this.b, this.c) = (a, b, c);
        public static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        public bool Contains(Vector2 p)
        {
            float ab = Cross(b - a, p - a), bc = Cross(c - b, p - b), ca = Cross(a - c, p - c);
            return (ab >= -.01f && bc >= -.01f && ca >= -.01f) ||
                (ab <= .01f && bc <= .01f && ca <= .01f);
        }
    }
}
