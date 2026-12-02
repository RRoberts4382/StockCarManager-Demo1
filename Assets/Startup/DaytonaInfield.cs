using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string DaytonaInfieldAsphalt = "Daytona infield asphalt";
    private const string DaytonaInfieldAsphaltPads = "Daytona infield asphalt pads";

    private void AddDaytonaInfield(IndianapolisTerrainGrid terrain, Material apronAsphalt, bool renderPavement = true)
    {
        var asset = Resources.Load<TextAsset>("Startup/DaytonaGisInfield");
        if (asset == null || apronAsphalt == null)
        {
            Debug.LogError("Daytona GIS infield data or apron material is missing.", this);
            return;
        }

        using var stream = new GZipStream(new MemoryStream(asset.bytes, false), CompressionMode.Decompress);
        using var reader = new BinaryReader(stream);
        const uint splitPavementFormat = 0x31464944;
        const uint asphaltPavementFormat = 0x32464944;
        const uint gradedPavementFormat = 0x33464944;
        uint format = reader.ReadUInt32();
        if (format is not (splitPavementFormat or asphaltPavementFormat or gradedPavementFormat))
            throw new InvalidDataException("Daytona GIS infield data has an invalid header.");

        float waterLevel = reader.ReadSingle();
        var asphaltSurface = ReadSurface(DaytonaInfieldAsphalt, graded: format == gradedPavementFormat);
        var asphaltPads = format == splitPavementFormat ? ReadSurface(DaytonaInfieldAsphaltPads) : default;
        var lakeSurface = ReadSurface("Lake Lloyd", waterLevel);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Daytona GIS infield data contains unexpected trailing bytes.");

        // Fit the asphalt to the adjoining grade, then cut its terrain bed
        // and rebuild the apron and pit verges against the full paved footprint.
        terrain.AddDrapedPavement(asphaltSurface.Vertices, asphaltSurface.Triangles);
        if (format == splitPavementFormat)
            terrain.AddDrapedPavement(asphaltPads.Vertices, asphaltPads.Triangles);
        terrain.BlendPavementEdges();
        if (!renderPavement)
            return;

        var water = MakeMaterial(new Color32(44, 81, 82, 255));
        water.SetFloat("_Smoothness", .82f);
        AddSurface(DaytonaInfieldAsphalt, apronAsphalt, asphaltSurface);
        if (format == splitPavementFormat)
            AddSurface(DaytonaInfieldAsphaltPads, apronAsphalt, asphaltPads);
        AddSurface("Lake Lloyd", water, lakeSurface);

        void AddSurface(string name, Material material, (Vector3[] Vertices, int[] Triangles) surface)
        {
            var vertices = Array.ConvertAll(surface.Vertices, customLayout.ToTrackSpace);
            AddRoadMesh(name, material, vertices, surface.Triangles, castShadows: false);
        }

        (Vector3[] Vertices, int[] Triangles) ReadSurface(string surfaceName, float? fixedHeight = null, bool graded = false)
        {
            // Infield asphalt is tessellated on a subdivision of the terrain's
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
                if (graded)
                {
                    // Runoff against an existing wall follows the original wall-side grade.
                    float targetHeight = reader.ReadSingle();
                    float weight = reader.ReadByte() / 255f;
                    y = Mathf.Lerp(y, targetHeight, weight);
                }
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
