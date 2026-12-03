using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string CharlotteLightingResource = "Startup/CharlottePrototypeLighting";
    private CharlotteLightingLayout charlotteLighting;

    [Serializable]
    private sealed class CharlotteLightingLayout
    {
        public IndianapolisFloodlight[] floodlights;
        public IndianapolisRoadLamp[] streetlights;
        public IndianapolisPitLamp[] pitLights;
        public IndianapolisWarningPanel[] panels;
        public float floodlightRange, floodlightAngle;
        public Vector3[] fireworks;
    }

    private void AddCharlottePrototypeLighting()
    {
        var asset = Resources.Load<TextAsset>(CharlotteLightingResource);
        if (asset == null)
            return;

        var layout = JsonUtility.FromJson<CharlotteLightingLayout>(asset.text);
        if (layout?.floodlights is not { Length: > 0 } ||
            layout.streetlights is not { Length: > 0 } ||
            layout.pitLights is not { Length: > 0 } ||
            layout.panels is not { Length: 9 })
        {
            Debug.LogError("Charlotte GIS prototype is missing authored lighting placements.", this);
            return;
        }

        charlotteLighting = layout;
        var floodlights = Array.ConvertAll(layout.floodlights, fixture =>
            (customLayout.ToTrackSpace(fixture.foot), customLayout.ToTrackSpace(fixture.head),
                customLayout.ToTrackSpace(fixture.aim)));
        var streetlights = Array.ConvertAll(layout.streetlights, fixture =>
            (customLayout.ToTrackSpace(fixture.foot), customLayout.ToTrackSpace(fixture.aim)));
        AddIowaNightLightFixtures(RegisterIowaVenueLight, floodlights, streetlights,
            floodlightRange: layout.floodlightRange >= 60f ? layout.floodlightRange : 86f,
            floodlightAngle: layout.floodlightAngle >= 90f ? layout.floodlightAngle : 112f);

        var pitRoot = CreateObject("Charlotte pit stall lighting", transform).transform;
        foreach (var fixture in layout.pitLights)
        {
            Vector3 foot = customLayout.ToTrackSpace(fixture.foot);
            Vector3 aim = customLayout.ToTrackSpace(fixture.aim);
            Vector3 direction = Vector3.ProjectOnPlane(aim - foot, Vector3.up);
            PlaceIowaPitStallLight(pitRoot, fixture.stall, foot, Quaternion.LookRotation(direction), aim);
        }

        var sites = new (string Name, float Station)[layout.panels.Length - 1];
        for (int i = 1; i < layout.panels.Length; i++)
            sites[i - 1] = (layout.panels[i].name, layout.panels[i].fraction);
        AddIowaSafetyLightFixtures(sites, PanelMount, wallHeight: 0f);
        ApplyIowaNightLighting(TrackSkyIsNight);

        (Vector3 Position, Vector3 Outward) PanelMount(float station)
        {
            var nearest = layout.panels[0];
            float distance = float.PositiveInfinity;
            foreach (var panel in layout.panels)
            {
                float gap = Mathf.Abs(Mathf.Repeat(panel.fraction * lapLength - station + lapLength * .5f,
                    lapLength) - lapLength * .5f);
                if (gap >= distance)
                    continue;
                nearest = panel;
                distance = gap;
            }
            return (customLayout.ToTrackSpace(nearest.cap), nearest.outward);
        }
    }

    private uint CharlotteLightingZone(Renderer renderer)
    {
        string name = renderer.name;
        if (name is "Pit entrance" or "Pit exit" ||
            name.Contains("apron continuation", StringComparison.Ordinal))
            return IowaRaceLightingLayer | IowaPitLightingLayer;
        if (name == "Charlotte infield concrete pad")
            return IowaPitLightingLayer | IowaRoadLightingLayer;

        if (teamPitBoxes != null && renderer.transform.IsChildOf(teamPitBoxes.transform) ||
            name is "Pit road" or "Concrete pit wall" or "White rectangular pit stall outlines" ||
            name.StartsWith("Charlotte pit ", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Pit ", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("pit road continuation", StringComparison.Ordinal))
            return IowaPitLightingLayer;

        if (name is "Racing surface" or "Apron asphalt" or "Outside track wall" or "Inside edge paint" ||
            name.StartsWith("Catch fence ", StringComparison.Ordinal) ||
            name.StartsWith("Restart zone", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Start and finish", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Charlotte choose cone", StringComparison.Ordinal) ||
            name.StartsWith("Charlotte billboard", StringComparison.Ordinal) ||
            name == "Lane markings")
            return IowaRaceLightingLayer;

        return IowaRoadLightingLayer;
    }
}
