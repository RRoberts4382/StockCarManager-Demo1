using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class WatkinsVenueFeatures
    {
        public WatkinsInfieldArea[] roads, carParking, stands, buildings, garage, haulerParking;
    }

    private void DrawWatkinsVenueFeatures(WatkinsVenueFeatures plan, IowaVehicleSite site,
        Func<WatkinsInfieldArea, Vector2[]> points, Func<Vector2, Vector3> ground,
        Func<Vector2, float> routeClearance, Func<Vector2, float> roadDistance,
        IowaRvMesh parkedCars)
    {
        var concrete = MakeMaterial(new Color32(156, 155, 146, 255));
        var roof = MakeMaterial(new Color32(207, 213, 212, 255));
        var glazing = MakeMaterial(new Color32(61, 79, 85, 255));
        var aluminum = MakeMaterial(new Color32(174, 183, 189, 255));
        var standBlue = MakeMaterial(new Color32(59, 94, 132, 255));
        var door = MakeMaterial(new Color32(102, 111, 114, 255));
        var structures = CreateObject("Watkins Glen venue buildings and grandstands", transform).transform;

        var existingStands = new List<Bounds>();
        foreach (var item in GetComponentsInChildren<Transform>(true))
        {
            if (!item.name.Contains("Grandstand", StringComparison.OrdinalIgnoreCase) &&
                !item.name.Contains("Bleachers", StringComparison.OrdinalIgnoreCase))
                continue;
            var renderers = item.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                continue;
            Bounds combined = renderers[0].bounds;
            foreach (var renderer in renderers)
                combined.Encapsulate(renderer.bounds);
            existingStands.Add(combined);
        }

        foreach (var area in plan.stands)
            AddGrandstand(area);
        foreach (var area in plan.buildings)
            AddBuilding(area, false);
        foreach (var area in plan.garage)
            AddBuilding(area, true);
        AddHaulers();
        AddEssesParking();

        void AddGrandstand(WatkinsInfieldArea area)
        {
            Vector2[] shape = points(area);
            Vector2 center = Mean(shape);
            Vector2 face = FacingTrack(center);
            Vector2 across = new Vector2(face.y, -face.x);
            float halfWidth = Mathf.Clamp(HalfExtent(shape, center, across) * .90f, 8f, 36f);
            float halfDepth = Mathf.Clamp(HalfExtent(shape, center, face) * .90f, 4.4f, 8f);
            var rotation = Rotation(face);
            foreach (float setback in new[] { 0f, 5f, 10f, 17f, 24f })
            {
                Vector2 place = center - face * setback;
                if (!ClearStructure(place, across, face, halfWidth, halfDepth, true))
                    continue;
                if (!site.TryReserve(new IowaParkingSpace(ground(place), rotation, halfWidth, halfDepth)))
                    continue;

                var group = CreateObject("Watkins Glen " + area.name, structures).transform;
                group.localPosition = ground(place);
                group.localRotation = rotation;
                const int rows = 8;
                int bays = Mathf.Max(1, Mathf.CeilToInt(2f * halfWidth / 11f));
                float width = 2f * halfWidth / bays;
                float tread = 2f * halfDepth / rows;
                for (int bay = 0; bay < bays; bay++)
                {
                    float x = -halfWidth + (bay + .5f) * width;
                    Vector2 bayCenter = place + across * x;
                    float floor = Mathf.Max(ground(bayCenter + face * halfDepth).y,
                        ground(bayCenter - face * halfDepth).y) - group.localPosition.y;
                    for (int row = 0; row < rows; row++)
                    {
                        float z = halfDepth - (row + .5f) * tread;
                        float rise = .55f + row * .38f;
                        Box("Grandstand deck", group, new Vector3(x, floor + rise - .12f, z),
                            new Vector3(width, .24f, tread), aluminum);
                        Box("Grandstand bench", group, new Vector3(x, floor + rise + .15f, z - .18f),
                            new Vector3(width - .8f, .20f, .32f), row % 4 == 0 ? standBlue : aluminum);
                    }
                    Box("Grandstand rear support", group, new Vector3(x, floor + 1.05f, -halfDepth + .5f),
                        new Vector3(.35f, 4.7f, .4f), concrete);
                }
                return;
            }
        }

        void AddBuilding(WatkinsInfieldArea area, bool garage)
        {
            Vector2[] shape = points(area);
            Vector2 center = Mean(shape);
            Vector2 across = LongSide(shape);
            Vector2 face = new Vector2(-across.y, across.x);
            if (Vector2.Dot(face, FacingTrack(center)) < 0f)
                face = -face;
            across = new Vector2(face.y, -face.x);
            float halfWidth = Mathf.Clamp(HalfExtent(shape, center, across) * .82f, 4f, garage ? 51f : 76f);
            float halfDepth = Mathf.Clamp(HalfExtent(shape, center, face) * .78f, 3f, garage ? 12f : 10f);
            var rotation = Rotation(face);
            foreach (float setback in new[] { 0f, 3f, 7f, 12f })
            {
                Vector2 place = center - face * setback;
                if (!ClearStructure(place, across, face, halfWidth, halfDepth, false))
                    continue;
                if (!site.TryReserve(new IowaParkingSpace(ground(place), rotation, halfWidth + 1f, halfDepth + 1f)))
                    continue;

                var group = CreateObject("Watkins Glen " + area.name, structures).transform;
                var basePoint = ground(place);
                float high = basePoint.y, low = high;
                foreach (float x in new[] { -halfWidth, halfWidth })
                foreach (float z in new[] { -halfDepth, halfDepth })
                {
                    float y = ground(place + across * x + face * z).y;
                    high = Mathf.Max(high, y);
                    low = Mathf.Min(low, y);
                }
                group.localPosition = new Vector3(basePoint.x, high, basePoint.z);
                group.localRotation = rotation;
                float height = garage ? 6f : 5.5f;
                float foundation = high - low + .2f;
                Box("Building walls and foundation", group, new Vector3(0f, (height - foundation) * .5f, 0f),
                    new Vector3(halfWidth * 2f, height + foundation, halfDepth * 2f), concrete);
                Box("Roof", group, Vector3.up * (height + .18f),
                    new Vector3(halfWidth * 2f + .7f, .36f, halfDepth * 2f + .7f), roof);
                int bays = Mathf.Max(1, Mathf.FloorToInt(halfWidth * 2f / (garage ? 5.2f : 7.5f)));
                float spacing = halfWidth * 2f / bays;
                for (int i = 0; i < bays; i++)
                    Box(garage ? "Garage bay door" : "Building window", group,
                        new Vector3(-halfWidth + (i + .5f) * spacing, garage ? 1.85f : 2.8f, halfDepth + .04f),
                        new Vector3(spacing * .73f, garage ? 3.7f : 1.25f, .10f), garage ? door : glazing);
                return;
            }
        }

        void AddHaulers()
        {
            var prefab = Resources.Load<GameObject>("Startup/RaceHauler");
            if (prefab == null)
                return;
            var group = CreateObject("Watkins Glen parked race haulers", transform).transform;
            var block = new MaterialPropertyBlock();
            int count = 0;
            foreach (var area in plan.haulerParking)
            {
                Vector2[] shape = points(area);
                Vector2 center = Mean(shape);
                Vector2 across = LongSide(shape);
                Vector2 face = new Vector2(-across.y, across.x);
                if (Vector2.Dot(face, FacingTrack(center)) < 0f)
                    face = -face;
                float width = HalfExtent(shape, center, across) * 2f;
                int bays = Mathf.Max(1, Mathf.FloorToInt(width / 5.7f));
                for (int bay = 0; bay < bays; bay++)
                {
                    Vector2 place = center + across * ((bay + .5f - bays * .5f) * 5.7f);
                    if (PolygonDistance(place - face * 8.5f, shape) < .5f ||
                        PolygonDistance(place + face * 8.5f, shape) < .5f ||
                        !ClearStructure(place, across, face, 1.8f, 9.2f, false))
                        continue;
                    var position = ground(place) + Vector3.up * .025f;
                    var heading = Rotation(face);
                    if (!site.TryReserve(new IowaParkingSpace(position, heading, 1.8f, 9.2f)))
                        continue;
                    var hauler = Instantiate(prefab, group, false);
                    hauler.name = $"Watkins Glen hauler {++count}";
                    hauler.transform.SetLocalPositionAndRotation(position, heading);
                    var paint = TeamLivery(count);
                    foreach (var renderer in hauler.GetComponentsInChildren<Renderer>(true))
                    {
                        renderer.gameObject.layer = PreviewLayer;
                        var slots = renderer.sharedMaterials;
                        for (int slot = 0; slot < slots.Length; slot++)
                        {
                            string name = slots[slot]?.name;
                            if (name == null || !name.StartsWith("Hauler ", StringComparison.Ordinal))
                                continue;
                            if (!name.StartsWith("Hauler Primary Paint", StringComparison.Ordinal) &&
                                !name.StartsWith("Hauler Roof Paint", StringComparison.Ordinal) &&
                                !name.StartsWith("Hauler Accent Paint", StringComparison.Ordinal))
                                continue;
                            block.Clear();
                            block.SetColor("_BaseColor", name.StartsWith("Hauler Accent Paint", StringComparison.Ordinal)
                                ? paint.HoodAndTrunk : paint.RoofAndSides);
                            renderer.SetPropertyBlock(block, slot);
                        }
                    }
                    foreach (var collider in hauler.GetComponentsInChildren<Collider>())
                        collider.enabled = false;
                }
            }
        }

        void AddEssesParking()
        {
            Vector2[][] pads = plan.carParking.Select(points).ToArray();
            int count = 0;
            float side = customLayout.InsideSign;
            for (float station = .10f * lapLength; station <= .265f * lapLength; station += 3.25f)
            {
                float edge = RoadWidths(station).x * .5f;
                Vector3 course = TrackPoint(station, 0f, out _, out _);
                Vector2 trackPoint = new Vector2(course.x, course.z);
                for (float depth = 8f + WatkinsInfieldWallMove; depth < 59f; depth += 5.8f)
                {
                    var sample = TrackPoint(station, side * (edge + depth), out _, out _);
                    Vector2 p = new Vector2(sample.x, sample.z);
                    Vector2 face = (trackPoint - p).normalized;
                    if (!pads.Any(pad => PolygonDistance(p, pad) > 2.7f) || roadDistance(p) >= -2.5f ||
                        routeClearance(p - face * 2.4f) < 1.2f ||
                        !site.TryReserve(new IowaParkingSpace(ground(p), Rotation(face), 1.15f, 2.55f)))
                        continue;
                    parkedCars.AddParkedCar(ground(p) + Vector3.up * .025f, Rotation(face), count % 3, 2.17f, count % 8);
                    count++;
                }
            }
        }

        bool ClearStructure(Vector2 center, Vector2 across, Vector2 face, float halfWidth, float halfDepth, bool stand)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(halfWidth * 2f / 6f));
            for (int i = 0; i <= steps; i++)
            {
                Vector2 row = center + across * Mathf.Lerp(-halfWidth, halfWidth, i / (float)steps);
                foreach (float z in new[] { -halfDepth, 0f, halfDepth })
                {
                    Vector2 p = row + face * z;
                    if (routeClearance(p) <= .9f || roadDistance(p) >= -.35f)
                        return false;
                    if (stand && existingStands.Any(b =>
                        {
                            Vector3 world = transform.TransformPoint(ground(p));
                            return world.x >= b.min.x - 2f && world.x <= b.max.x + 2f &&
                                world.z >= b.min.z - 2f && world.z <= b.max.z + 2f;
                        }))
                        return false;
                }
            }
            return true;
        }

        Vector2 FacingTrack(Vector2 p)
        {
            float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, ground(p));
            Vector3 center = TrackPoint(station, 0f, out _, out _);
            return (new Vector2(center.x, center.z) - p).normalized;
        }

        Quaternion Rotation(Vector2 face) => Quaternion.LookRotation(new Vector3(face.x, 0f, face.y));
        Vector2 Mean(Vector2[] shape) => shape.Aggregate(Vector2.zero, (sum, p) => sum + p) / shape.Length;
        float HalfExtent(Vector2[] shape, Vector2 center, Vector2 axis) =>
            shape.Max(p => Mathf.Abs(Vector2.Dot(p - center, axis)));

        Vector2 LongSide(Vector2[] shape)
        {
            Vector2 along = Vector2.right;
            float best = 0f;
            for (int i = 0; i < shape.Length; i++)
            {
                Vector2 edge = shape[(i + 1) % shape.Length] - shape[i];
                if (edge.sqrMagnitude <= best)
                    continue;
                along = edge.normalized;
                best = edge.sqrMagnitude;
            }
            return along;
        }
    }
}
