using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class CharlotteInfieldStructures
    {
        public CharlotteInfieldRun[] walls;
        public CharlotteInfieldRun[] closures;
        public CharlotteInfieldBuilding[] buildings;
        public Vector3[] pitWallConnection;
        public Vector3[] pitEntryWallConnection;
    }

    [Serializable]
    private sealed class CharlotteInfieldRun
    {
        public string name;
        public Vector3[] points;
    }

    [Serializable]
    private sealed class CharlotteInfieldBuilding
    {
        public string name, use, roof, architecture;
        public int[] frontages, serviceEdges;
        public int bays;
        public Vector3[] footprint;
        public float height;
    }

    private void AddCharlottePrototypeInfield(IndianapolisTerrainGrid terrain, Material apronAsphalt)
    {
        var pavement = Resources.Load<TextAsset>("Startup/CharlottePrototypeInfieldPavement");
        var concrete = Resources.Load<TextAsset>("Startup/CharlottePrototypeInfieldConcrete");
        var structures = Resources.Load<TextAsset>("Startup/CharlottePrototypeInfieldStructures");
        if (pavement == null || structures == null || apronAsphalt == null)
            throw new InvalidOperationException("Charlotte GIS prototype is missing its infield data or apron asphalt.");

        // Both finishes meet on the same grade. Registering either before sampling
        // the other would change the terrain and cause a lip at their boundary.
        var (asphaltVertices, asphaltTriangles) = ReadCharlotteInfieldPavement(pavement, terrain);
        var (slabVertices, slabTriangles) = concrete != null
            ? ReadCharlotteInfieldPavement(concrete, terrain)
            : (null, null);
        terrain.AddDrapedPavement(asphaltVertices, asphaltTriangles);
        if (slabVertices != null)
        {
            terrain.AddDrapedPavement(slabVertices, slabTriangles);
            var concreteFinish = MakeMaterial(new Color32(161, 158, 149, 255));
            concreteFinish.name = "Charlotte paddock concrete";
            concreteFinish.SetTexture("_BaseMap", BristolPavementTexture(true));
            concreteFinish.SetFloat("_Smoothness", .12f);
            AddRoadMesh("Charlotte infield concrete pad", concreteFinish,
                Array.ConvertAll(slabVertices, customLayout.ToTrackSpace), slabTriangles, castShadows: false);
        }
        AddCharlottePrototypeFrontstretch(terrain);
        terrain.BlendPavementEdges();
        AddRoadMesh("Charlotte infield asphalt", apronAsphalt,
            Array.ConvertAll(asphaltVertices, customLayout.ToTrackSpace), asphaltTriangles, castShadows: false);

        var layout = JsonUtility.FromJson<CharlotteInfieldStructures>(structures.text);
        AddCharlottePrototypeWalls(layout, terrain);
        AddCharlottePrototypePitWallConnection("pit exit", layout.pitWallConnection, .965f, terrain);
        AddCharlottePrototypePitWallConnection("Turn 4", layout.pitEntryWallConnection, .035f, terrain);
        AddCharlottePrototypeBuildings(layout.buildings, terrain);
    }

    private static (Vector3[] Vertices, int[] Triangles) ReadCharlotteInfieldPavement(TextAsset asset, IndianapolisTerrainGrid terrain)
    {
        using var stream = new GZipStream(new MemoryStream(asset.bytes, false), CompressionMode.Decompress);
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt32() != 0x31495043)
            throw new InvalidDataException("Charlotte infield pavement has an invalid header.");
        int vertexCount = reader.ReadInt32();
        int indexCount = reader.ReadInt32();
        if (vertexCount is < 3 or > 1000000 || indexCount is < 3 or > 6000000 || indexCount % 3 != 0)
            throw new InvalidDataException("Charlotte infield pavement has an invalid mesh size.");

        const float lift = .035f;
        var vertices = new Vector3[vertexCount];
        for (int i = 0; i < vertices.Length; i++)
        {
            float x = reader.ReadSingle(), z = reader.ReadSingle();
            float height = terrain.BlendRoadGrade(new Vector2(x, z), terrain.HeightAt(x, z) + lift,
                underlap: .004f, maxGradeCut: lift - .008f);
            vertices[i] = new Vector3(x, height, z);
        }
        var triangles = new int[indexCount];
        for (int i = 0; i < triangles.Length; i++)
        {
            int index = reader.ReadInt32();
            if ((uint)index >= (uint)vertexCount)
                throw new InvalidDataException("Charlotte infield pavement contains an invalid vertex index.");
            triangles[i] = index;
        }

        return (vertices, triangles);
    }

    private void AddCharlottePrototypeWalls(CharlotteInfieldStructures layout, IndianapolisTerrainGrid terrain)
    {
        const float thickness = .48f;
        const float wallHeight = .95f;
        const float foundation = .32f;
        var concrete = MakeMaterial(new Color32(188, 187, 178, 255));
        concrete.SetFloat("_Smoothness", .14f);
        foreach (var run in layout.walls)
        {
            var centerline = Array.ConvertAll(run.points, customLayout.ToTrackSpace);
            var face = new Vector3[centerline.Length];
            var inward = new Vector3[face.Length];
            var footing = new float[face.Length];
            for (int i = 0; i < face.Length; i++)
            {
                Vector3 tangent = centerline[Mathf.Min(i + 1, face.Length - 1)] - centerline[Mathf.Max(i - 1, 0)];
                inward[i] = Vector3.Cross(Vector3.up, tangent).normalized * customLayout.InsideSign;
                var front = centerline[i] - inward[i] * (thickness * .5f);
                var back = centerline[i] + inward[i] * (thickness * .5f);
                front.y = GradeAt(front);
                face[i] = front;
                footing[i] = Mathf.Min(front.y, GradeAt(back)) - foundation;
            }
            SmoothCharlotteWallGrade(face);
            AddIndianapolisWall($"Infield perimeter wall Charlotte {run.name}", concrete, face, inward,
                thickness, -foundation, wallHeight, false, footing: footing);
        }

        var precast = MakeMaterial(new Color32(199, 191, 177, 255));
        precast.SetFloat("_Smoothness", .14f);
        const float joint = .02f;
        const float moduleLength = 3.5f;
        int[] moduleFaces = BuildDaytonaJerseyFaces();
        foreach (var run in layout.closures)
        {
            var centers = Array.ConvertAll(run.points, customLayout.ToTrackSpace);
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int span = 1; span < centers.Length; span++)
            {
                Vector3 start = centers[span - 1], end = centers[span];
                float length = Vector3.Distance(start, end);
                int modules = Mathf.CeilToInt(length / moduleLength);
                var across = Vector3.Cross(Vector3.up, end - start).normalized;
                for (int module = 0; module < modules; module++)
                {
                    float begin = length * module / modules + (module == 0 ? 0f : joint * .5f);
                    float finish = length * (module + 1) / modules - (module == modules - 1 ? 0f : joint * .5f);
                    int first = vertices.Count;
                    WriteProfile(Vector3.LerpUnclamped(start, end, begin / length));
                    WriteProfile(Vector3.LerpUnclamped(start, end, finish / length));
                    foreach (int index in moduleFaces)
                        triangles.Add(first + index);
                }

                void WriteProfile(Vector3 center)
                {
                    float left = GradeAt(center - across * DaytonaJerseyHalfBase);
                    float right = GradeAt(center + across * DaytonaJerseyHalfBase);
                    foreach (var profile in DaytonaJerseyProfile)
                    {
                        var point = center + across * profile.x;
                        point.y = Mathf.Lerp(left, right, .5f + profile.x / (2f * DaytonaJerseyHalfBase)) + profile.y;
                        vertices.Add(point);
                    }
                }
            }
            AddRoadMesh($"Infield perimeter wall Charlotte Jersey {run.name}", precast,
                vertices.ToArray(), triangles.ToArray());
        }

        float GradeAt(Vector3 point)
        {
            var source = customLayout.ToSourceSpace(point);
            return terrain.FinishedSurfaceHeightAt(source.x, source.z);
        }
    }

    private static void SmoothCharlotteWallGrade(Vector3[] face)
    {
        if (face.Length < 3)
            return;

        const float radius = 6f;
        const float sigma = 2f;
        var height = new float[face.Length];
        var station = new float[face.Length];
        height[0] = face[0].y;
        for (int i = 1; i < face.Length; i++)
        {
            Vector3 offset = face[i] - face[i - 1];
            station[i] = station[i - 1] + Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z);
            height[i] = face[i].y;
        }

        for (int i = 1, first = 0; i < face.Length - 1; i++)
        {
            while (station[i] - station[first] > radius)
                first++;
            float weight = 0f, distance = 0f, distanceSquared = 0f, elevation = 0f, cross = 0f;
            for (int j = first; j < face.Length && station[j] - station[i] <= radius; j++)
            {
                float delta = station[j] - station[i];
                float span = station[Mathf.Min(j + 1, face.Length - 1)] - station[Mathf.Max(j - 1, 0)];
                float w = span * Mathf.Exp(-.5f * delta * delta / (sigma * sigma));
                weight += w;
                distance += w * delta;
                distanceSquared += w * delta * delta;
                elevation += w * height[j];
                cross += w * delta * height[j];
            }
            float determinant = weight * distanceSquared - distance * distance;
            if (determinant > .00001f)
            {
                // Fit a local grade rather than averaging away the longitudinal slope.
                float fitted = (elevation * distanceSquared - cross * distance) / determinant;
                float fromEnd = Mathf.Min(station[i], station[^1] - station[i]);
                face[i].y = Mathf.SmoothStep(height[i], fitted, fromEnd / radius);
            }
        }
    }

    private void AddCharlottePrototypePitWallConnection(string name, Vector3[] path, float wallFraction,
        IndianapolisTerrainGrid terrain)
    {
        if (path == null || path.Length < 2 || pitRoute == null)
            return;
        const float wallHeight = .95f;
        const float wallBase = .06f;
        var centerline = Array.ConvertAll(path, customLayout.ToTrackSpace);
        var edge = new Vector3[path.Length];
        var solid = new Vector3[path.Length];
        var footing = new float[path.Length];

        // Match the end row drawn by DrawPitWall exactly before grading the
        // continuation to the infield. This keeps both its face and cap flush.
        var through = pitRoute[1];
        var tangent = PitTangent(through, wallFraction, pitHeights[1], pitHeights[2]);
        solid[0] = Vector3.Cross(Vector3.up, tangent).normalized * pitWallSide;
        float wallLane = pitWallSide * definition.pitRoad.widthMeters * .5f;
        edge[0] = PitDrivingPosition(through, wallFraction, wallLane, pitHeights[1], pitHeights[2]);
        footing[0] = edge[0].y - wallBase;
        centerline[0] = edge[0] + solid[0] * (PitWallThickness * .5f);
        centerline[0].y = 0f;

        float wallSide = wallFraction < .5f ? -pitWallSide : pitWallSide;
        float gradeBlendLength = wallFraction < .5f ? 18f : 8f;
        float station = 0f;
        for (int i = 1; i < path.Length; i++)
        {
            station += Vector3.Distance(centerline[i - 1], centerline[i]);
            var heading = centerline[Mathf.Min(i + 1, path.Length - 1)] - centerline[i - 1];
            solid[i] = Vector3.Cross(Vector3.up, heading).normalized * wallSide;
            edge[i] = centerline[i] - solid[i] * (PitWallThickness * .5f);
            var front = customLayout.ToSourceSpace(edge[i]);
            var back = customLayout.ToSourceSpace(edge[i] + solid[i] * PitWallThickness);
            float frontGrade = terrain.FinishedSurfaceHeightAt(front.x, front.z);
            float backGrade = terrain.FinishedSurfaceHeightAt(back.x, back.z);
            edge[i].y = Mathf.SmoothStep(edge[0].y, frontGrade, station / gradeBlendLength);
            footing[i] = Mathf.Min(edge[i].y - wallBase, Mathf.Min(frontGrade, backGrade) - .25f);
        }

        SmoothCharlotteWallGrade(edge);
        var concrete = MakeMaterial(new Color32(177, 173, 163, 255));
        AddIndianapolisWall($"Infield perimeter wall Charlotte {name} extension", concrete, edge, solid,
            PitWallThickness, -wallBase, wallHeight, false, footing: footing);
    }
}
