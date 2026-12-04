using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class TrackPreview
{
    private SponsorBrand teamHaulerPlayerSponsor;

    private Transform PlaceTeamHauler(Transform parent, int slot, Vector3 center, Quaternion heading, bool liftRaised,
        Func<Vector3, float> heightAt = null)
    {
        var root = CreateTeamHauler(parent, slot % 3, liftRaised);
        if (root == null)
            return null;
        root.SetLocalPositionAndRotation(center, heading);
        if (heightAt != null)
            SeatTeamHauler(root.GetComponent<TeamHauler>(), center, heading, heightAt);
        SetTeamHaulerAppearance(root, null, null, TeamLivery(slot + 1), slot % 3, false);
        return root;
    }

    private static void SeatTeamHauler(TeamHauler hauler, Vector3 center, Quaternion heading,
        Func<Vector3, float> heightAt)
    {
        Transform root = hauler.transform;
        var contacts = new List<Vector3>(10);
        foreach (var renderer in TractorWheelRenderers(hauler.Cab))
        {
            Bounds bounds = HaulerBounds(renderer, root);
            contacts.Add(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
        }

        Transform trailerModel = hauler.Trailer.GetChild(0);
        foreach (var anchor in trailerModel.GetComponentsInChildren<Transform>(true))
            if (anchor.name.StartsWith("Axle ", StringComparison.Ordinal) &&
                anchor.name.EndsWith(" contact", StringComparison.Ordinal))
                contacts.Add(root.InverseTransformPoint(anchor.position));

        if (contacts.Count < 6)
        {
            root.localPosition = new Vector3(center.x, heightAt(center), center.z);
            return;
        }

        // Fit the wheel-contact plane and then lift it only enough to clear the most
        // elevated pavement sample. The authored X/Z bay center stays fixed.
        var grades = new float[contacts.Count];
        float meanX = 0, meanZ = 0, meanGrade = 0;
        for (int i = 0; i < contacts.Count; i++)
        {
            Vector3 contact = contacts[i];
            grades[i] = heightAt(center + heading * contact) - contact.y;
            meanX += contact.x;
            meanZ += contact.z;
            meanGrade += grades[i];
        }
        meanX /= contacts.Count;
        meanZ /= contacts.Count;
        meanGrade /= contacts.Count;
        float xx = 0, zz = 0, xz = 0, xy = 0, zy = 0;
        for (int i = 0; i < contacts.Count; i++)
        {
            float x = contacts[i].x - meanX;
            float z = contacts[i].z - meanZ;
            float y = grades[i] - meanGrade;
            xx += x * x;
            zz += z * z;
            xz += x * z;
            xy += x * y;
            zy += z * y;
        }
        float determinant = xx * zz - xz * xz;
        if (determinant > 1e-4f)
        {
            float crossfall = (xy * zz - zy * xz) / determinant;
            float rise = (zy * xx - xy * xz) / determinant;
            Vector3 forward = heading * Vector3.forward + Vector3.up * rise;
            Vector3 right = heading * Vector3.right + Vector3.up * crossfall;
            heading = Quaternion.LookRotation(forward, Vector3.Cross(forward, right));
        }
        float support = float.NegativeInfinity;
        foreach (Vector3 contact in contacts)
        {
            Vector3 offset = heading * contact;
            support = Mathf.Max(support, heightAt(center + offset) - offset.y);
        }
        root.SetLocalPositionAndRotation(new Vector3(center.x, support, center.z), heading);
    }

    private bool PaintTeamHaulersForSession(CarSimulationContext context, string seriesId)
    {
        if (venueHaulers is not { Length: > 0 } || !venueHaulers[0].TryGetComponent<TeamHauler>(out _))
            return false;

        var teamNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var teams = context.Cars.Select((entry, index) => (Entry: entry, Index: index))
            .Where(item => item.Entry != null && (!soloTestSession || item.Entry.playerEntry))
            .OrderByDescending(item => item.Entry.playerEntry)
            .Where(item => string.IsNullOrWhiteSpace(item.Entry.teamName) || teamNames.Add(item.Entry.teamName.Trim()))
            .Take(venueHaulers.Length).ToArray();
        int teamsPerLoadedLift = UsesMartinsvilleGisPrototype ? 1 : 5;
        int raisedTeamSlots = 0;
        int loaded = 0;
        for (int slot = 0; slot < venueHaulers.Length; slot++)
        {
            Transform root = venueHaulers[slot];
            var hauler = root.GetComponent<TeamHauler>();
            SessionCarResult entry = slot < teams.Length ? teams[slot].Entry : null;
            SponsorBrand sponsor = entry == null ? null : entry.playerEntry ? teamHaulerPlayerSponsor :
                SponsorCarDecals.ForRival(entry.car) ?? SponsorBrandCatalog.RivalFor(seriesId, teams[slot].Index);
            var guest = venueGuestHaulerPaint != null && slot < venueGuestHaulerPaint.Length
                ? venueGuestHaulerPaint[slot] : TeamLivery(slot + 1);
            var colors = entry?.teamPaint ?? entry?.car?.Paint ?? guest;
            bool loadLift = entry?.car != null && hauler.LiftRaised && raisedTeamSlots++ % teamsPerLoadedLift == 0;
            SetTeamHaulerAppearance(root, entry, sponsor, colors, slot % 3, loadLift);
            if (hauler.LiftCar != null)
                loaded++;
        }
        Debug.Log($"[{definition.name} team haulers] Assigned {teams.Length} team liveries and loaded {loaded} lifts.", this);
        return true;
    }
}
