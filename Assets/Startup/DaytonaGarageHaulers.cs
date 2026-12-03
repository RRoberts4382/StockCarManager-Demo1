using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private void AddDaytonaGarageHaulers(IndianapolisTerrainGrid terrain, DaytonaGarageHauler[] haulers) =>
        AddOvalGarageHaulers(haulers, point => DaytonaDetailGrade(terrain, point), "Daytona");

    private void AddOvalGarageHaulers(DaytonaGarageHauler[] haulers, Func<Vector3, float> heightAt, string venue)
    {
        if (haulers == null || haulers.Length == 0)
            return;

        var group = CreateObject(venue + " garage haulers", transform).transform;
        var roots = new List<Transform>(haulers.Length);
        var guestPaint = new List<(Color32 HoodAndTrunk, Color32 RoofAndSides)>(haulers.Length);
        var random = new System.Random(45);
        for (int i = 0; i < haulers.Length; i++)
        {
            DaytonaGarageHauler bay = haulers[i];
            var center = customLayout.ToTrackSpace(new Vector3(bay.center.x, 0f, bay.center.y));
            var heading = Quaternion.Euler(0f, bay.headingDegrees, 0f);
            var hauler = PlaceTeamHauler(group, i, center, heading, bay.liftRaised, heightAt);
            if (hauler == null)
            {
                Debug.LogWarning($"{venue} garage parking could not load the team hauler for bay {i + 1}.", this);
                continue;
            }

            hauler.name = $"{venue} garage hauler {i + 1:00}";
            var colors = (HoodAndTrunk: RandomHaulerPaint(random), RoofAndSides: RandomHaulerPaint(random));
            SetTeamHaulerAppearance(hauler, null, null, colors, i % 3, false);
            roots.Add(hauler);
            guestPaint.Add(colors);
        }

        venueHaulers = roots.ToArray();
        venueGuestHaulerPaint = guestPaint.ToArray();
    }

    private static Bounds HaulerBounds(Renderer renderer, Transform hauler)
    {
        Matrix4x4 toHauler = hauler.worldToLocalMatrix * renderer.localToWorldMatrix;
        Bounds source = renderer.localBounds;
        var bounds = new Bounds(toHauler.MultiplyPoint3x4(source.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            bounds.Encapsulate(toHauler.MultiplyPoint3x4(new Vector3(
                (i & 1) == 0 ? source.min.x : source.max.x,
                (i & 2) == 0 ? source.min.y : source.max.y,
                (i & 4) == 0 ? source.min.z : source.max.z)));
        }
        return bounds;
    }
}
