using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class IndianapolisSceneryLayout
    {
        public IndianapolisSceneryFeature[] features;
        public IndianapolisBuildingFinish[] modelFinishes;
    }

    [Serializable]
    private sealed class IndianapolisSceneryFeature
    {
        public string name, kind, finish;
        public Vector2[] points;
        public Vector2 facing;
        public IndianapolisBuildingPlacement model;
        public float heightMeters, seatTopMeters, widthMeters, liftMeters, spacingMeters, roadJoinRadiusMeters;
        public int floors, roadJoinEdge;
        public bool windows, suites, canopy, apronAsphalt, joinsPitEntry, blendIntoPit;
    }

    private void AddIndianapolisRacewayScenery(IndianapolisTerrainGrid terrain, Material apronAsphalt)
    {
        var asset = Resources.Load<TextAsset>("Startup/IndianapolisRacewayScenery");
        var layout = asset == null ? null : JsonUtility.FromJson<IndianapolisSceneryLayout>(asset.text);
        if (layout?.features == null)
        {
            Debug.LogError("Indianapolis Raceway Park is missing its measured scenery controls.");
            return;
        }

        var venue = CreateObject("Indianapolis Raceway Park measured scenery", transform).transform;
        grandstandScenery = CreateObject("IRP Grandstands", venue);
        var palette = new Dictionary<string, Material>(StringComparer.Ordinal);
        var modelFinishes = new Dictionary<string, IndianapolisBuildingFinish>(StringComparer.Ordinal);
        if (layout.modelFinishes != null)
            foreach (var finish in layout.modelFinishes)
                modelFinishes.Add(finish.name, finish);
        var apronEdge = new IndianapolisRoadEdge(terrain.ApronVertices, 2, closed: true);
        var pitEntryEdge = new IndianapolisRoadEdge(terrain.PitEntryVertices, IndianapolisPitRibbonStrips + 1, closed: false);
        var perimeterAccess = new List<Vector2[]>();
        var draped = new List<(Vector3[] vertices, IReadOnlyList<int> triangles)>();
        var standLevels = new Dictionary<IndianapolisSceneryFeature, float>();
        float Ground(Vector2 point) => terrain.HeightAt(point.x, point.y);

        // Draped pavement is generated against one base grade before its terrain beds are lowered.
        foreach (var feature in layout.features)
            if (feature.kind is "surface" or "path")
                AddFeature(feature);
        foreach (var (vertices, triangles) in draped)
            terrain.AddDrapedPavement(vertices, triangles);

        foreach (var feature in layout.features)
        {
            if (feature.kind != "grandstand")
                continue;
            float level = IndianapolisStandLevel(feature, terrain.FinishedSurfaceHeightAt);
            standLevels.Add(feature, level);
            var pad = new IndianapolisSceneryMesh();
            BuildIndianapolisSurface(feature.points, pad, _ => level, spacing: 2.5f);
            terrain.AddGrandstandPad(pad.vertices.ToArray(), pad.triangles[0]);
        }
        terrain.BlendPavementEdges(gradePitEntryMedian: true);
        foreach (var feature in layout.features)
            if (feature.kind is not ("surface" or "path"))
                AddFeature(feature);
        AddIndianapolisInfieldWall(terrain.HeightAt, terrain.PitEntryVertices, perimeterAccess);

        void AddFeature(IndianapolisSceneryFeature feature)
        {
            var geometry = new IndianapolisSceneryMesh();
            string[] finishes;
            switch (feature.kind)
            {
                case "grandstand":
                    BuildIndianapolisStand(feature, geometry, standLevels[feature]);
                    finishes = new[] { "bleacher", "tread", "steel", "window", "light_metal" };
                    break;
                case "building":
                    if (!string.IsNullOrEmpty(feature.model?.resource) &&
                        AddIndianapolisBuildingModel(feature, venue, terrain.FinishedSurfaceHeightAt, modelFinishes, palette))
                        return;
                    BuildIndianapolisBuilding(feature, geometry, Ground);
                    finishes = new[] { "body", "window", "steel", feature.finish };
                    break;
                case "path":
                    BuildIndianapolisPath(feature, geometry, Ground);
                    finishes = new[] { feature.finish };
                    break;
                case "water":
                    var waterCenter = IndianapolisOutlineCenter(feature.points);
                    float waterLevel = Ground(waterCenter) + feature.liftMeters;
                    BuildIndianapolisSurface(feature, geometry, _ => waterLevel, flat: true);
                    finishes = new[] { feature.finish };
                    break;
                case "surface":
                    if (feature.roadJoinRadiusMeters > 0f)
                        feature.points = (feature.joinsPitEntry ? pitEntryEdge : apronEdge).Extend(feature);
                    if (feature.roadJoinRadiusMeters > 0f || feature.blendIntoPit)
                    {
                        feature.spacingMeters = Mathf.Min(feature.spacingMeters, 1f);
                        BuildIndianapolisSurface(feature, geometry,
                            point => terrain.BlendRoadGrade(point, Ground(point) + feature.liftMeters));
                    }
                    else
                        BuildIndianapolisSurface(feature, geometry, point => Ground(point) + feature.liftMeters);
                    finishes = new[] { feature.finish };
                    break;
                default:
                    return;
            }
            if (geometry.vertices.Count == 0)
            {
                Debug.LogWarning($"No procedural scenery geometry was made for {feature.name}.");
                return;
            }
            if (IsIndianapolisPerimeterAccess(feature.name))
                perimeterAccess.Add(feature.points);
            if (feature.kind is "surface" or "path")
                draped.Add((geometry.vertices.ToArray(), geometry.triangles[0]));
            var parent = feature.kind == "grandstand" ? grandstandScenery.transform : venue;
            var item = CreateObject($"IRP {feature.name}", parent);
            var mesh = new Mesh { name = item.name };
            if (geometry.vertices.Count > ushort.MaxValue)
                mesh.indexFormat = IndexFormat.UInt32;
            var uv = new Vector2[geometry.vertices.Count];
            for (int i = 0; i < uv.Length; i++)
            {
                Vector3 point = geometry.vertices[i];
                uv[i] = new Vector2(point.x, point.z) * .25f;
                geometry.vertices[i] = customLayout.ToTrackSpace(point);
            }
            mesh.SetVertices(geometry.vertices);
            mesh.uv = uv;
            mesh.subMeshCount = finishes.Length;
            var paints = new Material[finishes.Length];
            for (int i = 0; i < finishes.Length; i++)
            {
                mesh.SetTriangles(geometry.triangles[i], i);
                if (feature.apronAsphalt)
                {
                    paints[i] = apronAsphalt;
                    continue;
                }
                if (!palette.TryGetValue(finishes[i], out var paint))
                {
                    paint = MakeMaterial(IndianapolisSceneryColor(finishes[i]));
                    paint.name = $"IRP {finishes[i].Replace('_', ' ')}";
                    paint.SetFloat("_Smoothness", finishes[i] is "window" or "water" ? .44f : .14f);
                    palette.Add(finishes[i], paint);
                }
                paints[i] = paint;
            }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            roadMeshes.Add(mesh);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = paints;
            if (feature.kind is "surface" or "path" or "water")
                renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private sealed class IndianapolisRoadEdge
    {
        private const float MouthUnderlap = .18f;
        private readonly Vector2[] edge;
        private readonly Vector2[] towardPavement;
        private readonly float[] distance;
        private readonly int segmentCount;
        private readonly bool closed;
        private float Length => distance[segmentCount];

        internal IndianapolisRoadEdge(Vector3[] pavement, int stride, bool closed)
        {
            this.closed = closed;
            edge = new Vector2[pavement.Length / stride];
            towardPavement = new Vector2[edge.Length];
            segmentCount = closed ? edge.Length : edge.Length - 1;
            distance = new float[segmentCount + 1];
            for (int i = 0; i < edge.Length; i++)
            {
                var outside = pavement[i * stride + stride - 1];
                var inside = pavement[i * stride];
                edge[i] = new Vector2(inside.x, inside.z);
                towardPavement[i] = new Vector2(outside.x - inside.x, outside.z - inside.z).normalized;
                if (i > 0)
                    distance[i] = distance[i - 1] + Vector2.Distance(edge[i - 1], edge[i]);
            }
            if (closed)
                distance[segmentCount] = distance[segmentCount - 1] + Vector2.Distance(edge[segmentCount - 1], edge[0]);
        }

        internal Vector2[] Extend(IndianapolisSceneryFeature feature)
        {
            Vector2[] outline = feature.points;
            int cap = feature.roadJoinEdge;
            int count = outline.Length;
            Vector2 a = outline[cap];
            Vector2 b = outline[(cap + 1) % count];
            Vector2 forwardA = (a - outline[(cap + count - 1) % count]).normalized;
            Vector2 forwardB = (b - outline[(cap + 2) % count]).normalized;
            // Ease both surveyed edges onto a common heading so the road cannot pinch past its old end.
            Vector2 forward = (forwardA + forwardB).normalized;
            var (stationA, runA) = Intersect(a, forward);
            var (stationB, runB) = Intersect(b, forward);
            if (float.IsPositiveInfinity(runA) || float.IsPositiveInfinity(runB))
                throw new InvalidOperationException($"The destination pavement could not be reached from {feature.name}.");
            float separation = stationB - stationA;
            if (closed)
                separation = Mathf.Repeat(separation + Length * .5f, Length) - Length * .5f;
            float radius = Mathf.Min(feature.roadJoinRadiusMeters, runA * .95f, runB * .95f);
            float endA = stationA - Mathf.Sign(separation) * radius;
            float endB = stationA + separation + Mathf.Sign(separation) * radius;
            var result = new List<Vector2>(outline.Length + 48);
            for (int i = 0; i < count; i++)
            {
                result.Add(outline[i]);
                if (i != cap)
                    continue;

                AddApproach(a, forwardA, runA - radius, reverse: false);
                AddCorner(a + forward * (runA - radius), Point(stationA), Point(endA), reverse: false);
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(endB - endA) / .45f));
                for (int j = 0; j <= steps; j++)
                    result.Add(Point(Mathf.Lerp(endA, endB, j / (float)steps), MouthUnderlap));
                AddCorner(b + forward * (runB - radius), Point(stationB), Point(endB), reverse: true);
                AddApproach(b, forwardB, runB - radius, reverse: true);
            }
            return result.ToArray();

            void AddApproach(Vector2 start, Vector2 originalHeading, float run, bool reverse)
            {
                float lead = Mathf.Min(run * .8f, 4f);
                Vector2 end = start + forward * lead;
                Vector2 inTangent = start + originalHeading * (lead / 3f);
                Vector2 outTangent = end - forward * (lead / 3f);
                for (int i = 1; i <= 4; i++)
                {
                    float t = (reverse ? 5 - i : i) * .25f;
                    float u = 1f - t;
                    result.Add(start * (u * u * u) + inTangent * (3f * u * u * t) +
                        outTangent * (3f * u * t * t) + end * (t * t * t));
                }
            }

            void AddCorner(Vector2 start, Vector2 tangentIntersection, Vector2 end, bool reverse)
            {
                for (int i = 0; i <= 8; i++)
                {
                    float t = (reverse ? 8 - i : i) / 8f;
                    Vector2 inAlong = Vector2.Lerp(start, tangentIntersection, t);
                    Vector2 outAlong = Vector2.Lerp(tangentIntersection, end, t);
                    result.Add(Vector2.Lerp(inAlong, outAlong, t));
                }
            }
        }

        private (float Station, float Run) Intersect(Vector2 start, Vector2 along)
        {
            float station = 0f;
            float bestRun = float.PositiveInfinity;
            for (int i = 0; i < segmentCount; i++)
            {
                Vector2 side = edge[(i + 1) % edge.Length] - edge[i];
                float determinant = IndianapolisCross(along, side);
                if (Mathf.Abs(determinant) < .00001f)
                    continue;
                Vector2 delta = edge[i] - start;
                float run = IndianapolisCross(delta, side) / determinant;
                float fraction = IndianapolisCross(delta, along) / determinant;
                if (run <= 0f || run >= bestRun || fraction < 0f || fraction > 1f)
                    continue;
                station = Mathf.Lerp(distance[i], distance[i + 1], fraction);
                bestRun = run;
            }
            return (station, bestRun);
        }

        private Vector2 Point(float station, float overlap = 0f)
        {
            station = closed ? Mathf.Repeat(station, Length) : Mathf.Clamp(station, 0f, Length);
            int i = Array.BinarySearch(distance, station);
            i = Mathf.Min(segmentCount - 1, i < 0 ? ~i - 1 : i);
            int next = (i + 1) % edge.Length;
            float t = Mathf.InverseLerp(distance[i], distance[i + 1], station);
            return Vector2.Lerp(edge[i], edge[next], t) +
                Vector2.Lerp(towardPavement[i], towardPavement[next], t) * overlap;
        }
    }

    private static Color IndianapolisSceneryColor(string name) => name switch
    {
        "asphalt" => new Color(.17f, .167f, .151f),
        "drag_asphalt" => new Color(.09f, .097f, .105f),
        "mottled_concrete" => new Color(.32f, .34f, .33f),
        "concrete" => new Color(.38f, .382f, .352f),
        "concourse" => new Color(.29f, .295f, .273f),
        "walkway" => new Color(.45f, .44f, .39f),
        "paddock" => new Color(.29f, .28f, .253f),
        "parking" => new Color(.22f, .22f, .196f),
        "water" => new Color(.035f, .063f, .065f),
        "body" => new Color(.42f, .40f, .35f),
        "dark_roof" => new Color(.14f, .165f, .176f),
        "tower_canopy" => new Color(.34f, .43f, .49f),
        "window" => new Color(.040f, .085f, .107f),
        "steel" => new Color(.25f, .27f, .25f),
        "bleacher" => new Color(.66f, .68f, .68f),
        "tread" => new Color(.39f, .42f, .42f),
        _ => new Color(.59f, .61f, .60f)
    };

    private static float IndianapolisCross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    private static Vector3 IndianapolisPosition(Vector2 point, float height) => new Vector3(point.x, height, point.y);

    private static Vector2 IndianapolisOutlineCenter(Vector2[] points)
    {
        Vector2 center = Vector2.zero;
        foreach (var point in points)
            center += point;
        return center / points.Length;
    }

    private static bool InsideIndianapolisOutline(Vector2[] ring, Vector2 point)
    {
        bool inside = false;
        for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
        {
            var a = ring[i];
            var b = ring[j];
            if ((a.y > point.y) != (b.y > point.y) &&
                point.x < a.x + (b.x - a.x) * (point.y - a.y) / (b.y - a.y))
                inside = !inside;
        }
        return inside;
    }

    private static List<(int a, int b, int c)> TriangulateIndianapolisOutline(Vector2[] ring)
    {
        const float tolerance = .0001f;
        var indices = new List<int>(ring.Length);
        for (int i = 0; i < ring.Length; i++)
            indices.Add(i);
        var result = new List<(int, int, int)>();
        while (indices.Count > 3)
        {
            bool advanced = false;
            for (int i = 0; i < indices.Count; i++)
            {
                int a = indices[(i + indices.Count - 1) % indices.Count];
                int b = indices[i];
                int c = indices[(i + 1) % indices.Count];
                Vector2 ab = ring[b] - ring[a], bc = ring[c] - ring[b], ca = ring[a] - ring[c];
                float area = IndianapolisCross(ab, bc);
                if (Mathf.Abs(area) <= tolerance && Vector2.Dot(ab, bc) > 0)
                {
                    indices.RemoveAt(i);
                    advanced = true;
                    break;
                }
                if (area <= tolerance)
                    continue;
                bool blocked = false;
                foreach (int point in indices)
                {
                    if (point == a || point == b || point == c)
                        continue;
                    if (IndianapolisCross(ab, ring[point] - ring[a]) >= -tolerance &&
                        IndianapolisCross(bc, ring[point] - ring[b]) >= -tolerance &&
                        IndianapolisCross(ca, ring[point] - ring[c]) >= -tolerance)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (blocked)
                    continue;
                result.Add((a, b, c));
                indices.RemoveAt(i);
                advanced = true;
                break;
            }
            if (!advanced)
                return new List<(int, int, int)>();
        }
        if (indices.Count == 3)
            result.Add((indices[0], indices[1], indices[2]));
        return result;
    }

    private sealed class IndianapolisSceneryMesh
    {
        internal readonly List<Vector3> vertices = new();
        internal readonly List<int>[] triangles = { new(), new(), new(), new(), new() };
        private readonly Dictionary<Vector2Int, int> drapedIndices = new();

        internal int Add(Vector3 position)
        {
            vertices.Add(position);
            return vertices.Count - 1;
        }

        internal int Draped(Vector2 point, Func<Vector2, float> grade)
        {
            var key = new Vector2Int(Mathf.RoundToInt(point.x * 10000), Mathf.RoundToInt(point.y * 10000));
            if (drapedIndices.TryGetValue(key, out int index))
                return index;
            index = Add(IndianapolisPosition(point, grade(point)));
            drapedIndices.Add(key, index);
            return index;
        }

        internal void Triangle(int a, int b, int c, int finish)
        {
            var indices = triangles[finish];
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
        }

        internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int finish)
        {
            int start = Add(a);
            Add(b);
            Add(c);
            Add(d);
            Quad(start, start + 1, start + 2, start + 3, finish);
        }

        internal void Quad(int a, int b, int c, int d, int finish, bool reverse = false)
        {
            if (reverse)
                (b, d) = (d, b);
            Triangle(a, b, c, finish);
            Triangle(a, c, d, finish);
        }

        internal void Box(Vector2 origin, Vector2 right, Vector2 rear, float left, float end, float front,
            float back, float bottom, float top, int finish, float riseAlongRight = 0)
        {
            if (end - left < .015f || back - front < .015f || top - bottom < .015f)
                return;
            Vector3 Point(float x, float z, float y) =>
                IndianapolisPosition(origin + x * right + z * rear, y + x * riseAlongRight);
            var a = Point(left, front, bottom);
            var b = Point(end, front, bottom);
            var c = Point(end, back, bottom);
            var d = Point(left, back, bottom);
            var e = Point(left, front, top);
            var f = Point(end, front, top);
            var g = Point(end, back, top);
            var h = Point(left, back, top);
            bool reverse = IndianapolisCross(right, rear) < 0;
            Face(a, b, c, d);
            Face(e, h, g, f);
            Face(a, e, f, b);
            Face(b, f, g, c);
            Face(c, g, h, d);
            Face(d, h, e, a);

            void Face(Vector3 p, Vector3 q, Vector3 r, Vector3 s)
            {
                if (reverse) Quad(p, s, r, q, finish);
                else Quad(p, q, r, s, finish);
            }
        }
    }

    private static void BuildIndianapolisSurface(IndianapolisSceneryFeature feature,
        IndianapolisSceneryMesh mesh, Func<Vector2, float> grade, bool flat = false) =>
        BuildIndianapolisSurface(feature.points, mesh, grade, feature.spacingMeters, flat);

    private static void BuildIndianapolisSurface(Vector2[] ring, IndianapolisSceneryMesh mesh,
        Func<Vector2, float> grade, float spacing, bool flat = false)
    {
        var triangles = TriangulateIndianapolisOutline(ring);
        float spacingSquared = spacing * spacing;
        foreach (var (a, b, c) in triangles)
            AddTriangle(ring[a], ring[b], ring[c]);

        void AddTriangle(Vector2 a, Vector2 b, Vector2 c)
        {
            float ab = (a - b).sqrMagnitude, bc = (b - c).sqrMagnitude, ca = (c - a).sqrMagnitude;
            float longest = Mathf.Max(ab, Mathf.Max(bc, ca));
            if (flat || longest <= spacingSquared)
            {
                int ia = mesh.Draped(a, grade), ib = mesh.Draped(b, grade), ic = mesh.Draped(c, grade);
                if (ia != ib && ib != ic && ic != ia)
                    mesh.Triangle(ia, ic, ib, 0);
                return;
            }
            // Bisect a common edge by its physical length so adjoining triangles share its subdivisions.
            if (longest == bc)
                (a, b, c) = (b, c, a);
            else if (longest == ca)
                (a, b, c) = (c, a, b);
            Vector2 middle = (a + b) * .5f;
            AddTriangle(a, middle, c);
            AddTriangle(middle, b, c);
        }
    }

    private static void BuildIndianapolisPath(IndianapolisSceneryFeature feature,
        IndianapolisSceneryMesh mesh, Func<Vector2, float> ground)
    {
        var source = feature.points;
        var path = new List<Vector2> { source[0] };
        for (int i = 1; i < source.Length; i++)
        {
            float length = Vector2.Distance(source[i - 1], source[i]);
            if (length < .01f)
                continue;
            int steps = Mathf.CeilToInt(length / 2f);
            for (int j = 1; j <= steps; j++)
                path.Add(Vector2.Lerp(source[i - 1], source[i], j / (float)steps));
        }
        int columns = Mathf.Max(3, Mathf.CeilToInt(feature.widthMeters / 2) + 1);
        for (int row = 0; row < path.Count; row++)
        {
            Vector2 forward = (path[Mathf.Min(row + 1, path.Count - 1)] - path[Mathf.Max(0, row - 1)]).normalized;
            var across = new Vector2(-forward.y, forward.x);
            for (int column = 0; column < columns; column++)
            {
                Vector2 point = path[row] + across * (feature.widthMeters * (column / (float)(columns - 1) - .5f));
                mesh.Add(IndianapolisPosition(point, ground(point) + feature.liftMeters));
                if (row == 0 || column == 0)
                    continue;
                int lower = row * columns + column;
                mesh.Triangle(lower - columns - 1, lower, lower - 1, 0);
                mesh.Triangle(lower - columns - 1, lower - columns, lower, 0);
            }
        }
    }

    private static float IndianapolisMedianGround(Vector2[] ring, Func<Vector2, float> ground)
    {
        var grades = Array.ConvertAll(ring, point => ground(point));
        Array.Sort(grades);
        return (grades[grades.Length / 2] + grades[(grades.Length - 1) / 2]) * .5f;
    }

    private static void BuildIndianapolisBuilding(IndianapolisSceneryFeature feature,
        IndianapolisSceneryMesh mesh, Func<Vector2, float> ground)
    {
        var ring = feature.points;
        var triangles = TriangulateIndianapolisOutline(ring);
        float grade = IndianapolisMedianGround(ring, ground);
        float roof = grade + feature.heightMeters;
        bool tower = feature.finish == "tower_canopy";
        float upperWall = tower ? roof - 2 : roof;
        for (int i = 0; i < ring.Length; i++)
        {
            Vector2 a = ring[i], b = ring[(i + 1) % ring.Length], span = b - a;
            mesh.Quad(IndianapolisPosition(a, ground(a) - .28f), IndianapolisPosition(a, upperWall),
                IndianapolisPosition(b, upperWall), IndianapolisPosition(b, ground(b) - .28f), 0);
            if (feature.windows && span.magnitude >= 3)
            {
                Vector2 outward = new Vector2(span.y, -span.x).normalized * .025f;
                int bays = Mathf.Max(2, Mathf.CeilToInt(span.magnitude / 3.1f));
                int floors = Mathf.Max(1, feature.floors);
                float floorHeight = (upperWall - grade) / floors;
                for (int floor = 0; floor < floors; floor++)
                {
                    float low = grade + floorHeight * (floor + .35f);
                    float high = grade + floorHeight * (floor + .76f);
                    for (int bay = 0; bay < bays; bay++)
                        Panel(a + outward + span * ((bay + .15f) / bays),
                            a + outward + span * ((bay + .85f) / bays), low, high, 1);
                }
            }
            if (tower)
            {
                int divisions = Mathf.Max(1, Mathf.CeilToInt(span.magnitude / 4.2f));
                for (int j = 0; j < divisions; j++)
                    mesh.Box(a + span * (j / (float)divisions), Vector2.right, Vector2.up,
                        -.105f, .105f, -.105f, .105f, upperWall, roof, 2);
            }
            Panel(a, b, roof - .13f, roof, 3);
        }
        if (tower)
            RoofPlane(upperWall + .025f, 2);
        RoofPlane(roof, 3);

        void Panel(Vector2 a, Vector2 b, float low, float high, int material)
        {
            mesh.Quad(IndianapolisPosition(a, low), IndianapolisPosition(a, high),
                IndianapolisPosition(b, high), IndianapolisPosition(b, low), material);
        }

        void RoofPlane(float level, int finish)
        {
            int start = mesh.vertices.Count;
            foreach (var point in ring)
                mesh.Add(IndianapolisPosition(point, level));
            foreach (var (a, b, c) in triangles)
                mesh.Triangle(start + a, start + c, start + b, finish);
        }
    }

    private static List<float> IndianapolisStandSpan(Vector2[] polygon, float depth)
    {
        var hits = new List<float>(polygon.Length);
        for (int i = 0; i < polygon.Length; i++)
        {
            Vector2 a = polygon[i], b = polygon[(i + 1) % polygon.Length];
            if (depth >= Mathf.Min(a.y, b.y) && depth < Mathf.Max(a.y, b.y))
                hits.Add(Mathf.Lerp(a.x, b.x, (depth - a.y) / (b.y - a.y)));
        }
        hits.Sort();
        return hits;
    }

    private static float IndianapolisStandLevel(IndianapolisSceneryFeature feature, Func<float, float, float> grade)
    {
        var ring = feature.points;
        Vector2 facing = feature.facing.normalized;
        Vector2 front = ring[0], end = ring[1];
        float furthestFront = float.NegativeInfinity;
        for (int i = 0; i < ring.Length; i++)
        {
            Vector2 a = ring[i], b = ring[(i + 1) % ring.Length];
            if (Mathf.Abs(Vector2.Dot((b - a).normalized, facing)) > .55f)
                continue;
            float station = Vector2.Dot((a + b) * .5f, facing);
            if (station <= furthestFront)
                continue;
            furthestFront = station;
            front = a;
            end = b;
        }
        // The front approach sets the stand datum. Rear terrain can rise beneath the seats.
        int count = Mathf.Max(3, Mathf.CeilToInt(Vector2.Distance(front, end) / 2.5f));
        var heights = new float[count];
        for (int i = 0; i < count; i++)
        {
            Vector2 sample = Vector2.Lerp(front, end, (i + .5f) / count) + facing * .25f;
            heights[i] = grade(sample.x, sample.y);
        }
        Array.Sort(heights);
        return (heights[(count - 1) / 2] + heights[count / 2]) * .5f;
    }

    private static void BuildIndianapolisStand(IndianapolisSceneryFeature feature,
        IndianapolisSceneryMesh mesh, float baseHeight)
    {
        var ring = feature.points;
        var origin = IndianapolisOutlineCenter(ring);
        Vector2 longest = Vector2.zero;
        for (int i = 0; i < ring.Length; i++)
        {
            Vector2 edge = ring[(i + 1) % ring.Length] - ring[i];
            if (edge.sqrMagnitude > longest.sqrMagnitude)
                longest = edge;
        }
        Vector2 right = longest.normalized;
        var rear = new Vector2(-right.y, right.x);
        if (Vector2.Dot(rear, feature.facing) > 0)
            rear = -rear;
        var local = Array.ConvertAll(ring, point =>
            new Vector2(Vector2.Dot(point - origin, right), Vector2.Dot(point - origin, rear)));
        float front = float.PositiveInfinity, back = float.NegativeInfinity;
        foreach (var point in local)
        {
            front = Mathf.Min(front, point.y);
            back = Mathf.Max(back, point.y);
        }
        float depth = back - front;
        int rows = Mathf.Clamp(Mathf.FloorToInt(depth / .9f), 8, 27);
        float height = feature.heightMeters > 0 ? feature.heightMeters : Mathf.Max(4, rows * .35f);
        float rise = feature.seatTopMeters > 0 ? feature.seatTopMeters - .115f
            : height * (feature.suites ? .73f : feature.canopy ? .92f : 1);
        float rowRise = rise / rows;
        float step = depth * (feature.suites ? .86f : .98f) / rows;
        if (step <= .25f)
            return;
        for (int row = 0; row < rows; row++)
        {
            float start = front + row * step;
            float top = (row + 1) * rowRise;
            var span = IndianapolisStandSpan(local, start + step * .52f);
            for (int pair = 0; pair + 1 < span.Count; pair += 2)
            {
                float left = span[pair], rightEdge = span[pair + 1];
                int bays = Mathf.Max(1, Mathf.CeilToInt((rightEdge - left) / 12.5f));
                for (int bay = 0; bay < bays; bay++)
                {
                    float a = Mathf.Lerp(left, rightEdge, bay / (float)bays);
                    float b = Mathf.Lerp(left, rightEdge, (bay + 1) / (float)bays);
                    float aisle = Mathf.Min(1, (b - a) / 4);
                    LevelRow(a, b, start, start + step * .985f, top - .115f, top, 1);
                    LevelRow(a + .08f, b - aisle, start + step * .43f, start + step * .92f, top, top + .115f, 0);
                    if (row % 4 == 0)
                        mesh.Box(origin, right, rear, b - aisle * .70f, b - aisle * .34f, start + step * .34f,
                            start + step * .57f, baseHeight - .16f, baseHeight + top - .025f, 2);
                }
            }
        }
        if (feature.suites || feature.canopy)
        {
            float lower = baseHeight + rise - .15f;
            float upper = baseHeight + height + .9f;
            float roofStart = back - depth * (feature.suites ? .22f : .36f);
            var spans = IndianapolisStandSpan(local, back - depth * .14f);
            for (int i = 0; i + 1 < spans.Count; i += 2)
            {
                float left = spans[i], rightEdge = spans[i + 1];
                mesh.Box(origin, right, rear, left, rightEdge, roofStart, back, upper, upper + .18f, 4);
                int bays = Mathf.Max(1, Mathf.CeilToInt((rightEdge - left) / 7));
                for (int post = 0; post <= bays; post++)
                {
                    float station = Mathf.Lerp(left, rightEdge, post / (float)bays);
                    mesh.Box(origin, right, rear, station - .075f, station + .075f, back - .35f, back - .19f,
                        lower, upper, 2);
                }
                if (feature.suites)
                    mesh.Box(origin, right, rear, left + .08f, rightEdge - .08f, roofStart + .2f, back - .25f,
                        lower, upper - .15f, 3);
            }
        }

        void LevelRow(float a, float b, float frontDepth, float rearDepth, float bottom, float top, int material)
        {
            if (b - a >= .015f)
                mesh.Box(origin, right, rear, a, b, frontDepth, rearDepth,
                    baseHeight + bottom, baseHeight + top, material);
        }
    }
}
