using UnityEngine;

public sealed partial class TrackPreview
{
    private const int DaytonaFloodlightCount = 72;

    private void AddDaytonaVenueLighting(IndianapolisTerrainGrid terrain)
    {
        if (!importedTrackGeometry)
            return;

        var floodlights = new (Vector3 Foot, Vector3 Head, Vector3 Aim)[DaytonaFloodlightCount];
        for (int i = 0; i < floodlights.Length; i++)
        {
            float station = (i + .5f) * lapLength / floodlights.Length;
            float fromFinish = station - definition.StartFinishFraction * lapLength;
            if (Mathf.Abs(fromFinish) < 14f)
                station += fromFinish < 0f ? -14f : 14f;
            var (edge, outward) = SampleOutsideEdge(station);
            outward.y = 0f;
            outward.Normalize();
            Vector3 foot = edge + outward * 3.6f;
            foot.y = DaytonaDetailGrade(terrain, foot);
            Vector3 head = foot + Vector3.up * (edge.y - foot.y + 27f) - outward * .7f;
            Vector3 center = TrackPoint(station, 0f, out _, out _);
            Vector3 aim = Vector3.Lerp(center, TrackPoint(station, ApronLane(station), out _, out _), .20f);
            floodlights[i] = (foot, head, aim);
        }

        AddIowaNightLightFixtures(RegisterIowaVenueLight, floodlights, DaytonaStreetlightSites(terrain),
            floodlightRange: 86f, floodlightAngle: 110f);

        var panels = new (string, float)[]
        {
            ("Front straight exit", .555f), ("Turn 1 midpoint", .606f), ("Turn 2 midpoint", .711f),
            ("Back straight entrance", .773f), ("Back straight exit", .031f), ("Turn 3 midpoint", .103f),
            ("Turn 4 midpoint", .200f), ("Front straight entrance", .270f)
        };
        float finish = definition.StartFinishFraction * lapLength;
        var fence = SampleOutsideEdge(finish);
        Vector3 horizontal = Vector3.ProjectOnPlane(fence.Outward, Vector3.up).normalized;
        Vector3 stand = fence.Position + horizontal * 2.35f;
        Vector3 along = Vector3.Cross(Vector3.up, horizontal);
        float left = DaytonaDetailGrade(terrain, stand + along * 1.48f);
        float right = DaytonaDetailGrade(terrain, stand - along * 1.48f);
        float ladder = DaytonaDetailGrade(terrain, stand + horizontal * 1.52f);
        // Tie the deck height to the banked edge so the officials clear the catch fence.
        BuildIowaFlagArmRig(AddIowaFlagStandScenery(authoredPlacement: (stand, horizontal),
            authoredFootings: (left, right, ladder)));
        AddIowaSafetyLightFixtures(panels, SampleOutsideEdge);
        ApplyIowaNightLighting(TrackSkyIsNight);
    }

    private (Vector3 Foot, Vector3 Aim)[] DaytonaStreetlightSites(IndianapolisTerrainGrid terrain)
    {
        var data = Resources.Load<TextAsset>("Startup/DaytonaVenueDetails");
        var layout = data == null ? null : JsonUtility.FromJson<DaytonaDetailLayout>(data.text);
        if (layout?.streetlights == null)
            return System.Array.Empty<(Vector3, Vector3)>();
        var result = new (Vector3 Foot, Vector3 Aim)[layout.streetlights.Length];
        for (int i = 0; i < result.Length; i++)
        {
            var site = layout.streetlights[i];
            var foot = customLayout.ToTrackSpace(new Vector3(site.x, site.y, site.z));
            var aim = foot + Quaternion.Euler(0f, site.heading, 0f) * Vector3.forward * 7f;
            aim.y = DaytonaDetailGrade(terrain, aim);
            result[i] = (foot, aim);
        }
        return result;
    }

    private uint DaytonaLightingZone(Renderer renderer)
    {
        string name = renderer.name;
        if (teamPitBoxes != null && renderer.transform.IsChildOf(teamPitBoxes.transform)
            || name.StartsWith("Pit ", System.StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Daytona pit ", System.StringComparison.Ordinal)
            || name.Contains("pit road continuation", System.StringComparison.Ordinal)
            || name == "Concrete pit wall" || name == "White rectangular pit stall outlines")
            return IowaPitLightingLayer;
        if (name is "Racing surface" or "Apron asphalt" or "Outside SAFER wall" or "Outer edge"
            || name.StartsWith("Restart zone", System.StringComparison.Ordinal)
            || name.StartsWith("Start and finish", System.StringComparison.Ordinal)
            || name.StartsWith("Daytona catch fence ", System.StringComparison.Ordinal)
            || name is "Daytona tri-oval outside lane dashes" or "Daytona choose cone"
                or "Daytona yellow-white-yellow apron seam")
            return IowaRaceLightingLayer;
        return IowaRoadLightingLayer;
    }
}
