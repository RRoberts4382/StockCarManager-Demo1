using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private void DrawWatkinsCanopies(IowaVehicleSite site, List<IowaParkingSpace> campsiteProps,
        Func<Vector2, Vector3> ground, Func<Vector2, float> routeClearance, Func<Vector2, float> pavementDistance)
    {
        var fenceCenters = watkinsInsideFenceCenters;
        var fenceAcross = watkinsInsideFenceAcross;
        var fencePanels = watkinsInsideFencePanels;
        if (fenceCenters == null || fenceAcross == null || fencePanels == null)
            return;

        var models = LoadTracksideCanopies(1.15f, 1.38f);
        if (models.Count == 0)
            return;

        const float fenceCrowdClearance = 4.1f;
        const float maximumTrackDistance = 42f;
        var random = new System.Random(70269);
        var crowdRandom = new System.Random(73193);
        var appearance = new TrackCanopyAppearance(this, definition.id);
        Transform canopyGroup = null;
        var barrels = new IowaPitWorkMesh();
        int barrelCount = 0;
        int nextModel = 0;
        float panelPerMeter = (fenceCenters.Length - 1) / lapLength;
        for (float station = .13f * lapLength; station < .90f * lapLength;
            station += 60f + (float)random.NextDouble() * 42f)
        {
            // Require an uninterrupted section of fence on both sides of the whole site.
            int first = Mathf.FloorToInt((station - 9f) * panelPerMeter);
            int last = Mathf.FloorToInt((station + 9f) * panelPerMeter);
            if (Array.IndexOf(fencePanels, false, first, last - first + 1) >= 0)
                continue;

            float panel = station * panelPerMeter;
            int index = (int)panel;
            Vector3 fence = Vector3.Lerp(fenceCenters[index], fenceCenters[index + 1], panel - index);
            Vector3 inward = Vector3.Lerp(fenceAcross[index], fenceAcross[index + 1], panel - index);
            inward.y = 0f;
            inward = inward.normalized * customLayout.InsideSign;
            Vector3 trackCenter = TrackPoint(station, 0f, out _, out _);
            var acrossFence = Vector3.Cross(Vector3.up, inward);
            float yaw = (float)random.NextDouble() * 32f - 16f;
            // The most visible valances on the shared models face local left and right.
            var heading = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.LookRotation(acrossFence);

            for (int choice = 0; choice < models.Count; choice++)
            {
                var model = models[(nextModel + choice) % models.Count];
                float halfWidth = model.HalfWidth + .15f, halfLength = model.HalfLength + .15f;
                float reach = Mathf.Abs(Vector3.Dot(heading * Vector3.right, inward)) * halfWidth +
                    Mathf.Abs(Vector3.Dot(heading * Vector3.forward, inward)) * halfLength;
                bool large = model.HalfWidth > 1.6f || model.HalfLength > 1.6f;
                bool placed = false;
                for (int attempt = 0; attempt < 7; attempt++)
                {
                    float shift = attempt == 0 ? 0f : (attempt % 2 == 0 ? -1f : 1f) * ((attempt + 1) / 2) * 1.5f;
                    float setback = fenceCrowdClearance + reach + .30f + attempt / 3 * 1.05f;
                    Vector3 center = ground(Flat(fence + inward * setback + acrossFence * shift));
                    var pad = new IowaParkingSpace(center, heading, halfWidth, halfLength);
                    if ((Flat(trackCenter) - Flat(center)).sqrMagnitude > maximumTrackDistance * maximumTrackDistance ||
                        !CanUse(pad, fence, inward) || !FitGrade(pad, out var foot, out var orientation) ||
                        !VisibleOnApproach(station, foot + Vector3.up * 1.95f))
                        continue;

                    // Leave usable space for at least one barrel whenever placing a large tent.
                    IowaParkingSpace barrel = default;
                    if (large && !FindBeside(pad, fence, inward, random, .38f, .38f, out barrel))
                        continue;
                    if (!site.TryReserve(pad))
                        continue;

                    canopyGroup ??= CreateObject("Watkins Glen trackside canopies", transform).transform;
                    appearance.Place(canopyGroup, model, foot, orientation);
                    if (large)
                    {
                        PlaceBarrel(barrel);
                        if (random.Next(2) == 0 && FindBeside(pad, fence, inward, random, .38f, .38f, out barrel))
                            PlaceBarrel(barrel);
                    }

                    if (!soloTestSession)
                    {
                        int people = large ? crowdRandom.Next(1, 5) : crowdRandom.Next(3);
                        for (int i = 0; i < people; i++)
                        {
                            if (!FindBeside(pad, fence, inward, crowdRandom, .48f, 1.45f, out var path) || !site.TryReserve(path))
                                break;
                            Vector3 start = ground(Flat(path.Center - path.Along * .95f));
                            Vector3 end = ground(Flat(path.Center + path.Along * .95f));
                            var heights = new float[5];
                            for (int sample = 0; sample < heights.Length; sample++)
                                heights[sample] = ground(Flat(Vector3.Lerp(start, end, sample / 4f))).y;
                            QueueIowaWalkingFan(start, end, crowdRandom.Next(), groundHeights: heights);
                        }
                    }
                    nextModel = (nextModel + choice + 1) % models.Count;
                    placed = true;
                    break;
                }
                if (placed)
                    break;
            }
        }

        if (barrelCount > 0)
            AddIowaFanFurnishings(barrels, "Watkins Glen canopy trash barrels");

        bool CanUse(IowaParkingSpace pad, Vector3 fence, Vector3 inward)
        {
            float radius = Mathf.Sqrt(pad.HalfWidth * pad.HalfWidth + pad.HalfLength * pad.HalfLength);
            Vector2 center = Flat(pad.Center);
            float inwardExtent = Mathf.Abs(Vector3.Dot(pad.Across, inward)) * pad.HalfWidth +
                Mathf.Abs(Vector3.Dot(pad.Along, inward)) * pad.HalfLength;
            return Vector3.Dot(pad.Center - fence, inward) >= fenceCrowdClearance + inwardExtent &&
                routeClearance(center) > radius + .45f && pavementDistance(center) < -radius - .45f &&
                !WatkinsBetweenPitExitAndTrack(pad.Center) && site.IsClear(pad) &&
                !campsiteProps.Exists(prop => prop.Intersects(pad));
        }

        bool FindBeside(IowaParkingSpace pad, Vector3 fence, Vector3 inward, System.Random placementRandom,
            float halfWidth, float halfLength, out IowaParkingSpace space)
        {
            int side = placementRandom.Next(4);
            for (int attempt = 0; attempt < 16; attempt++)
            {
                int edge = (side + attempt) % 4;
                bool useLongSide = edge < 2;
                Vector3 outwards = (useLongSide ? pad.Across : pad.Along) * (edge % 2 == 0 ? 1f : -1f);
                Vector3 along = useLongSide ? pad.Along : pad.Across;
                float edgeDepth = useLongSide ? pad.HalfWidth : pad.HalfLength;
                float edgeLength = useLongSide ? pad.HalfLength : pad.HalfWidth;
                float offset = ((float)placementRandom.NextDouble() * 2f - 1f) * edgeLength;
                Vector3 point = pad.Center + outwards * (edgeDepth + halfWidth + .4f + attempt / 4 * .4f) + along * offset;
                space = new IowaParkingSpace(ground(Flat(point)), Quaternion.LookRotation(along), halfWidth, halfLength);
                if (!space.Intersects(pad) && CanUse(space, fence, inward))
                    return true;
            }
            space = default;
            return false;
        }

        void PlaceBarrel(IowaParkingSpace barrel)
        {
            if (!site.TryReserve(barrel))
                return;
            AddIowaTrashBarrel(barrels, barrel.Center);
            barrelCount++;
        }

        bool FitGrade(IowaParkingSpace pad, out Vector3 foot, out Quaternion orientation)
        {
            Vector3 width = pad.Across * pad.HalfWidth;
            Vector3 length = pad.Along * pad.HalfLength;
            float a = ground(Flat(pad.Center - width - length)).y;
            float b = ground(Flat(pad.Center + width - length)).y;
            float c = ground(Flat(pad.Center - width + length)).y;
            float d = ground(Flat(pad.Center + width + length)).y;
            Vector3 across = width * 2f + Vector3.up * ((b + d - a - c) * .5f);
            Vector3 forward = length * 2f + Vector3.up * ((c + d - a - b) * .5f);
            Vector3 up = Vector3.Cross(forward, across).normalized;
            orientation = Quaternion.LookRotation(forward, up);
            foot = pad.Center;
            // Seat the feet on small grade changes and skip rough or steep grass.
            foot.y = Mathf.Min(foot.y, (a + b + c + d - Mathf.Abs(a + d - b - c)) * .25f);
            return up.y > .985f && Mathf.Abs(a + d - b - c) < .28f;
        }

        bool VisibleOnApproach(float station, Vector3 roof)
        {
            for (float lead = 34f; lead <= 74f; lead += 20f)
            {
                Vector3 eye = TrackPoint(station - lead, 0f, out var forward, out _) + Vector3.up * 1.4f;
                if (Vector2.Dot(Flat(forward).normalized, Flat(roof - eye).normalized) < .70f)
                    continue;
                bool aboveGround = true;
                for (int sample = 1; sample <= 7; sample++)
                {
                    Vector3 ray = Vector3.Lerp(eye, roof, sample * .125f);
                    if (ground(Flat(ray)).y > ray.y - .15f)
                    {
                        aboveGround = false;
                        break;
                    }
                }
                if (aboveGround)
                    return true;
            }
            return false;
        }

        Vector2 Flat(Vector3 point) => new(point.x, point.z);
    }
}
