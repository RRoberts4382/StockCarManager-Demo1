using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const int MartinsvilleGisPrototypeTrackId = 48;
    private const float MartinsvilleGisGroundElevation = 0f;
    // A small rendering offset keeps the planar turf clear of flush paving.
    private const float MartinsvilleGisGrassElevation = MartinsvilleGisGroundElevation - .012f;
    private const float MartinsvilleCurbWidth = .25f;
    private const float MartinsvilleMinimumCurbWidth = .005f;
    private const string MartinsvilleGisWallResource = "Startup/MartinsvilleGisInfieldWalls";

    private Material martinsvilleRacingConcrete;
    private MartinsvilleGisInfieldPlan martinsvilleGisInfieldPlan;

    private bool UsesMartinsvilleGisPrototype => definition?.id == MartinsvilleGisPrototypeTrackId;

    [Serializable]
    private sealed class MartinsvilleGisInfieldPlan
    {
        public float widthMeters;
        public MartinsvilleGisFeature[] walls;
        public MartinsvilleGisFeature[] hardstands;
        public float[] raceWidthOffsetsMeters;
        public float[] raceVerticalOffsetsMeters;
        public float[] backstretchApronWidthsMeters;
        public float[] grassStripWidthsMeters;
        public float[] yellowPaintWidthsMeters;
        public float[] yellowPaintOffsetsMeters;
        public MartinsvilleConcreteBand[] racingConcreteBands;
        public Vector3[] sandBarrels;
        public MartinsvilleGisFeature[] pitDividerPaving;
        public MartinsvilleGisFeature infieldAsphalt;
    }

    [Serializable]
    private sealed class MartinsvilleConcreteBand
    {
        public float[] stationsMeters;
        public float[] innerOffsetsMeters;
        public float[] outerOffsetsMeters;

        public float Start => stationsMeters[0];
        public float End => stationsMeters[^1];

        public bool Contains(float station) => station >= Start && station <= End;

        public Vector2 Offsets(float station)
        {
            int row = Array.BinarySearch(stationsMeters, station);
            if (row >= 0)
                return new Vector2(innerOffsetsMeters[row], outerOffsetsMeters[row]);
            int next = ~row;
            int previous = next - 1;
            float progress = (station - stationsMeters[previous]) / (stationsMeters[next] - stationsMeters[previous]);
            return new Vector2(
                Mathf.LerpUnclamped(innerOffsetsMeters[previous], innerOffsetsMeters[next], progress),
                Mathf.LerpUnclamped(outerOffsetsMeters[previous], outerOffsetsMeters[next], progress));
        }
    }

    [Serializable]
    private sealed class MartinsvilleGisFeature
    {
        public string name;
        public Vector3[] points;
        public bool catchFence;
        public bool hasVertexElevations;
    }

    private MartinsvilleGisInfieldPlan GetMartinsvilleGisInfieldPlan()
    {
        if (martinsvilleGisInfieldPlan != null)
            return martinsvilleGisInfieldPlan;

        var asset = Resources.Load<TextAsset>(MartinsvilleGisWallResource);
        var layout = asset == null ? null : JsonUtility.FromJson<MartinsvilleGisInfieldPlan>(asset.text);
        if (layout?.walls is not { Length: 3 } || !(layout.widthMeters > 0f) || !float.IsFinite(layout.widthMeters))
            throw new InvalidDataException("Martinsville is missing the approved infield wall runs.");

        ValidateProfile(layout.raceWidthOffsetsMeters, nameof(layout.raceWidthOffsetsMeters));
        ValidateProfile(layout.raceVerticalOffsetsMeters, nameof(layout.raceVerticalOffsetsMeters));
        ValidateProfile(layout.backstretchApronWidthsMeters, nameof(layout.backstretchApronWidthsMeters));
        ValidateProfile(layout.grassStripWidthsMeters, nameof(layout.grassStripWidthsMeters));
        ValidateProfile(layout.yellowPaintWidthsMeters, nameof(layout.yellowPaintWidthsMeters));
        ValidateProfile(layout.yellowPaintOffsetsMeters, nameof(layout.yellowPaintOffsetsMeters));
        ValidateMartinsvilleConcreteBands(layout.racingConcreteBands);
        return martinsvilleGisInfieldPlan = layout;

        static void ValidateProfile(float[] profile, string name)
        {
            if (profile != null && (profile.Length < 2 || !Array.TrueForAll(profile, float.IsFinite)))
                throw new InvalidDataException($"Invalid Martinsville station profile: {name}.");
        }
    }

    private void ValidateMartinsvilleConcreteBands(MartinsvilleConcreteBand[] bands)
    {
        if (bands == null)
            return;
        if (bands.Length != 2)
            throw new InvalidDataException("Martinsville requires a concrete band at each end of the track.");

        float previous = 0f;
        foreach (var band in bands)
        {
            if (band?.stationsMeters is not { Length: >= 2 } ||
                band.innerOffsetsMeters?.Length != band.stationsMeters.Length ||
                band.outerOffsetsMeters?.Length != band.stationsMeters.Length)
                throw new InvalidDataException("Invalid Martinsville concrete band profile.");

            for (int row = 0; row < band.stationsMeters.Length; row++)
            {
                float station = band.stationsMeters[row];
                float inner = band.innerOffsetsMeters[row];
                float outer = band.outerOffsetsMeters[row];
                if (!float.IsFinite(station) || station <= previous || station >= lapLength ||
                    !float.IsFinite(inner) || !float.IsFinite(outer) || inner < 0f || outer <= inner)
                    throw new InvalidDataException("Invalid Martinsville concrete band station or offsets.");
                previous = station;
            }
        }
    }

    private float MartinsvilleRaceWidthOffset(float station) =>
        SampleMartinsvilleProfile(GetMartinsvilleGisInfieldPlan().raceWidthOffsetsMeters, station);

    private float MartinsvilleRaceVerticalOffset(float station) =>
        SampleMartinsvilleProfile(GetMartinsvilleGisInfieldPlan().raceVerticalOffsetsMeters, station);

    private float MartinsvilleApronWidth(float station, float fallback) =>
        SampleMartinsvilleProfile(GetMartinsvilleGisInfieldPlan().backstretchApronWidthsMeters, station, fallback);

    private float SampleMartinsvilleProfile(float[] profile, float station, float fallback = 0f)
    {
        if (profile == null)
            return fallback;
        float sample = Mathf.Repeat(station, lapLength) * profile.Length / lapLength;
        int first = Mathf.FloorToInt(sample);
        return Mathf.LerpUnclamped(profile[first % profile.Length], profile[(first + 1) % profile.Length],
            sample - first);
    }

    private Material MakeMartinsvilleRacingConcrete()
    {
        if (martinsvilleRacingConcrete != null)
            return martinsvilleRacingConcrete;
        martinsvilleRacingConcrete = MakeMaterial(new Color32(153, 150, 142, 255));
        martinsvilleRacingConcrete.name = "Martinsville racing concrete";
        martinsvilleRacingConcrete.SetTexture("_BaseMap", BristolPavementTexture(true));
        martinsvilleRacingConcrete.SetFloat("_Smoothness", .12f);
        return martinsvilleRacingConcrete;
    }

    private void AddMartinsvilleGisDrivingGeometry(Material asphalt, Material markings, Material grass)
    {
        int rows = customLayout.Samples;
        var race = new (float Station, float Width, Vector3 Inner, Vector3 Outer)[rows];
        var stripeInner = new Vector3[rows];
        var stripeOuter = new Vector3[rows];
        var innerEdge = new Vector3[rows];
        var apronEdge = new Vector3[rows];
        var grassEdge = new Vector3[rows];
        var yellowNear = new Vector3[rows];
        var yellowFar = new Vector3[rows];
        var yellowCurbEdge = new Vector3[rows];
        var grassWidths = new float[rows];
        var yellowCurbWidths = new float[rows];
        float inside = customLayout.InsideSign;
        var layout = GetMartinsvilleGisInfieldPlan();
        asphalt.SetTexture("_BaseMap", BristolPavementTexture(false));
        asphalt.SetFloat("_Smoothness", .12f);
        for (int i = 0; i < rows; i++)
        {
            float station = customLayout.SampleDistance(i);
            var widths = RoadWidths(station);
            float half = widths.x * .5f;
            innerEdge[i] = TrackPoint(station, inside * half, out var forward, out _);
            var outer = TrackPoint(station, -inside * (half + IndianapolisWallOverlap), out _, out _);
            race[i] = (station, widths.x, innerEdge[i], outer);
            apronEdge[i] = widths.y > 0f ? TrackPoint(station, inside * (half + widths.y), out _, out _) : innerEdge[i];
            grassWidths[i] = Mathf.Max(0f, SampleMartinsvilleProfile(layout.grassStripWidthsMeters, station));
            float yellowWidth = Mathf.Max(0f, SampleMartinsvilleProfile(layout.yellowPaintWidthsMeters, station));
            float yellowOffset = Mathf.Max(0f, SampleMartinsvilleProfile(layout.yellowPaintOffsetsMeters, station));
            Vector3 inward = Vector3.Cross(Vector3.up, forward).normalized * inside;
            grassEdge[i] = MartinsvilleInfieldStripEdge(innerEdge[i], inward, grassWidths[i]);
            yellowNear[i] = innerEdge[i] + inward * yellowOffset;
            yellowNear[i].y = Mathf.Lerp(innerEdge[i].y, MartinsvilleGisGroundElevation, yellowOffset * .5f);
            yellowFar[i] = MartinsvilleInfieldStripEdge(yellowNear[i], inward, yellowWidth);
            // Leave the open approach clear where the original paint is set back.
            float curbFade = 1f - Mathf.SmoothStep(0f, 1f, yellowOffset / MartinsvilleCurbWidth);
            float curbWidth = Mathf.Min(yellowWidth, MartinsvilleCurbWidth) * curbFade;
            yellowCurbWidths[i] = curbWidth;
            yellowCurbEdge[i] = curbWidth > 0f
                ? Vector3.LerpUnclamped(innerEdge[i], yellowFar[i], curbWidth / (yellowWidth + yellowOffset))
                : innerEdge[i];
            bool yellowMeetsTrack = yellowWidth > .002f && yellowOffset <= .002f;
            stripeInner[i] = innerEdge[i] + Vector3.up * .018f;
            stripeOuter[i] = grassWidths[i] > .002f || yellowMeetsTrack || curbWidth >= MartinsvilleMinimumCurbWidth
                ? stripeInner[i] :
                TrackPoint(station, inside * (half - .10f), out _, out _) + Vector3.up * .018f;
        }

        AddMartinsvilleRacingPavement(race, layout.racingConcreteBands, asphalt);

        AddMartinsvilleTaperedStrip("Apron asphalt", asphalt, innerEdge, apronEdge);
        AddMartinsvilleTaperedStrip("Turns 1 and 2 grass strip", grass, innerEdge, grassEdge);
        var yellow = MakeMaterial(new Color32(231, 183, 35, 255));
        AddMartinsvilleCurb("Turns 1 and 2 yellow curb", yellow, innerEdge, grassEdge, grassWidths);
        if (layout.yellowPaintWidthsMeters is { Length: > 0 })
        {
            AddMartinsvilleTaperedStrip("Turns 3 and 4 yellow pavement", yellow, yellowNear, yellowFar,
                maskTrackGrass: true);
            AddMartinsvilleCurb("Turns 3 and 4 yellow curb", yellow, innerEdge, yellowCurbEdge, yellowCurbWidths);
        }
        AddMartinsvilleTaperedStrip("Inside edge paint", markings, stripeInner, stripeOuter, castShadows: false);
        AddBankedOvalRaceMarkers(markings);

        var concrete = MakeMaterial(new Color32(205, 202, 192, 255));
        AddBankedOutsideWall(curvedFence: true, concrete: concrete);
        AddMartinsvilleOutsideBankTieIn(grass);
        AddMartinsvilleInfield(layout, asphalt, concrete);
        AddMartinsvilleSandBarrels(layout.sandBarrels);
    }

    private void AddMartinsvilleRacingPavement(
        (float Station, float Width, Vector3 Inner, Vector3 Outer)[] native,
        MartinsvilleConcreteBand[] bands, Material pavement)
    {
        bands ??= Array.Empty<MartinsvilleConcreteBand>();
        var caps = new List<float>(bands.Length * 2);
        foreach (var band in bands)
        {
            caps.Add(band.Start);
            caps.Add(band.End);
        }

        var sections = new List<(float Station, float Width, Vector3 Inner, Vector3 Outer)>(native.Length + caps.Count);
        int cap = 0;
        for (int i = 0; i < native.Length; i++)
        {
            var first = native[i];
            sections.Add(first);
            var next = native[(i + 1) % native.Length];
            float nextStation = i + 1 == native.Length ? lapLength : next.Station;
            while (cap < caps.Count && caps[cap] < nextStation)
            {
                float station = caps[cap++];
                if (station <= first.Station)
                    continue;

                // Split at the approved material cap on the existing graded edges.
                float progress = (station - first.Station) / (nextStation - first.Station);
                sections.Add((station, RoadWidths(station).x,
                    Vector3.LerpUnclamped(first.Inner, next.Inner, progress),
                    Vector3.LerpUnclamped(first.Outer, next.Outer, progress)));
            }
        }

        var vertices = new List<Vector3>(sections.Count * 4);
        var rails = new int[sections.Count, 4];
        for (int i = 0; i < sections.Count; i++)
        {
            var section = sections[i];
            var band = BandAt(section.Station);
            Vector2 offsets = band?.Offsets(section.Station) ?? new Vector2(0f, section.Width * .5f);
            if (offsets.y >= section.Width)
                throw new InvalidDataException("A Martinsville concrete rail reaches the outside racing edge.");
            float span = section.Width + IndianapolisWallOverlap;
            rails[i, 0] = Append(section.Inner);
            rails[i, 1] = offsets.x == 0f ? rails[i, 0] :
                Append(Vector3.LerpUnclamped(section.Inner, section.Outer, offsets.x / span));
            rails[i, 2] = Append(Vector3.LerpUnclamped(section.Inner, section.Outer, offsets.y / span));
            rails[i, 3] = Append(section.Outer);
        }

        var asphalt = new List<int>(sections.Count * 12);
        var concrete = new List<int>(sections.Count * 6);
        for (int i = 0; i < sections.Count; i++)
        {
            int next = (i + 1) % sections.Count;
            float nextStation = next == 0 ? lapLength : sections[next].Station;
            bool insideBand = BandAt((sections[i].Station + nextStation) * .5f) != null;
            for (int column = 0; column < 3; column++)
            {
                // Include the shoulder between the fitted band and the inside curb.
                var triangles = insideBand && column < 2 ? concrete : asphalt;
                int a = rails[i, column], b = rails[next, column];
                int c = rails[i, column + 1], d = rails[next, column + 1];
                AddIndianapolisPavingFace(vertices, triangles, a, b, c);
                AddIndianapolisPavingFace(vertices, triangles, c, b, d);
            }
        }
        // The materials share vertices and normals along both seams and caps.
        AddMartinsvilleRacingMesh(vertices.ToArray(), asphalt, concrete, pavement);

        MartinsvilleConcreteBand BandAt(float station)
        {
            foreach (var band in bands)
                if (band.Contains(station))
                    return band;
            return null;
        }

        int Append(Vector3 vertex)
        {
            int index = vertices.Count;
            vertices.Add(vertex);
            return index;
        }
    }

    private static Vector3 MartinsvilleInfieldStripEdge(Vector3 raceEdge, Vector3 inward, float width)
    {
        if (width <= 0f)
            return raceEdge;

        Vector3 edge = raceEdge + inward * width;
        edge.y = MartinsvilleGisGroundElevation;
        return edge;
    }

    private void AddMartinsvilleSandBarrels(Vector3[] anchors)
    {
        if (anchors is not { Length: > 0 })
            return;

        const float barrelRadius = .37f;
        const float barrelHeight = .83f;
        var barrels = new IowaPitWorkMesh();
        foreach (Vector3 anchor in anchors)
        {
            Vector3 floor = customLayout.ToTrackSpace(anchor);
            Vector3 top = floor + Vector3.up * barrelHeight;
            barrels.Cylinder(floor, top, .34f, barrelRadius, IowaPitWorkMesh.Part.SkinMedium, 16);
            barrels.Cylinder(top, top + Vector3.up * .055f, barrelRadius, .35f, IowaPitWorkMesh.Part.Rubber, 16);
        }
        AddIowaFanFurnishings(barrels, "Martinsville Turn 3 sand barrels", new Color32(240, 193, 32, 255));
    }

    private void AddMartinsvilleTaperedStrip(string name, Material material, Vector3[] from, Vector3[] to,
        bool castShadows = true, bool maskTrackGrass = false)
    {
        var rowIndices = new int[from.Length];
        Array.Fill(rowIndices, -1);
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        for (int i = 0; i < from.Length; i++)
        {
            int next = (i + 1) % from.Length;
            if (from[i] == to[i] && from[next] == to[next])
                continue;

            int a = AppendRow(i), b = AppendRow(next);
            // The end of a narrowing strip can have just one visible triangle.
            AddIndianapolisPavingFace(vertices, triangles, a, b, a + 1);
            AddIndianapolisPavingFace(vertices, triangles, a + 1, b, b + 1);
        }
        if (maskTrackGrass)
            AddMartinsvilleInfieldPaving(name, material, vertices, triangles);
        else if (triangles.Count > 0)
            AddRoadMesh(name, material, vertices.ToArray(), triangles.ToArray(), castShadows: castShadows);

        int AppendRow(int row)
        {
            if (rowIndices[row] >= 0)
                return rowIndices[row];
            rowIndices[row] = vertices.Count;
            vertices.Add(from[row]);
            vertices.Add(to[row]);
            return rowIndices[row];
        }
    }

    private void AddMartinsvilleCurb(string name, Material yellow, Vector3[] innerEdge,
        Vector3[] supportEdge, float[] widths)
    {
        const float curbHeight = .035f;
        var vertices = new List<Vector3>();
        var triangles = new List<int>();
        int start = 0;
        while (start < widths.Length)
        {
            if (widths[start] < MartinsvilleMinimumCurbWidth)
            {
                start++;
                continue;
            }
            int end = start + 1;
            while (end < widths.Length && widths[end] >= MartinsvilleMinimumCurbWidth)
                end++;
            if (end - start >= 2)
            {
                var face = new Vector3[end - start];
                var directions = new Vector3[face.Length];
                for (int i = 0; i < face.Length; i++)
                {
                    int row = start + i;
                    face[i] = innerEdge[row];
                    directions[i] = (supportEdge[row] - innerEdge[row]) *
                        (Mathf.Min(widths[row], MartinsvilleCurbWidth) / widths[row]);
                }
                AppendIndianapolisSolidStrip(vertices, triangles, face, directions, 1f, -.005f, curbHeight, false);
            }
            start = end;
        }
        if (triangles.Count > 0)
            AddRoadMesh(name, yellow, vertices.ToArray(), triangles.ToArray(), castShadows: false);
    }

    private void AddMartinsvilleRacingMesh(Vector3[] vertices, List<int> asphalt, List<int> concrete, Material pavement)
    {
        const string name = "Racing surface";
        bool hasConcrete = concrete.Count > 0;
        var mesh = new Mesh { name = name, vertices = vertices, subMeshCount = hasConcrete ? 2 : 1 };
        mesh.SetTriangles(asphalt, 0);
        if (hasConcrete)
            mesh.SetTriangles(concrete, 1);
        SetPavementCoordinates(mesh);
        mesh.RecalculateNormals();
        roadMeshes.Add(mesh);
        RecordTrackGrassPavement(name, vertices, mesh.triangles);
        var surface = CreateObject(name, transform);
        surface.AddComponent<MeshFilter>().sharedMesh = mesh;
        surface.AddComponent<MeshRenderer>().sharedMaterials = hasConcrete
            ? new[] { pavement, MakeMartinsvilleRacingConcrete() } : new[] { pavement };
    }

    private void AddMartinsvilleOutsideBankTieIn(Material grass)
    {
        const string name = "Martinsville outside banking tie-in";
        const int columns = 7;
        int rows = customLayout.Samples;
        var apron = new Vector3[rows * columns];
        var triangles = new List<int>(rows * (columns - 1) * 6);
        for (int i = 0; i < rows; i++)
        {
            Vector3 wall = IndianapolisOuterEdge(customLayout.SampleDistance(i), out var outward);
            float rise = wall.y - MartinsvilleGisGrassElevation;
            float reach = Mathf.Max(2f, 2.8f * Mathf.Abs(rise));
            for (int j = 0; j < columns; j++)
            {
                float fraction = j / (float)(columns - 1);
                Vector3 position = wall + outward * (reach * fraction);
                position.y = Mathf.SmoothStep(wall.y - .020f, MartinsvilleGisGrassElevation, fraction);
                apron[i * columns + j] = position;
            }
        }
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < columns - 1; j++)
                AddMartinsvillePavingQuad(name, apron, triangles, i * columns + j, (i + 1) % rows * columns + j, columns);
        AddRoadMesh(name, grass, apron, triangles.ToArray());
    }

    private static void AddMartinsvillePavingQuad(string name, Vector3[] vertices, List<int> triangles,
        int from, int to, int stride)
    {
        // Both rows must contain adjacent samples in the same order.
        int before = triangles.Count;
        AddIndianapolisPavingFace(vertices, triangles, from, to, from + 1);
        AddIndianapolisPavingFace(vertices, triangles, from + 1, to, to + 1);
        if (triangles.Count != before + 6)
            throw new InvalidDataException($"{name}: degenerate quad at row {from / stride}.");
    }

    private void AddMartinsvilleInfield(MartinsvilleGisInfieldPlan layout, Material asphalt, Material concrete)
    {
        var floor = new List<Vector3>();
        var floors = new List<int>();
        if (layout.infieldAsphalt != null)
            AppendMartinsvillePavedArea(layout.infieldAsphalt, MartinsvilleGisGroundElevation - .008f, floor, floors);
        else
            foreach (var hardstand in layout.hardstands ?? Array.Empty<MartinsvilleGisFeature>())
                AppendMartinsvillePavedArea(hardstand, MartinsvilleGisGroundElevation, floor, floors);
        AddMartinsvilleInfieldPaving("Martinsville infield asphalt", asphalt, floor, floors);

        var pit = new List<Vector3>();
        var pitFaces = new List<int>();
        foreach (var shoulder in layout.pitDividerPaving ?? Array.Empty<MartinsvilleGisFeature>())
            AppendMartinsvillePavedArea(shoulder, .045f, pit, pitFaces);
        if (pitFaces.Count > 0)
            AddMartinsvilleInfieldPaving("Pit wall and stall asphalt", asphalt, pit, pitFaces);

        const float wallHeight = 1.05f;
        var steel = MakeMaterial(new Color32(95, 104, 111, 255));
        float width = Vector3.Distance(customLayout.ToTrackSpace(Vector3.zero),
            customLayout.ToTrackSpace(Vector3.right * layout.widthMeters));
        foreach (var wall in layout.walls)
        {
            if (string.IsNullOrWhiteSpace(wall.name) || wall.points is not { Length: >= 2 })
                throw new InvalidDataException("Martinsville infield wall runs need a name and two endpoints.");

            Vector3[] center = Array.ConvertAll(wall.points,
                point => customLayout.ToTrackSpace(new Vector3(point.x, MartinsvilleGisGroundElevation, point.z)));
            float side = FacingAwayFromRacing(center);
            var face = new Vector3[center.Length];
            var back = new Vector3[center.Length];
            var sections = new (Vector3 Edge, Vector3 Outside, Vector3 Up)[center.Length];
            for (int i = 0; i < center.Length; i++)
            {
                Vector3 before = center[Mathf.Max(0, i - 1)];
                Vector3 after = center[Mathf.Min(center.Length - 1, i + 1)];
                back[i] = Vector3.Cross(Vector3.up, after - before).normalized * side;
                if (back[i] == Vector3.zero)
                    throw new InvalidDataException($"{wall.name}: duplicate infield wall samples at row {i}.");
                face[i] = center[i] - back[i] * (width * .5f);
                sections[i] = (face[i], back[i], Vector3.up);
            }
            AddIndianapolisWall(wall.name, concrete, face, back, width, -.05f, wallHeight, false);
            if (wall.catchFence)
                AddDaytonaCatchFence(sections, wallHeight, side, steel, loop: false, capOffset: width * .5f,
                    meshName: $"{wall.name} catch fence");
        }
    }

    private void AddMartinsvilleInfieldPaving(string name, Material material, List<Vector3> vertices, List<int> faces)
    {
        if (faces.Count == 0)
            return;
        Vector3[] points = vertices.ToArray();
        int[] triangles = faces.ToArray();
        AddRoadMesh(name, material, points, triangles);
        if (collectTrackGrass)
            trackGrassPaving.Add((points, triangles, false));
    }

    private void AppendMartinsvillePavedArea(MartinsvilleGisFeature feature, float fallbackElevation,
        List<Vector3> vertices, List<int> triangles)
    {
        if (string.IsNullOrWhiteSpace(feature.name) || feature.points is not { Length: >= 3 })
            throw new InvalidDataException("Martinsville paved surfaces need a name and a pavement outline.");
        var source = (Vector3[])feature.points.Clone();
        float area = 0f;
        for (int i = 0; i < source.Length; i++)
        {
            Vector3 point = source[i], next = source[(i + 1) % source.Length];
            area += point.x * next.z - point.z * next.x;
        }
        if (area < 0f)
            Array.Reverse(source);

        var outline = Array.ConvertAll(source, point => new Vector2(point.x, point.z));
        var faces = TriangulateIndianapolisOutline(outline);
        if (faces.Count == 0)
            throw new InvalidDataException($"{feature.name}: invalid Martinsville pavement outline.");
        int offset = vertices.Count;
        foreach (var point in source)
            vertices.Add(customLayout.ToTrackSpace(
                new Vector3(point.x, feature.hasVertexElevations ? point.y : fallbackElevation, point.z)));
        int triangleStart = triangles.Count;
        foreach (var (a, b, c) in faces)
            AddIndianapolisPavingFace(vertices, triangles, offset + a, offset + b, offset + c);
        if (triangles.Count - triangleStart != faces.Count * 3)
            throw new InvalidDataException($"{feature.name}: degenerate Martinsville pavement triangle.");
    }

    private float FacingAwayFromRacing(Vector3[] wall)
    {
        int i = (wall.Length - 1) / 2;
        Vector3 nearest = .5f * (wall[i] + wall[i + 1]);
        float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, nearest);
        Vector3 racingCenter = customLayout.Sample(station, out _, out _);
        Vector3 normal = Vector3.Cross(Vector3.up, wall[i + 1] - wall[i]);
        return Vector3.Dot(normal, racingCenter - nearest) > 0f ? -1f : 1f;
    }
}
