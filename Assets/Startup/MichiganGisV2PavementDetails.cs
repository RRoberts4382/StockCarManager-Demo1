using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private readonly List<float> michiganPitCrossStripeStations = new();

    private bool MichiganPitDashHasCrossStripeClearance(float station, float length)
    {
        foreach (float cross in michiganPitCrossStripeStations)
            if (station < cross + .85f && station + length > cross - .85f)
                return false;
        return true;
    }

    private void AddMichiganPavementDetails(Material white)
    {
        float finish = definition.StartFinishFraction * lapLength;
        var black = MakeMaterial(new Color32(15, 14, 13, 255));
        var orange = MakeMaterial(new Color32(255, 97, 9, 255));
        var yellow = MakeMaterial(new Color32(237, 185, 34, 255));
        Vector3 center = TrackPoint(finish, 0f, out Vector3 raceForward, out _);

        var apronFace = new[] { OnApron(finish - .18f, 0f), OnApron(finish - .18f, 1f),
            OnApron(finish + .18f, 0f), OnApron(finish + .18f, 1f) };
        AddQuad("Michigan apron start finish stripe", white, apronFace);

        float halfPit = definition.pitRoad.widthMeters * .5f;
        AddQuad("Michigan pit road start finish stripe", white,
            new[] { OnPitFinish(-.18f, -halfPit), OnPitFinish(-.18f, halfPit),
                OnPitFinish(.18f, -halfPit), OnPitFinish(.18f, halfPit) });

        // Visual timing stripes are evenly fitted on either side of the central exclusion.
        float seam = PitFinishStation(0f, 0f);
        michiganPitCrossStripeStations.Clear();
        michiganPitCrossStripeStations.Add(seam);
        for (int side = -1; side <= 1; side += 2)
            for (float station = seam + side * 60.96f;
                station > pitTraffic.RoadStart + 2f && station < pitTraffic.RoadEnd - 2f;
                station += side * 60.96f)
            {
                michiganPitCrossStripeStations.Add(station);
                AddQuad("Michigan pit timing stripe", white, new[]
                {
                    PitPoint(station - .18f, -halfPit), PitPoint(station - .18f, halfPit),
                    PitPoint(station + .18f, -halfPit), PitPoint(station + .18f, halfPit)
                });
            }

        AddConnectorStripe("Michigan pit entry inner yellow", michiganBakedPits.entry);
        AddConnectorStripe("Michigan pit exit inner yellow", michiganBakedPits.exit);

        float cone = finish + 15.24f;
        // The tip faces oncoming traffic. The downstream rectangle is separate.
        Vector2 tip = new(0f, -.88f);
        Vector2 left = new(-.74f, .33f);
        Vector2 right = new(.74f, .33f);
        Stroke(black, "Michigan choose cone outline", tip, left, .29f, .026f);
        Stroke(black, "Michigan choose cone outline", tip, right, .29f, .026f);
        Stroke(black, "Michigan choose cone outline rectangle", new Vector2(-.38f, .61f),
            new Vector2(.38f, .61f), .30f, .026f);
        Stroke(orange, "Michigan choose cone orange", tip, left * .96f, .17f, .029f);
        Stroke(orange, "Michigan choose cone orange", tip, right * .96f, .17f, .029f);
        Stroke(orange, "Michigan choose cone orange rectangle", new Vector2(-.32f, .61f),
            new Vector2(.32f, .61f), .19f, .029f);

        Vector3 OnApron(float station, float across)
        {
            Vector2 width = RoadWidths(station);
            return TrackPoint(station, customLayout.InsideSign * (width.x * .5f + width.y * across), out _, out _) +
                Vector3.up * .02f;
        }

        Vector3 PitPoint(float station, float lane) => SamplePacePitPoint(station, lane) + Vector3.up * .02f;
        Vector3 OnPitFinish(float along, float lane) => PitPoint(PitFinishStation(along, lane), lane);

        float PitFinishStation(float along, float lane)
        {
            float low = pitTraffic.RoadStart, high = pitTraffic.RoadEnd;
            for (int i = 0; i < 20; i++)
            {
                float station = (low + high) * .5f;
                if (Vector3.Dot(SamplePacePitPoint(station, lane) - center, raceForward) < along)
                    low = station;
                else
                    high = station;
            }
            return (low + high) * .5f;
        }

        void AddConnectorStripe(string name, Vector3[] ribbon)
        {
            var edge = new Vector3[michiganBakedPits.rows];
            var inset = new Vector3[edge.Length];
            float inside = pitWallSide * halfPit;
            for (int row = 0; row < edge.Length; row++)
            {
                float fraction = row / (float)(edge.Length - 1);
                edge[row] = SamplePitRibbon(ribbon, fraction, inside - pitWallSide * .10f) + Vector3.up * .020f;
                inset[row] = SamplePitRibbon(ribbon, fraction, inside - pitWallSide * .23f) + Vector3.up * .020f;
            }
            AddIndianapolisStrip(name, yellow, edge, inset, false, castShadows: false);
        }

        void Stroke(Material material, string name, Vector2 from, Vector2 to, float width, float lift)
        {
            Vector2 direction = (to - from).normalized;
            Vector2 side = new Vector2(direction.y, -direction.x) * (width * .5f);
            AddQuad(name, material, new[] { Project(from - side), Project(from + side),
                Project(to - side), Project(to + side) });
            Vector3 Project(Vector2 point) =>
                TrackPoint(cone + point.y, point.x, out _, out _) + Vector3.up * lift;
        }

        void AddQuad(string name, Material material, Vector3[] vertices)
        {
            var faces = new List<int>(6);
            AddIndianapolisPavingFace(vertices, faces, 0, 2, 1);
            AddIndianapolisPavingFace(vertices, faces, 1, 2, 3);
            AddRoadMesh(name, material, vertices, faces.ToArray(), castShadows: false);
        }
    }
}
