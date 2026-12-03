using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string KansasVenueSystemsResource = "Startup/KansasGisVenueSystems";

    [Serializable]
    private sealed class KansasVenueSystemLayout
    {
        public int trackId;
        public IndianapolisFloodlight[] floodlights;
        public IndianapolisRoadLamp[] streetlights;
        public IndianapolisPitLamp[] pitLights;
        public IndianapolisWarningPanel[] panels;
        public float floodlightRange, floodlightAngle;
        public KansasPylonSite pylon;
    }

    [Serializable]
    private sealed class KansasPylonSite
    {
        public Vector3 position, towardTrack;
    }

    private void AddKansasGisVenueSystems()
    {
        var asset = Resources.Load<TextAsset>(KansasVenueSystemsResource);
        if (asset == null)
            return;
        var layout = JsonUtility.FromJson<KansasVenueSystemLayout>(asset.text);
        if (layout?.trackId != KansasGisPrototypeTrackId || layout.floodlights is not { Length: > 0 } ||
            layout.streetlights is not { Length: > 0 } || layout.pitLights is not { Length: 40 } ||
            layout.panels is not { Length: 9 } || layout.pylon == null)
        {
            Debug.LogError("Kansas GIS prototype is missing approved venue system placements.", this);
            return;
        }

        Vector3 Source(Vector3 point) => customLayout.ToTrackSpace(point);

        AddIowaNightLightFixtures(RegisterIowaVenueLight,
            Array.ConvertAll(layout.floodlights, fixture => (Source(fixture.foot), Source(fixture.head), Source(fixture.aim))),
            Array.ConvertAll(layout.streetlights, fixture => (Source(fixture.foot), Source(fixture.aim))),
            layout.floodlightRange, layout.floodlightAngle, elevatedFootingRadius: .235f);

        var pitRoot = CreateObject("Kansas pit stall lighting", transform).transform;
        foreach (var fixture in layout.pitLights)
        {
            Vector3 foot = Source(fixture.foot);
            Vector3 aim = Source(fixture.aim);
            Vector3 direction = Vector3.ProjectOnPlane(aim - foot, Vector3.up);
            PlaceIowaPitStallLight(pitRoot, fixture.stall, foot, Quaternion.LookRotation(direction), aim);
        }

        var sites = new (string Name, float Station)[layout.panels.Length - 1];
        for (int i = 1; i < layout.panels.Length; i++)
            sites[i - 1] = (layout.panels[i].name, layout.panels[i].fraction);

        AddIowaSafetyLightFixtures(sites, PanelMount, wallHeight: 0f);
        ApplyIowaNightLighting(TrackSkyIsNight);

        BuildScoringPylon(Source(layout.pylon.position), layout.pylon.towardTrack,
            positions: 20, timedLapsOnly: true, displayName: "Kansas Speedway");

        (Vector3 Position, Vector3 Outward) PanelMount(float station)
        {
            var nearest = layout.panels[0];
            float distance = Mathf.Abs(Mathf.DeltaAngle(nearest.fraction * 360f, station / lapLength * 360f));
            foreach (var panel in layout.panels)
            {
                float gap = Mathf.Abs(Mathf.DeltaAngle(panel.fraction * 360f, station / lapLength * 360f));
                if (gap >= distance)
                    continue;
                nearest = panel;
                distance = gap;
            }
            return (Source(nearest.cap), nearest.outward);
        }
    }

    private uint KansasLightingZone(Renderer renderer)
    {
        string name = renderer.name;
        if (name.StartsWith("Infield perimeter wall", StringComparison.Ordinal) ||
            name.StartsWith("Kansas emergency ", StringComparison.Ordinal))
            return IowaRaceLightingLayer | IowaRoadLightingLayer;

        if (name is "Pit entrance asphalt" or "Pit exit asphalt" ||
            name.Contains("inner yellow stripe", StringComparison.Ordinal))
            return IowaRaceLightingLayer | IowaPitLightingLayer;

        if (teamPitBoxes != null && renderer.transform.IsChildOf(teamPitBoxes.transform) ||
            name is "Pit road asphalt" or "Concrete pit wall" or "White rectangular pit stall outlines" ||
            name.StartsWith("Kansas pit ", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Pit speed-limit ", StringComparison.Ordinal) ||
            name.Contains("pit road continuation", StringComparison.Ordinal))
            return IowaPitLightingLayer;

        if (name is "Racing surface" or "Apron asphalt" or "Outside track wall" or "Inside edge paint" ||
            name.StartsWith("Catch fence ", StringComparison.Ordinal) ||
            name.StartsWith("Start finish checker", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Start and finish apron", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Restart zone ", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Kansas choose cone", StringComparison.Ordinal) ||
            name.StartsWith("Kansas billboard", StringComparison.Ordinal) ||
            name == "Kansas racing lane dashes")
            return IowaRaceLightingLayer;

        return IowaRoadLightingLayer;
    }
}
