using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float MichiganGrandstandPadElevation = LevelOvalGroundElevation + .016f;
    private const float MichiganGrandstandPadExtension = 33.528f;
    private const float MichiganGrandstandWallClearance = .52f;

    [Serializable]
    private sealed class MichiganGrandstandEndLayout
    {
        public MichiganGrandstandEndSite[] sites;
    }

    [Serializable]
    private sealed class MichiganGrandstandEndSite
    {
        public float distanceFeet, depthFeet;
        public string model;
        public bool concession;
    }

    private void AddMichiganGrandstandPad(float start, float end, float rear, Material grass)
    {
        float first = start - MichiganGrandstandPadExtension;
        float last = end + MichiganGrandstandPadExtension;
        float length = last - first;
        AddLevelOvalBankShoulder(grass, (station, reach) =>
        {
            float offset = Mathf.Repeat(station - first + lapLength * .5f, lapLength) - lapLength * .5f;
            float pastPad = Mathf.Max(0f, Mathf.Max(-offset, offset - length));
            // The exterior seating and concourse share one level plane. Retain the
            // banked shoulder's full profile as it tapers back beyond the pad.
            return Mathf.Lerp(Mathf.Min(.47f, reach), reach, Mathf.SmoothStep(0f, 1f, pastPad / 22f));
        });

        int sections = Mathf.CeilToInt(length / 2f);
        var trackside = new Vector3[sections + 1];
        var outside = new Vector3[sections + 1];
        var apron = new Vector3[sections + 1];
        for (int i = 0; i <= sections; i++)
        {
            float station = Mathf.Lerp(first, last, (float)i / sections);
            trackside[i] = MichiganGrandstandGroundPoint(station, MichiganGrandstandWallClearance);
            outside[i] = MichiganGrandstandGroundPoint(station, rear + 1.20f);
            apron[i] = MichiganGrandstandGroundPoint(station, rear + 2.12f);
            apron[i].y = LevelOvalGroundElevation - .021f;
        }

        var concrete = MakeMaterial(new Color32(178, 171, 157, 255));
        AddIndianapolisStrip("Michigan continuous grandstand concrete pad", concrete,
            trackside, outside, false, castShadows: false);
        AddIndianapolisStrip("Michigan grandstand pad rear grade blend", concrete,
            outside, apron, false, castShadows: false);
        AddEndJoin(first, -1f, trackside[0], outside[0]);
        AddEndJoin(last, 1f, trackside[^1], outside[^1]);
        AddMichiganGrandstandEndSites(start, end);

        void AddEndJoin(float station, float direction, Vector3 insideEdge, Vector3 outsideEdge)
        {
            var lowerInside = MichiganGrandstandGroundPoint(station + direction * 1.1f, MichiganGrandstandWallClearance);
            var lowerOutside = MichiganGrandstandGroundPoint(station + direction * 1.1f, rear + 1.20f);
            lowerInside.y = lowerOutside.y = LevelOvalGroundElevation - .021f;
            AddIndianapolisStrip("Michigan grandstand pad end grade blend", concrete,
                new[] { lowerInside, insideEdge }, new[] { lowerOutside, outsideEdge }, false, castShadows: false);
        }
    }

    private Vector3 MichiganGrandstandGroundPoint(float station, float setback)
    {
        var edge = SampleOutsideEdge(Mathf.Repeat(station, lapLength));
        Vector3 position = edge.Position + edge.Outward * setback;
        position.y = MichiganGrandstandPadElevation;
        return position;
    }

    private void AddMichiganGrandstandEndSites(float start, float end)
    {
        var asset = Resources.Load<TextAsset>("Startup/MichiganGisV2GrandstandEnds");
        var layout = asset == null ? null : JsonUtility.FromJson<MichiganGrandstandEndLayout>(asset.text);
        if (layout?.sites is not { Length: > 0 })
            throw new InvalidOperationException("Michigan is missing the grandstand end placements.");

        var models = LoadTracksideCanopies(2.35f, 2.35f);
        var appearance = new TrackCanopyAppearance(this, definition.id);
        var amenities = new IowaPitWorkMesh();
        var bins = new Dictionary<Color32, IowaPitWorkMesh>();
        var raceFans = new List<(Vector3 Position, Vector3 Facing, int Seed)>();
        const float feet = .3048f;
        for (int side = 0; side < 2; side++)
        {
            var parent = CreateObject(side == 0 ? "Michigan Turn 4 grandstand end fan area" :
                "Michigan Turn 1 grandstand end fan area", transform).transform;
            for (int i = 0; i < layout.sites.Length; i++)
            {
                var site = layout.sites[i];
                float station = side == 0 ? start + site.distanceFeet * feet : end - site.distanceFeet * feet;
                Vector3 point = MichiganGrandstandGroundPoint(station, site.depthFeet * feet);
                var edge = SampleOutsideEdge(Mathf.Repeat(station, lapLength));
                Quaternion heading = Quaternion.LookRotation(-edge.Outward, Vector3.up);
                Vector3 front = heading * Vector3.forward;
                Vector3 right = heading * Vector3.right;

                var model = models.Find(candidate => candidate.Source.name == site.model);
                if (model.Source != null)
                {
                    model.Scale *= Mathf.Min(1f, 2.35f / model.HalfWidth, 2.35f / model.HalfLength);
                    Color32 color = appearance.PlaceBranded(parent, model, point, heading, i % 3 == 0);
                    if (!bins.TryGetValue(color, out var barrel))
                    {
                        barrel = new IowaPitWorkMesh();
                        bins.Add(color, barrel);
                    }
                    AddIowaTrashBarrel(barrel, point + right * 2.81f - front * .63f);
                }

                if (site.concession)
                    AddIowaConcessionCart(amenities, point - front * .90f, heading, (i + side) % 2 == 0);

                int seed = 50400 + side * 523 + i * 11;
                QueueIowaStandingFan(point + right * 1.19f + front * 1.32f, -right, seed);
                QueueIowaStandingFan(point - right * 1.03f + front * 1.39f, -front, seed + 1);
                QueueIowaStandingFan(point - right * 2.94f + front * .52f, right, seed + 2);
                QueueIowaStandingFan(point + right * 2.86f + front * 1.88f, -right, seed + 3);
                raceFans.Add((point + front * 2.65f, -front, seed + 4));
                raceFans.Add((point - right * 2.15f + front * 2.52f, right, seed + 5));
                raceFans.Add((point + right * 2.95f - front * 2.68f, front, seed + 6));
            }
            BuildIowaFans(parent, "Michigan grandstand end fans", compactStanding: true);
        }

        AddIowaFanFurnishings(amenities, "Michigan grandstand end concessions");
        foreach (var batch in bins)
            AddIowaFanFurnishings(batch.Value, "Michigan grandstand end canopy bins", batch.Key);
        bakedGrandstandRaceCrowd = CreateObject("Michigan grandstand end race-day fans", transform);
        foreach (var fan in raceFans)
            QueueIowaStandingFan(fan.Position, fan.Facing, fan.Seed);
        BuildIowaFans(bakedGrandstandRaceCrowd.transform, "Michigan grandstand end race-day fans", compactStanding: true);
        bakedGrandstandRaceCrowd.SetActive(false);
    }
}
