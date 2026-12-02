using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float CharlotteGrandstandPadOffset = .035f;
    private const float CharlotteGrandstandRowRise = .38f;
    private const int CharlotteGrandstandRows = 32;

    private readonly struct CharlotteGrandstandSection
    {
        internal readonly Vector3 WalkwayEdge, SeatingFront, SeatingRear, Outward;
        internal readonly float Station, PadHeight;
        internal readonly bool HasPressBox;
        internal float WalkwayAlignedCrest => SeatingFront.y + CharlotteGrandstandPadOffset +
            CharlotteGrandstandRows * CharlotteGrandstandRowRise;

        internal CharlotteGrandstandSection(Vector3 walkwayEdge, Vector3 seatingFront, Vector3 seatingRear,
            Vector3 outward, float station, float padHeight)
        {
            WalkwayEdge = walkwayEdge;
            SeatingFront = seatingFront;
            SeatingRear = seatingRear;
            Outward = outward;
            Station = station;
            PadHeight = padHeight;
            HasPressBox = true;
        }

        internal Vector3 SeatPoint(float depth, float height)
        {
            Vector3 point = SeatingFront + Outward * depth;
            point.y = height;
            return point;
        }

        internal Vector3 AbovePad(float depth, float height) => SeatPoint(depth, PadHeight + height);
    }

    private CharlotteGrandstandSection[] AddCharlottePrototypeGrandstands(IndianapolisTerrainGrid terrain,
        TrackPitPoint[] frontage)
    {
        const float wallWidth = .40f;
        const float walkwayWidth = 2.44f;
        const float walkwayFall = .042f;
        const float treadDepth = .82f;
        const float rowRise = CharlotteGrandstandRowRise;
        const float rearConcourse = 1.76f;
        const float aisleWidth = 1.28f;
        const int rows = CharlotteGrandstandRows;
        const float seatingDepth = rows * treadDepth + rearConcourse;
        if (frontage is not { Length: >= 2 })
            throw new InvalidOperationException("Charlotte grandstands require surveyed frontage limits.");

        int wallSamples = customLayout.Samples;
        var wall = new Vector3[wallSamples];
        var exterior = new Vector3[wallSamples];
        for (int i = 0; i < wallSamples; i++)
            wall[i] = IndianapolisOuterEdge(customLayout.SampleDistance(i), out exterior[i]);

        int first = NearestSection(frontage[0]);
        int last = NearestSection(frontage[^1]);
        int intervalCount = (last + wallSamples - first) % wallSamples;
        if (intervalCount < 3 || intervalCount >= wallSamples / 2)
            throw new InvalidOperationException("Charlotte grandstand frontage does not describe the frontstretch arc.");

        var walkway = new Vector3[(intervalCount + 1) * 2];
        var stations = new float[intervalCount + 1];
        for (int i = 0; i <= intervalCount; i++)
        {
            int sample = (first + i) % wallSamples;
            Vector3 frontageEdge = wall[sample] + exterior[sample] * wallWidth - Vector3.up * .03f;
            walkway[2 * i] = frontageEdge;
            walkway[2 * i + 1] = frontageEdge + exterior[sample] * walkwayWidth - Vector3.up * walkwayFall;
            if (i > 0)
                stations[i] = stations[i - 1] + Mathf.Sqrt(PlanDistanceSquared(walkway[2 * i + 1], walkway[2 * i - 1]));
        }

        var bays = FitBays();
        var aisles = new (float Start, float End)[bays.Count - 1];
        for (int i = 0; i < aisles.Length; i++)
        {
            // Widen the connecting aisle locally where the adjoining level bays step down.
            float half = Mathf.Max(aisleWidth, 8f * Mathf.Abs(bays[i + 1].Level - bays[i].Level)) * .5f;
            aisles[i] = (bays[i].End - half, bays[i].End + half);
        }
        var sections = new CharlotteGrandstandSection[intervalCount + 1];
        for (int i = 0; i <= intervalCount; i++)
            sections[i] = Section(walkway[2 * i], walkway[2 * i + 1], exterior[(first + i) % wallSamples], stations[i]);

        var loft = new List<CharlotteGrandstandSection>(sections);
        foreach (var aisle in aisles)
        {
            AddBoundary(aisle.Start);
            AddBoundary(aisle.End);
        }
        loft.Sort((a, b) => a.Station.CompareTo(b.Station));
        var structure = loft.ToArray();

        float[] bedDepths = { 0f, 2f, 4f, 8f, 14f, 20f, seatingDepth };
        int bedWidth = bedDepths.Length;
        var terrainBed = new Vector3[structure.Length * bedWidth];
        for (int i = 0; i < structure.Length; i++)
            for (int column = 0; column < bedWidth; column++)
            {
                var section = structure[i];
                float depth = bedDepths[column];
                var point = section.AbovePad(depth, 0f);
                point.y = Mathf.Min(Ground(point), section.PadHeight + .36f * depth - .10f);
                terrainBed[i * bedWidth + column] = point;
            }

        const int endGradeWidth = 7;
        Vector3[] westWalkwayGrade = WalkwayEndGrade(first, -1, 0, 0);
        Vector3[] eastWalkwayGrade = WalkwayEndGrade(last, 1, walkway.Length - 2, terrainBed.Length - bedWidth);
        int[] stripTriangles = WalkTriangles(walkway);
        terrain.AddDrapedPavement(Array.ConvertAll(walkway, customLayout.ToSourceSpace), stripTriangles);
        terrain.AddGrandstandPad(Array.ConvertAll(terrainBed, customLayout.ToSourceSpace), WalkTriangles(terrainBed, bedWidth));
        foreach (var grade in new[] { westWalkwayGrade, eastWalkwayGrade })
            terrain.AddGrandstandPad(Array.ConvertAll(grade, customLayout.ToSourceSpace), WalkTriangles(grade, endGradeWidth));

        var walkwayMaterial = MakeMaterial(new Color32(153, 150, 140, 255));
        walkwayMaterial.name = "Charlotte walkway concrete";
        walkwayMaterial.SetTexture("_BaseMap", BristolPavementTexture(true));
        walkwayMaterial.SetFloat("_Smoothness", .12f);
        AddRoadMesh("Charlotte grandstand walkway", walkwayMaterial, walkway, stripTriangles, castShadows: false);

        grandstandScenery = CreateObject("Charlotte Frontstretch Grandstands", transform);
        var attendance = grandstandScenery.AddComponent<GrandstandAttendance>();
        var finishes = new Material[(int)DaytonaStandFinish.PressBoxCladding + 1];
        SetFinish(DaytonaStandFinish.Concrete, "terrace concrete", new Color32(179, 176, 166, 255), .14f);
        SetFinish(DaytonaStandFinish.Foundation, "foundation concrete", new Color32(144, 141, 130, 255), .13f);
        SetFinish(DaytonaStandFinish.Fascia, "stair nosings", new Color32(198, 199, 190, 255), .23f);
        SetFinish(DaytonaStandFinish.Rail, "bench supports", new Color32(110, 118, 123, 255), .29f);
        SetFinish(DaytonaStandFinish.WhiteSeats, "aluminum benches", new Color32(194, 203, 204, 255), .26f);
        SetFinish(DaytonaStandFinish.MixedSeats, "blue benches", new Color32(52, 92, 128, 255), .21f);
        SetFinish(DaytonaStandFinish.BlackSeats, "red benches", new Color32(143, 63, 54, 255), .22f);

        var foundation = new DaytonaStandMesh();
        for (int i = 0; i < structure.Length - 1; i++)
        {
            var a = structure[i];
            var b = structure[i + 1];
            var aBed = terrainBed[i * bedWidth];
            var bBed = terrainBed[(i + 1) * bedWidth];
            aBed.y = Mathf.Min(aBed.y, a.SeatingFront.y) - .02f;
            bBed.y = Mathf.Min(bBed.y, b.SeatingFront.y) - .02f;
            foundation.Face(a.SeatingFront, b.SeatingFront, b.AbovePad(0f, 0f), a.AbovePad(0f, 0f),
                -a.Outward, DaytonaStandFinish.Foundation);
            foundation.Face(aBed, bBed, b.SeatingFront, a.SeatingFront, -a.Outward, DaytonaStandFinish.Foundation);
            foundation.Face(terrainBed[(i + 1) * bedWidth - 1] - Vector3.up * .02f,
                terrainBed[(i + 2) * bedWidth - 1] - Vector3.up * .02f,
                b.SeatingRear, a.SeatingRear, a.Outward, DaytonaStandFinish.Foundation);
        }
        AddStandMesh("Charlotte grandstand foundation", foundation);

        var terraces = new DaytonaStandMesh();
        for (int row = 0; row < rows; row++)
        {
            float depth = row * treadDepth;
            float top = (row + 1) * rowRise;
            Sweep(terraces, structure, depth, top - rowRise, depth, top, DaytonaStandFinish.Foundation);
            Sweep(terraces, structure, depth, top, depth + treadDepth, top, DaytonaStandFinish.Concrete);
            CloseTerraceEnds(terraces, depth, depth + treadDepth, top);
        }
        Sweep(terraces, structure, rows * treadDepth, rows * rowRise, seatingDepth, rows * rowRise,
            DaytonaStandFinish.Concrete);
        CloseTerraceEnds(terraces, rows * treadDepth, seatingDepth, rows * rowRise);
        AddStandMesh("Charlotte grandstand treads", terraces);

        var benches = new DaytonaStandMesh();
        var stairs = new DaytonaStandMesh();
        for (int bay = 0; bay < bays.Count; bay++)
        {
            float from = bay == 0 ? .34f : aisles[bay - 1].End;
            float to = bay == aisles.Length ? stations[^1] - .34f : aisles[bay].Start;
            var seating = Span(from, to, 2.1f);
            var aisle = bay == aisles.Length ? null : Span(to, aisles[bay].End, 0f);
            var color = bay % 9 < 2 ? DaytonaStandFinish.MixedSeats : bay % 9 == 5
                ? DaytonaStandFinish.BlackSeats : DaytonaStandFinish.WhiteSeats;
            string audienceSection = $"Charlotte seating bay {bay + 1}";
            for (int row = 0; row < rows; row++)
            {
                float depth = row * treadDepth;
                float height = (row + 1) * rowRise;
                float near = depth + .26f;
                float far = depth + .62f;
                Sweep(benches, seating, near, height + .305f, near, height + .39f, color);
                Sweep(benches, seating, near, height + .39f, far, height + .39f, color);
                Sweep(benches, seating, far, height + .39f, far, height + .305f, DaytonaStandFinish.Rail);
                Cap(benches, seating[0], seating[1], near, far, height + .305f, height + .39f, color);
                Cap(benches, seating[^1], seating[^2], near, far, height + .305f, height + .39f, color);
                SeatSupportsAndAttendance(seating, audienceSection, depth + .46f, height);
                if (aisle == null || row == rows - 1)
                    continue;
                float halfRise = height + rowRise * .5f;
                float stepFront = depth + treadDepth * .57f;
                float stepBack = depth + treadDepth;
                Sweep(stairs, aisle, stepFront, height, stepFront, halfRise, DaytonaStandFinish.Foundation);
                Sweep(stairs, aisle, stepFront, halfRise, stepFront + .045f, halfRise, DaytonaStandFinish.Fascia);
                Sweep(stairs, aisle, stepFront + .045f, halfRise, stepBack, halfRise, DaytonaStandFinish.Concrete);
                Cap(stairs, aisle[0], aisle[1], stepFront, stepBack, height, halfRise);
                Cap(stairs, aisle[^1], aisle[^2], stepFront, stepBack, height, halfRise);
            }
        }
        AddStandMesh("Charlotte grandstand benches", benches);
        AddStandMesh("Charlotte grandstand aisle steps", stairs);
        AddRearConcourseAccess();
        return sections;

        Vector3[] WalkwayEndGrade(int anchor, int direction, int walkIndex, int bedIndex)
        {
            // Carry the exact concrete seam through the verge and match the stand pad's end at the side.
            const float reach = 12f;
            var points = new List<Vector3>();
            int sample = anchor;
            float distance = 0f;
            while (true)
            {
                Vector3 inside = wall[sample] + exterior[sample] * wallWidth - Vector3.up * .03f;
                float fraction = Mathf.Clamp01(distance / reach);
                for (int column = 0; column < endGradeWidth; column++)
                {
                    float width = column < 4 ? walkwayWidth * (column / 3f) : walkwayWidth + bedDepths[column - 3];
                    Vector3 point = inside + exterior[sample] * width;
                    float seam = column < 4 ? Mathf.Lerp(walkway[walkIndex].y, walkway[walkIndex + 1].y, column / 3f)
                        : terrainBed[bedIndex + column - 3].y;
                    point.y = Mathf.SmoothStep(seam - .007f, Ground(point) - .025f, fraction);
                    points.Add(point);
                }
                if (distance >= reach)
                    break;
                int next = (sample + direction + wallSamples) % wallSamples;
                distance += Mathf.Sqrt(PlanDistanceSquared(wall[sample], wall[next]));
                sample = next;
            }
            return points.ToArray();
        }

        void CloseTerraceEnds(DaytonaStandMesh mesh, float near, float far, float top)
        {
            EndFace(0, 1);
            EndFace(structure.Length - 1, structure.Length - 2);

            void EndFace(int edge, int neighbor)
            {
                var section = structure[edge];
                Vector3 direction = section.SeatingFront - structure[neighbor].SeatingFront;
                direction.y = 0f;
                mesh.Face(section.SeatPoint(near, BedHeight(near) - .02f),
                    section.SeatPoint(far, BedHeight(far) - .02f), section.AbovePad(far, top),
                    section.AbovePad(near, top), direction, DaytonaStandFinish.Concrete);

                float BedHeight(float depth)
                {
                    int column = 1;
                    while (column < bedWidth - 1 && bedDepths[column] < depth)
                        column++;
                    int offset = edge * bedWidth;
                    float t = Mathf.InverseLerp(bedDepths[column - 1], bedDepths[column], depth);
                    return Mathf.Lerp(terrainBed[offset + column - 1].y, terrainBed[offset + column].y, t);
                }
            }
        }

        void AddRearConcourseAccess()
        {
            const float going = .30f;
            const float riseLimit = .18f;
            const float landingLength = 1.45f;
            var west = sections[0];
            float crest = west.SeatingRear.y;
            Vector3 forward = west.SeatingFront - sections[1].SeatingFront;
            forward.y = 0f;
            forward.Normalize();
            Vector3 inner = west.SeatPoint(rows * treadDepth, crest);
            Vector3 outer = west.SeatingRear;
            var stair = new DaytonaStandMesh();
            float landing = crest - riseLimit;
            int count = 2;
            for (; count <= 80; count++)
            {
                float foot = count * going;
                // The last tread shares this elevation. Include its leading corners as well as the landing.
                float grade = Mathf.Max(FootGrade(foot - going), FootGrade(foot + landingLength * .5f),
                    FootGrade(foot + landingLength));
                landing = Mathf.Min(crest - riseLimit, grade + .035f);
                if (crest - landing <= count * riseLimit)
                    break;
            }
            if (count > 80)
                throw new InvalidOperationException("Charlotte west grandstand stair cannot reach the rear service grade.");

            float rise = (crest - landing) / count;
            var landingSurface = new Vector3[4];
            for (int step = 0; step <= count; step++)
            {
                float near = step * going;
                float far = near + (step == count ? landingLength : going);
                float upper = crest - step * rise;
                float level = step == count ? landing : upper - rise;
                var a = StairPoint(inner, near, level);
                var b = StairPoint(outer, near, level);
                var c = StairPoint(outer, far, level);
                var d = StairPoint(inner, far, level);
                Vector3 footA = SkirtFoot(a), footB = SkirtFoot(b), footC = SkirtFoot(c), footD = SkirtFoot(d);
                if (step < count)
                    stair.Face(a, b, StairPoint(outer, near, upper), StairPoint(inner, near, upper),
                        forward, DaytonaStandFinish.Foundation);
                stair.Face(a, b, c, d, Vector3.up, DaytonaStandFinish.Concrete);
                stair.Face(footA, footD, d, a, -west.Outward, DaytonaStandFinish.Foundation);
                stair.Face(footB, footC, c, b, west.Outward, DaytonaStandFinish.Foundation);
                if (step < count)
                    continue;
                landingSurface[0] = a;
                landingSurface[1] = b;
                landingSurface[2] = d;
                landingSurface[3] = c;
                stair.Face(footD, footC, c, d, forward, DaytonaStandFinish.Foundation);
            }
            // The elevated steps stand on concrete. Only the level landing meets the surrounding grade.
            terrain.AddDrapedPavement(Array.ConvertAll(landingSurface, customLayout.ToSourceSpace), WalkTriangles(landingSurface));
            AddRail(inner + west.Outward * .08f);
            AddRail(outer - west.Outward * .08f);
            AddStandMesh("Charlotte grandstand rear access stairs", stair);

            Vector3 SkirtFoot(Vector3 edge)
            {
                return new Vector3(edge.x, Mathf.Min(Ground(edge), edge.y) - .06f, edge.z);
            }

            float FootGrade(float distance)
            {
                Vector3 along = forward * distance;
                return Mathf.Max(Ground(inner + along), Ground(outer + along));
            }

            void AddRail(Vector3 edge)
            {
                const float railHeight = .97f;
                float foot = count * going;
                stair.Beam(StairPoint(edge, 0f, crest + railHeight),
                    StairPoint(edge, foot, landing + railHeight), west.Outward, .055f, DaytonaStandFinish.Rail);
                for (int step = 0; step <= count; step += 4)
                {
                    float level = crest - step * rise;
                    float tread = Mathf.Max(landing, level - rise);
                    stair.Beam(StairPoint(edge, step * going, tread), StairPoint(edge, step * going, level + railHeight),
                        west.Outward, .045f, DaytonaStandFinish.Rail);
                }
                stair.Beam(StairPoint(edge, foot, landing + railHeight),
                    StairPoint(edge, foot + landingLength, landing + railHeight), west.Outward, .055f, DaytonaStandFinish.Rail);
                stair.Beam(StairPoint(edge, foot + landingLength, landing),
                    StairPoint(edge, foot + landingLength, landing + railHeight), west.Outward, .045f, DaytonaStandFinish.Rail);
            }

            Vector3 StairPoint(Vector3 edge, float distance, float height)
            {
                Vector3 point = edge + forward * distance;
                point.y = height;
                return point;
            }
        }

        void SeatSupportsAndAttendance(CharlotteGrandstandSection[] path, string name, float depth, float height)
        {
            const float pitch = GrandstandMeshBuilder.SeatSpacing;
            float seatStart = pitch * .67f;
            for (int index = 0; index < path.Length - 1; index++)
            {
                var a = path[index];
                var b = path[index + 1];
                var leg = a.AbovePad(depth, height);
                benches.Beam(leg, leg + Vector3.up * .306f, a.Outward, .07f, DaytonaStandFinish.Rail);
                Vector3 front = a.AbovePad(depth, height + .39f);
                Vector3 back = b.AbovePad(depth, height + .39f);
                float length = Vector3.Distance(front, back);
                float limit = length - (index == path.Length - 2 ? pitch * .67f : .0001f);
                int count = Mathf.Max(0, Mathf.FloorToInt((limit - seatStart) / pitch) + 1);
                if (count > 0)
                {
                    var strip = new GrandstandMeshBuilder.SeatStrip(new Vector3(seatStart - length * .5f, 0f, 0f), count);
                    attendance.Register(name, strip, front, back, a.Outward, b.Outward, length);
                }
                seatStart += count * pitch - length;
            }
            var endLeg = path[^1].AbovePad(depth, height);
            benches.Beam(endLeg, endLeg + Vector3.up * .306f, path[^1].Outward, .07f, DaytonaStandFinish.Rail);
        }

        int NearestSection(TrackPitPoint anchor)
        {
            Vector3 target = customLayout.ToTrackSpace(new Vector3(anchor.x, 0f, anchor.z));
            float closest = float.PositiveInfinity;
            int result = 0;
            for (int i = 0; i < wall.Length; i++)
            {
                float distance = PlanDistanceSquared(wall[i], target);
                if (distance < closest)
                {
                    closest = distance;
                    result = i;
                }
            }
            return result;
        }

        void AddStandMesh(string name, DaytonaStandMesh data)
        {
            Mesh mesh = data.Build(name, finishes, out Material[] materialsForMesh);
            roadMeshes.Add(mesh);
            var part = CreateObject(name, grandstandScenery.transform);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = materialsForMesh;
        }

        void SetFinish(DaytonaStandFinish slot, string name, Color32 color, float gloss)
        {
            var material = MakeMaterial(color);
            material.name = "Charlotte grandstand " + name;
            material.SetFloat("_Smoothness", gloss);
            finishes[(int)slot] = material;
        }

        List<(float End, float Level)> FitBays()
        {
            const float maximumBayLength = 22f;
            const float maximumBayRelief = .38f;
            var result = new List<(float End, float Level)>();
            int end = 0;
            while (end < intervalCount)
            {
                int start = end;
                float low = walkway[2 * start + 1].y;
                float high = low;
                while (end < intervalCount && stations[end + 1] - stations[start] <= maximumBayLength)
                {
                    float next = walkway[2 * end + 3].y;
                    float minimum = Mathf.Min(low, next);
                    float maximum = Mathf.Max(high, next);
                    if (maximum - minimum > maximumBayRelief)
                        break;
                    low = minimum;
                    high = maximum;
                    end++;
                }
                if (stations[end] - stations[start] < aisleWidth * 2f)
                    throw new InvalidOperationException("Charlotte grandstand bay is too short for its connecting aisles.");
                result.Add((stations[end], high + CharlotteGrandstandPadOffset));
            }
            return result;
        }

        CharlotteGrandstandSection Section(Vector3 wallEdge, Vector3 seatingFront, Vector3 outward, float station)
        {
            int bay = 0;
            while (bay < aisles.Length && station > aisles[bay].End)
                bay++;
            float padHeight = bays[bay].Level;
            if (bay < aisles.Length && station >= aisles[bay].Start)
            {
                float t = Mathf.InverseLerp(aisles[bay].Start, aisles[bay].End, station);
                padHeight = Mathf.SmoothStep(padHeight, bays[bay + 1].Level, t);
            }
            padHeight = Mathf.Max(padHeight, seatingFront.y + CharlotteGrandstandPadOffset);
            Vector3 rear = seatingFront + outward * seatingDepth;
            rear.y = padHeight + rows * rowRise;
            return new CharlotteGrandstandSection(wallEdge, seatingFront, rear, outward, station, padHeight);
        }

        void AddBoundary(float station)
        {
            const float minimumSeparation = .001f;
            int index = Array.BinarySearch(stations, station);
            if (index >= 0)
                return;
            int hi = ~index;
            if (Mathf.Min(station - stations[hi - 1], stations[hi] - station) > minimumSeparation)
                loft.Add(AtStation(station));
        }

        float Ground(Vector3 point)
        {
            Vector3 source = customLayout.ToSourceSpace(point);
            return terrain.HeightAt(source.x, source.z);
        }

        CharlotteGrandstandSection[] Span(float start, float end, float spacing)
        {
            const float jointGap = .01f;
            var points = new List<CharlotteGrandstandSection> { AtStation(start) };
            foreach (var section in sections)
                if (section.Station > start + jointGap && section.Station < end - jointGap &&
                    section.Station - points[^1].Station >= spacing)
                    points.Add(section);
            points.Add(AtStation(end));
            return points.ToArray();
        }

        CharlotteGrandstandSection AtStation(float station)
        {
            int index = Array.BinarySearch(stations, station);
            if (index >= 0)
                return sections[index];
            int hi = ~index;
            var left = sections[hi - 1];
            var right = sections[hi];
            float t = Mathf.InverseLerp(left.Station, right.Station, station);
            return Section(Vector3.Lerp(left.WalkwayEdge, right.WalkwayEdge, t),
                Vector3.Lerp(left.SeatingFront, right.SeatingFront, t), Vector3.Lerp(left.Outward, right.Outward, t), station);
        }

        static void Sweep(DaytonaStandMesh mesh, CharlotteGrandstandSection[] path, float inner, float innerHeight,
            float outer, float outerHeight, DaytonaStandFinish finish)
        {
            for (int i = 0; i < path.Length - 1; i++)
            {
                var a = path[i];
                var b = path[i + 1];
                Vector3 normal = outer == inner ? a.Outward * (outerHeight < innerHeight ? 1f : -1f) : Vector3.up;
                mesh.Face(a.AbovePad(inner, innerHeight), b.AbovePad(inner, innerHeight),
                    b.AbovePad(outer, outerHeight), a.AbovePad(outer, outerHeight), normal, finish);
            }
        }

        static void Cap(DaytonaStandMesh mesh, CharlotteGrandstandSection end, CharlotteGrandstandSection neighbor,
            float inner, float outer, float low, float high,
            DaytonaStandFinish finish = DaytonaStandFinish.Concrete)
        {
            Vector3 forward = end.SeatingFront - neighbor.SeatingFront;
            forward.y = 0f;
            mesh.Face(end.AbovePad(inner, low), end.AbovePad(outer, low), end.AbovePad(outer, high),
                end.AbovePad(inner, high), forward, finish);
        }

        static int[] WalkTriangles(Vector3[] points, int width = 2)
        {
            var indices = new int[(points.Length / width - 1) * (width - 1) * 6];
            int next = 0;
            for (int row = 0; row < points.Length / width - 1; row++)
                for (int column = 0; column < width - 1; column++)
                {
                    int a = row * width + column, b = a + 1, c = a + width, d = c + 1;
                    bool flip = Vector3.Cross(points[c] - points[a], points[b] - points[a]).y < 0f;
                    indices[next++] = a;
                    indices[next++] = flip ? b : c;
                    indices[next++] = flip ? c : b;
                    indices[next++] = b;
                    indices[next++] = flip ? d : c;
                    indices[next++] = flip ? c : d;
                }
            return indices;
        }

        static float PlanDistanceSquared(Vector3 a, Vector3 b) =>
            (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z);
    }
}
