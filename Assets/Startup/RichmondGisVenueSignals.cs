using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string RichmondGisVenueSignalsResource = "Startup/RichmondGisVenueSignals";

    [Serializable]
    private sealed class RichmondGisVenueSignalLayout
    {
        public int trackId;
        public IndianapolisFloodlight[] floodlights;
        public IndianapolisRoadLamp[] streetlights;
        public IndianapolisWarningPanel[] panels;
        public RichmondGisSponsorSign[] signs;
        public RichmondGisFlagstand flagstand;
        public RichmondGisPylonSite pylon;
        public float floodlightRange, floodlightAngle;
    }

    [Serializable]
    private sealed class RichmondGisSponsorSign
    {
        public string name;
        public Vector3 position, rearward;
        public float width, height;
        public bool banner, grandstand;
    }

    [Serializable]
    private sealed class RichmondGisFlagstand
    {
        public Vector3 position, outward;
        public float setback, left, right, ladder, postsOffset, ladderOffset;
    }

    [Serializable]
    private sealed class RichmondGisPylonSite
    {
        public Vector3 position, towardTrack;
    }

    private void AddRichmondGisVenueSignals()
    {
        var asset = Resources.Load<TextAsset>(RichmondGisVenueSignalsResource);
        var layout = asset == null ? null : JsonUtility.FromJson<RichmondGisVenueSignalLayout>(asset.text);
        if (layout?.trackId != RichmondGisPrototypeTrackId || layout.floodlights is not { Length: > 0 } ||
            layout.streetlights is not { Length: > 0 } || layout.panels is not { Length: 9 } ||
            layout.signs is not { Length: > 0 } || layout.flagstand == null || layout.pylon == null)
        {
            Debug.LogError("Richmond Raceway is missing the fitted venue signal placements.", this);
            return;
        }

        AddRichmondGisSponsorSigns(layout.signs);
        var stand = layout.flagstand;
        BuildIowaFlagArmRig(AddIowaFlagStandScenery(stand.setback,
            (Source(stand.position), stand.outward), (stand.left, stand.right, stand.ladder),
            (stand.postsOffset, stand.ladderOffset)));

        var panels = new (string Name, float Station)[layout.panels.Length - 1];
        for (int i = 0; i < panels.Length; i++)
            panels[i] = (layout.panels[i + 1].name, layout.panels[i + 1].fraction);
        AddIowaSafetyLightFixtures(panels, FindPanelMount, wallHeight: 0f);

        AddIowaNightLightFixtures(RegisterIowaVenueLight,
            Array.ConvertAll(layout.floodlights, light => (Source(light.foot), Source(light.head), Source(light.aim))),
            Array.ConvertAll(layout.streetlights, light => (Source(light.foot), Source(light.aim))),
            layout.floodlightRange, layout.floodlightAngle);
        ApplyIowaNightLighting(TrackSkyIsNight);

        BuildScoringPylon(Source(layout.pylon.position), layout.pylon.towardTrack,
            positions: 20, timedLapsOnly: true, displayName: "Richmond Raceway");

        Vector3 Source(Vector3 point) => customLayout.ToTrackSpace(point);

        (Vector3 Position, Vector3 Outward) FindPanelMount(float station)
        {
            var nearest = layout.panels[0];
            float degrees = station / lapLength * 360f;
            foreach (var panel in layout.panels)
            {
                if (Mathf.Abs(Mathf.DeltaAngle(degrees, panel.fraction * 360f)) <
                    Mathf.Abs(Mathf.DeltaAngle(degrees, nearest.fraction * 360f)))
                    nearest = panel;
            }
            return (Source(nearest.cap), nearest.outward);
        }
    }

    private void AddRichmondGisSponsorSigns(RichmondGisSponsorSign[] signs)
    {
        var backstretch = CreateObject("Richmond backstretch sponsorship", transform).transform;
        var stands = CreateObject("Richmond grandstand sponsorship", grandstandScenery.transform).transform;
        var mountingSteel = MakeMaterial(new Color32(75, 84, 88, 255));
        for (int i = 0; i < signs.Length; i++)
        {
            var site = signs[i];
            var brand = GetBillboardBrand(i);
            if (brand?.Logo == null || brand.Wordmark == null)
            {
                Debug.LogError($"Richmond sponsor sign {site.name} needs a shared logo and wordmark.", this);
                continue;
            }

            var sign = CreateObject("Richmond sponsor " + site.name, site.grandstand ? stands : backstretch).transform;
            sign.SetLocalPositionAndRotation(customLayout.ToTrackSpace(site.position),
                Quaternion.LookRotation(site.rearward, Vector3.up));

            bool banner = site.banner;
            float depth = banner ? .018f : .075f;
            var paint = GetSponsorBillboardPaint(SponsorBillboardFaceColor(brand, i));
            Box("Sponsor sign face", sign, Vector3.zero, new Vector3(site.width, site.height, depth), paint);
            AddSponsorBillboardArtwork(sign, brand, i, Vector3.back * (depth * .5f + .012f),
                site.width * .95f, site.height * .95f, requireNameAndLogo: true);

            for (int side = -1; side <= 1; side += 2)
            {
                float x = site.width * (banner ? .46f : .35f) * side;
                Vector3 mount = new(x, 0f, depth * .5f + .082f);
                Vector3 size = banner ? new Vector3(.045f, site.height, .18f) :
                    new Vector3(.09f, site.height * .77f, .205f);
                Box(banner ? "Fence banner ties" : "Rigid sign frame mount", sign, mount, size, mountingSteel);
            }
        }
    }

    private uint RichmondGisLightingZone(Renderer renderer)
    {
        string name = renderer.name;
        if (name is "Pit entrance" or "Pit exit" or "Richmond pit entry apron blend" or "Pit road apron divider" ||
            name.StartsWith("Richmond Turn 4 pit divider ", StringComparison.Ordinal))
            return IowaRaceLightingLayer | IowaPitLightingLayer;

        if (teamPitBoxes != null && renderer.transform.IsChildOf(teamPitBoxes.transform) ||
            name is "Pit road" or "Concrete pit wall" or "White rectangular pit stall outlines" ||
            name.StartsWith("Pit speed-limit ", StringComparison.Ordinal) ||
            name.StartsWith("Richmond pit work ", StringComparison.OrdinalIgnoreCase))
            return IowaPitLightingLayer;

        if (name is "Racing surface" or "Apron asphalt" or "Outside track wall" or "Inside edge paint" ||
            name.StartsWith("Catch fence ", StringComparison.Ordinal) ||
            name.StartsWith("Start finish checker ", StringComparison.Ordinal) ||
            name.StartsWith("Restart zone ", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Richmond apron wall tie ", StringComparison.Ordinal) ||
            renderer.transform.parent != null &&
            renderer.transform.parent.name.StartsWith("Richmond sponsor Backstretch ", StringComparison.Ordinal))
            return IowaRaceLightingLayer;

        return IowaRoadLightingLayer;
    }
}
