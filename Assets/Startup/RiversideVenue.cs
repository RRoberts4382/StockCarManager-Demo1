using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private GameObject riversideLayout;
    private GameObject riversideScenery;
    private bool UsesRiversideVenue => riversideScenery != null;

    private void LoadRiversideScenery()
    {
        if (riversideLayout == null)
            return;

        var asset = Resources.Load<GameObject>("Startup/RiversideVenue");
        if (asset == null)
        {
            Debug.LogWarning("Track scenery is missing: RiversideVenue.", this);
            return;
        }

        // The two exports share their source coordinates. Inherit the same
        // FBX axis correction as the racing surface and both pit merges.
        riversideScenery = Instantiate(asset, riversideLayout.transform, false);
        ApplyMatteTrackScenery(riversideScenery);
        foreach (var child in riversideScenery.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = PreviewLayer;
    }

    private void AddRiversideVenue()
    {
        AddSpecialtyGarage("Riverside", new Vector3(0f, .01f, -22f), Quaternion.identity, .88f, 2);
        AddScoringPylonAtPitWalkway("Riverside", 15.4f + 3.048f * .5f);
        AddVenueHaulers("Riverside", transform.TransformDirection(Vector3.forward));
        foreach (var marker in riversideScenery.GetComponentsInChildren<Transform>(true))
        {
            if (marker.name == "Riverside Spotter camera")
                iowaSpotterPosition = transform.InverseTransformPoint(marker.position);
        }

        AddAuthoredOvalVenue("Riverside", new (string Name, float Station)[]
        {
            ("Frontstretch exit", .167f),
            ("Turn 1 midpoint", .250f),
            ("Turn 2 midpoint", .415f),
            ("Backstretch entrance", .500f),
            ("Backstretch exit", .667f),
            ("Turn 3 midpoint", .750f),
            ("Turn 4 midpoint", .915f),
            ("Frontstretch entrance", 0f)
        }, 37117);
    }
}
