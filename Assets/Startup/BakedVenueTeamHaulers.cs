using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class BakedTeamHaulerLayout
    {
        public BakedTeamHaulerSite[] sites;
    }

    [Serializable]
    private sealed class BakedTeamHaulerSite
    {
        public float x, y, z, heading;
        public Vector3 up;
        public bool liftRaised;
    }

    private void AddFittedBakedTeamHaulers()
    {
        if (!importedTrackGeometry || customLayout == null)
            return;

        string resource, venue;
        switch (definition.id)
        {
            case IndianapolisBakedTrackId:
                resource = "Startup/IndianapolisRacewayParkTeamHaulers";
                venue = "IRP";
                break;
            case CharlottePrototypeTrackId:
                resource = "Startup/CharlottePrototypeTeamHaulers";
                venue = "Charlotte";
                break;
            default:
                return;
        }

        var asset = Resources.Load<TextAsset>(resource);
        var sites = asset == null ? null : JsonUtility.FromJson<BakedTeamHaulerLayout>(asset.text)?.sites;
        if (sites == null || sites.Length == 0)
            return;

        var group = CreateObject(venue + " team haulers", transform).transform;
        int count = soloTestSession ? 1 : sites.Length;
        var raised = new Queue<(Transform Root, int Bay)>();
        var folded = new Queue<(Transform Root, int Bay)>();
        for (int slot = 0; slot < count; slot++)
        {
            BakedTeamHaulerSite site = sites[slot];
            Vector3 center = customLayout.ToTrackSpace(new Vector3(site.x, site.y, site.z));
            Quaternion heading = Quaternion.Euler(0f, site.heading, 0f);
            var hauler = PlaceTeamHauler(group, slot, center, heading, site.liftRaised,
                point => center.y - Vector3.Dot(new Vector3(point.x - center.x, 0f, point.z - center.z), site.up) / site.up.y);
            if (hauler == null)
                continue;

            hauler.name = $"{venue} team hauler {slot + 1:00}";
            (site.liftRaised ? raised : folded).Enqueue((hauler, slot));
        }

        venueHaulers = new Transform[raised.Count + folded.Count];
        venueGuestHaulerPaint = new (Color32, Color32)[venueHaulers.Length];
        bool preferRaised = sites[0].liftRaised;
        for (int index = 0; index < venueHaulers.Length; index++)
        {
            // Share the early roster assignments between both lift poses.
            var queue = raised.Count > 0 && (preferRaised || folded.Count == 0) ? raised : folded;
            var (root, bay) = queue.Dequeue();
            venueHaulers[index] = root;
            venueGuestHaulerPaint[index] = TeamLivery(bay + 1);
            preferRaised = !preferRaised;
        }
    }
}
