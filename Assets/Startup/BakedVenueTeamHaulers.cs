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

        string venue;
        BakedTeamHaulerSite[] sites;
        Func<Vector3, float> heightAt = null;
        switch (definition.id)
        {
            case IndianapolisBakedTrackId:
                sites = LoadFittedBakedTeamHaulerSites("Startup/IndianapolisRacewayParkTeamHaulers");
                venue = "IRP";
                break;
            case CharlottePrototypeTrackId:
                sites = LoadFittedBakedTeamHaulerSites("Startup/CharlottePrototypeTeamHaulers");
                venue = "Charlotte";
                break;
            case RichmondGisPrototypeTrackId:
                sites = LoadFittedBakedTeamHaulerSites("Startup/RichmondGisTeamHaulers");
                heightAt = RichmondGisGroundHeight;
                venue = "Richmond";
                break;
            case MichiganGisPrototypeTrackId:
                sites = LoadFittedBakedTeamHaulerSites("Startup/MichiganGisV2TeamHaulers");
                venue = "Michigan";
                break;
            case MartinsvilleGisPrototypeTrackId:
                sites = LoadFittedBakedTeamHaulerSites("Startup/MartinsvilleGisTeamHaulers");
                venue = "Martinsville";
                break;
            case KansasGisPrototypeTrackId:
                if (kansasVenuePlacements?.teamHaulers is not { Length: > 0 } kansasSites)
                    return;
                sites = Array.ConvertAll(kansasSites, site => new BakedTeamHaulerSite
                {
                    x = site.x,
                    y = site.y,
                    z = site.z,
                    heading = site.heading,
                    liftRaised = site.liftRaised,
                });
                heightAt = KansasVenueGrade;
                venue = "Kansas";
                break;
            default:
                return;
        }

        if (sites == null || sites.Length == 0)
            return;

        var group = CreateObject(venue + " team haulers", transform).transform;
        bool martinsville = definition.id == MartinsvilleGisPrototypeTrackId;
        int count = soloTestSession && !martinsville ? 1 : sites.Length;
        int guestLiveryStart = martinsville ? 27 : 1;
        var raised = new Queue<(Transform Root, int Bay)>();
        var folded = new Queue<(Transform Root, int Bay)>();
        for (int slot = 0; slot < count; slot++)
        {
            BakedTeamHaulerSite site = sites[slot];
            Vector3 center = customLayout.ToTrackSpace(new Vector3(site.x, site.y, site.z));
            Quaternion heading = Quaternion.Euler(0f, site.heading, 0f);
            Func<Vector3, float> pavement = heightAt ?? (point =>
                center.y - Vector3.Dot(new Vector3(point.x - center.x, 0f, point.z - center.z), site.up) / site.up.y);
            var hauler = PlaceTeamHauler(group, slot, center, heading, site.liftRaised, pavement);
            if (hauler == null)
                continue;

            hauler.name = $"{venue} team hauler {slot + 1:00}";
            (site.liftRaised ? raised : folded).Enqueue((hauler, slot));
        }

        venueHaulers = new Transform[raised.Count + folded.Count];
        venueGuestHaulerPaint = new (Color32, Color32)[venueHaulers.Length];
        // Give Martinsville's lead team a raised lift, including one-car practice.
        bool preferRaised = martinsville || sites[0].liftRaised;
        for (int index = 0; index < venueHaulers.Length; index++)
        {
            // Share the early roster assignments between both lift poses.
            var queue = raised.Count > 0 && (preferRaised || folded.Count == 0) ? raised : folded;
            var (root, bay) = queue.Dequeue();
            venueHaulers[index] = root;
            venueGuestHaulerPaint[index] = TeamLivery(bay + guestLiveryStart);
            preferRaised = !preferRaised;
        }
    }

    private static BakedTeamHaulerSite[] LoadFittedBakedTeamHaulerSites(string resource)
    {
        var asset = Resources.Load<TextAsset>(resource);
        return asset == null ? null : JsonUtility.FromJson<BakedTeamHaulerLayout>(asset.text)?.sites;
    }
}
