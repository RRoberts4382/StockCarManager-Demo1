using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class CharlotteSpectatorBuilding
    {
        public string name;
        public string kind;
        public TrackPitPoint[] footprint;
        public TrackPitPoint[] seatingFootprint;
        public int[] frontageEdges;
        public int floors;
        public float height;
        public float podiumHeight;
    }

    private const string CharlottePressBoxName = "Charlotte continuous press box";
    private const string CharlotteOriginalCondoTerraceName = "Charlotte original condo seating terrace";
    private const string CharlotteOriginalCondoWalkwayName = "Charlotte original condo walkway";
    private const float CharlottePressDepth = 4.5f;
    private const float CharlotteCondoTerraceClearance = 2.10f;

    private void AddCharlottePrototypeSpectatorBuildings(CharlotteSpectatorBuilding[] buildings,
        CharlotteGrandstandSection[] pressSections, IndianapolisTerrainGrid terrain)
    {
        var root = CreateObject("Charlotte spectator buildings", transform).transform;
        var condominiums = new List<Vector3[]>();
        (Vector3[] Vertices, int[] Triangles) firstCondoCapGrade = default;
        foreach (CharlotteSpectatorBuilding building in buildings ?? Array.Empty<CharlotteSpectatorBuilding>())
        {
            var outline = Array.ConvertAll(building.footprint, TrackPoint);
            var roof = CharlotteSpectatorRoofTriangles(outline);
            if (roof.Count == 0)
                throw new ArgumentException($"Invalid Charlotte spectator building footprint: {building.name}");
            if (building.kind is "condo1984" or "condo1991")
                condominiums.Add(outline);

            var model = new GarageBuildingMesh();
            float gradeSum = 0f, footing = float.PositiveInfinity;
            foreach (var corner in outline)
                gradeSum += Ground(corner);
            float site = gradeSum / outline.Length;
            float roofHeight = site + building.height;
            float podium = site + building.podiumHeight;
            bool hasTerrace = building.kind == "condo1984" && building.seatingFootprint is { Length: 4 };
            bool positive = CharlotteOutlineArea(outline) > 0f;
            int eaveEdge = 0;
            float eaveLength = 0f;
            for (int i = 0; i < outline.Length; i++)
            {
                Vector3 a = outline[i], b = outline[(i + 1) % outline.Length];
                float width = Vector3.Distance(a, b);
                if (width > eaveLength)
                {
                    eaveLength = width;
                    eaveEdge = i;
                }
                int probes = Mathf.Max(1, Mathf.CeilToInt(width / 3f));
                for (int j = 0; j < probes; j++)
                    footing = Mathf.Min(footing, Ground(Vector3.Lerp(a, b, j / (float)probes)));
            }
            footing -= .28f;

            Vector3 previousFacing = Facing(outline[^1], outline[0]);
            float previousRecess = Recess(IsFront(outline.Length - 1));
            for (int i = 0; i < outline.Length; i++)
            {
                Vector3 a = outline[i], b = outline[(i + 1) % outline.Length];
                Vector3 facing = Facing(a, b);
                bool front = IsFront(i);
                float recess = Recess(front);
                var frame = CharlotteSpectatorFrame(a, b, facing);
                var facade = new GarageBuildingMesh();
                AddCharlotteSpectatorFacade(facade, Vector3.Distance(a, b), footing, podium, roofHeight,
                    Mathf.Max(1, building.floors), building.kind, front, recess, frame, Ground);
                model.AddPlaced(facade, frame);

                Vector3 previousCorner = a - previousFacing * previousRecess;
                Vector3 nextCorner = a - facing * recess;
                CharlotteQuad(model, Level(previousCorner, footing), Level(nextCorner, footing),
                    Level(nextCorner, podium), Level(previousCorner, podium),
                    (previousFacing + facing).normalized, GarageSurface.Foundation);
                CharlotteQuad(model, Level(a, roofHeight - .32f), Level(b, roofHeight - .32f),
                    Level(b, roofHeight), Level(a, roofHeight), facing, GarageSurface.Trim);
                previousFacing = facing;
                previousRecess = recess;
            }

            for (int i = 0; i < roof.Count; i += 3)
            {
                Vector3 a = outline[roof[i]], b = outline[roof[i + 1]], c = outline[roof[i + 2]];
                a.y = b.y = c.y = roofHeight;
                model.AddTriangle(a, b, c, Vector3.up, GarageSurface.Roof);
            }
            AddCharlotteSpectatorRoofUnits(model, outline, eaveEdge, roofHeight, building.kind);
            AddCharlotteSpectatorMesh(root, building.name, model, CharlotteSpectatorFinishes(building.kind));
            if (hasTerrace)
            {
                Vector3[] terrace = Array.ConvertAll(building.seatingFootprint, TrackPoint);
                Transform parent = grandstandScenery != null ? grandstandScenery.transform : root;
                Vector3[] seatingEdge = AddCharlotteOriginalCondoWalkway(terrain, terrace[0], terrace[1], out firstCondoCapGrade);
                AddCharlotteOriginalCondoTerrace(parent, terrace, seatingEdge, podium, terrain, Ground);
            }

            bool IsFront(int edge) => building.frontageEdges == null ? edge == eaveEdge
                : Array.IndexOf(building.frontageEdges, edge) >= 0;
            Vector3 Facing(Vector3 a, Vector3 b) => Vector3.Cross(Vector3.up, b - a).normalized * (positive ? 1f : -1f);
            float Recess(bool front) => front ? (hasTerrace ? 2f : .64f) : .24f;
            static Vector3 Level(Vector3 point, float height) => new Vector3(point.x, height, point.z);
        }

        if (firstCondoCapGrade.Vertices != null)
            terrain.AddGrandstandPad(Array.ConvertAll(firstCondoCapGrade.Vertices, customLayout.ToSourceSpace),
                firstCondoCapGrade.Triangles);

        Vector3 TrackPoint(TrackPitPoint point) => customLayout.ToTrackSpace(new Vector3(point.x, 0f, point.z));

        if (pressSections != null && pressSections.Length > 1)
        {
            Transform pressParent = grandstandScenery != null ? grandstandScenery.transform : root;
            AddCharlottePressBox(pressParent, pressSections, condominiums);
        }

        float Ground(Vector3 point)
        {
            Vector3 source = customLayout.ToSourceSpace(point);
            return terrain.FinishedSurfaceHeightAt(source.x, source.z);
        }
    }

    private static void AddCharlotteSpectatorFacade(GarageBuildingMesh facade, float width, float footing,
        float podium, float roof, int floors, string kind, bool front, float podiumRecess, Matrix4x4 frame,
        Func<Vector3, float> ground)
    {
        bool club = kind is "smith" or "ford";
        bool balconies = front && kind is "condo1991" or "ford";
        bool overlooksTerrace = kind == "condo1984" && podiumRecess > 1f;
        facade.Box(0f, footing, -podiumRecess - .10f, width, podium, -podiumRecess, GarageSurface.Foundation);
        facade.Box(0f, podium - .32f, -podiumRecess - .10f, width, podium + .11f, .07f, GarageSurface.Trim);
        // Weatherproof backing remains visible as the solid wall between window groups.
        facade.Box(0f, podium, -.12f, width, roof - .32f, 0f, GarageSurface.Concrete);

        float span = front ? (club ? 4.8f : 4.45f) : 5.6f;
        int bays = Mathf.Max(1, Mathf.RoundToInt(width / span));
        float bay = width / bays;
        float storey = (roof - podium - .35f) / floors;
        for (int level = 0; level < floors; level++)
        {
            float bottom = podium + storey * level;
            if (level > 0)
                facade.Box(0f, bottom - .065f, -.06f, width, bottom + .135f, front ? .19f : .08f,
                    GarageSurface.AlternateConcrete);
            if (bay < 1.05f)
                continue;
            for (int i = 0; i < bays; i++)
            {
                float start = i * bay;
                float margin = front ? Mathf.Min(.43f, bay * .16f) : bay * .24f;
                float sill = bottom + storey * (front ? .20f : .31f);
                float lintel = bottom + storey * (front ? .83f : .74f);
                AddCharlotteSpectatorWindow(facade, start + margin, start + bay - margin, sill, lintel,
                    club && front ? 3 : 2);
                if (balconies)
                {
                    float left = start + margin, right = start + bay - margin;
                    facade.Box(left, bottom + .035f, -.038f, right, bottom + .18f, .38f, GarageSurface.Trim);
                    facade.Box(left, bottom + .60f, .35f, right, bottom + .662f, .40f, GarageSurface.DarkMetal);
                    facade.Box(left, bottom + .18f, .35f, left + .052f, bottom + .61f, .40f, GarageSurface.DarkMetal);
                    facade.Box(right - .052f, bottom + .18f, .35f, right, bottom + .61f, .40f, GarageSurface.DarkMetal);
                }
            }
        }

        for (int i = 0; i < bays; i++)
        {
            float midpoint = (i + .5f) * bay;
            float grade = ground(frame.MultiplyPoint3x4(new Vector3(midpoint, 0f, .10f)));
            float clearance = podium - grade;
            if (front && bay > .8f && clearance > 1.25f)
            {
                float pier = (i + .10f) * bay;
                float projection = overlooksTerrace ? -1.62f : .075f;
                facade.Box(pier, grade - .24f, -podiumRecess, pier + .22f, podium - .28f, projection,
                    GarageSurface.AlternateConcrete);
                if (clearance > 4.1f && !overlooksTerrace)
                {
                    float transom = podium - 1.35f;
                    facade.Box(midpoint - bay * .32f, transom, -podiumRecess + .03f, midpoint + bay * .32f,
                        transom + .55f, -podiumRecess + .13f, GarageSurface.DarkMetal);
                }
            }
            if (overlooksTerrace || bay < 1.35f || clearance < 2.35f || (i % 3 != (front ? 0 : 1) && bays > 2))
                continue;

            float halfWidth = Mathf.Min(front ? .88f : 1.12f, bay * .28f);
            float doorTop = grade + Mathf.Min(clearance - .18f, 2.55f);
            facade.Box(midpoint - halfWidth, grade - .08f, -podiumRecess + .012f, midpoint + halfWidth,
                doorTop, -podiumRecess + .08f, GarageSurface.DarkMetal);
            facade.Box(midpoint - halfWidth + .078f, grade + .017f, -podiumRecess + .08f,
                midpoint + halfWidth - .078f, doorTop - .09f, -podiumRecess + .108f,
                front ? GarageSurface.Glass : GarageSurface.Door);
            facade.Box(midpoint - .031f, grade + .04f, -podiumRecess + .109f, midpoint + .031f,
                doorTop - .08f, -podiumRecess + .132f, GarageSurface.DoorRib);
        }
    }

    private void AddCharlotteOriginalCondoTerrace(Transform parent, Vector3[] plan, Vector3[] seatingEdge,
        float podium, IndianapolisTerrainGrid terrain, Func<Vector3, float> ground)
    {
        const float tread = .86f;
        const float maximumRise = .32f;
        const float podiumSlab = .32f;
        const float firstRise = .12f;
        const float groundClearance = .06f;
        Vector3 depth = plan[3] - plan[0];
        Vector3 width = plan[1] - plan[0];
        int rows = Mathf.Max(2, Mathf.RoundToInt(depth.magnitude / tread));
        int sections = seatingEdge.Length;
        if (Vector3.Dot(seatingEdge[^1] - seatingEdge[0], width) < 0f)
            Array.Reverse(seatingEdge);

        float crestLimit = podium - podiumSlab - CharlotteCondoTerraceClearance;
        Vector3 facing = -depth.normalized;
        Vector3 side = width.normalized;
        var pad = new Vector3[(rows + 1) * sections];
        var padTriangles = new int[rows * (sections - 1) * 6];
        var terrace = new GarageBuildingMesh();
        for (int row = 0; row <= rows; row++)
        {
            for (int i = 0; i < sections; i++)
            {
                Vector3 point = seatingEdge[i] + depth * (row / (float)rows);
                // Hold the concrete seam near the walkway grade and cut high spots below the treads.
                point.y = row == 0 ? point.y - .008f : Mathf.Min(ground(point), Height(i, row - 1) - groundClearance);
                pad[row * sections + i] = point;
            }
        }

        for (int row = 0; row < rows; row++)
        {
            for (int i = 0; i < sections - 1; i++)
            {
                int p = row * sections + i, q = p + 1, s = p + sections, r = s + 1;
                int index = (row * (sections - 1) + i) * 6;
                bool flip = Vector3.Cross(pad[q] - pad[p], pad[r] - pad[p]).y < 0f;
                padTriangles[index] = p;
                padTriangles[index + 1] = flip ? r : q;
                padTriangles[index + 2] = flip ? q : r;
                padTriangles[index + 3] = p;
                padTriangles[index + 4] = flip ? s : r;
                padTriangles[index + 5] = flip ? r : s;

                float left = Height(i, row), right = Height(i + 1, row);
                Vector3 a = AtHeight(pad[p], left), b = AtHeight(pad[q], right);
                Vector3 c = AtHeight(pad[r], right), d = AtHeight(pad[s], left);
                CharlotteQuad(terrace, a, b, c, d, Vector3.up, GarageSurface.AlternateConcrete);
                float previousLeft = row == 0 ? seatingEdge[i].y - .025f : Height(i, row - 1);
                float previousRight = row == 0 ? seatingEdge[i + 1].y - .025f : Height(i + 1, row - 1);
                CharlotteQuad(terrace, AtHeight(a, previousLeft), AtHeight(b, previousRight), b, a,
                    facing, GarageSurface.Foundation);
                if (i == 0)
                    CharlotteQuad(terrace, pad[p] - Vector3.up * .12f, a, d, pad[s] - Vector3.up * .12f,
                        -side, GarageSurface.Foundation);
                if (i == sections - 2)
                    CharlotteQuad(terrace, pad[q] - Vector3.up * .12f, b, c, pad[r] - Vector3.up * .12f,
                        side, GarageSurface.Foundation);
                if (row == rows - 1)
                    CharlotteQuad(terrace, pad[s] - Vector3.up * .12f, pad[r] - Vector3.up * .12f, c, d,
                        -facing, GarageSurface.Foundation);

                float start = Vector3.Dot(a - plan[0], side) / width.magnitude;
                float end = Vector3.Dot(b - plan[0], side) / width.magnitude;
                AddBench(a, b, start, end, .025f, .31f, i);
                AddBench(a, b, start, end, .335f, .665f, i);
                AddBench(a, b, start, end, .69f, .975f, i);
            }
        }
        terrain.AddGrandstandPad(Array.ConvertAll(pad, customLayout.ToSourceSpace), padTriangles);
        AddCharlotteSpectatorMesh(parent, CharlotteOriginalCondoTerraceName, terrace, CharlotteSpectatorFinishes("terrace"));

        float Height(int section, int row)
        {
            float first = seatingEdge[section].y + firstRise;
            float crest = Mathf.Min(crestLimit, first + (rows - 1) * maximumRise);
            return Mathf.Lerp(first, crest, row / (float)(rows - 1));
        }

        void AddBench(Vector3 a, Vector3 b, float start, float end, float left, float right, int section)
        {
            float first = Mathf.Max(start, left), last = Mathf.Min(end, right);
            if (last - first < .00001f)
                return;
            Vector3 from = Vector3.Lerp(a, b, (first - start) / (end - start)) - facing * .47f;
            Vector3 to = Vector3.Lerp(a, b, (last - start) / (end - start)) - facing * .47f;
            Vector3 along = (to - from).normalized;
            Vector3 up = Vector3.Cross(facing, along).normalized;
            if (up.y < 0f)
            {
                (from, to) = (to, from);
                up = -up;
            }
            float length = Vector3.Distance(from, to);
            var bench = new GarageBuildingMesh();
            bench.Box(0f, .19f, -.09f, length, .25f, .13f, GarageSurface.DoorRib);
            if (section % 5 == 0 && length > .10f)
                bench.Box(length * .5f - .036f, 0f, -.055f, length * .5f + .036f, .19f, .070f,
                    GarageSurface.DarkMetal);
            terrace.AddPlaced(bench, Matrix4x4.TRS(from, Quaternion.LookRotation(facing, up), Vector3.one));
        }

        static Vector3 AtHeight(Vector3 point, float height) => new Vector3(point.x, height, point.z);
    }

    private Vector3[] AddCharlotteOriginalCondoWalkway(IndianapolisTerrainGrid terrain, Vector3 a, Vector3 b,
        out (Vector3[] Vertices, int[] Triangles) startGrade)
    {
        const float wallWidth = .40f;
        const float walkwayWidth = 2.44f;
        const float crossfall = .042f;
        const float maximumCrossGrade = .06f;
        int samples = customLayout.Samples;
        var wall = new Vector3[samples];
        var exterior = new Vector3[samples];
        int first = 0, last = 0;
        float closestA = float.PositiveInfinity, closestB = float.PositiveInfinity;
        for (int i = 0; i < samples; i++)
        {
            wall[i] = IndianapolisOuterEdge(customLayout.SampleDistance(i), out exterior[i]);
            float distanceA = DistanceSquared(wall[i], a), distanceB = DistanceSquared(wall[i], b);
            if (distanceA < closestA)
                (first, closestA) = (i, distanceA);
            if (distanceB < closestB)
                (last, closestB) = (i, distanceB);
        }
        int count = (last + samples - first) % samples;
        bool aFirst = count <= samples / 2;
        if (count > samples / 2)
        {
            first = last;
            count = samples - count;
        }
        if (count < 2)
            throw new InvalidOperationException("The first-turn walkway has no wall arc outside the seating terrace.");

        var walk = new Vector3[2 * (count + 1)];
        var seatingEdge = new Vector3[count + 1];
        var indices = new int[6 * count];
        Vector3 seatingDirection = b - a;
        for (int i = 0; i <= count; i++)
        {
            int station = (first + i) % samples;
            Vector3 outward = exterior[station];
            Vector3 edge = wall[station] + outward * wallWidth - Vector3.up * .03f;
            Vector3 outer = edge + outward * walkwayWidth - Vector3.up * crossfall;
            Vector3 delta = a - edge;
            float determinant = CrossPlan(outward, seatingDirection);
            bool connects = false;
            if (i == 0 || i == count)
            {
                // Close the small end wedges without moving the existing wall stations.
                Vector3 endpoint = (i == 0) == aFirst ? a : b;
                connects = DistanceSquared(edge, endpoint) >= walkwayWidth * walkwayWidth;
                if (connects)
                    outer = endpoint;
            }
            else if (Mathf.Abs(determinant) > .001f)
            {
                float reach = CrossPlan(delta, seatingDirection) / determinant;
                float alongSeating = CrossPlan(delta, outward) / determinant;
                connects = reach >= walkwayWidth && alongSeating >= 0f && alongSeating <= 1f;
                if (connects)
                    outer = edge + outward * reach;
            }
            if (connects)
            {
                Vector3 source = customLayout.ToSourceSpace(outer);
                float grade = terrain.FinishedSurfaceHeightAt(source.x, source.z) + .025f;
                float limit = Mathf.Sqrt(DistanceSquared(edge, outer)) * maximumCrossGrade;
                outer.y = edge.y + Mathf.Clamp(grade - edge.y, -limit, limit);
            }
            walk[2 * i] = edge;
            walk[2 * i + 1] = outer;
            seatingEdge[i] = outer;
            if (i == 0)
                continue;
            int p = 2 * i - 2, q = p + 1, r = p + 2, s = p + 3;
            bool flip = Vector3.Cross(walk[r] - walk[p], walk[q] - walk[p]).y < 0f;
            int triangle = 6 * (i - 1);
            indices[triangle] = p;
            indices[triangle + 1] = flip ? q : r;
            indices[triangle + 2] = flip ? r : q;
            indices[triangle + 3] = q;
            indices[triangle + 4] = flip ? s : r;
            indices[triangle + 5] = flip ? r : s;
        }
        startGrade = BuildCapGrade();
        terrain.AddDrapedPavement(Array.ConvertAll(walk, customLayout.ToSourceSpace), indices);
        var concrete = MakeMaterial(new Color32(153, 150, 140, 255));
        concrete.name = "Charlotte original condo walkway concrete";
        concrete.SetTexture("_BaseMap", BristolPavementTexture(true));
        concrete.SetFloat("_Smoothness", .12f);
        AddRoadMesh(CharlotteOriginalCondoWalkwayName, concrete, walk, indices, castShadows: false);
        return seatingEdge;

        (Vector3[] Vertices, int[] Triangles) BuildCapGrade()
        {
            const float reach = 7f;
            const int capColumns = 7;
            const int shoulderColumns = 6;
            const int columns = capColumns + shoulderColumns;
            const float seamClearance = .007f;
            Vector3 insideCap = walk[0];
            Vector3 outsideCap = walk[1];
            Vector3 acrossCap = Vector3.ProjectOnPlane(outsideCap - insideCap, Vector3.up).normalized;
            Vector3 away = Vector3.Cross(Vector3.up, acrossCap);
            int sample = first;
            Vector3 inside = insideCap;
            if (Vector3.Dot(away, WallExterior(Previous(sample)) - insideCap) < 0f)
                away = -away;

            var points = new List<Vector3>();
            float distance = 0f;
            while (true)
            {
                Vector3 outside = outsideCap + away * distance;
                for (int column = 0; column < columns; column++)
                {
                    float across = Mathf.Min(column, capColumns - 1) / (float)(capColumns - 1);
                    float shoulder = Mathf.Max(0, column - capColumns + 1);
                    Vector3 point = Vector3.Lerp(inside, outside, across) + acrossCap * shoulder;
                    Vector3 source = customLayout.ToSourceSpace(point);
                    float concrete = Mathf.Lerp(insideCap.y, outsideCap.y, across) - seamClearance;
                    float natural = terrain.HeightAt(source.x, source.z) - .025f;
                    // The seating foundation continues past the concrete cap. Hold its near grade
                    // until clear of the end wall before blending into the higher exterior ground.
                    float foundation = concrete - .24f * Mathf.Clamp01(shoulder);
                    float shoulderBlend = Mathf.InverseLerp(2.15f, shoulderColumns, shoulder);
                    float seam = Mathf.SmoothStep(foundation, natural, shoulderBlend);
                    point.y = Mathf.SmoothStep(seam, natural, distance / reach);
                    points.Add(point);
                }
                if (distance >= reach)
                    break;

                sample = Previous(sample);
                Vector3 next = WallExterior(sample);
                float length = Mathf.Sqrt(DistanceSquared(inside, next));
                float advance = Mathf.Min(length, reach - distance);
                inside = Vector3.Lerp(inside, next, advance / length);
                distance = Mathf.Min(reach, distance + length);
            }

            int rows = points.Count / columns;
            var triangles = new int[(rows - 1) * (columns - 1) * 6];
            int triangle = 0;
            for (int row = 0; row < rows - 1; row++)
                for (int column = 0; column < columns - 1; column++)
                {
                    int p = row * columns + column, q = p + 1, r = p + columns, s = r + 1;
                    bool flip = Vector3.Cross(points[r] - points[p], points[q] - points[p]).y < 0f;
                    triangles[triangle++] = p;
                    triangles[triangle++] = flip ? q : r;
                    triangles[triangle++] = flip ? r : q;
                    triangles[triangle++] = q;
                    triangles[triangle++] = flip ? s : r;
                    triangles[triangle++] = flip ? r : s;
                }
            return (points.ToArray(), triangles);

            int Previous(int index) => (index + samples - 1) % samples;
            Vector3 WallExterior(int index) => wall[index] + exterior[index] * wallWidth - Vector3.up * .03f;
        }

        static float DistanceSquared(Vector3 left, Vector3 right) =>
            (left.x - right.x) * (left.x - right.x) + (left.z - right.z) * (left.z - right.z);

        static float CrossPlan(Vector3 left, Vector3 right) => left.x * right.z - left.z * right.x;
    }

    private static void AddCharlotteSpectatorWindow(GarageBuildingMesh facade, float left, float right,
        float sill, float lintel, int panes)
    {
        if (right - left < .4f || lintel - sill < .3f)
            return;
        facade.Box(left, sill, -.015f, right, lintel, .054f, GarageSurface.DarkMetal);
        facade.Box(left + .072f, sill + .069f, .053f, right - .072f, lintel - .069f, .089f, GarageSurface.Glass);
        for (int j = 1; j < panes; j++)
        {
            float separator = Mathf.Lerp(left, right, j / (float)panes);
            facade.Box(separator - .029f, sill + .055f, .088f, separator + .029f, lintel - .055f, .109f,
                GarageSurface.DoorRib);
        }
        facade.Box(left - .055f, sill - .062f, -.015f, right + .055f, sill + .014f, .15f, GarageSurface.Trim);
    }

    private static void AddCharlotteSpectatorRoofUnits(GarageBuildingMesh model, Vector3[] outline,
        int eaveEdge, float roof, string kind)
    {
        Vector3 a = outline[eaveEdge], b = outline[(eaveEdge + 1) % outline.Length];
        Vector3 forward = (b - a).normalized;
        Vector3 inward = Vector3.Cross(Vector3.up, forward) * (CharlotteOutlineArea(outline) > 0f ? -1f : 1f);
        float width = kind == "smith" ? 3.3f : 1.45f;
        float depth = kind == "smith" ? 2.4f : 1.05f;
        int count = Mathf.Clamp(Mathf.FloorToInt(Vector3.Distance(a, b) / 13f), 1, 7);
        var equipment = new GarageBuildingMesh();
        float top = kind == "smith" ? 1.52f : .68f;
        equipment.Box(-width, 0f, -depth, width, top, depth, GarageSurface.AlternateConcrete);
        equipment.Box(-width * .71f, top, -depth * .64f, width * .71f, top + .073f, depth * .64f,
            GarageSurface.DarkMetal);
        for (int i = 0; i < count; i++)
        {
            Vector3 center = Vector3.Lerp(a, b, (i + .5f) / count) + inward * (depth + 2.4f);
            if (!CharlotteSpectatorContains(center - forward * width - inward * depth, outline)
                || !CharlotteSpectatorContains(center - forward * width + inward * depth, outline)
                || !CharlotteSpectatorContains(center + forward * width - inward * depth, outline)
                || !CharlotteSpectatorContains(center + forward * width + inward * depth, outline))
                continue;
            center.y = roof;
            model.AddPlaced(equipment, Matrix4x4.TRS(center, Quaternion.LookRotation(inward), Vector3.one));
        }
    }

    private void AddCharlottePressBox(Transform parent, CharlotteGrandstandSection[] sections, List<Vector3[]> condos)
    {
        var front = new Vector3[sections.Length];
        var back = new Vector3[sections.Length];
        for (int i = 0; i < sections.Length; i++)
        {
            Vector3 rear = sections[i].SeatingRear;
            Vector3 run = rear - sections[i].SeatingFront;
            run.y = 0f;
            front[i] = rear;
            back[i] = rear + run.normalized * CharlottePressDepth;
        }

        var kept = new bool[sections.Length - 1];
        var quad = new Vector3[4];
        bool hasPressBoxSpan = false;
        for (int i = 0; i < kept.Length; i++)
        {
            if (!sections[i].HasPressBox || !sections[i + 1].HasPressBox)
                continue;
            quad[0] = front[i]; quad[1] = front[i + 1]; quad[2] = back[i + 1]; quad[3] = back[i];
            if (condos.Exists(outline => CharlotteSpectatorOverlaps(quad, outline)))
                continue;
            kept[i] = true;
            hasPressBoxSpan = true;
        }
        if (!hasPressBoxSpan)
            return;

        const float pressRoomHeight = 3.90f;
        var model = new GarageBuildingMesh();
        for (int i = 0; i < kept.Length; i++)
        {
            if (!kept[i])
                continue;
            int next = i + 1;
            Vector3 topFront = front[i], topBack = back[i], nextFront = front[next], nextBack = back[next];
            // The roof follows the continuous walkway grade while the seating decks are level in each bay.
            topFront.y = topBack.y = sections[i].WalkwayAlignedCrest + pressRoomHeight;
            nextFront.y = nextBack.y = sections[next].WalkwayAlignedCrest + pressRoomHeight;
            Vector3 towardTrack = Vector3.Cross(Vector3.up, nextFront - topFront).normalized;
            if (Vector3.Dot(towardTrack, topFront - topBack + nextFront - nextBack) < 0f)
                towardTrack = -towardTrack;
            CharlotteQuad(model, topFront, nextFront, nextBack, topBack, Vector3.up, GarageSurface.Roof);
            Side(front[i], front[next], topFront, nextFront, towardTrack);
            Side(back[i], back[next], topBack, nextBack, -towardTrack);
            if (i == 0 || !kept[i - 1])
                Side(back[i], front[i], topBack, topFront, (topFront - nextFront).normalized);
            if (i == kept.Length - 1 || !kept[i + 1])
                Side(front[next], back[next], nextFront, nextBack, (nextFront - topFront).normalized);

            var glazing = new GarageBuildingMesh();
            float width = Vector3.ProjectOnPlane(nextFront - topFront, Vector3.up).magnitude;
            float glazingRoof = (topFront.y + nextFront.y) * .5f;
            int bays = Mathf.Max(1, Mathf.RoundToInt(width / 3.8f));
            for (int bay = 0; bay < bays; bay++)
                AddCharlotteSpectatorWindow(glazing, width * bay / bays + .10f, width * (bay + 1) / bays - .10f,
                    glazingRoof - 2.58f, glazingRoof - .80f, 2);
            model.AddPlaced(glazing, CharlotteSpectatorFrame(topFront, nextFront, towardTrack));
        }
        AddCharlotteSpectatorMesh(parent, CharlottePressBoxName, model, CharlotteSpectatorFinishes("press"));

        void Side(Vector3 a, Vector3 b, Vector3 topA, Vector3 topB, Vector3 outward)
        {
            Vector3 fascia = Vector3.up * .42f;
            CharlotteQuad(model, a - Vector3.up * .13f, b - Vector3.up * .13f, topB - fascia, topA - fascia,
                outward, GarageSurface.Concrete);
            CharlotteQuad(model, topA - fascia, topB - fascia, topB, topA, outward, GarageSurface.Trim);
        }
    }

    private void AddCharlotteSpectatorMesh(Transform parent, string name, GarageBuildingMesh model, Material[] finishes)
    {
        var asset = CreateObject(name, parent);
        var mesh = model.Finish(name + " architecture");
        roadMeshes.Add(mesh);
        asset.AddComponent<MeshFilter>().sharedMesh = mesh;
        asset.AddComponent<MeshRenderer>().sharedMaterials = finishes;
    }

    private Material[] CharlotteSpectatorFinishes(string kind)
    {
        Color32 panel = kind switch
        {
            "smith" => new(184, 173, 150, 255),
            "ford" => new(194, 197, 190, 255),
            "condo1984" => new(196, 197, 188, 255),
            "condo1991" => new(192, 184, 165, 255),
            _ => new(190, 197, 199, 255)
        };
        Color32 glass = kind switch
        {
            "smith" => new(63, 91, 107, 255),
            "ford" => new(70, 112, 132, 255),
            "condo1984" => new(64, 95, 109, 255),
            "condo1991" => new(79, 105, 111, 255),
            _ => new(61, 97, 121, 255)
        };
        return new[]
        {
            Finish("facade panels", panel, .22f),
            Finish("concrete slabs and equipment", new(193, 190, 178, 255), .21f),
            Finish("podium and storage wall", new(133, 132, 127, 255), .19f),
            Finish("service doors", new(104, 114, 113, 255), .35f),
            Finish("window mullions", new(121, 137, 146, 255), .39f),
            Finish("window surrounds and railings", new(53, 64, 70, 255), .26f),
            Finish("coping and fascia", new(224, 224, 213, 255), .32f),
            Finish("glazing", glass, .68f),
            Finish("flat roof", new(207, 206, 193, 255), .20f),
            Finish("safety fittings", new(192, 152, 60, 255), .25f)
        };

        Material Finish(string name, Color32 color, float smoothness)
        {
            Material material = MakeMaterial(color);
            material.name = "Charlotte " + kind + " " + name;
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }
    }

    private static Matrix4x4 CharlotteSpectatorFrame(Vector3 a, Vector3 b, Vector3 facing)
    {
        if (Vector3.Dot(Vector3.Cross(Vector3.up, facing), b - a) < 0f)
            a = b;
        a.y = 0f;
        return Matrix4x4.TRS(a, Quaternion.LookRotation(facing), Vector3.one);
    }

    private static float CharlotteSpectatorTurn(Vector3 a, Vector3 b, Vector3 c) =>
        (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);

    private static float CharlotteOutlineArea(Vector3[] outline)
    {
        float twiceArea = 0f;
        for (int i = 1; i + 1 < outline.Length; i++)
            twiceArea += CharlotteSpectatorTurn(outline[0], outline[i], outline[i + 1]);
        return twiceArea * .5f;
    }

    private static bool CharlotteSpectatorContains(Vector3 point, Vector3[] outline)
    {
        bool inside = false;
        for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++)
        {
            Vector3 a = outline[i], b = outline[j];
            if ((a.z > point.z) != (b.z > point.z)
                && point.x < a.x + (b.x - a.x) * (point.z - a.z) / (b.z - a.z))
                inside = !inside;
        }
        return inside;
    }

    private static bool CharlotteSpectatorOverlaps(Vector3[] a, Vector3[] b)
    {
        foreach (Vector3 point in a)
            if (CharlotteSpectatorContains(point, b))
                return true;
        foreach (Vector3 point in b)
            if (CharlotteSpectatorContains(point, a))
                return true;
        for (int i = 0; i < a.Length; i++)
        {
            Vector3 start = a[i], end = a[(i + 1) % a.Length];
            for (int j = 0; j < b.Length; j++)
            {
                Vector3 left = b[j], right = b[(j + 1) % b.Length];
                if (CharlotteSpectatorTurn(start, end, left) * CharlotteSpectatorTurn(start, end, right) < 0f
                    && CharlotteSpectatorTurn(left, right, start) * CharlotteSpectatorTurn(left, right, end) < 0f)
                    return true;
            }
        }
        return false;
    }

    // Ear clipping keeps roof triangles on the surveyed mass even at concave corners.
    private static List<int> CharlotteSpectatorRoofTriangles(Vector3[] outline)
    {
        var triangles = new List<int>();
        var ring = new List<int>(outline.Length);
        bool positive = CharlotteOutlineArea(outline) > 0f;
        for (int i = 0; i < outline.Length; i++)
            ring.Add(positive ? i : outline.Length - 1 - i);
        while (ring.Count >= 3)
        {
            int ear = -1;
            for (int i = 0; i < ring.Count; i++)
            {
                int left = ring[(i + ring.Count - 1) % ring.Count], middle = ring[i], right = ring[(i + 1) % ring.Count];
                Vector3 a = outline[left], b = outline[middle], c = outline[right];
                if (CharlotteSpectatorTurn(a, b, c) <= .00001f)
                    continue;
                bool occupied = false;
                foreach (int other in ring)
                {
                    if (other == left || other == middle || other == right)
                        continue;
                    Vector3 point = outline[other];
                    if (CharlotteSpectatorTurn(a, b, point) >= -.00001f
                        && CharlotteSpectatorTurn(b, c, point) >= -.00001f
                        && CharlotteSpectatorTurn(c, a, point) >= -.00001f)
                    {
                        occupied = true;
                        break;
                    }
                }
                if (occupied)
                    continue;
                triangles.Add(left); triangles.Add(middle); triangles.Add(right);
                ear = i;
                break;
            }
            if (ear < 0)
            {
                triangles.Clear();
                break;
            }
            ring.RemoveAt(ear);
        }
        return triangles;
    }
}
