using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class LasVegasFixtureLayout
    {
        public CharlotteVideoSite[] screens;
        public LasVegasBillboardSite[] billboards;
        public DaytonaDetailLayout fanAreas;
        public Vector3[] fireworks;
        public Vector3[] fanLamps;
        public LasVegasWayfindingSite[] wayfinding;
    }

    [Serializable]
    private sealed class LasVegasBillboardSite
    {
        public Vector3 position, outward;
        public float panelBottom;
    }

    [Serializable]
    private sealed class LasVegasWayfindingSite
    {
        public Vector3 position;
        public float heading;
        public string label;
    }

    private LasVegasFixtureLayout lasVegasFixtures;

    private static readonly (string Name, float Station)[] LasVegasSafetySites =
    {
        ("Frontstretch exit", .127f), ("Turn 1 midpoint", .215f), ("Turn 2 midpoint", .315f),
        ("Backstretch entrance", .400f), ("Backstretch exit", .600f),
        ("Turn 3 midpoint", .685f), ("Turn 4 midpoint", .785f), ("Frontstretch entrance", .873f)
    };

    private void AddLasVegasVenue()
    {
        const string venue = "Las Vegas";
        const float walkwayCenter = 17.524f;
        foreach (var marker in GetComponentsInChildren<Transform>(true))
        {
            if (marker.name == venue + " Spotter camera")
                iowaSpotterPosition = transform.InverseTransformPoint(marker.position);
        }

        AddScoringPylonAtPitWalkway(venue, walkwayCenter);
        AddLasVegasTeamHaulers();
        var fixtures = Resources.Load<TextAsset>("Startup/LasVegasFixtures");
        lasVegasFixtures = fixtures == null ? null : JsonUtility.FromJson<LasVegasFixtureLayout>(fixtures.text);
        if (lasVegasFixtures?.screens != null)
            foreach (var screen in lasVegasFixtures.screens)
                AddTrackVideoScreen(screen, venue, 640, 360);
        AddLasVegasWayfinding();
        AddLasVegasFanLamps();

        var campgrounds = Resources.Load<TextAsset>("Startup/LasVegasCampgrounds");
        var camp = campgrounds == null ? null : JsonUtility.FromJson<DaytonaDetailLayout>(campgrounds.text);
        var layout = lasVegasFixtures?.fanAreas ?? camp;
        if (layout != null)
        {
            layout.campers = camp?.campers;
            layout.campPods = camp?.campPods;
            layout.carts = camp?.carts;
            AddOvalOutdoorDetails(layout, point => point.y, venue, 26072, rearRvBanners: true);
        }
        AddAuthoredOvalVenue(venue, LasVegasSafetySites, 26071);
    }

    private void AddLasVegasBillboards(LasVegasBillboardSite[] sites)
    {
        const float panelHeight = 3.8f;
        var steel = MakeMaterial(new Color32(74, 85, 92, 255));
        for (int i = 0; i < sites.Length; i++)
        {
            var site = sites[i];
            var board = CreateObject($"Las Vegas track-facing billboard {i + 1:00}", transform).transform;
            board.SetLocalPositionAndRotation(customLayout.ToTrackSpace(site.position),
                Quaternion.LookRotation(site.outward, Vector3.up));
            float bottom = site.panelBottom - board.localPosition.y;
            float center = bottom + panelHeight * .5f;
            var brand = GetBillboardBrand(i);
            var face = GetSponsorBillboardPaint(brand != null
                ? SponsorBillboardFaceColor(brand, i) : new Color32(44, 52, 61, 255));
            Box("Billboard panel", board, Vector3.up * center,
                new Vector3(BillboardWidth, panelHeight, .27f), face);
            for (int side = -1; side <= 1; side += 2)
                Box("Billboard support", board, new Vector3(side * 4.65f, bottom * .5f, .22f),
                    new Vector3(.31f, bottom, .40f), steel);
            if (brand != null)
                AddSponsorBillboardArtwork(board, brand, i, new Vector3(0f, center, -.18f),
                    BillboardWidth, panelHeight);
        }
    }

    private void AddLasVegasWayfinding()
    {
        if (lasVegasFixtures?.wayfinding is not { Length: > 0 } sites)
            return;
        var blue = MakeMaterial(new Color32(22, 49, 72, 255));
        var steel = MakeMaterial(new Color32(68, 74, 79, 255));
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        foreach (var site in sites)
        {
            var post = CreateObject($"Las Vegas wayfinding {site.label}", transform).transform;
            post.SetLocalPositionAndRotation(customLayout.ToTrackSpace(site.position),
                Quaternion.Euler(0f, site.heading, 0f));
            Box("Sign post", post, Vector3.up, new Vector3(.11f, 2f, .11f), steel);
            Box("Wayfinding panel", post, Vector3.up * 1.84f, new Vector3(2.4f, .47f, .09f), blue);
            if (font != null)
                AddBillboardText(post, "Destination", site.label, new Vector3(0f, 1.84f, -.055f),
                    .20f, Color.white, font);
        }
    }

    private void AddLasVegasFanLamps()
    {
        if (lasVegasFixtures?.fanLamps is not { Length: > 0 } sites)
            return;
        var steel = MakeMaterial(new Color32(71, 77, 84, 255));
        for (int i = 0; i < sites.Length; i++)
        {
            var foot = customLayout.ToTrackSpace(sites[i]);
            Box($"Las Vegas fan plaza lamp pole {i + 1:00}", transform, foot + Vector3.up * 2.75f,
                new Vector3(.17f, 5.5f, .17f), steel);
            Box($"Las Vegas fan plaza lamp housing {i + 1:00}", transform, foot + new Vector3(0, 5.46f, .30f),
                new Vector3(.38f, .17f, .78f), steel);
            // The authored-venue pass attaches the shared night emitter to this lens.
            Box($"Las Vegas street lamp fan plaza {i + 1:00}", transform, foot + new Vector3(0, 5.36f, .46f),
                new Vector3(.32f, .04f, .43f), steel);
        }
    }

    private void AddLasVegasTeamHaulers()
    {
        const string stallPrefix = "Las Vegas hauler stall ";
        const string bayPrefix = "Las Vegas hauler garage bay ";
        var markers = GetComponentsInChildren<Transform>(true);
        var stalls = markers.Where(item => item.name.StartsWith(stallPrefix, StringComparison.Ordinal))
            .OrderBy(item => item.name, StringComparer.Ordinal).ToArray();
        var bays = markers.Where(item => item.name.StartsWith(bayPrefix, StringComparison.Ordinal))
            .ToDictionary(item => item.name.Substring(bayPrefix.Length), StringComparer.Ordinal);
        var group = CreateObject("Las Vegas parked haulers", transform).transform;
        int count = soloTestSession ? Mathf.Min(1, stalls.Length) : stalls.Length;
        var haulers = new List<Transform>(count);
        var paints = new List<(Color32, Color32)>(count);
        for (int i = 0; i < count; i++)
        {
            var stall = stalls[i];
            if (!bays.TryGetValue(stall.name.Substring(stallPrefix.Length), out var bay))
                continue;
            var position = transform.InverseTransformPoint(stall.position);
            var nose = Vector3.ProjectOnPlane(position - transform.InverseTransformPoint(bay.position), Vector3.up);
            var hauler = PlaceTeamHauler(group, i, position, Quaternion.LookRotation(nose), liftRaised: false,
                heightAt: _ => position.y);
            if (hauler == null)
                continue;
            hauler.name = $"Las Vegas team hauler {i + 1:00}";
            haulers.Add(hauler);
            paints.Add(TeamLivery(i + 1));
        }
        venueHaulers = haulers.ToArray();
        venueGuestHaulerPaint = paints.ToArray();
        foreach (var stall in stalls)
            HideAuthoredVenueMarker(stall);
    }
}
