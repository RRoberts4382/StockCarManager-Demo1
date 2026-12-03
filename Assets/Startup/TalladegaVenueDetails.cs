using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float TalladegaWorkBoxClearance = 3.25f;
    private const float TalladegaWalkStart = 19.2f;
    private const float TalladegaWalkEnd = TalladegaWalkStart + PitPromenadeWidth;
    private TalladegaPaving talladegaDetailGround;
    private readonly List<(Vector3 Point, Vector3 Look, int Seed)> talladegaRacePromenadeFans = new();

    private void AddTalladegaVenueDetails()
    {
        if (pitRoute == null)
            return;

        talladegaDetailGround = new TalladegaPaving();
        var core = transform.Find("Talladega GIS baked core");
        if (core != null)
        {
            Matrix4x4 worldToTrack = transform.worldToLocalMatrix;
            foreach (var filter in core.GetComponentsInChildren<MeshFilter>())
            {
                string name = filter.name;
                if (name is "Racing surface" or "Apron asphalt" or "Pit road asphalt" or "Pit entrance asphalt" or "Pit exit asphalt"
                    || name.StartsWith(TalladegaInfieldAsphalt, StringComparison.Ordinal)
                    || name is "Talladega outside grade" or "Talladega infield grade"
                    || name.StartsWith("Talladega Pit ", StringComparison.Ordinal) && name.Contains(" verge "))
                    talladegaDetailGround.Add(filter.sharedMesh, worldToTrack * filter.transform.localToWorldMatrix);
            }
        }

        var data = Resources.Load<TextAsset>("Startup/TalladegaVenueDetails");
        var layout = data == null ? null : JsonUtility.FromJson<DaytonaDetailLayout>(data.text);
        if (layout == null)
        {
            Debug.LogError("Talladega venue detail placements are missing.", this);
            return;
        }

        if (layout.teamHaulers is { Length: > 0 })
        {
            var bays = Array.ConvertAll(layout.teamHaulers, site => new DaytonaGarageHauler
            {
                center = new Vector2(site.x, site.z),
                headingDegrees = site.heading,
                liftRaised = site.liftRaised
            });
            AddOvalGarageHaulers(bays, TalladegaDetailGrade, "Talladega");
        }

        AddOvalOutdoorDetails(layout, TalladegaDetailGrade, "Talladega", 402612, rearRvBanners: true);
        AddTalladegaRaceSignals();
    }

    private float TalladegaDetailGrade(Vector3 point) =>
        talladegaDetailGround?.SurfaceHeight(point, groundHeight - .05f) ?? groundHeight - .05f;

    private void AddTalladegaPitPromenade(List<(Vector3 Point, Vector3 Look, int Seed)> overflowFans)
    {
        float length = pitLengths[1];
        var fixtures = new IowaPitWorkMesh();
        const int seed = 400627;
        const float fixtureOffset = TalladegaWalkEnd + 3.35f;
        int index = 0;
        for (float station = 34f; station < length - 33f; station += 26f, index++)
        {
            Vector3 point = PitPromenadePoint(station / length, fixtureOffset, out var along, out var infield);
            point.y = TalladegaDetailGrade(point);
            var facing = Quaternion.LookRotation(-infield, Vector3.up);
            if ((index & 1) == 0)
            {
                AddIowaConcessionCart(fixtures, point, facing, index % 4 == 0);
                AddIowaTrashBarrel(fixtures, point + along * 2.8f);
            }
            else
            {
                AddIowaPortableToilet(fixtures, point, facing);
                AddIowaTrashBarrel(fixtures, point + along * 1.4f);
            }
            var fanAnchor = point + along * 4.3f - infield * .55f;
            fanAnchor.y = TalladegaDetailGrade(fanAnchor);
            QueueIowaStandingFan(fanAnchor, -along, seed + index * 27);
            for (int person = 1; person <= 4; person++)
            {
                Vector3 extra = fanAnchor + along * (person * .8f) - infield * ((person % 2) * .75f);
                extra.y = TalladegaDetailGrade(extra);
                overflowFans.Add((extra, point - extra, seed + index * 27 + person));
            }

            float walkOffset = Mathf.Lerp(TalladegaWalkStart, TalladegaWalkEnd, (index & 1) == 0 ? .28f : .72f);
            float start = station - 5f, end = station + 10f;
            if ((index & 1) != 0)
                (start, end) = (end, start);
            var path = new Vector3[7];
            for (int i = 0; i < path.Length; i++)
            {
                float fraction = Mathf.Lerp(start, end, i / (float)(path.Length - 1)) / length;
                path[i] = PitPromenadePoint(fraction, walkOffset, out _, out _);
                path[i].y = TalladegaDetailGrade(path[i]);
            }
            QueueIowaWalkingFan(path[0], path[^1], seed + 3000 + index,
                groundHeights: Array.ConvertAll(path, position => position.y));
        }
        AddIowaFanFurnishings(fixtures, "Talladega pit promenade concessions, barrels and portable toilets");
        overflowFans.AddRange(talladegaRacePromenadeFans);
        talladegaRacePromenadeFans.Clear();
    }

    private void AddTalladegaRaceSignals()
    {
        var warningSites = new (string, float)[]
        {
            ("Front straight exit", .259f), ("Turn 1 midpoint", .313f), ("Turn 2 midpoint", .420f),
            ("Back straight entrance", .474f), ("Back straight exit", .695f),
            ("Turn 3 midpoint", .755f), ("Turn 4 midpoint", .874f), ("Front straight entrance", .933f)
        };
        AddIowaSafetyLightFixtures(warningSites, station =>
        {
            var (sample, normal) = SampleOutsideEdge(station);
            Vector3 horizontal = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
            return (sample + horizontal * .56f, horizontal);
        }, wallHeight: 1.10f);
        float finish = definition.StartFinishFraction * lapLength;
        var (edge, wallOutward) = SampleOutsideEdge(finish);
        Vector3 outward = Vector3.ProjectOnPlane(wallOutward, Vector3.up).normalized;
        Vector3 along = Vector3.Cross(Vector3.up, outward);
        const float standSetback = 2.08f;
        Vector3 stand = edge + outward * standSetback;
        float Foot(Vector3 point) => TalladegaDetailGrade(point) + .15f;
        Vector3 frontPost = stand - outward * .48f;
        BuildIowaFlagArmRig(AddIowaFlagStandScenery(standSetback, (stand, outward),
            (Foot(frontPost - along * 1.31f), Foot(frontPost + along * 1.31f),
                Foot(stand + outward * 1.38f + along * .79f))));
    }
}
