using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class IndianapolisLighting
    {
        public IndianapolisFloodlight[] floodlights;
        public IndianapolisRoadLamp[] streetlights;
        public IndianapolisPitLamp[] pitLights;
        public IndianapolisWarningPanel[] panels;
        public IndianapolisFlagStand flagstand;
        public Vector3[] fireworks;
    }

    [Serializable]
    private sealed class IndianapolisFloodlight
    {
        public Vector3 foot, head, aim;
    }

    [Serializable]
    private sealed class IndianapolisRoadLamp
    {
        public Vector3 foot, aim;
    }

    [Serializable]
    private sealed class IndianapolisPitLamp
    {
        public int stall;
        public Vector3 foot, aim;
    }

    [Serializable]
    private sealed class IndianapolisWarningPanel
    {
        public string name;
        public float fraction;
        public Vector3 cap, outward;
    }

    [Serializable]
    private sealed class IndianapolisFlagStand
    {
        public Vector3 position, outward;
        public float leftPost, rightPost, ladder;
    }

    private IndianapolisLighting indianapolisLighting;

    private void AddIndianapolisVenueLighting()
    {
        var asset = Resources.Load<TextAsset>("Startup/IndianapolisRacewayParkLighting");
        var layout = asset == null ? null : JsonUtility.FromJson<IndianapolisLighting>(asset.text);
        if (layout?.floodlights is not { Length: > 0 } || layout.streetlights is not { Length: > 0 } ||
            layout.pitLights is not { Length: > 0 } || layout.panels is not { Length: > 1 } || layout.flagstand == null)
        {
            Debug.LogError("Baked IRP is missing its lighting and flagstand placements.", this);
            return;
        }

        indianapolisLighting = layout;
        var floodlights = Array.ConvertAll(layout.floodlights, fixture =>
            (customLayout.ToTrackSpace(fixture.foot), customLayout.ToTrackSpace(fixture.head),
                customLayout.ToTrackSpace(fixture.aim)));
        var streetlights = Array.ConvertAll(layout.streetlights, lamp =>
            (customLayout.ToTrackSpace(lamp.foot), customLayout.ToTrackSpace(lamp.aim)));
        AddIowaNightLightFixtures(RegisterIowaVenueLight, floodlights, streetlights, 88f, 120f);

        var pitRoot = CreateObject("IRP pit stall lighting", transform).transform;
        foreach (var fixture in layout.pitLights)
        {
            Vector3 foot = customLayout.ToTrackSpace(fixture.foot);
            Vector3 aim = customLayout.ToTrackSpace(fixture.aim);
            Vector3 heading = Vector3.ProjectOnPlane(aim - foot, Vector3.up);
            PlaceIowaPitStallLight(pitRoot, fixture.stall, foot, Quaternion.LookRotation(heading), aim);
        }

        var stand = layout.flagstand;
        BuildIowaFlagArmRig(AddIowaFlagStandScenery(
            authoredPlacement: (customLayout.ToTrackSpace(stand.position), stand.outward),
            authoredFootings: (stand.leftPost, stand.rightPost, stand.ladder)));

        var sites = new (string Name, float Station)[layout.panels.Length - 1];
        for (int i = 1; i < layout.panels.Length; i++)
            sites[i - 1] = (layout.panels[i].name, layout.panels[i].fraction);
        AddIowaSafetyLightFixtures(sites, PanelMount, wallHeight: 0f);
        ApplyIowaNightLighting(TrackSkyIsNight);

        (Vector3 Position, Vector3 Outward) PanelMount(float station)
        {
            var nearest = layout.panels[0];
            foreach (var panel in layout.panels)
                if (Mathf.Abs(panel.fraction * lapLength - station) < Mathf.Abs(nearest.fraction * lapLength - station))
                    nearest = panel;
            return (customLayout.ToTrackSpace(nearest.cap), nearest.outward);
        }
    }

    private static uint IndianapolisLightingZone(Renderer renderer)
    {
        string name = renderer.name;
        if (name is "IRP paint Pit entry and exit edges" or "IRP paint Start finish extensions" or
            "Pit entrance asphalt" or "Pit exit asphalt" or "Pit apron frontage asphalt")
            return IowaRaceLightingLayer | IowaPitLightingLayer;

        if (name.StartsWith("Start finish checker", StringComparison.Ordinal) ||
            name.StartsWith("Restart zone ", StringComparison.Ordinal) ||
            name.StartsWith("IRP catch fence ", StringComparison.Ordinal) ||
            name is "Racing surface" or "Apron asphalt" or "Outside track wall" or "IRP interior oval boundary paint" or
                "IRP paint Track lane dashes" or "IRP paint Choose cone" or "IRP paint Victory Lane")
            return IowaRaceLightingLayer;

        if (name.StartsWith("IRP pit ", StringComparison.Ordinal) ||
            name.StartsWith("IRP work concrete ", StringComparison.Ordinal) ||
            name.StartsWith("Pit stall side wall", StringComparison.Ordinal) ||
            name is "Pit road asphalt" or "Pit speed-limit start" or "Pit speed-limit end" or
                "Pit stall working concrete" or "IRP painted pit boxes" or "Pit road apron divider" or "IRP paint Pit timing sections")
            return IowaPitLightingLayer;

        if (name.StartsWith("Infield wall ", StringComparison.Ordinal))
            return IowaRoadLightingLayer;

        return name is "IRP East infield crossing" or "IRP North infield diagonal service road" or
            "IRP South infield access spur" or "IRP Infield parking and paddock" or "IRP North diagonal west shoulder" or
            "IRP North diagonal east shoulder" or "IRP South spur paddock shoulder"
            ? IowaRoadLightingLayer : 0;
    }
}
