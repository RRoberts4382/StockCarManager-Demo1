using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string TalladegaInfieldAsphalt = "Talladega infield asphalt";

    private void AddTalladegaTerrainAndBarriers(Material grass, Material asphalt, float ground)
    {
        const float innerShoulder = 15f;
        const float outerShoulder = 85f;
        const float mergeClearance = 18f;
        const float wallSetback = .35f;
        const float infieldWallShift = 100f * TrackDefinition.MetersPerFoot;
        const float infieldSetback = wallSetback + infieldWallShift;
        const float wallWidth = .42f;
        const float wallHeight = 1.10f;
        float inside = customLayout.InsideSign;
        float[] gradeSteps = { 0f, .06f, .15f, .30f, .50f, .75f, 1f };
        if (UsesTalladegaBakedVenue)
        {
            AddTalladegaInfield(asphalt, ground, null);
            AddTalladegaGrandstands(OutsideGroundHeight, wallSetback);
            return;
        }
        string[] pitNames = { "Pit entrance", "Pit road", "Pit exit" };
        var paving = new TalladegaPaving();
        var pitPaving = new TalladegaPaving();
        var mergeCutout = new TalladegaMergeCutout();
        paving.Add(FindMesh("Flat apron"));
        foreach (string name in pitNames)
        {
            paving.Add(FindMesh(name));
            pitPaving.Add(FindMesh(name));
        }

        void AddGrades()
        {
            int count = customLayout.Samples + 1;
            var rim = new Vector3[count];
            var normals = new Vector3[count];
            for (int i = 0; i < count; i++)
                (rim[i], normals[i]) = Boundary(customLayout.SampleDistance(i), -inside);
            AddGroundStrip("Talladega outside grade", rim, normals, outerShoulder, false);
            for (int i = 0; i < count; i++)
                (rim[i], normals[i]) = Boundary(customLayout.SampleDistance(i), inside);
            AddGroundStrip("Talladega infield grade", rim, normals, innerShoulder, true);

            foreach (string name in pitNames)
            {
                var mesh = FindMesh(name);
                if (mesh == null)
                    continue;
                var vertices = mesh.vertices;
                int rows = PitRibbonSegments + 1;
                int columns = vertices.Length / rows;
                var edges = new Vector3[rows];
                var directions = new Vector3[rows];
                for (int side = 0; side < 2; side++)
                {
                    for (int i = 0; i < rows; i++)
                    {
                        int a = i * columns;
                        int b = a + columns - 1;
                        int column = side == 0 ? a : b;
                        edges[i] = vertices[column];
                        Vector3 outward = vertices[column] - vertices[side == 0 ? b : a];
                        if (outward.sqrMagnitude < .000001f)
                        {
                            // At the apron end the paved ribbon narrows to its centerline.
                            Vector3 before = vertices[Mathf.Max(0, i - 1) * columns];
                            Vector3 after = vertices[Mathf.Min(rows - 1, i + 1) * columns];
                            outward = Vector3.Cross(Vector3.up, after - before) * (side == 0 ? -1f : 1f);
                        }
                        outward.y = 0f;
                        directions[i] = outward.normalized;
                    }
                    AddGroundStrip("Talladega " + name + " verge " + (side + 1), edges, directions, innerShoulder, true);
                }
            }
        }

        var concrete = MakeMaterial(new Color32(190, 190, 181, 255));
        concrete.SetFloat("_Smoothness", .14f);
        AddWall("Talladega outside wall", -inside, 0f, lapLength, wallSetback, closed: true);
        // Return the two ends toward the pit wall on the infield side of the merges.
        float insideStart = pitTraffic == null ? 0f : pitTraffic.ExitDistance + mergeClearance;
        float insideLength = pitTraffic == null ? lapLength :
            lapLength - (pitTraffic.ExitDistance - pitTraffic.EntryDistance) - mergeClearance * 2f;
        if (insideLength > 0f)
            AddWall("Talladega inside wall", inside, insideStart, insideLength,
                infieldSetback, closed: pitTraffic == null, pitWall: FindMesh("Concrete pit wall")?.vertices);

        // The bounds are the straight tangents traced on the GIS layout, measured
        // as fractions of the racing spline. The front strips end at the wall returns.
        float backstretchStart = .47397f * lapLength;
        float backstretchEnd = .69511f * lapLength;
        AddAsphalt("backstretch", backstretchStart, backstretchEnd);
        AddAsphaltTaper("backstretch Turn 2 taper", backstretchStart, downstream: false);
        AddAsphaltTaper("backstretch Turn 3 taper", backstretchEnd, downstream: true);
        if (pitTraffic != null && insideLength > 0f)
        {
            float turnFourEnd = .93308f * lapLength;
            float turnOneStart = .25879f * lapLength;
            AddAsphalt("frontstretch pit approach", turnFourEnd, insideStart + insideLength);
            AddAsphalt("frontstretch pit departure", insideStart, turnOneStart);
            AddAsphaltTaper("Turn 4 taper", turnFourEnd, downstream: false);
            AddAsphaltTaper("Turn 1 taper", turnOneStart, downstream: true);
        }
        AddTalladegaInfield(asphalt, ground, mergeCutout);
        AddGrades();
        AddTalladegaGrandstands(OutsideGroundHeight, wallSetback);

        float OutsideGroundHeight(float station, float offset)
        {
            float edgeHeight = Boundary(station, -inside).Point.y;
            float fraction = Mathf.Clamp01(offset / outerShoulder);
            int upper = 1;
            while (upper < gradeSteps.Length - 1 && fraction > gradeSteps[upper])
                upper++;
            return Mathf.Lerp(GradeHeight(edgeHeight, gradeSteps[upper - 1]),
                GradeHeight(edgeHeight, gradeSteps[upper]),
                Mathf.InverseLerp(gradeSteps[upper - 1], gradeSteps[upper], fraction));
        }

        float GradeHeight(float edgeHeight, float fraction) =>
            Mathf.SmoothStep(edgeHeight - .012f, ground + .004f, fraction);

        Mesh FindMesh(string name) => transform.Find(name)?.GetComponent<MeshFilter>().sharedMesh;

        (Vector3 Point, Vector3 Normal) Boundary(float station, float side)
        {
            var widths = RoadWidths(station);
            float lane = side * (widths.x * .5f + (side == inside ? widths.y : 0f));
            Vector3 point = TrackPoint(station, lane, out var forward, out _);
            return (point, Vector3.Cross(Vector3.up, forward).normalized * side);
        }

        void AddGroundStrip(string name, Vector3[] edge, Vector3[] outward, float width, bool trimAgainstPavement)
        {
            int columns = gradeSteps.Length;
            var vertices = new Vector3[edge.Length * columns];
            for (int i = 0; i < edge.Length; i++)
            for (int j = 0; j < columns; j++)
            {
                float step = gradeSteps[j];
                Vector3 point = edge[i] + outward[i] * (width * step);
                point.y = GradeHeight(edge[i].y, step);
                if (trimAgainstPavement)
                    point.y = paving.LimitHeight(point);
                vertices[i * columns + j] = point;
            }
            AddSurfaceStrip(name, grass, vertices, columns, clipMergeTurf: trimAgainstPavement);
        }

        void AddAsphaltTaper(string name, float station, bool downstream)
        {
            const float cornerRadius = 10f * TrackDefinition.MetersPerFoot;
            var edge = Boundary(station, inside);
            float direction = downstream ? 1f : -1f;
            Vector3 along = Vector3.Cross(edge.Normal, Vector3.up) * (inside * direction);
            Vector3 wall = edge.Point + edge.Normal * (infieldSetback + .025f);
            Vector3 cutNormal = (along + edge.Normal).normalized;
            Vector3 cutDirection = (along - edge.Normal).normalized;

            // The circle center is one radius into the grass from the apron
            // and one radius from the 45-degree edge at its point of tangency.
            float low = 0f, high = infieldSetback * 2f;
            if (Vector3.Dot(CircleCenter(high) - wall, cutNormal) < cornerRadius)
                return;
            for (int i = 0; i < 20; i++)
            {
                float middle = (low + high) * .5f;
                if (Vector3.Dot(CircleCenter(middle) - wall, cutNormal) < cornerRadius)
                    low = middle;
                else
                    high = middle;
            }

            float tip = station + direction * high;
            Vector3 center = CircleCenter(high);
            Vector3 lineTangent = center - cutNormal * cornerRadius;
            var cornerStations = new List<float>(63);
            for (int i = 1; i < 64; i++)
                cornerStations.Add(tip - direction * (2f * cornerRadius * i / 64f));
            AddAsphalt(name, Mathf.Min(station, tip), Mathf.Max(station, tip), Width, cornerStations);

            Vector3 CircleCenter(float travel)
            {
                float s = station + direction * travel;
                Vector3 apron = Boundary(s, inside).Point;
                Vector3 tangent = Boundary(s + .2f, inside).Point - Boundary(s - .2f, inside).Point;
                Vector3 inward = Vector3.Cross(Vector3.up, tangent).normalized * inside;
                return apron + inward * cornerRadius;
            }

            float Width(Vector3 point, Vector3 inward)
            {
                float lineWidth = Vector3.Dot(wall - point, cutNormal) /
                    Mathf.Max(.001f, Vector3.Dot(inward, cutNormal));
                if (Vector3.Dot(point + inward * lineWidth - lineTangent, cutDirection) <= 0f)
                    return lineWidth;

                // The nearer intersection of the apron cross-section with the
                // circle rounds the join by adding to the original taper.
                Vector3 towardCenter = Vector3.ProjectOnPlane(center - point, Vector3.up);
                float projection = Vector3.Dot(towardCenter, inward);
                Vector3 perpendicular = towardCenter - inward * projection;
                float reach = cornerRadius * cornerRadius - perpendicular.sqrMagnitude;
                return reach < 0f ? lineWidth : Mathf.Max(lineWidth, projection - Mathf.Sqrt(reach));
            }
        }

        void AddAsphalt(string name, float start, float end, System.Func<Vector3, Vector3, float> taperedWidth = null,
            List<float> cornerStations = null)
        {
            if (end <= start)
                return;
            // Use the apron mesh's own stations along the seam. Finish just
            // under the face of the wall to avoid thin gaps between mesh rows.
            var stations = new List<float> { start };
            for (int i = 0; i < customLayout.Samples; i++)
            {
                float station = customLayout.SampleDistance(i);
                if (station <= start)
                    station += lapLength;
                if (station > start && station < end)
                    stations.Add(station);
            }
            if (cornerStations != null)
                stations.AddRange(cornerStations);
            stations.Add(end);
            stations.Sort();
            var offsets = new float[gradeSteps.Length + 2];
            offsets[0] = -.04f;
            for (int i = 0; i < gradeSteps.Length; i++)
                offsets[i + 1] = innerShoulder * gradeSteps[i];
            offsets[offsets.Length - 1] = infieldSetback + .025f;
            var vertices = new Vector3[stations.Count * offsets.Length];
            for (int i = 0; i < stations.Count; i++)
            {
                var edge = Boundary(stations[i], inside);
                float width = taperedWidth == null ? offsets[offsets.Length - 1] :
                    Mathf.Max(0f, taperedWidth(edge.Point, edge.Normal));
                for (int j = 0; j < offsets.Length; j++)
                {
                    float offset = Mathf.Min(offsets[j], width);
                    Vector3 point = edge.Point + edge.Normal * offset;
                    point.y = offset < 0f ? edge.Point.y - .007f :
                        Mathf.SmoothStep(edge.Point.y + .005f, ground + .010f, offset / innerShoulder);
                    vertices[i * offsets.Length + j] = point;
                }
            }
            string label = TalladegaInfieldAsphalt + " - " + name;
            AddSurfaceStrip(label, asphalt, vertices, offsets.Length);
            if (taperedWidth != null)
            {
                paving.Add(FindMesh(label));
                mergeCutout.AddRibbon(vertices, offsets.Length);
            }
        }

        void AddSurfaceStrip(string name, Material material, Vector3[] vertices, int columns, bool clipMergeTurf = false)
        {
            var triangles = new List<int>((vertices.Length / columns - 1) * (columns - 1) * 6);
            for (int row = columns; row < vertices.Length; row += columns)
            for (int j = 1; j < columns; j++)
            {
                int index = row + j;
                AddUpward(index - columns - 1, index - 1, index - columns);
                AddUpward(index - columns, index - 1, index);
            }
            if (clipMergeTurf)
                mergeCutout.Clip(ref vertices, ref triangles);
            AddRoadMesh(name, material, vertices, triangles.ToArray(), castShadows: false);

            void AddUpward(int a, int b, int c)
            {
                float y = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).y;
                if (Mathf.Abs(y) < .000001f)
                    return;
                triangles.Add(a);
                triangles.Add(y > 0f ? b : c);
                triangles.Add(y > 0f ? c : b);
            }
        }

        void AddWall(string name, float side, float start, float length, float setback, bool closed,
            Vector3[] pitWall = null)
        {
            int segments = Mathf.CeilToInt(length / 2f);
            var wall = new List<TalladegaWallSection>(segments + 1);
            bool joinsPitWall = !closed && pitWall is { Length: >= 8 };
            if (joinsPitWall)
            {
                int end = pitWall.Length - 4;
                var pitEnd = ReadPitWallSection(pitWall, end);
                AppendWallReturn(wall, pitEnd, PerimeterSection(start),
                    (pitEnd.Cap - ReadPitWallSection(pitWall, end - 4).Cap).normalized,
                    PerimeterHeading(start), pitAtStart: true);
            }
            int perimeterStart = wall.Count;
            for (int i = 0; i <= segments; i++)
                wall.Add(PerimeterSection(start + length * i / segments));
            if (joinsPitWall)
            {
                var pitStart = ReadPitWallSection(pitWall, 0);
                AppendWallReturn(wall, wall[wall.Count - 1], pitStart, PerimeterHeading(start + length),
                    (ReadPitWallSection(pitWall, 4).Cap - pitStart.Cap).normalized, pitAtStart: false);

                AddMergeFill(wall, 0, perimeterStart, start, atExit: true);
                AddMergeFill(wall, perimeterStart + segments, wall.Count - 1, start + length, atExit: false);
            }

            var feet = new Vector3[wall.Count];
            var across = new Vector3[feet.Length];
            var panels = new bool[feet.Length];
            var vertices = new Vector3[feet.Length * 4];
            var triangles = new List<int>((wall.Count - 1) * 24 + 12);
            for (int i = 0; i < feet.Length; i++)
            {
                var section = wall[i];
                Vector3 rear = section.Across * section.Width;
                across[i] = section.Across;
                feet[i] = section.Cap + rear * .5f;
                panels[i] = i < feet.Length - 1;
                int index = i * 4;
                vertices[index] = new Vector3(section.Cap.x, section.Base, section.Cap.z);
                vertices[index + 1] = vertices[index] + rear;
                vertices[index + 2] = section.Cap + rear;
                vertices[index + 3] = section.Cap;
                if (i == 0)
                    continue;
                for (int j = 0; j < 4; j++)
                {
                    int next = (j + 1) % 4;
                    AddFace(index - 4 + j, index + j, index + next, index - 4 + next);
                }
            }
            if (!closed && !joinsPitWall)
            {
                AddFace(0, 1, 2, 3);
                int end = (wall.Count - 1) * 4;
                AddFace(end + 3, end + 2, end + 1, end);
            }
            AddRoadMesh(name, concrete, vertices, triangles.ToArray());
            DrawTrackCatchFence(name + " catch fence", feet, across, panels, 0f, 0f);

            TalladegaWallSection PerimeterSection(float station)
            {
                var boundary = Boundary(station, side);
                Vector3 face = boundary.Point + boundary.Normal * setback;
                if (side == inside)
                    face.y = ground;
                return new TalladegaWallSection(face + Vector3.up * wallHeight, boundary.Normal, wallWidth, face.y - .12f);
            }

            Vector3 PerimeterHeading(float station) =>
                (PerimeterSection(station + .5f).Cap - PerimeterSection(station - .5f).Cap).normalized;

            void AddFace(int a, int b, int c, int d)
            {
                triangles.Add(a);
                triangles.Add(side > 0f ? d : b);
                triangles.Add(c);
                triangles.Add(a);
                triangles.Add(c);
                triangles.Add(side > 0f ? b : d);
            }
        }

        void AddMergeFill(List<TalladegaWallSection> wall, int first, int last, float perimeterStation, bool atExit)
        {
            const int acrossSegments = 24;
            var pitEnd = wall[atExit ? first : last];
            Vector3 pitEdge = pitEnd.Cap - pitEnd.Across * definition.pitRoad.widthMeters;
            var vertices = new Vector3[(last - first + 1) * (acrossSegments + 1)];
            var seam = new Vector3[(last - first + 1) * 2];
            for (int i = first; i <= last; i++)
            {
                Vector3 wallFace = wall[i].Cap;
                bool atPit = i == (atExit ? first : last);
                bool atPerimeter = i == (atExit ? last : first);
                float station = atPerimeter ? perimeterStation :
                    TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, wallFace);
                var widths = RoadWidths(station);
                Vector3 stripe = TrackPoint(station, inside * widths.x * .5f, out var forward, out _);
                Vector3 inward = Vector3.Cross(Vector3.up, forward).normalized * inside;
                int row = i - first;
                // A continuous asphalt seam covers the grass slivers even where
                // the straight pit edge hasn't reached the racing surface yet.
                seam[row * 2] = stripe - inward * .06f + Vector3.up * .003f;
                seam[row * 2 + 1] = stripe + inward * (widths.y + .04f) + Vector3.up * .008f;
                float projection = Vector3.Dot(inward, pitEnd.Across);
                float offset = atPerimeter || projection <= .1f ? 0f :
                    Mathf.Max(0f, Vector3.Dot(pitEdge - stripe, pitEnd.Across) / projection);
                // Project onto the straight extension of pit road's outside edge.
                // Once it meets the race surface, follow the stripe instead.
                Vector3 edge = atPit ? pitEdge : stripe + inward * offset;
                Vector3 span = Vector3.ProjectOnPlane(wallFace + wall[i].Across * .04f - edge, Vector3.up);
                float distanceFromPit = Vector3.ProjectOnPlane(wallFace - pitEnd.Cap, Vector3.up).magnitude;
                float pitHeight = pitEnd.Base + .06f;
                for (int j = 0; j <= acrossSegments; j++)
                {
                    float fraction = j / (float)acrossSegments;
                    Vector3 point = edge + span * fraction;
                    float fromApron = offset + span.magnitude * fraction - widths.y;
                    float apronHeight = Mathf.SmoothStep(stripe.y + .007f, ground + .012f, fromApron / innerShoulder);
                    point.y = Mathf.SmoothStep(pitHeight, apronHeight, distanceFromPit / 35f);
                    point.y = Mathf.Max(ground + .008f, pitPaving.LimitHeight(point, .003f));
                    vertices[row * (acrossSegments + 1) + j] = point;
                }
            }
            string label = TalladegaInfieldAsphalt + (atExit ? " - pit exit" : " - pit entry");
            AddSurfaceStrip(label, asphalt, vertices, acrossSegments + 1);
            paving.Add(FindMesh(label));
            mergeCutout.AddRibbon(vertices, acrossSegments + 1);
            AddSurfaceStrip(label + " apron seam", asphalt, seam, 2);
            paving.Add(FindMesh(label + " apron seam"));
            mergeCutout.AddRibbon(seam, 2);
        }

        TalladegaWallSection ReadPitWallSection(Vector3[] vertices, int row)
        {
            // DrawPitWall orders the left and right corners by the pit heading.
            // Pick the face at the pavement edge and preserve the exact wall cap.
            int face = pitWallSide < 0f ? row + 2 : row + 1;
            int back = pitWallSide < 0f ? row + 1 : row + 2;
            Vector3 cap = vertices[face];
            Vector3 thickness = vertices[back] - cap;
            return new TalladegaWallSection(cap, thickness.normalized, thickness.magnitude,
                vertices[pitWallSide < 0f ? row + 3 : row].y);
        }

        void AppendWallReturn(List<TalladegaWallSection> wall, TalladegaWallSection begin,
            TalladegaWallSection end, Vector3 forward, Vector3 endForward, bool pitAtStart)
        {
            Vector3 chord = end.Cap - begin.Cap;
            float length = chord.magnitude;
            int count = Mathf.CeilToInt(length / 1.5f);
            float tangentLength = length * .75f;
            Vector3 inward = Vector3.Cross(Vector3.up, chord).normalized * inside;
            var pitEnd = pitAtStart ? begin : end;
            // Include the pit cross-section exactly. The perimeter rows supply
            // the other endpoint, so no wall or fence panels are duplicated.
            if (pitAtStart)
                wall.Add(begin);
            for (int i = 1; i < count; i++)
            {
                float t = i / (float)count;
                Vector3 tangent = Cap(t + .001f) - Cap(t - .001f);
                Vector3 across = Vector3.Cross(Vector3.up, tangent).normalized * inside;
                float distanceFromPit = (pitAtStart ? t : 1f - t) * length;
                float bottom = Mathf.SmoothStep(pitEnd.Base, ground - .12f, distanceFromPit / 10f);
                wall.Add(new TalladegaWallSection(Cap(t), across, Mathf.Lerp(begin.Width, end.Width, t), bottom));
            }
            if (!pitAtStart)
                wall.Add(end);

            Vector3 Cap(float t)
            {
                t = Mathf.Clamp01(t);
                float blend = t * (1f - t);
                return PitHermite(begin.Cap, end.Cap, forward * tangentLength, endForward * tangentLength, t)
                    + inward * (24f * blend * blend);
            }
        }
    }

    // A height clamp at grass vertices cannot prevent a triangle with one
    // uncovered corner from sticking through the pavement. Cut the grass
    // against the added pavement footprints in plan and keep its original grade.
    private sealed class TalladegaMergeCutout
    {
        private readonly List<(Vector3 A, Vector3 B, Vector3 C, Rect Bounds)> footprint = new();
        private Rect bounds;

        internal void AddRibbon(Vector3[] vertices, int columns)
        {
            for (int i = columns; i < vertices.Length; i += columns)
            {
                Vector3 left = vertices[i - columns];
                Vector3 right = vertices[i - 1];
                Vector3 nextLeft = vertices[i];
                Vector3 nextRight = vertices[i + columns - 1];
                AddTriangle(left, nextLeft, right);
                AddTriangle(right, nextLeft, nextRight);
            }
        }

        internal void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            double area = Side(a, b, c);
            if (System.Math.Abs(area) < .00001)
                return;
            if (area < 0f)
                (b, c) = (c, b);
            var triangleBounds = PlanBounds(a, b, c);
            bounds = footprint.Count == 0 ? triangleBounds : Rect.MinMaxRect(
                Mathf.Min(bounds.xMin, triangleBounds.xMin), Mathf.Min(bounds.yMin, triangleBounds.yMin),
                Mathf.Max(bounds.xMax, triangleBounds.xMax), Mathf.Max(bounds.yMax, triangleBounds.yMax));
            footprint.Add((a, b, c, triangleBounds));
        }

        internal void Clip(ref Vector3[] vertices, ref List<int> triangles)
        {
            if (footprint.Count == 0)
                return;
            var result = new List<int>(triangles.Count);
            var addedVertices = new List<Vector3>();
            var fragments = new List<List<Vector3>>();
            var remaining = new List<List<Vector3>>();
            for (int i = 0; i < triangles.Count; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                Rect triangleBounds = PlanBounds(vertices[a], vertices[b], vertices[c]);
                List<Vector3> original = null;
                fragments.Clear();
                if (bounds.Overlaps(triangleBounds))
                {
                    foreach (var cut in footprint)
                    {
                        if (!cut.Bounds.Overlaps(triangleBounds))
                            continue;
                        if (original == null)
                        {
                            original = new List<Vector3> { vertices[a], vertices[b], vertices[c] };
                            fragments.Add(original);
                        }
                        remaining.Clear();
                        foreach (var fragment in fragments)
                            Subtract(fragment, cut.A, cut.B, cut.C, remaining);
                        (fragments, remaining) = (remaining, fragments);
                        if (fragments.Count == 0)
                            break;
                    }
                }
                if (original == null || (fragments.Count == 1 && fragments[0] == original))
                {
                    result.Add(a);
                    result.Add(b);
                    result.Add(c);
                    continue;
                }

                foreach (var fragment in fragments)
                {
                    int first = vertices.Length + addedVertices.Count;
                    addedVertices.AddRange(fragment);
                    for (int j = 1; j + 1 < fragment.Count; j++)
                    {
                        if (System.Math.Abs(Side(fragment[0], fragment[j], fragment[j + 1])) < .00001)
                            continue;
                        result.Add(first);
                        result.Add(first + j);
                        result.Add(first + j + 1);
                    }
                }
            }
            if (addedVertices.Count > 0)
            {
                int first = vertices.Length;
                System.Array.Resize(ref vertices, first + addedVertices.Count);
                addedVertices.CopyTo(vertices, first);
            }
            triangles = result;
        }

        private static void Subtract(List<Vector3> polygon, Vector3 a, Vector3 b, Vector3 c,
            List<List<Vector3>> result)
        {
            var inside = polygon;
            int start = result.Count;
            for (int i = 0; i < 3; i++)
            {
                var (from, to) = i switch { 0 => (a, b), 1 => (b, c), _ => (c, a) };
                bool hasInside = false, hasOutside = false;
                foreach (Vector3 point in inside)
                {
                    double side = Side(from, to, point);
                    hasInside |= side > 0.0;
                    hasOutside |= side < 0.0;
                }
                if (!hasInside)
                {
                    // This polygon did not intersect the cutout. Keep it whole.
                    result.RemoveRange(start, result.Count - start);
                    result.Add(polygon);
                    return;
                }
                if (!hasOutside)
                    continue;

                var kept = new List<Vector3>(inside.Count + 1);
                var removed = new List<Vector3>(inside.Count + 1);
                Vector3 previous = inside[inside.Count - 1];
                double before = Side(from, to, previous);
                foreach (Vector3 point in inside)
                {
                    double after = Side(from, to, point);
                    if ((before > 0.0 && after < 0.0) || (before < 0.0 && after > 0.0))
                    {
                        Vector3 crossing = Vector3.LerpUnclamped(previous, point, (float)(before / (before - after)));
                        kept.Add(crossing);
                        removed.Add(crossing);
                    }
                    if (after <= 0.0)
                        kept.Add(point);
                    if (after >= 0.0)
                        removed.Add(point);
                    previous = point;
                    before = after;
                }
                if (kept.Count >= 3)
                    result.Add(kept);
                inside = removed;
            }
        }

        private static Rect PlanBounds(Vector3 a, Vector3 b, Vector3 c) => Rect.MinMaxRect(
            Mathf.Min(a.x, Mathf.Min(b.x, c.x)), Mathf.Min(a.z, Mathf.Min(b.z, c.z)),
            Mathf.Max(a.x, Mathf.Max(b.x, c.x)), Mathf.Max(a.z, Mathf.Max(b.z, c.z)));

        private static double Side(Vector3 a, Vector3 b, Vector3 p) =>
            ((double)b.x - a.x) * ((double)p.z - a.z) - ((double)b.z - a.z) * ((double)p.x - a.x);
    }

    private readonly struct TalladegaWallSection
    {
        internal readonly Vector3 Cap;
        internal readonly Vector3 Across;
        internal readonly float Width;
        internal readonly float Base;

        internal TalladegaWallSection(Vector3 cap, Vector3 across, float width, float baseHeight)
        {
            Cap = cap;
            Across = across;
            Width = width;
            Base = baseHeight;
        }
    }

    // Cap overlapping verge strips against the actual pavement mesh, including
    // the tapered pit merges that meet the continuous apron.
    private sealed class TalladegaPaving
    {
        private const float CellSize = 16f;
        private readonly Dictionary<Vector2Int, List<(Vector3 A, Vector3 B, Vector3 C)>> cells = new();

        private static Vector2Int Cell(float x, float z) =>
            new(Mathf.FloorToInt(x / CellSize), Mathf.FloorToInt(z / CellSize));

        internal void Add(Mesh mesh, Matrix4x4? meshToTrack = null)
        {
            if (mesh == null)
                return;
            var vertices = mesh.vertices;
            if (meshToTrack is Matrix4x4 matrix)
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
            var triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var a = vertices[triangles[i]];
                var b = vertices[triangles[i + 1]];
                var c = vertices[triangles[i + 2]];
                var min = Cell(Mathf.Min(a.x, b.x, c.x), Mathf.Min(a.z, b.z, c.z));
                var max = Cell(Mathf.Max(a.x, b.x, c.x), Mathf.Max(a.z, b.z, c.z));
                for (int z = min.y; z <= max.y; z++)
                for (int x = min.x; x <= max.x; x++)
                {
                    var cell = new Vector2Int(x, z);
                    if (!cells.TryGetValue(cell, out var faces))
                        cells.Add(cell, faces = new List<(Vector3, Vector3, Vector3)>());
                    faces.Add((a, b, c));
                }
            }
        }

        internal float LimitHeight(Vector3 point, float clearance = .018f) =>
            Mathf.Min(point.y, Height(point, findHighest: false) - clearance);

        internal float SurfaceHeight(Vector3 point, float fallback) =>
            Mathf.Max(fallback, Height(point, findHighest: true));

        private float Height(Vector3 point, bool findHighest)
        {
            float height = findHighest ? float.NegativeInfinity : float.PositiveInfinity;
            if (!cells.TryGetValue(Cell(point.x, point.z), out var faces))
                return height;
            foreach (var (a, b, c) in faces)
            {
                float area = Cross(b - a, c - a);
                if (Mathf.Abs(area) < .000001f)
                    continue;
                float u = Cross(point - a, c - a) / area;
                float v = Cross(b - a, point - a) / area;
                if (u >= 0f && v >= 0f && u + v <= 1f)
                {
                    float faceHeight = a.y + u * (b.y - a.y) + v * (c.y - a.y);
                    height = findHighest ? Mathf.Max(height, faceHeight) : Mathf.Min(height, faceHeight);
                }
            }
            return height;
        }

        private static float Cross(Vector3 a, Vector3 b) => a.x * b.z - a.z * b.x;
    }
}
