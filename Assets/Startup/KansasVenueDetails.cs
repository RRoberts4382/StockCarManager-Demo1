using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string KansasVenuePlacements = "Startup/KansasGisVenuePlacements";
    private DaytonaDetailLayout kansasVenuePlacements;
    private TalladegaPaving kansasDetailPaving;

    private bool UsesKansasPitWork => UsesKansasGisPrototype && importedTrackGeometry && kansasVenuePlacements != null;

    private float KansasVenueGrade(Vector3 point) =>
        kansasDetailPaving?.SurfaceHeight(point, KansasGisGroundElevation) ?? KansasGisGroundElevation;

    private void AddKansasVenuePopulation()
    {
        var asset = Resources.Load<TextAsset>(KansasVenuePlacements);
        if (asset == null)
            return;

        kansasVenuePlacements = JsonUtility.FromJson<DaytonaDetailLayout>(asset.text);
        if (kansasVenuePlacements?.teamHaulers is not { Length: 40 } haulers)
            throw new InvalidOperationException("Kansas venue details require the forty fitted team bays.");

        kansasDetailPaving = new TalladegaPaving();
        var venue = transform.Find(KansasGisBakedVenueName);
        if (venue == null)
            throw new InvalidOperationException("Kansas venue detail sites require the approved baked pavement.");

        // The model-space chart coordinates are converted by the same layout that places the bake.
        foreach (var filter in venue.GetComponentsInChildren<MeshFilter>())
        {
            var name = filter.name;
            if (name.StartsWith("Kansas ", StringComparison.Ordinal) &&
                (name.Contains(" paving") || name.Contains(" asphalt") || name.Contains(" parking apron") ||
                 name.Contains(" hardstand") || name.Contains(" walkway") || name.Contains(" promenade") ||
                 name.Contains(" service loop") || name.Contains(" public parking walk") ||
                 name.Contains(" foundation pad") || name == "Kansas outside banking tie-in") ||
                name is "West Parking North" or "West Parking South")
                kansasDetailPaving.Add(filter.sharedMesh, transform.worldToLocalMatrix * filter.transform.localToWorldMatrix);
        }

        var bays = Array.ConvertAll(haulers, site => new DaytonaGarageHauler
        {
            center = new Vector2(site.x, site.z),
            headingDegrees = site.heading,
        });
        AddOvalGarageHaulers(bays, KansasVenueGrade, "Kansas");
        AddOvalOutdoorDetails(kansasVenuePlacements, KansasVenueGrade, "Kansas", 47047, rearRvBanners: true);
        AddKansasRecoveryStaging();

        float finish = definition.StartFinishFraction * lapLength;
        var (edge, wallOutward) = SampleOutsideEdge(finish);
        Vector3 outward = Vector3.ProjectOnPlane(wallOutward, Vector3.up).normalized;
        Vector3 along = Vector3.Cross(Vector3.up, outward);
        const float setback = 2.3f;
        Vector3 stand = edge + outward * setback;
        Vector3 frontPosts = stand - outward * .48f;
        BuildIowaFlagArmRig(AddIowaFlagStandScenery(setback, (stand, outward),
            (KansasVenueGrade(frontPosts - along * 1.31f), KansasVenueGrade(frontPosts + along * 1.31f),
             KansasVenueGrade(stand + outward * 1.38f + along * .79f))));
    }
}
