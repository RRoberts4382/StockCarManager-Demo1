using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private void AddIndianapolisTerrain(Material grassMaterial) =>
        AddGradedOvalTerrain(grassMaterial, "Startup/IndianapolisRacewayTerrain", "IRP procedural terrain",
            AddIndianapolisRacewayScenery);

    private void AddGradedOvalTerrain(Material grassMaterial, string elevationResource, string meshName,
        Action<IndianapolisTerrainGrid, Material> addScenery = null, bool renderTerrain = true,
        IReadOnlyList<(Vector3[] Vertices, int[] Triangles, string SourceName)> gradePavement = null)
    {
        var elevations = Resources.Load<TextAsset>(elevationResource);
        if (elevations == null)
            throw new InvalidOperationException($"{definition.name} is missing its terrain elevation data.");

        var terrain = new IndianapolisTerrainGrid(elevations.bytes, matchPavedGrade: UsesGradedOvalPrototype);
        Material apronAsphalt = null;
        if (gradePavement == null)
        {
            foreach (var pavement in GetComponentsInChildren<MeshFilter>())
            {
                if (pavement.name is not ("Racing surface" or "Road surface" or "Apron asphalt" or "Flat apron" or
                    "Pit entrance asphalt" or "Pit entrance" or "Pit road asphalt" or "Pit road" or "Pit exit asphalt" or
                    "Pit exit" or "Pit stall working concrete" or AcePitStallDeck or AceEmergencyPavement or AceInfieldPavement) &&
                    !pavement.name.StartsWith("Pit apron frontage asphalt", StringComparison.Ordinal))
                    continue;
                var mesh = pavement.sharedMesh;
                if (mesh == null)
                    continue;
                var vertices = mesh.vertices;
                var toTrack = transform.worldToLocalMatrix * pavement.transform.localToWorldMatrix;
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i] = customLayout.ToSourceSpace(toTrack.MultiplyPoint3x4(vertices[i]));
                if (UsesAceSpeedwayLayout && pavement.name == "Racing surface")
                    terrain.GradeLevelInfield(vertices, definition.layoutPoints[0].elevationMeters);
                terrain.AddPavement(vertices, mesh.triangles, pavement.name, blendRaisedPavement: UsesAceSpeedwayLayout);
                if (pavement.name is "Apron asphalt" or "Flat apron")
                    apronAsphalt = pavement.GetComponent<Renderer>().sharedMaterial;
            }
        }
        else
        {
            foreach (var (vertices, triangles, sourceName) in gradePavement)
                terrain.AddPavement(vertices, triangles, sourceName);
        }

        terrain.BlendPavementEdges();
        addScenery?.Invoke(terrain, apronAsphalt);
        if (!renderTerrain)
            return;

        var ground = CreateObject(meshName, transform);
        var groundMesh = terrain.BuildMesh(customLayout, meshName);
        roadMeshes.Add(groundMesh);
        ground.AddComponent<MeshFilter>().sharedMesh = groundMesh;
        ground.AddComponent<MeshRenderer>().sharedMaterial = grassMaterial;
    }

    private sealed class IndianapolisTerrainGrid
    {
        private const int HeaderBytes = 20;
        private const float PavementClearance = .18f;
        private const float EdgeClearance = .007f;
        private const float VergeWidth = 2.75f;
        private const int VergeSteps = 5;
        private const float PitEntryMedianReach = 12f;
        private const int PitEntryMedianSteps = 8;
        private readonly int columns;
        private readonly int rows;
        private readonly float startX;
        private readonly float startZ;
        private readonly float step;
        private readonly float[] heights;
        private readonly bool matchPavedGrade;
        private bool[] levelInfieldSamples;
        private readonly List<Vector3> clipped = new(7);
        private readonly List<Vector3> scratch = new(7);
        private readonly List<PavementTriangle> pavement = new();
        private readonly Dictionary<int, List<int>> pavementCells = new();
        private readonly List<PavementBoundary> boundaries = new();
        private readonly List<PavementTriangle> standPads = new();
        private PavementBoundary apronBoundary;
        private PavementBoundary pitEntryBoundary;
        private int firstPitEntryTriangle = -1;
        private int endPitEntryTriangle = -1;
        private int firstPitRoadTriangle = -1;
        private int endPitRoadTriangle = -1;
        private int firstPitFrontageTriangle = -1;
        private int endPitFrontageTriangle = -1;
        private int firstDrapedTriangle = int.MaxValue;
        private int firstMedianTriangle = int.MaxValue;
        private readonly List<Vector3> vergeVertices = new();
        private readonly List<int> vergeTriangles = new();
        private readonly Dictionary<Vector3Int, int> vergeVertexIndices = new();
        private readonly Dictionary<int, List<int>> vergeCells = new();
        internal Vector3[] ApronVertices => apronBoundary.Vertices;
        internal Vector3[] PitEntryVertices => pitEntryBoundary.Vertices;

        private readonly struct PavementTriangle
        {
            internal readonly Vector3 A;
            internal readonly Vector3 B;
            internal readonly Vector3 C;

            internal PavementTriangle(Vector3 a, Vector3 b, Vector3 c)
            {
                A = a;
                B = b;
                C = c;
            }
        }

        private readonly struct VergeRamp
        {
            internal readonly Vector3 Edge;
            internal readonly Vector3 Span;
            internal readonly float? AdjoiningGrade;

            internal VergeRamp(Vector3 edge, Vector3 span, float? adjoiningGrade)
            {
                Edge = edge;
                Span = span;
                AdjoiningGrade = adjoiningGrade;
            }
        }

        private sealed class PavementBoundary
        {
            internal readonly Vector3[] Vertices;
            internal readonly Dictionary<(int, int), (int, int)> Edges = new();
            internal readonly Vector3[] Outwards;
            internal readonly bool Draped;
            internal readonly float BlendWidth;

            internal PavementBoundary(Vector3[] vertices, bool draped, float blendWidth)
            {
                Vertices = vertices;
                Draped = draped;
                Outwards = new Vector3[vertices.Length];
                BlendWidth = blendWidth;
            }

            internal void AddEdge(int from, int to)
            {
                var key = from < to ? (from, to) : (to, from);
                if (!Edges.Remove(key))
                    Edges.Add(key, (from, to));
            }
        }

        internal IndianapolisTerrainGrid(byte[] bytes, bool matchPavedGrade = false)
        {
            this.matchPavedGrade = matchPavedGrade;
            using var reader = new BinaryReader(new MemoryStream(bytes, false));
            if (bytes.Length < HeaderBytes || reader.ReadUInt32() != 0x54505249)
                throw new InvalidDataException("Procedural oval terrain data has an invalid header.");
            columns = reader.ReadUInt16();
            rows = reader.ReadUInt16();
            startX = reader.ReadSingle();
            startZ = reader.ReadSingle();
            step = reader.ReadSingle();
            int count = columns * rows;
            if (columns < 2 || rows < 2 || count > 1000000 || !(step > 0f) ||
                bytes.Length != HeaderBytes + 2 * count)
                throw new InvalidDataException("Procedural oval terrain data has an invalid grid.");
            heights = new float[count];
            for (int i = 0; i < count; i++)
                heights[i] = reader.ReadInt16() * .01f;
        }

        internal void GradeLevelInfield(Vector3[] racingVertices, float datum)
        {
            // The racing strip alternates inner and outer vertices. Match the whole infield to
            // the coplanar roads, then return to the native grade beneath the racing pavement.
            const float blendReach = 3f;
            var outline = new Vector2[racingVertices.Length / 2];
            for (int i = 0; i < outline.Length; i++)
            {
                var center = (racingVertices[2 * i] + racingVertices[2 * i + 1]) * .5f;
                outline[i] = new Vector2(center.x, center.z);
            }

            var influence = new float[heights.Length];
            var crossings = new List<float>();
            for (int row = 0; row < rows; row++)
            {
                crossings.Clear();
                float north = startZ + row * step;
                for (int i = 0; i < outline.Length; i++)
                {
                    Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
                    if ((a.y > north) != (b.y > north))
                        crossings.Add(a.x + (b.x - a.x) * ((north - a.y) / (b.y - a.y)));
                }
                crossings.Sort();
                for (int i = 0; i + 1 < crossings.Count; i += 2)
                {
                    int left = Mathf.Max(0, Mathf.CeilToInt((crossings[i] - startX) / step));
                    int right = Mathf.Min(columns - 1, Mathf.FloorToInt((crossings[i + 1] - startX) / step));
                    for (int column = left; column <= right; column++)
                        influence[row * columns + column] = 1f;
                }
            }

            for (int i = 0; i < outline.Length; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
                Vector2 segment = b - a;
                float lengthSquared = segment.sqrMagnitude;
                if (lengthSquared <= .000001f)
                    continue;
                int left = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, b.x) - blendReach - startX) / step));
                int right = Mathf.Min(columns - 1, Mathf.FloorToInt((Mathf.Max(a.x, b.x) + blendReach - startX) / step));
                int bottom = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.y, b.y) - blendReach - startZ) / step));
                int top = Mathf.Min(rows - 1, Mathf.FloorToInt((Mathf.Max(a.y, b.y) + blendReach - startZ) / step));
                for (int row = bottom; row <= top; row++)
                    for (int column = left; column <= right; column++)
                    {
                        int index = row * columns + column;
                        if (influence[index] >= 1f)
                            continue;
                        var offset = new Vector2(startX + column * step, startZ + row * step) - a;
                        float t = Mathf.Clamp01(Vector2.Dot(offset, segment) / lengthSquared);
                        float distance = (offset - segment * t).magnitude;
                        influence[index] = Mathf.Max(influence[index], 1f - Mathf.SmoothStep(0f, 1f, distance / blendReach));
                    }
            }

            float ground = datum - EdgeClearance;
            levelInfieldSamples = new bool[heights.Length];
            for (int i = 0; i < heights.Length; i++)
            {
                bool level = influence[i] >= 1f;
                levelInfieldSamples[i] = level;
                heights[i] = level ? ground : Mathf.Lerp(heights[i], ground, influence[i]);
            }
        }

        internal void AddPavement(Vector3[] vertices, IReadOnlyList<int> triangles, string name, bool blendRaisedPavement = false)
        {
            float blendWidth = VergeWidth;
            if (blendRaisedPavement)
                foreach (var point in vertices)
                    blendWidth = Mathf.Max(blendWidth, Mathf.Min(10f,
                        3f * Mathf.Abs(point.y - BaseHeightAt(point.x, point.z))));

            int firstTriangle = pavement.Count;
            var boundary = AddPavement(vertices, triangles, PavementClearance, draped: false, blendWidth: blendWidth);
            if (name == "Apron asphalt")
                apronBoundary = boundary;
            if (name == "Pit entrance asphalt")
            {
                pitEntryBoundary = boundary;
                firstPitEntryTriangle = firstTriangle;
                endPitEntryTriangle = pavement.Count;
            }
            else if (name == "Pit road asphalt")
            {
                firstPitRoadTriangle = firstTriangle;
                endPitRoadTriangle = pavement.Count;
            }
            else if (name.StartsWith("Pit apron frontage asphalt", StringComparison.Ordinal))
            {
                firstPitFrontageTriangle = firstTriangle;
                endPitFrontageTriangle = pavement.Count;
            }
        }

        internal void AddDrapedPavement(Vector3[] vertices, IReadOnlyList<int> triangles)
        {
            firstDrapedTriangle = Mathf.Min(firstDrapedTriangle, pavement.Count);
            AddPavement(vertices, triangles, EdgeClearance, draped: true);
        }

        internal void AddGrandstandPad(Vector3[] vertices, IReadOnlyList<int> triangles)
        {
            float relief = 0f;
            foreach (var point in vertices)
                relief = Mathf.Max(relief, Mathf.Abs(point.y - HeightAt(point.x, point.z)));
            float blendWidth = Mathf.Clamp(relief * 5f, 4f, 22f);
            AddPavement(vertices, triangles, EdgeClearance, draped: true, blendWidth: blendWidth);
            for (int i = 0; i < triangles.Count; i += 3)
                standPads.Add(new PavementTriangle(vertices[triangles[i]],
                    vertices[triangles[i + 1]], vertices[triangles[i + 2]]));
        }

        private PavementBoundary AddPavement(Vector3[] vertices, IReadOnlyList<int> triangles, float clearance,
            bool draped, float blendWidth = VergeWidth)
        {
            var boundary = new PavementBoundary(vertices, draped, blendWidth);
            for (int i = 0; i < triangles.Count; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                float turn = Turn(vertices[a], vertices[b], vertices[c]);
                if (Mathf.Abs(turn) < .000001f)
                    continue;
                if (turn > 0f)
                    (b, c) = (c, b);
                boundary.AddEdge(a, b);
                boundary.AddEdge(b, c);
                boundary.AddEdge(c, a);
                RegisterPavement(new PavementTriangle(vertices[a], vertices[b], vertices[c]), clearance);
            }
            foreach (var (from, to) in boundary.Edges.Values)
            {
                var normal = Vector3.Cross(vertices[to] - vertices[from], Vector3.up).normalized;
                boundary.Outwards[from] += normal;
                boundary.Outwards[to] += normal;
            }
            boundaries.Add(boundary);
            return boundary;
        }

        private void CellBounds(PavementTriangle triangle, out int left, out int right, out int bottom, out int top)
        {
            Vector3 a = triangle.A, b = triangle.B, c = triangle.C;
            left = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - startX) / step));
            right = Mathf.Min(columns - 2, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - startX) / step));
            bottom = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - startZ) / step));
            top = Mathf.Min(rows - 2, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - startZ) / step));
        }

        private void RegisterPavement(PavementTriangle triangle, float clearance)
        {
            int triangleIndex = pavement.Count;
            pavement.Add(triangle);
            CellBounds(triangle, out int left, out int right, out int bottom, out int top);
            for (int z = bottom; z <= top; z++)
            {
                for (int x = left; x <= right; x++)
                {
                    int corner = z * columns + x;
                    // Cap the whole ground cell below the lowest pavement point inside it.
                    // Checking only the terrain vertices misses narrow triangles crossing a cell.
                    clipped.Clear();
                    clipped.Add(triangle.A);
                    clipped.Add(triangle.B);
                    clipped.Add(triangle.C);
                    Clip(clipped, scratch, 0, startX + x * step, true);
                    Clip(scratch, clipped, 0, startX + (x + 1) * step, false);
                    Clip(clipped, scratch, 2, startZ + z * step, true);
                    Clip(scratch, clipped, 2, startZ + (z + 1) * step, false);
                    if (clipped.Count == 0)
                        continue;
                    Register(pavementCells, corner, triangleIndex);
                    if (matchPavedGrade)
                    {
                        FitCellToPavement(corner, startX + x * step, startZ + z * step);
                        continue;
                    }
                    float height = float.PositiveInfinity;
                    foreach (var point in clipped)
                        height = Mathf.Min(height, point.y);
                    CapHeight(corner, height);
                    CapHeight(corner + 1, height);
                    CapHeight(corner + columns, height);
                    CapHeight(corner + columns + 1, height);
                }
            }

            void CapHeight(int sample, float surfaceHeight)
            {
                // A deep cut would dig into the common infield grade beside each paved ribbon.
                float gap = levelInfieldSamples?[sample] == true ? EdgeClearance : clearance;
                heights[sample] = Mathf.Min(heights[sample], surfaceHeight - gap);
            }
        }

        private void FitCellToPavement(int corner, float x, float z)
        {
            // Ground and pavement are both planar on either side of the grid
            // diagonal. Check that diagonal as well as the clipped deck corners.
            // Lower only the intersected half-cell if the soil would show through.
            float a = heights[corner];
            float b = heights[corner + 1];
            float c = heights[corner + columns];
            float d = heights[corner + columns + 1];
            float eastCut = 0f;
            float westCut = 0f;
            Vector3 previous = clipped[^1];
            float previousSide = Side(previous);
            foreach (Vector3 point in clipped)
            {
                float side = Side(point);
                if (side * previousSide < 0f)
                {
                    Vector3 diagonal = Vector3.LerpUnclamped(previous, point, previousSide / (previousSide - side));
                    float diagonalHeight = Mathf.LerpUnclamped(a, d, (diagonal.x - x) / step);
                    float cut = diagonalHeight - diagonal.y + EdgeClearance;
                    eastCut = Mathf.Max(eastCut, cut);
                    westCut = Mathf.Max(westCut, cut);
                }

                float u = (point.x - x) / step;
                float v = (point.z - z) / step;
                float required = point.y - EdgeClearance;
                float height = side >= 0f ? a + (b - a) * u + (d - b) * v
                    : a + (c - a) * v + (d - c) * u;
                if (side >= 0f)
                    eastCut = Mathf.Max(eastCut, height - required);
                if (side <= 0f)
                    westCut = Mathf.Max(westCut, height - required);
                previous = point;
                previousSide = side;
            }

            float sharedCut = Mathf.Max(eastCut, westCut);
            heights[corner] -= sharedCut;
            heights[corner + columns + 1] -= sharedCut;
            heights[corner + 1] -= eastCut;
            heights[corner + columns] -= westCut;

            float Side(Vector3 point) => (point.x - x) - (point.z - z);
        }

        private static void Register(Dictionary<int, List<int>> cells, int cell, int triangle)
        {
            if (!cells.TryGetValue(cell, out var entries))
                cells.Add(cell, entries = new List<int>());
            entries.Add(triangle);
        }

        internal void BlendPavementEdges(bool gradePitEntryMedian = false)
        {
            vergeVertices.Clear();
            vergeTriangles.Clear();
            vergeVertexIndices.Clear();
            vergeCells.Clear();
            var candidates = new HashSet<int>();
            var fragments = new List<List<Vector3>>();
            var pool = new Stack<List<Vector3>>();
            var overlap = new List<Vector3>(8);
            var overlapScratch = new List<Vector3>(8);
            var scenicGradeLimits = new Dictionary<Vector2Int, float>();
            if (gradePitEntryMedian)
            {
                foreach (var face in FitPitEntryMedian(candidates))
                    AddVergeTriangle(face, draped: false, scenicClearance: .018f);

                // Clip shorter verges against the grass strip. The subgrade only needs enough clearance to hide,
                // so it can still blend into the surrounding ground at the ends beside the frontage.
                firstMedianTriangle = pavement.Count;
                for (int i = 0; i < vergeTriangles.Count; i += 3)
                    RegisterPavement(new PavementTriangle(vergeVertices[vergeTriangles[i]],
                        vergeVertices[vergeTriangles[i + 1]], vergeVertices[vergeTriangles[i + 2]]), EdgeClearance);
            }
            foreach (var pad in standPads)
                AppendVerge(pad.A, pad.B, pad.C);
            foreach (var boundary in boundaries)
            {
                int blendSteps = Mathf.Max(VergeSteps, Mathf.CeilToInt(boundary.BlendWidth / .75f));
                foreach (var (from, to) in boundary.Edges.Values)
                {
                    Vector3 a = boundary.Vertices[from], b = boundary.Vertices[to];
                    Vector3 outward = Vector3.Cross(b - a, Vector3.up).normalized;
                    // Edges along another paved ribbon (notably the oval/apron join) need no verge.
                    const float exposure = .008f;
                    if (IsPaved(a + outward * exposure) && IsPaved(b + outward * exposure) &&
                        IsPaved((a + b) * .5f + outward * exposure))
                        continue;

                    VergeRamp left = FitRamp(a, VergeOffset(boundary.Outwards[from], outward) * boundary.BlendWidth, candidates, out _);
                    VergeRamp right = FitRamp(b, VergeOffset(boundary.Outwards[to], outward) * boundary.BlendWidth, candidates, out _);
                    Vector3 a0 = GradedPoint(left, 0f);
                    Vector3 b0 = GradedPoint(right, 0f);
                    for (int row = 1; row <= blendSteps; row++)
                    {
                        float fraction = row / (float)blendSteps;
                        Vector3 a1 = GradedPoint(left, fraction);
                        Vector3 b1 = GradedPoint(right, fraction);
                        AddVergeTriangle(new PavementTriangle(a0, b0, a1), boundary.Draped);
                        AddVergeTriangle(new PavementTriangle(b0, b1, a1), boundary.Draped);
                        a0 = a1;
                        b0 = b1;
                    }
                }
            }

            void AddVergeTriangle(PavementTriangle triangle, bool draped, float scenicClearance = .032f)
            {
                if (Mathf.Abs(Turn(triangle.A, triangle.B, triangle.C)) < .000001f)
                    return;
                CellBounds(triangle, out int left, out int right, out int bottom, out int top);
                candidates.Clear();
                for (int z = bottom; z <= top; z++)
                    for (int x = left; x <= right; x++)
                        if (pavementCells.TryGetValue(z * columns + x, out var entries))
                            candidates.UnionWith(entries);
                var first = Rent();
                first.Add(triangle.A);
                first.Add(triangle.B);
                first.Add(triangle.C);
                fragments.Add(first);
                foreach (int candidate in candidates)
                {
                    var deck = pavement[candidate];
                    int existing = fragments.Count;
                    for (int i = existing - 1; i >= 0; i--)
                    {
                        var fragment = fragments[i];
                        // Skip edge-only contact. Only cut the verge when it would cover actual pavement.
                        ClipAgainstEdge(fragment, overlap, deck.A, deck.B, true);
                        ClipAgainstEdge(overlap, overlapScratch, deck.B, deck.C, true);
                        ClipAgainstEdge(overlapScratch, overlap, deck.C, deck.A, true);
                        if (!HasArea(overlap))
                            continue;
                        fragments.RemoveAt(i);
                        SubtractDeck(fragment, deck);
                        Return(fragment);
                    }
                    if (fragments.Count == 0)
                        break;
                }
                foreach (var fragment in fragments)
                {
                    if (!draped && firstDrapedTriangle < firstMedianTriangle && firstDrapedTriangle < pavement.Count)
                    {
                        for (int i = 0; i < fragment.Count; i++)
                            fragment[i] = MatchScenicShoulder(fragment[i], scenicGradeLimits, scenicClearance);
                    }
                    for (int i = 1; i + 1 < fragment.Count; i++)
                        AppendVerge(fragment[0], fragment[i], fragment[i + 1]);
                    Return(fragment);
                }
                fragments.Clear();
            }

            void SubtractDeck(List<Vector3> fragment, PavementTriangle deck)
            {
                KeepOutside(fragment, deck.A, deck.B);
                ClipAgainstEdge(fragment, overlap, deck.A, deck.B, true, matchGrade: true);
                KeepOutside(overlap, deck.B, deck.C);
                ClipAgainstEdge(overlap, overlapScratch, deck.B, deck.C, true, matchGrade: true);
                KeepOutside(overlapScratch, deck.C, deck.A);
            }

            void KeepOutside(List<Vector3> fragment, Vector3 a, Vector3 b)
            {
                var outside = Rent();
                ClipAgainstEdge(fragment, outside, a, b, false, matchGrade: true);
                if (HasArea(outside))
                    fragments.Add(outside);
                else
                    Return(outside);
            }

            List<Vector3> Rent() => pool.Count > 0 ? pool.Pop() : new List<Vector3>(8);

            void Return(List<Vector3> points)
            {
                points.Clear();
                pool.Push(points);
            }
        }

        private List<PavementTriangle> FitPitEntryMedian(HashSet<int> candidates)
        {
            var triangles = new List<PavementTriangle>();
            if (apronBoundary == null || firstPitEntryTriangle < 0)
                return triangles;

            var ramps = new Dictionary<int, VergeRamp>();
            foreach (var (from, to) in apronBoundary.Edges.Values)
            {
                var left = CrossSection(from);
                var right = CrossSection(to);
                if (!left.AdjoiningGrade.HasValue || !right.AdjoiningGrade.HasValue)
                    continue;

                Vector3 a = MedianPoint(left, 0);
                Vector3 b = MedianPoint(right, 0);
                for (int column = 1; column <= PitEntryMedianSteps; column++)
                {
                    Vector3 nextA = MedianPoint(left, column);
                    Vector3 nextB = MedianPoint(right, column);
                    triangles.Add(new PavementTriangle(a, b, nextA));
                    triangles.Add(new PavementTriangle(b, nextB, nextA));
                    a = nextA;
                    b = nextB;
                }
            }
            return triangles;

            VergeRamp CrossSection(int index)
            {
                if (ramps.TryGetValue(index, out var ramp))
                    return ramp;
                Vector3 origin = apronBoundary.Vertices[index];
                Vector3 inward = apronBoundary.Outwards[index].normalized;
                // Crossings and the straight frontage cut the finished median without replacing its grade anchors.
                if (!IsPaved(origin + inward * .008f, fitMedian: true))
                {
                    ramp = FitRamp(origin, inward * PitEntryMedianReach, candidates, out int hit, fitMedian: true);
                    bool atEntry = firstPitEntryTriangle <= hit && hit < endPitEntryTriangle;
                    bool atPitRoad = firstPitRoadTriangle <= hit && hit < endPitRoadTriangle;
                    if (!atEntry && !atPitRoad)
                        ramp = default;
                }
                ramps.Add(index, ramp);
                return ramp;
            }

            static Vector3 MedianPoint(VergeRamp ramp, int column)
            {
                float fraction = column / (float)PitEntryMedianSteps;
                Vector3 point = ramp.Edge + fraction * ramp.Span;
                point.y = Mathf.SmoothStep(ramp.Edge.y, ramp.AdjoiningGrade.Value, fraction) - EdgeClearance;
                return point;
            }
        }

        private Vector3 MatchScenicShoulder(Vector3 point, Dictionary<Vector2Int, float> limits, float clearance)
        {
            var key = new Vector2Int(Mathf.RoundToInt(point.x * 10000f), Mathf.RoundToInt(point.z * 10000f));
            if (!limits.TryGetValue(key, out float limit))
            {
                const float reach = .28f;
                float nearestDistance = reach * reach;
                float grade = float.PositiveInfinity;
                var radius = new Vector3(reach, 0f, reach);
                CellBounds(new PavementTriangle(point - radius, point + radius, point), out int left, out int right,
                    out int bottom, out int top);
                for (int z = bottom; z <= top; z++)
                {
                    for (int x = left; x <= right; x++)
                    {
                        if (!pavementCells.TryGetValue(z * columns + x, out var entries))
                            continue;
                        foreach (int index in entries)
                        {
                            if (index < firstDrapedTriangle || index >= firstMedianTriangle)
                                continue;
                            var deck = pavement[index];
                            if (TryGrade(point, deck.A, deck.B, deck.C, out float deckGrade))
                            {
                                nearestDistance = 0f;
                                grade = Mathf.Min(grade, deckGrade);
                                continue;
                            }
                            CheckEdge(deck.A, deck.B);
                            CheckEdge(deck.B, deck.C);
                            CheckEdge(deck.C, deck.A);
                        }
                    }
                }
                // At a nearby walkway the race verge must give way to that pavement's own shoulder.
                limit = grade + .24f * Mathf.Sqrt(nearestDistance);
                limits.Add(key, limit);

                void CheckEdge(Vector3 a, Vector3 b)
                {
                    Vector3 edge = b - a;
                    edge.y = 0f;
                    if (edge.sqrMagnitude < .000001f)
                        return;
                    float t = Mathf.Clamp01(Vector3.Dot(point - a, edge) / edge.sqrMagnitude);
                    Vector3 offset = point - (a + edge * t);
                    offset.y = 0f;
                    float distance = offset.sqrMagnitude;
                    if (distance < nearestDistance)
                    {
                        nearestDistance = distance;
                        grade = Mathf.Lerp(a.y, b.y, t);
                    }
                }
            }
            point.y = Mathf.Min(point.y, limit - clearance);
            return point;
        }

        private static Vector3 VergeOffset(Vector3 averaged, Vector3 outward)
        {
            Vector3 normal = averaged.normalized;
            // Limit miters at acute ends without splitting neighboring edge rows.
            float projection = Vector3.Dot(normal, outward);
            return projection > .5f ? normal / projection : normal * 2f;
        }

        private VergeRamp FitRamp(Vector3 origin, Vector3 span, HashSet<int> nearby, out int hit, bool fitMedian = false)
        {
            Vector3 end = origin + span;
            CellBounds(new PavementTriangle(origin, end, end), out int left, out int right, out int bottom, out int top);
            nearby.Clear();
            for (int z = bottom; z <= top; z++)
                for (int x = left; x <= right; x++)
                    if (pavementCells.TryGetValue(z * columns + x, out var entries))
                        nearby.UnionWith(entries);
            float nearest = 1f;
            float? grade = null;
            int nearestTriangle = -1;
            foreach (int index in nearby)
            {
                // Let the normal verge reach the end of a grass strip. Clipping joins their grades there.
                if (!AnchorsVerge(index, fitMedian))
                    continue;
                var road = pavement[index];
                CheckBoundary(road.A, road.B, index);
                CheckBoundary(road.B, road.C, index);
                CheckBoundary(road.C, road.A, index);
            }
            hit = nearestTriangle;
            return new VergeRamp(origin, span * nearest, grade);

            void CheckBoundary(Vector3 a, Vector3 b, int index)
            {
                Vector3 edge = b - a;
                float crossing = span.x * edge.z - span.z * edge.x;
                if (crossing <= .00001f)
                    return; // Keep crossings that enter the paved side of an edge.
                Vector3 delta = a - origin;
                float alongRamp = (delta.x * edge.z - delta.z * edge.x) / crossing;
                float alongRoad = (delta.x * span.z - delta.z * span.x) / crossing;
                if (alongRamp > .0005f && alongRamp < nearest && alongRoad >= 0f && alongRoad <= 1f)
                {
                    nearest = alongRamp;
                    grade = a.y + (b.y - a.y) * alongRoad;
                    nearestTriangle = index;
                }
            }
        }

        private Vector3 GradedPoint(VergeRamp ramp, float t)
        {
            Vector3 point = ramp.Edge + ramp.Span * t;
            // A small clearance below asphalt prevents coplanar flicker at the seam.
            // A narrow verge bridges to the adjoining grade. An open verge fades into the terrain.
            point.y = ramp.AdjoiningGrade.HasValue
                ? ramp.Edge.y + (ramp.AdjoiningGrade.Value - ramp.Edge.y) * t - EdgeClearance
                : Mathf.SmoothStep(ramp.Edge.y - EdgeClearance, BaseHeightAt(point.x, point.z) - .025f, t);
            return point;
        }

        private static float Turn(Vector3 a, Vector3 b, Vector3 c) =>
            (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);

        private static bool HasArea(List<Vector3> polygon)
        {
            for (int i = 1; i + 1 < polygon.Count; i++)
                if (Mathf.Abs(Turn(polygon[0], polygon[i], polygon[i + 1])) > .000001f)
                    return true;
            return false;
        }

        private static void ClipAgainstEdge(List<Vector3> input, List<Vector3> output, Vector3 a, Vector3 b,
            bool inside, bool matchGrade = false)
        {
            output.Clear();
            if (input.Count == 0)
                return;
            float sign = inside ? -1f : 1f;
            Vector3 previous = input[input.Count - 1];
            float priorDistance = sign * Turn(a, b, previous);
            foreach (var point in input)
            {
                float distance = sign * Turn(a, b, point);
                if ((distance >= 0f) != (priorDistance >= 0f))
                {
                    Vector3 crossing = Vector3.LerpUnclamped(previous, point, priorDistance / (priorDistance - distance));
                    if (matchGrade)
                        crossing = AtPavementGrade(crossing, a, b);
                    output.Add(crossing);
                }
                if (distance >= 0f)
                    output.Add(matchGrade && Mathf.Abs(distance) <= .00001f ? AtPavementGrade(point, a, b) : point);
                previous = point;
                priorDistance = distance;
            }
        }

        private static Vector3 AtPavementGrade(Vector3 point, Vector3 a, Vector3 b)
        {
            float x = b.x - a.x, z = b.z - a.z;
            float lengthSquared = x * x + z * z;
            if (lengthSquared < .000001f)
                return point;
            float along = ((point.x - a.x) * x + (point.z - a.z) * z) / lengthSquared;
            if (along >= -.0001f && along <= 1.0001f)
                point.y = a.y + (b.y - a.y) * along - EdgeClearance;
            return point;
        }

        private void AppendVerge(Vector3 a, Vector3 b, Vector3 c)
        {
            float turn = Turn(a, b, c);
            if (Mathf.Abs(turn) < .000001f)
                return;
            if (turn > 0f)
                (b, c) = (c, b);
            int first = VergeVertex(a), second = VergeVertex(b), third = VergeVertex(c);
            if (first == second || first == third || second == third)
                return;
            int index = vergeTriangles.Count;
            vergeTriangles.Add(first);
            vergeTriangles.Add(second);
            vergeTriangles.Add(third);
            CellBounds(new PavementTriangle(a, b, c), out int left, out int right, out int bottom, out int top);
            for (int z = bottom; z <= top; z++)
                for (int x = left; x <= right; x++)
                    Register(vergeCells, z * columns + x, index);
        }

        private int VergeVertex(Vector3 point)
        {
            var key = new Vector3Int(Mathf.RoundToInt(point.x * 10000f), Mathf.RoundToInt(point.y * 10000f),
                Mathf.RoundToInt(point.z * 10000f));
            if (vergeVertexIndices.TryGetValue(key, out int index))
                return index;
            index = vergeVertices.Count;
            vergeVertices.Add(point);
            vergeVertexIndices.Add(key, index);
            return index;
        }

        private bool IsPaved(Vector3 point, bool fitMedian = false)
        {
            if (!pavementCells.TryGetValue(CellAt(point.x, point.z), out var nearby))
                return false;
            foreach (int index in nearby)
            {
                if (!AnchorsVerge(index, fitMedian))
                    continue;
                var face = pavement[index];
                if (TryGrade(point, face.A, face.B, face.C, out _))
                    return true;
            }
            return false;
        }

        private bool AnchorsVerge(int index, bool fitMedian) => fitMedian
            ? index < firstDrapedTriangle && (index < firstPitFrontageTriangle || index >= endPitFrontageTriangle)
            : index < firstMedianTriangle;

        private int CellAt(float x, float z)
        {
            int column = Mathf.FloorToInt((x - startX) / step);
            int row = Mathf.FloorToInt((z - startZ) / step);
            return column >= 0 && column < columns - 1 && row >= 0 && row < rows - 1 ? row * columns + column : -1;
        }

        private static bool TryGrade(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out float grade)
        {
            grade = 0f;
            float determinant = Turn(a, b, c);
            float u = Turn(a, p, c) / determinant;
            float v = Turn(a, b, p) / determinant;
            if (u < -.00001f || v < -.00001f || u + v > 1.00001f)
                return false;
            grade = a.y + u * (b.y - a.y) + v * (c.y - a.y);
            return true;
        }

        private static void Clip(List<Vector3> input, List<Vector3> output, int axis, float boundary, bool keepGreater)
        {
            output.Clear();
            if (input.Count == 0)
                return;
            Vector3 previous = input[input.Count - 1];
            float sign = keepGreater ? 1f : -1f;
            float previousDistance = (previous[axis] - boundary) * sign;
            foreach (var point in input)
            {
                float distance = (point[axis] - boundary) * sign;
                bool inside = distance >= 0f;
                if (inside != (previousDistance >= 0f))
                    output.Add(Vector3.LerpUnclamped(previous, point, previousDistance / (previousDistance - distance)));
                if (inside)
                    output.Add(point);
                previous = point;
                previousDistance = distance;
            }
        }

        internal float HeightAt(float sourceX, float sourceZ)
        {
            float height = BaseHeightAt(sourceX, sourceZ);
            if (vergeCells.TryGetValue(CellAt(sourceX, sourceZ), out var nearby))
            {
                var point = new Vector3(sourceX, 0f, sourceZ);
                foreach (int index in nearby)
                    if (TryGrade(point, vergeVertices[vergeTriangles[index]], vergeVertices[vergeTriangles[index + 1]],
                            vergeVertices[vergeTriangles[index + 2]], out float grade))
                        height = Mathf.Max(height, grade);
            }
            return height;
        }

        internal float FinishedSurfaceHeightAt(float sourceX, float sourceZ)
        {
            float grade = HeightAt(sourceX, sourceZ);
            if (pavementCells.TryGetValue(CellAt(sourceX, sourceZ), out var nearby))
            {
                var point = new Vector3(sourceX, 0f, sourceZ);
                foreach (int index in nearby)
                {
                    var triangle = pavement[index];
                    if (TryGrade(point, triangle.A, triangle.B, triangle.C, out float height))
                        grade = Mathf.Max(grade, height);
                }
            }
            return grade;
        }

        internal float BlendRoadGrade(Vector2 location, float grade, float underlap = .008f,
            float maxGradeCut = float.PositiveInfinity)
        {
            const float blendDistance = 6f;
            Vector3 point = new Vector3(location.x, 0f, location.y);
            Vector3 reach = new Vector3(blendDistance, 0f, blendDistance);
            CellBounds(new PavementTriangle(point - reach, point + reach, point), out int left, out int right,
                out int bottom, out int top);
            float nearestSquared = blendDistance * blendDistance;
            float edgeGrade = grade;
            float coveredGrade = float.NegativeInfinity;
            for (int z = bottom; z <= top; z++)
                for (int x = left; x <= right; x++)
                {
                    if (!pavementCells.TryGetValue(z * columns + x, out var nearby))
                        continue;
                    foreach (int index in nearby)
                    {
                        var face = pavement[index];
                        if (TryGrade(point, face.A, face.B, face.C, out float height))
                            coveredGrade = Mathf.Max(coveredGrade, height);
                        else if (float.IsNegativeInfinity(coveredGrade))
                        {
                            FindNearestEdge(face.A, face.B);
                            FindNearestEdge(face.B, face.C);
                            FindNearestEdge(face.C, face.A);
                        }
                    }
                }

            return float.IsNegativeInfinity(coveredGrade)
                ? Mathf.Max(grade - maxGradeCut,
                    Mathf.SmoothStep(edgeGrade - underlap, grade, Mathf.Sqrt(nearestSquared) / blendDistance))
                : coveredGrade - underlap;

            void FindNearestEdge(Vector3 a, Vector3 b)
            {
                var edge = new Vector2(b.x - a.x, b.z - a.z);
                var offset = new Vector2(point.x - a.x, point.z - a.z);
                float fraction = Mathf.Clamp01(Vector2.Dot(offset, edge) / edge.sqrMagnitude);
                float squared = (offset - edge * fraction).sqrMagnitude;
                if (squared < nearestSquared)
                {
                    nearestSquared = squared;
                    edgeGrade = Mathf.Lerp(a.y, b.y, fraction);
                }
            }
        }

        private float BaseHeightAt(float sourceX, float sourceZ)
        {
            float column = (sourceX - startX) / step;
            float row = (sourceZ - startZ) / step;
            if (column < 0f || column > columns - 1 || row < 0f || row > rows - 1)
                return 0f;
            int x = Mathf.Min((int)column, columns - 2);
            int z = Mathf.Min((int)row, rows - 2);
            float u = column - x, v = row - z;
            int corner = z * columns + x;
            float a = heights[corner], d = heights[corner + columns + 1];
            // Match the diagonal used by the terrain mesh so foundations meet its rendered grade.
            return u >= v ? a * (1f - u) + heights[corner + 1] * (u - v) + d * v
                : a * (1f - v) + heights[corner + columns] * (v - u) + d * u;
        }

        internal Mesh BuildMesh(TrackLayout layout, string meshName)
        {
            var positions = new Vector3[heights.Length + vergeVertices.Count];
            var uv = new Vector2[positions.Length];
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    int index = row * columns + column;
                    var sample = new Vector3(startX + column * step, heights[index], startZ + row * step);
                    positions[index] = layout.ToTrackSpace(sample);
                    uv[index] = new Vector2(sample.x, sample.z) * .125f;
                }
            }
            var triangles = new int[(columns - 1) * (rows - 1) * 6 + vergeTriangles.Count];
            int cursor = 0;
            for (int row = 0; row < rows - 1; row++)
            {
                for (int column = 0; column < columns - 1; column++)
                {
                    int a = row * columns + column;
                    int d = a + columns + 1;
                    triangles[cursor++] = a;
                    triangles[cursor++] = a + columns;
                    triangles[cursor++] = d;
                    triangles[cursor++] = a;
                    triangles[cursor++] = d;
                    triangles[cursor++] = a + 1;
                }
            }
            for (int i = 0; i < vergeVertices.Count; i++)
            {
                int index = heights.Length + i;
                Vector3 sample = vergeVertices[i];
                positions[index] = layout.ToTrackSpace(sample);
                uv[index] = new Vector2(sample.x, sample.z) * .125f;
            }
            foreach (int index in vergeTriangles)
                triangles[cursor++] = heights.Length + index;

            var mesh = new Mesh { name = meshName, indexFormat = IndexFormat.UInt32 };
            mesh.vertices = positions;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
