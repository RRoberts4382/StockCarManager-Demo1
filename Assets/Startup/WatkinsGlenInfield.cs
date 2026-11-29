using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class WatkinsInfieldArea
    {
        public string name;
        public float width;
        public Vector2[] points;
    }

    [Serializable]
    private sealed class WatkinsInfieldPlan
    {
        public WatkinsInfieldArea[] roads, parking, camping;
    }

    private void DrawWatkinsInfield(Material asphalt)
    {
        var asset = Resources.Load<TextAsset>("Startup/WatkinsGlenInfield");
        if (asset == null || watkinsTerrain == null || pitRoute == null)
            return;
        var plan = JsonUtility.FromJson<WatkinsInfieldPlan>(asset.text);
        var featuresAsset = Resources.Load<TextAsset>("Startup/WatkinsGlenVenueFeatures");
        var features = featuresAsset != null ? JsonUtility.FromJson<WatkinsVenueFeatures>(featuresAsset.text) : null;
        var roads = plan.roads.Concat(features?.roads ?? Array.Empty<WatkinsInfieldArea>())
            .Select(area => (area.width, Points(area))).ToArray();
        var lots = plan.parking.Concat(features?.carParking ?? Array.Empty<WatkinsInfieldArea>())
            .Concat(features?.haulerParking ?? Array.Empty<WatkinsInfieldArea>()).Select(Points).ToArray();
        var protectedRoute = new List<(Vector2 Point, float Radius)>();
        for (float s = 0f; s < lapLength; s += 5f)
        {
            var runoff = WatkinsRunoff(s);
            var edge = TrackPoint(s, 0f, out _, out _);
            protectedRoute.Add((Flat(edge), RoadWidths(s).x * .5f + 3.2f));
            if (runoff.Width > 0f)
            {
                var runoffCenter = TrackPoint(s, runoff.Side * (RoadWidths(s).x * .5f + runoff.Width * .5f), out _, out _);
                protectedRoute.Add((Flat(runoffCenter), runoff.Width * .5f + 2.5f));
            }
        }
        if (watkinsInsideFencePanels != null && watkinsInsideFenceCenters != null)
        {
            for (int i = 0; i < watkinsInsideFenceCenters.Length - 1; i++)
            {
                if (!watkinsInsideFencePanels[i])
                    continue;
                Vector3 a = watkinsInsideFenceCenters[i], b = watkinsInsideFenceCenters[i + 1];
                protectedRoute.Add((Flat(a), 2f));
                protectedRoute.Add((Flat(Vector3.Lerp(a, b, .5f)), 2f));
            }
        }
        foreach (var route in pitRoute)
            for (int i = 0; i <= 100; i++)
                protectedRoute.Add((Flat(PitPosition(route, i / 100f, 0f, 0f)), definition.pitRoad.widthMeters * .5f + 5f));
        foreach (var control in definition.visualCoursePoints ?? Array.Empty<TrackLayoutPoint>())
            protectedRoute.Add((Flat(customLayout.ToTrackSpace(new Vector3(control.x, 0f, control.z))), roadHalfWidth + 5f));

        // Keep route queries local even when the scenery spans the whole infield.
        const float routeCellSize = 20f;
        var routeCells = new Dictionary<Vector2Int, List<(Vector2 Point, float Radius)>>();
        foreach (var sample in protectedRoute)
        {
            float extent = sample.Radius + 16f;
            var first = RouteCell(sample.Point - Vector2.one * extent);
            var last = RouteCell(sample.Point + Vector2.one * extent);
            for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
            {
                var key = new Vector2Int(x, z);
                if (!routeCells.TryGetValue(key, out var bucket))
                    routeCells.Add(key, bucket = new List<(Vector2 Point, float Radius)>());
                bucket.Add(sample);
            }
        }

        Vector2[] outline = roads.SelectMany(r => r.Item2).Concat(lots.SelectMany(l => l)).ToArray();
        if (outline.Length == 0) return;
        // Subdivide the terrain cells with the same diagonal. Each asphalt
        // triangle then lies over one terrain plane, including at clipped edges.
        Vector2 origin = Flat(customLayout.ToTrackSpace(new Vector3(watkinsTerrainX, 0f, watkinsTerrainZ)));
        Vector2 next = Flat(customLayout.ToTrackSpace(new Vector3(watkinsTerrainX + watkinsTerrainStep, 0f, watkinsTerrainZ)));
        float terrainStep = next.x - origin.x;
        float step = terrainStep / Mathf.Max(1, Mathf.CeilToInt(terrainStep / 2f));
        float xmin = origin.x + Mathf.Floor((outline.Min(p => p.x) - 7f - origin.x) / step) * step;
        float zmin = origin.y + Mathf.Floor((outline.Min(p => p.y) - 7f - origin.y) / step) * step;
        int nx = Mathf.CeilToInt((outline.Max(p => p.x) + 7f - xmin) / step);
        int nz = Mathf.CeilToInt((outline.Max(p => p.y) + 7f - zmin) / step);
        var field = new float[nx + 1, nz + 1];
        for (int z = 0; z <= nz; z++)
        for (int x = 0; x <= nx; x++)
        {
            Vector2 point = Grid(x, z);
            float distance = PavementDistance(point);
            field[x, z] = distance < -step * 2f ? distance : Mathf.Min(distance, RouteClearance(point));
        }

        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        var polygon = new List<Vector2>(4);
        for (int z = 0; z < nz; z++)
        for (int x = 0; x < nx; x++)
        {
            Vector2 a = Grid(x, z), b = Grid(x, z + 1), c = Grid(x + 1, z + 1), d = Grid(x + 1, z);
            FillTriangle(a, field[x, z], b, field[x, z + 1], c, field[x + 1, z + 1]);
            FillTriangle(a, field[x, z], c, field[x + 1, z + 1], d, field[x + 1, z]);
        }
        if (triangles.Count > 0)
        {
            // Keep pavement in manageable meshes while retaining shared edge positions.
            for (int start = 0; start < triangles.Count; start += 60000)
            {
                int count = Mathf.Min(60000, triangles.Count - start);
                int first = triangles[start], last = triangles[start + count - 1];
                // Fan indices are not monotone, so take the actual vertex interval.
                for (int i = start; i < start + count; i++)
                {
                    first = Mathf.Min(first, triangles[i]);
                    last = Mathf.Max(last, triangles[i]);
                }
                int[] faces = triangles.GetRange(start, count).Select(i => i - first).ToArray();
                AddRoadMesh("Watkins Glen infield asphalt", asphalt,
                    vertices.GetRange(first, last - first + 1).ToArray(), faces, castShadows: false);
            }
        }

        var site = new IowaVehicleSite(transform);
        var parkedCars = new IowaRvMesh();
        if (features != null)
            DrawWatkinsVenueFeatures(features, site, Points, Ground, RouteClearance, RoadDistance, parkedCars);
        var campers = new IowaRvMesh();
        var carts = new IowaRvMesh();
        var grills = new IowaRvMesh();
        var occupied = new List<Vector2>();
        var campsiteProps = new List<IowaParkingSpace>();
        int campsiteIndex = 0;
        int seed = 22051;

        // Put the inside-wall row first so the camping grids cannot displace it.
        // Where a service lane, runoff, or the alternate course is close,
        // move the campsite farther into the infield or leave the opening clear.
        const float turnFour = .310f;
        const float carouselExit = .654f;
        const float wallRowPitch = 4.4f;
        float inside = customLayout.InsideSign;
        var wallSetbacks = new[] { 15f, 20f, 25f };
        int wallRowCount = 0;
        Vector2 firstWallSite = default, firstWallAlong = default, firstWallInward = default;
        for (float station = turnFour * lapLength; station <= carouselExit * lapLength; station += wallRowPitch)
        {
            Vector3 center = TrackPoint(station, 0f, out var tangent, out _);
            Vector2 along = Flat(tangent).normalized;
            Vector2 inward = new Vector2(along.y, -along.x) * inside;
            foreach (float setback in wallSetbacks)
            {
                Vector2 p = Flat(center) + inward * (RoadWidths(station).x * .5f + setback + WatkinsInfieldWallMove);
                if (!ClearCampsite(p, 5f, 3.6f) || !PlaceCampsite(p, along, inward, null, true))
                    continue;
                if (wallRowCount == 0)
                    (firstWallSite, firstWallAlong, firstWallInward) = (p, along, inward);
                wallRowCount++;
                break;
            }
        }

        // Continue the first Esses row into the infield so the fronts and
        // broad sides of the RVs interrupt the on-board sightline.
        int inwardRowCount = 0;
        if (wallRowCount > 0)
        {
            for (int slot = 1; slot <= 11; slot++)
            {
                Vector2 p = firstWallSite + firstWallInward * (slot * 15f);
                if (ClearCampsite(p, 5f) && PlaceCampsite(p, firstWallAlong, firstWallInward, null, true))
                    inwardRowCount++;
            }
        }

        foreach (var zone in plan.camping)
        {
            var points = Points(zone);
            Vector2 start = points[0], along = (points[1] - start).normalized;
            float left = points.Min(p => p.x), right = points.Max(p => p.x);
            float bottom = points.Min(p => p.y), top = points.Max(p => p.y);
            int placed = 0;
            for (float z = bottom + 7f; z < top && placed < 14; z += 14f)
            for (float x = left + 7f; x < right && placed < 14; x += 15f)
            {
                var p = new Vector2(x, z);
                if (PolygonDistance(p, points) < 7f || !ClearCampsite(p, 7f))
                    continue;
                if (PlaceCampsite(p, along, new Vector2(-along.y, along.x), points, false))
                    placed++;
            }
        }

        Color32[] colors =
        {
            new Color32(225, 223, 213, 255), new Color32(177, 172, 153, 255),
            new Color32(185, 196, 204, 255), new Color32(214, 204, 188, 255),
            new Color32(92, 121, 127, 255), new Color32(136, 101, 73, 255),
            new Color32(96, 107, 128, 255), new Color32(141, 110, 98, 255),
            new Color32(46, 61, 69, 255), new Color32(42, 42, 41, 255),
            new Color32(173, 175, 169, 255), new Color32(137, 49, 43, 255)
        };
        var palette = colors.Select(color => MakeMaterial(color)).ToArray();
        AddIowaVehicleMesh("Watkins Glen Esses parked cars", parkedCars, palette);
        AddIowaVehicleMesh("Watkins Glen camping RVs", campers, palette);
        AddIowaVehicleMesh("Watkins Glen camping golf carts", carts, palette);
        AddIowaVehicleMesh("Watkins Glen camping grills", grills, palette);
        DrawWatkinsCanopies(site, campsiteProps, Ground, RouteClearance, PavementDistance);
        DrawWatkinsTrees(ClearTree, Ground);
        int fenceFans = AddFenceFans();
#if UNITY_EDITOR
        Debug.Log($"WATKINS GLEN CAMPSITES: {campsiteIndex} RV placements, including {wallRowCount} inside-wall sites " +
            $"and {inwardRowCount} inward-row sites. {fenceFans} fence fans.");
#endif

        Vector2 Grid(int x, int z) => new Vector2(xmin + x * step, zmin + z * step);
        Vector2[] Points(WatkinsInfieldArea area) => area.points.Select(p =>
            Flat(customLayout.ToTrackSpace(new Vector3(p.x, 0f, p.y)))).ToArray();
        Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);
        Vector3 Ground(Vector2 p)
        {
            var world = new Vector3(p.x, 0f, p.y);
            world.y = WatkinsInfieldTerrainHeight(world);
            return world;
        }

        Vector2Int RouteCell(Vector2 p) =>
            new Vector2Int(Mathf.FloorToInt(p.x / routeCellSize), Mathf.FloorToInt(p.y / routeCellSize));

        float RouteClearance(Vector2 p)
        {
            float clearance = float.PositiveInfinity;
            if (!routeCells.TryGetValue(RouteCell(p), out var candidates))
                return clearance;
            foreach (var sample in candidates)
                clearance = Mathf.Min(clearance, Vector2.Distance(p, sample.Point) - sample.Radius);
            return clearance;
        }

        float RoadDistance(Vector2 p)
        {
            float distance = float.NegativeInfinity;
            foreach (var road in roads)
            {
                var points = road.Item2;
                for (int i = 1; i < points.Length; i++)
                    distance = Mathf.Max(distance, road.width * .5f - SegmentDistance(p, points[i - 1], points[i]));
            }
            return distance;
        }

        float PavementDistance(Vector2 p)
        {
            float distance = RoadDistance(p);
            foreach (var lot in lots)
                distance = Mathf.Max(distance, PolygonDistance(p, lot));
            return distance;
        }

        bool ClearCampsite(Vector2 p, float margin, float spacing = 11.4f) =>
            RouteClearance(p) > margin + 6f && PavementDistance(p) < -margin &&
            !occupied.Any(other => (p - other).sqrMagnitude < spacing * spacing);
        bool ClearTree(Vector2 p, float crown) => RouteClearance(p) > crown + 1.5f &&
            PavementDistance(p) < -crown - .8f &&
            site.IsClear(new IowaParkingSpace(Ground(p), Quaternion.identity, crown, crown)) &&
            !occupied.Any(other => (p - other).sqrMagnitude < (crown + 9f) * (crown + 9f));
        bool ClearProp(Vector2 p, Vector2[] zone) => (zone == null || PolygonDistance(p, zone) > 1.5f) &&
            RouteClearance(p) > 7f && PavementDistance(p) < -1.8f &&
            site.IsClear(new IowaParkingSpace(Ground(p), Quaternion.identity, .75f, 1.1f)) &&
            !occupied.Take(occupied.Count - 1).Any(other => (p - other).sqrMagnitude < 48f);

        int AddFenceFans()
        {
            var panels = watkinsInsideFencePanels;
            var centers = watkinsInsideFenceCenters;
            var across = watkinsInsideFenceAcross;
            if (soloTestSession || panels == null || centers == null || across == null)
                return 0;

            const float firstStation = 4f;
            const float nearDepth = .80f;
            const float farDepth = 3.58f;
            const float peoplePerMeter = 3.39f;
            const float featherLength = 18f;
            const float minimumSpacing = .64f;
            const float personCellSize = .45f;
            float toPanel = (centers.Length - 1) / lapLength;
            float pitBuffer = definition.pitRoad.widthMeters * .5f + 1.3f;
            var random = new System.Random(26353);
            var people = new Dictionary<Vector2Int, Vector2>();
            int sectionCount = Mathf.Max(1, Mathf.CeilToInt((lapLength - 2f * firstStation) / 2f));
            float sectionLength = (lapLength - 2f * firstStation) / sectionCount;
            int count = 0;
            int runStart = -1;

            // Find crowd stretches using actual fan clearances, so an access gap can
            // end a crowd even when the nearby fence panels continue uninterrupted.
            for (int section = 0; section <= sectionCount; section++)
            {
                float middle = firstStation + (section + .5f) * sectionLength;
                bool open = section < sectionCount &&
                    (TryFanPosition(middle, nearDepth, out _, out _) ||
                     TryFanPosition(middle, (nearDepth + farDepth) * .5f, out _, out _) ||
                     TryFanPosition(middle, farDepth, out _, out _));
                if (open)
                {
                    if (runStart < 0)
                        runStart = section;
                }
                else if (runStart >= 0)
                {
                    FillStretch(runStart, section);
                    runStart = -1;
                }
            }
            return count;

            void FillStretch(int start, int end)
            {
                for (int section = start; section < end; section++)
                {
                    float fromEnd = Mathf.Min(section - start + .5f, end - section - .5f) * sectionLength;
                    float density = Mathf.SmoothStep(0f, 1f, fromEnd / featherLength);
                    int target = Mathf.FloorToInt(sectionLength * peoplePerMeter * density + (float)random.NextDouble());
                    float begin = firstStation + section * sectionLength;
                    int placed = 0;
                    for (int attempt = 0; attempt < target * 3 && placed < target; attempt++)
                    {
                        float station = begin + (float)random.NextDouble() * sectionLength;
                        float depth = Mathf.Lerp(nearDepth, farDepth, (float)random.NextDouble());
                        if (!TryFanPosition(station, depth, out var position, out var facing) ||
                            !ClaimFanSpace(Flat(position)))
                            continue;
                        QueueIowaStandingFan(position, facing, seed++);
                        count++;
                        placed++;
                    }
                }
            }

            bool TryFanPosition(float station, float depth, out Vector3 position, out Vector3 facing)
            {
                position = facing = default;
                int before = Mathf.Max(0, Mathf.FloorToInt((station - 3.25f) * toPanel));
                int after = Mathf.Min(panels.Length - 2, Mathf.FloorToInt((station + 3.25f) * toPanel));
                for (int i = before; i <= after; i++)
                    if (!panels[i])
                        return false;

                float panel = station * toPanel;
                int index = Mathf.FloorToInt(panel);
                float t = panel - index;
                Vector3 infield = Vector3.Lerp(across[index], across[index + 1], t).normalized * inside;
                Vector3 fence = Vector3.Lerp(centers[index], centers[index + 1], t);
                Vector2 p = Flat(fence + infield * depth);
                if (RoadDistance(p) > -1.2f || lots.Any(lot => PolygonDistance(p, lot) > -.5f))
                    return false;

                position = Ground(p);
                facing = -infield;
                if (WatkinsBetweenPitExitAndTrack(position) ||
                    !site.IsClear(new IowaParkingSpace(position, Quaternion.identity, .46f, .46f)))
                    return false;

                Vector3 source = customLayout.ToSourceSpace(position);
                source.y = 0f;
                return !pitRoute.Any(route => (route.Sample(route.ClosestFraction(source)) - source).sqrMagnitude <
                    pitBuffer * pitBuffer);
            }

            bool ClaimFanSpace(Vector2 point)
            {
                int col = Mathf.FloorToInt(point.x / personCellSize);
                int row = Mathf.FloorToInt(point.y / personCellSize);
                for (int x = col - 2; x <= col + 2; x++)
                for (int z = row - 2; z <= row + 2; z++)
                    if (people.TryGetValue(new Vector2Int(x, z), out Vector2 neighbor) &&
                        (point - neighbor).sqrMagnitude < minimumSpacing * minimumSpacing)
                        return false;

                people.Add(new Vector2Int(col, row), point);
                return true;
            }
        }

        bool PlaceCampsite(Vector2 p, Vector2 along, Vector2 awayFromTrack, Vector2[] zone, bool wallRow)
        {
            var heading = Quaternion.LookRotation(new Vector3(along.x, 0f, along.y));
            var rvHeading = heading;
            if (wallRow)
            {
                // The RV model's windshield faces local +Z.
                Vector2 front = p - awayFromTrack * 6f;
                Vector2 rear = p + awayFromTrack * 6f;
                if (PavementDistance(front) >= -1.6f || PavementDistance(rear) >= -1.6f ||
                    RouteClearance(front) <= 2f || RouteClearance(rear) <= 2f)
                    return false;
                rvHeading = Quaternion.LookRotation(new Vector3(-awayFromTrack.x, 0f, -awayFromTrack.y));
            }
            if (!campers.AddRv(site, Ground(p), rvHeading, wallRow ? 0f : 2f).HasValue)
                return false;
            occupied.Add(p);
            campsiteIndex++;

            // Keep people and campsite equipment on the infield side of the RV.
            var cart = p + along * (wallRow ? 1.4f : 7.2f) + awayFromTrack * (wallRow ? 9.4f : 3.7f);
            var grill = p - along * (wallRow ? 1.4f : 3f) + awayFromTrack * (wallRow ? 6.8f : 3.6f);
            var fan = grill + awayFromTrack * 1.2f;
            if (campsiteIndex % 3 == 0 && ClearProp(cart, zone))
            {
                Vector3 position = Ground(cart);
                carts.AddGolfCart(position, heading, campsiteIndex % 8);
                campsiteProps.Add(new IowaParkingSpace(position, heading, .85f, 1.35f));
            }
            if ((wallRow || campsiteIndex % 2 == 0) && ClearProp(grill, zone))
            {
                Vector3 position = Ground(grill);
                grills.AddGrill(position, heading, campsiteIndex % 4 == 0);
                campsiteProps.Add(new IowaParkingSpace(position, heading, .58f, .58f));
            }
            if (ClearProp(fan, zone))
            {
                Vector3 position = Ground(fan);
                QueueIowaStandingFan(position, new Vector3(-awayFromTrack.x, 0f, -awayFromTrack.y), seed++);
                campsiteProps.Add(new IowaParkingSpace(position, Quaternion.identity, .46f, .46f));
            }
            return true;
        }

        void FillTriangle(Vector2 a, float da, Vector2 b, float db, Vector2 c, float dc)
        {
            if (da < 0f && db < 0f && dc < 0f)
                return;
            polygon.Clear();
            Clip(a, da, b, db);
            Clip(b, db, c, dc);
            Clip(c, dc, a, da);
            int start = vertices.Count;
            foreach (Vector2 p in polygon)
                vertices.Add(Ground(p) + Vector3.up * .016f);
            for (int i = 1; i + 1 < polygon.Count; i++)
            {
                triangles.Add(start);
                triangles.Add(start + i);
                triangles.Add(start + i + 1);
            }
        }

        void Clip(Vector2 a, float da, Vector2 b, float db)
        {
            if (da >= 0f) polygon.Add(a);
            if ((da < 0f) != (db < 0f)) polygon.Add(Vector2.Lerp(a, b, da / (da - db)));
        }
    }

    private float WatkinsInfieldTerrainHeight(Vector3 point)
    {
        Vector3 source = customLayout.ToSourceSpace(point);
        float x = Mathf.Clamp((source.x - watkinsTerrainX) / watkinsTerrainStep, 0f, watkinsTerrainWidth - 1);
        float z = Mathf.Clamp((source.z - watkinsTerrainZ) / watkinsTerrainStep, 0f, watkinsTerrainDepth - 1);
        int col = Mathf.Min((int)x, watkinsTerrainWidth - 2);
        int row = Mathf.Min((int)z, watkinsTerrainDepth - 2);
        int i = row * watkinsTerrainWidth + col;
        float tx = x - col, tz = z - row;
        float a = watkinsTerrain[i], c = watkinsTerrain[i + watkinsTerrainWidth + 1];
        return tz >= tx
            ? a * (1f - tz) + watkinsTerrain[i + watkinsTerrainWidth] * (tz - tx) + c * tx
            : a * (1f - tx) + watkinsTerrain[i + 1] * (tx - tz) + c * tz;
    }

    private static float SegmentDistance(Vector2 point, Vector2 start, Vector2 end)
    {
        Vector2 edge = end - start;
        float t = Mathf.Clamp01(Vector2.Dot(point - start, edge) / Mathf.Max(.001f, edge.sqrMagnitude));
        return Vector2.Distance(point, start + t * edge);
    }

    private static float PolygonDistance(Vector2 p, Vector2[] points)
    {
        float distance = float.PositiveInfinity;
        bool inside = false;
        for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
        {
            Vector2 a = points[j], b = points[i];
            distance = Mathf.Min(distance, SegmentDistance(p, a, b));
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside ? distance : -distance;
    }
}
