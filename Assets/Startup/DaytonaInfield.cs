using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string DaytonaInfieldAsphalt = "Daytona infield asphalt";
    private const string DaytonaInfieldConcrete = "Daytona infield concrete";

    private void AddDaytonaInfield(IndianapolisTerrainGrid terrain, Material apronAsphalt)
    {
        var asset = Resources.Load<TextAsset>("Startup/DaytonaGisInfield");
        if (asset == null || apronAsphalt == null)
        {
            Debug.LogError("Daytona GIS infield data or apron material is missing.", this);
            return;
        }

        using var stream = new GZipStream(new MemoryStream(asset.bytes, false), CompressionMode.Decompress);
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt32() != 0x31464944)
            throw new InvalidDataException("Daytona GIS infield data has an invalid header.");

        float waterLevel = reader.ReadSingle();
        var concrete = MakeMaterial(new Color32(126, 128, 122, 255));
        concrete.SetFloat("_Smoothness", .18f);
        var water = MakeMaterial(new Color32(44, 81, 82, 255));
        water.SetFloat("_Smoothness", .82f);

        var asphaltSurface = ReadSurface(DaytonaInfieldAsphalt);
        var concreteSurface = ReadSurface(DaytonaInfieldConcrete);
        var lakeSurface = ReadSurface("Lake Lloyd", waterLevel);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Daytona GIS infield data contains unexpected trailing bytes.");

        // Fit both surfaces to the same starting grade, then cut their terrain bed
        // and rebuild the apron and pit verges against the full paved footprint.
        terrain.AddDrapedPavement(asphaltSurface.Vertices, asphaltSurface.Triangles);
        terrain.AddDrapedPavement(concreteSurface.Vertices, concreteSurface.Triangles);
        terrain.BlendPavementEdges();

        AddSurface(DaytonaInfieldAsphalt, apronAsphalt, asphaltSurface);
        AddSurface(DaytonaInfieldConcrete, concrete, concreteSurface);
        AddSurface("Lake Lloyd", water, lakeSurface);

        void AddSurface(string name, Material material, (Vector3[] Vertices, int[] Triangles) surface)
        {
            var vertices = Array.ConvertAll(surface.Vertices, customLayout.ToTrackSpace);
            AddRoadMesh(name, material, vertices, surface.Triangles, castShadows: false);
        }

        (Vector3[] Vertices, int[] Triangles) ReadSurface(string surfaceName, float? fixedHeight = null)
        {
            // Asphalt and concrete are tessellated on a subdivision of the terrain's
            // triangles so their edges follow the same grade without grass showing through.
            const float pavementLift = .035f;
            int vertexCount = reader.ReadInt32();
            int indexCount = reader.ReadInt32();
            if (vertexCount is < 3 or > 1000000 || indexCount is < 3 or > 6000000 || indexCount % 3 != 0)
                throw new InvalidDataException($"Daytona GIS infield has an invalid mesh size for {surfaceName}.");

            var vertices = new Vector3[vertexCount];
            for (int i = 0; i < vertices.Length; i++)
            {
                float x = reader.ReadSingle();
                float z = reader.ReadSingle();
                float y = fixedHeight ?? terrain.BlendRoadGrade(new Vector2(x, z),
                    terrain.HeightAt(x, z) + pavementLift, underlap: .004f, maxGradeCut: pavementLift - .008f);
                vertices[i] = new Vector3(x, y, z);
            }

            var triangles = new int[indexCount];
            for (int i = 0; i < triangles.Length; i++)
            {
                int index = reader.ReadInt32();
                if ((uint)index >= (uint)vertexCount)
                    throw new InvalidDataException($"Daytona GIS infield has an invalid mesh index for {surfaceName}.");
                triangles[i] = index;
            }
            return (vertices, triangles);
        }
    }
}
