using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class ExorcistPaceCarLettering : MonoBehaviour
{
    private const string Role = "Pace Car";
    private const string LeftDoor = "SCM_door_lf_ok_001";
    private const string RightDoor = "SCM_door_rf_ok_001";
    private const int FontSize = 96;
    private const float EffectPadding = .016f;
    private static readonly int FontAtlas = Shader.PropertyToID("_MainTex");
    private static readonly Vector2 ShadowOffset = new(.007f, -.009f);

    // Outer-door samples in the Camaro's unscaled metre coordinates. Depths are in tenths of a millimetre.
    // The lowest three LODs share one pair of profiles. The upper two use the same profile on both sides.
    private static readonly float[] Along = { -0.660f, -0.610f, -0.550f, -0.470f, -0.390f, -0.290f, -0.190f, -0.155f, -0.120f, -0.090f, 0.000f, 0.090f, 0.190f, 0.290f, 0.390f, 0.470f, 0.550f, 0.610f, 0.660f };
    private static readonly float[] Height = { 0.480f, 0.495f, 0.500f, 0.505f, 0.510f, 0.520f, 0.535f, 0.555f, 0.575f, 0.595f, 0.615f, 0.635f, 0.655f, 0.675f, 0.695f, 0.705f, 0.715f, 0.725f, 0.735f, 0.745f, 0.755f, 0.764f };
    private static readonly int[,] LowLeft =
    {
        { 8895, 8882, 8866, 8844, 8823, 8797, 8770, 8790, 8810, 8828, 8875, 8856, 8834, 8814, 8824, 8831, 8839, 8845, 8850 },
        { 8903, 8890, 8874, 8853, 8832, 8805, 8840, 8861, 8882, 8886, 8866, 8847, 8825, 8824, 8833, 8841, 8849, 8854, 8859 },
        { 8906, 8893, 8877, 8856, 8834, 8808, 8864, 8885, 8889, 8883, 8863, 8844, 8823, 8827, 8836, 8844, 8852, 8857, 8862 },
        { 8909, 8896, 8880, 8859, 8837, 8829, 8888, 8894, 8886, 8880, 8861, 8841, 8820, 8830, 8840, 8847, 8855, 8861, 8865 },
        { 8912, 8899, 8883, 8861, 8840, 8853, 8899, 8891, 8884, 8877, 8858, 8838, 8824, 8833, 8843, 8850, 8858, 8864, 8869 },
        { 8918, 8904, 8888, 8867, 8846, 8901, 8893, 8885, 8878, 8871, 8852, 8833, 8830, 8839, 8849, 8857, 8864, 8870, 8875 },
        { 8926, 8913, 8897, 8876, 8913, 8906, 8884, 8877, 8869, 8863, 8843, 8830, 8839, 8849, 8858, 8866, 8874, 8879, 8884 },
        { 8937, 8924, 8914, 8933, 8916, 8894, 8873, 8865, 8858, 8851, 8834, 8842, 8852, 8861, 8871, 8879, 8886, 8892, 8897 },
        { 8949, 8952, 8939, 8922, 8904, 8883, 8861, 8854, 8846, 8840, 8846, 8855, 8864, 8874, 8884, 8891, 8899, 8905, 8909 },
        { 8951, 8940, 8927, 8910, 8893, 8871, 8850, 8844, 8847, 8850, 8859, 8867, 8877, 8887, 8896, 8904, 8911, 8917, 8922 },
        { 8940, 8929, 8916, 8899, 8882, 8860, 8853, 8856, 8860, 8863, 8871, 8880, 8890, 8899, 8909, 8916, 8924, 8930, 8935 },
        { 8928, 8917, 8905, 8887, 8870, 8856, 8866, 8869, 8872, 8875, 8884, 8893, 8902, 8912, 8921, 8929, 8937, 8942, 8947 },
        { 8917, 8906, 8893, 8876, 8859, 8869, 8878, 8882, 8885, 8888, 8896, 8905, 8915, 8924, 8934, 8941, 8949, 8955, 8960 },
        { 8905, 8895, 8882, 8864, 8872, 8881, 8891, 8894, 8898, 8900, 8909, 8918, 8927, 8937, 8946, 8954, 8962, 8967, 8972 },
        { 8894, 8883, 8870, 8877, 8884, 8894, 8903, 8907, 8910, 8913, 8922, 8930, 8940, 8949, 8959, 8967, 8974, 8980, 8985 },
        { 8888, 8877, 8875, 8883, 8891, 8900, 8910, 8913, 8916, 8919, 8928, 8937, 8946, 8956, 8965, 8973, 8974, 8972, 8970 },
        { 8882, 8876, 8881, 8889, 8897, 8906, 8916, 8919, 8923, 8926, 8934, 8943, 8946, 8942, 8937, 8934, 8931, 8930, 8934 },
        { 8877, 8882, 8888, 8895, 8903, 8913, 8918, 8917, 8916, 8914, 8910, 8907, 8902, 8898, 8894, 8890, 8892, 8896, 8899 },
        { 8884, 8888, 8890, 8887, 8883, 8879, 8875, 8873, 8872, 8871, 8867, 8863, 8859, 8855, 8850, 8852, 8857, 8861, 8864 },
        { 8851, 8849, 8847, 8843, 8840, 8836, 8831, 8830, 8828, 8827, 8823, 8819, 8815, 8811, 8812, 8817, 8822, 8826, 8829 },
        { 8808, 8806, 8803, 8800, 8796, 8792, 8788, 8786, 8785, 8783, 8780, 8776, 8772, 8770, 8777, 8782, 8787, 8791, 8795 },
        { 8768, 8766, 8764, 8760, 8757, 8753, 8748, 8747, 8745, 8744, 8740, 8737, 8732, 8739, 8745, 8751, 8756, 8760, 8763 },
    };
    private static readonly int[,] LowRight =
    {
        { 8856, 8809, 8814, 8820, 8826, 8834, 8842, 8845, 8847, 8850, 8857, 8856, 8854, 8852, 8849, 8847, 8845, 8844, 8843 },
        { 8864, 8829, 8834, 8840, 8846, 8854, 8862, 8865, 8868, 8870, 8869, 8867, 8864, 8862, 8860, 8858, 8856, 8854, 8853 },
        { 8857, 8836, 8841, 8847, 8853, 8861, 8869, 8871, 8874, 8875, 8873, 8870, 8868, 8865, 8863, 8861, 8859, 8858, 8856 },
        { 8839, 8843, 8847, 8854, 8860, 8868, 8875, 8878, 8879, 8878, 8876, 8874, 8871, 8869, 8866, 8865, 8863, 8861, 8860 },
        { 8845, 8849, 8854, 8860, 8866, 8874, 8882, 8883, 8882, 8882, 8879, 8877, 8875, 8872, 8870, 8868, 8866, 8865, 8863 },
        { 8859, 8863, 8867, 8874, 8880, 8888, 8891, 8890, 8889, 8889, 8886, 8884, 8882, 8879, 8877, 8875, 8873, 8871, 8870 },
        { 8879, 8883, 8887, 8894, 8900, 8904, 8901, 8900, 8900, 8899, 8897, 8895, 8892, 8890, 8887, 8885, 8883, 8882, 8881 },
        { 8906, 8910, 8914, 8920, 8920, 8918, 8915, 8914, 8913, 8913, 8911, 8908, 8906, 8903, 8901, 8899, 8897, 8896, 8894 },
        { 8932, 8936, 8938, 8936, 8934, 8931, 8929, 8928, 8927, 8927, 8924, 8922, 8920, 8917, 8915, 8913, 8911, 8910, 8908 },
        { 8954, 8953, 8952, 8950, 8948, 8945, 8943, 8942, 8941, 8940, 8938, 8936, 8934, 8931, 8929, 8927, 8925, 8923, 8922 },
        { 8945, 8949, 8954, 8960, 8962, 8959, 8957, 8956, 8955, 8954, 8952, 8950, 8947, 8945, 8943, 8941, 8939, 8937, 8936 },
        { 8931, 8935, 8939, 8946, 8952, 8960, 8967, 8970, 8969, 8968, 8966, 8964, 8961, 8959, 8956, 8954, 8953, 8951, 8950 },
        { 8917, 8920, 8925, 8931, 8938, 8945, 8953, 8956, 8959, 8961, 8968, 8975, 8975, 8973, 8970, 8968, 8966, 8965, 8964 },
        { 8902, 8906, 8911, 8917, 8923, 8931, 8939, 8942, 8945, 8947, 8954, 8961, 8969, 8977, 8984, 8982, 8980, 8979, 8977 },
        { 8888, 8892, 8897, 8903, 8909, 8917, 8925, 8928, 8930, 8933, 8940, 8947, 8955, 8962, 8970, 8976, 8983, 8987, 8991 },
        { 8881, 8885, 8890, 8896, 8902, 8910, 8918, 8921, 8923, 8926, 8933, 8940, 8947, 8955, 8963, 8969, 8976, 8973, 8970 },
        { 8874, 8878, 8883, 8889, 8895, 8903, 8911, 8913, 8916, 8919, 8926, 8933, 8940, 8948, 8942, 8937, 8932, 8931, 8934 },
        { 8867, 8871, 8875, 8882, 8888, 8896, 8904, 8906, 8909, 8911, 8918, 8916, 8909, 8903, 8897, 8892, 8892, 8896, 8900 },
        { 8860, 8864, 8868, 8875, 8881, 8889, 8888, 8886, 8884, 8882, 8876, 8871, 8864, 8858, 8852, 8852, 8858, 8862, 8865 },
        { 8853, 8857, 8861, 8861, 8856, 8849, 8843, 8841, 8839, 8837, 8831, 8825, 8819, 8813, 8812, 8818, 8823, 8827, 8831 },
        { 8827, 8824, 8820, 8815, 8810, 8804, 8798, 8796, 8794, 8792, 8786, 8780, 8774, 8771, 8778, 8783, 8789, 8793, 8796 },
        { 8787, 8784, 8780, 8775, 8770, 8764, 8757, 8755, 8753, 8751, 8745, 8740, 8733, 8740, 8747, 8752, 8758, 8762, 8765 },
    };
    private static readonly int[,] High =
    {
        { 8904, 8901, 8897, 8888, 8877, 8859, 8844, 8842, 8840, 8838, 8836, 8832, 8829, 8829, 8837, 8848, 8859, 8870, 8885 },
        { 8914, 8912, 8909, 8903, 8895, 8882, 8871, 8870, 8868, 8866, 8863, 8860, 8857, 8858, 8864, 8871, 8882, 8891, 8903 },
        { 8917, 8915, 8912, 8906, 8900, 8888, 8879, 8877, 8875, 8874, 8871, 8868, 8865, 8866, 8872, 8879, 8890, 8897, 8909 },
        { 8920, 8918, 8915, 8910, 8903, 8894, 8886, 8884, 8882, 8881, 8878, 8876, 8873, 8874, 8880, 8886, 8897, 8904, 8914 },
        { 8923, 8921, 8918, 8913, 8907, 8899, 8891, 8889, 8887, 8886, 8885, 8883, 8881, 8882, 8888, 8894, 8904, 8910, 8918 },
        { 8927, 8926, 8923, 8919, 8912, 8908, 8902, 8900, 8899, 8898, 8898, 8897, 8896, 8898, 8904, 8910, 8917, 8922, 8927 },
        { 8932, 8931, 8930, 8927, 8923, 8919, 8916, 8916, 8915, 8915, 8914, 8914, 8915, 8916, 8922, 8926, 8933, 8937, 8941 },
        { 8938, 8937, 8936, 8933, 8932, 8929, 8929, 8929, 8930, 8930, 8930, 8932, 8935, 8938, 8944, 8948, 8953, 8956, 8958 },
        { 8945, 8944, 8942, 8941, 8939, 8939, 8940, 8940, 8941, 8941, 8944, 8946, 8950, 8953, 8958, 8963, 8967, 8969, 8972 },
        { 8947, 8945, 8944, 8943, 8942, 8944, 8946, 8946, 8947, 8949, 8953, 8955, 8961, 8965, 8971, 8976, 8980, 8983, 8984 },
        { 8947, 8946, 8945, 8945, 8946, 8948, 8952, 8953, 8955, 8956, 8959, 8964, 8968, 8973, 8978, 8982, 8988, 8991, 8993 },
        { 8945, 8944, 8943, 8942, 8945, 8947, 8951, 8954, 8955, 8957, 8960, 8966, 8971, 8978, 8984, 8989, 8994, 8998, 9001 },
        { 8939, 8938, 8936, 8938, 8941, 8944, 8950, 8953, 8955, 8957, 8962, 8968, 8973, 8979, 8983, 8988, 8992, 8996, 9000 },
        { 8931, 8931, 8931, 8933, 8934, 8938, 8942, 8944, 8946, 8947, 8952, 8956, 8963, 8969, 8975, 8981, 8986, 8990, 8994 },
        { 8914, 8913, 8914, 8916, 8917, 8923, 8928, 8929, 8931, 8934, 8940, 8945, 8952, 8959, 8964, 8966, 8970, 8972, 8975 },
        { 8906, 8904, 8905, 8907, 8909, 8915, 8920, 8922, 8925, 8927, 8933, 8936, 8938, 8941, 8946, 8948, 8953, 8956, 8959 },
        { 8897, 8895, 8895, 8898, 8901, 8907, 8909, 8910, 8910, 8911, 8913, 8916, 8919, 8923, 8928, 8931, 8937, 8940, 8943 },
        { 8883, 8885, 8885, 8884, 8885, 8886, 8888, 8889, 8890, 8890, 8893, 8896, 8899, 8904, 8910, 8915, 8920, 8922, 8924 },
        { 8866, 8865, 8863, 8862, 8862, 8864, 8866, 8868, 8869, 8870, 8873, 8876, 8880, 8885, 8887, 8891, 8893, 8895, 8898 },
        { 8846, 8842, 8840, 8840, 8840, 8843, 8845, 8847, 8848, 8849, 8851, 8851, 8853, 8855, 8858, 8863, 8865, 8869, 8872 },
        { 8823, 8820, 8818, 8818, 8818, 8819, 8818, 8818, 8818, 8818, 8819, 8819, 8822, 8825, 8829, 8834, 8838, 8842, 8845 },
        { 8798, 8797, 8795, 8792, 8790, 8789, 8788, 8788, 8788, 8789, 8791, 8791, 8795, 8798, 8803, 8807, 8812, 8815, 8818 },
    };
    // High detail clearance = 0.0027f. Low detail clearance = 0.0045f.

    private sealed class DoorInk
    {
        internal Mesh Mesh;
        internal TrackBodyDamageSurface.NumberVertex[,] Grid;
    }

    private readonly List<DoorInk> doors = new(4);
    private readonly List<TrackBodyDamageSurface.NumberVertex> polygon = new(8);
    private readonly List<TrackBodyDamageSurface.NumberVertex> clip = new(8);
    private readonly List<CharacterInfo> glyphs = new();
    private readonly List<Vector3> points = new();
    private readonly List<Vector2> uvs = new();
    private readonly List<Vector4> glyphBounds = new();
    private readonly List<Vector2> shadowOffsets = new();
    private readonly List<int> triangles = new();
    private Font font;
    private Material material;
    private string trackName;
    private bool atlasDirty;

    internal static void Add(Transform car, string trackName, int layer)
    {
        if (!car.TryGetComponent<LODGroup>(out var lodGroup) || lodGroup.lodCount != 5 ||
            car.TryGetComponent<ExorcistPaceCarLettering>(out _))
            return;

        var font = Resources.Load<Font>("Fonts/EncodeSansExpanded-Black");
        var shader = Resources.Load<Shader>("Startup/PaceCarDoorLettering");
        if (font == null || shader == null)
            return;

        var lettering = car.gameObject.AddComponent<ExorcistPaceCarLettering>();
        lettering.font = font;
        lettering.material = new Material(shader) { name = "Pace car door lettering" };
        lettering.trackName = trackName?.Replace('\r', ' ').Replace('\n', ' ').Trim() ?? string.Empty;
        lettering.AddDoors(lodGroup, layer);
        lettering.Rebuild();
    }

    private void AddDoors(LODGroup group, int layer)
    {
        var lods = group.GetLODs();
        var shared = new Dictionary<(string Door, bool HighDetail), Mesh>();
        for (int level = 0; level < lods.Length; level++)
        {
            var renderers = new List<Renderer>(lods[level].renderers);
            bool highDetail = level < 2;
            foreach (var door in lods[level].renderers)
            {
                if (door == null || (door.name != LeftDoor && door.name != RightDoor))
                    continue;

                var key = (door.name, highDetail);
                string label = door.name == LeftDoor ? "Left door lettering" : "Right door lettering";
                if (!shared.TryGetValue(key, out var mesh))
                {
                    float side = Mathf.Sign(transform.InverseTransformPoint(door.bounds.center).x);
                    int[,] depth = highDetail ? High : door.name == LeftDoor ? LowLeft : LowRight;
                    mesh = CreateDoorMesh(label, side, depth, highDetail ? .0027f : .0045f);
                    shared.Add(key, mesh);
                }

                var decal = new GameObject($"{label} (LOD {lods.Length - level})") { layer = layer };
                decal.transform.SetParent(transform, false);
                decal.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = decal.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderers.Add(renderer);
            }
            lods[level].renderers = renderers.ToArray();
        }

        group.SetLODs(lods);
    }

    private Mesh CreateDoorMesh(string label, float side, int[,] depth, float clearance)
    {
        var mesh = new Mesh { name = label };
        var grid = new TrackBodyDamageSurface.NumberVertex[Height.Length, Along.Length];
        for (int row = 0; row < Height.Length; row++)
        {
            for (int column = 0; column < Along.Length; column++)
            {
                var point = new Vector3(side * (depth[row, column] * .0001f + clearance), Height[row], Along[column]);
                grid[row, column] = new TrackBodyDamageSurface.NumberVertex(new Vector2(side * point.z, point.y), point);
            }
        }
        doors.Add(new DoorInk { Mesh = mesh, Grid = grid });
        return mesh;
    }

    private void OnEnable()
    {
        Font.textureRebuilt += OnAtlasRebuilt;
        atlasDirty = true;
    }

    private void OnDisable() => Font.textureRebuilt -= OnAtlasRebuilt;

    private void OnAtlasRebuilt(Font changedFont)
    {
        if (changedFont == font)
            atlasDirty = true;
    }

    private void LateUpdate()
    {
        if (atlasDirty && font != null)
            Rebuild();
    }

    private void Rebuild()
    {
        font.RequestCharactersInTexture(trackName + Role + "?", FontSize);
        material.SetTexture(FontAtlas, font.material.mainTexture);
        foreach (var door in doors)
        {
            points.Clear();
            uvs.Clear();
            glyphBounds.Clear();
            shadowOffsets.Clear();
            triangles.Clear();

            AddLine(door.Grid, trackName, .698f, .114f, 1.27f, 1.28f);
            AddLine(door.Grid, Role, trackName.Length > 0 ? .556f : .625f, .102f, .95f, 1.23f);
            door.Mesh.Clear();
            door.Mesh.SetVertices(points);
            door.Mesh.SetUVs(0, uvs);
            door.Mesh.SetUVs(1, glyphBounds);
            door.Mesh.SetUVs(2, shadowOffsets);
            door.Mesh.SetTriangles(triangles, 0);
        }
        atlasDirty = false;
    }

    private void AddLine(TrackBodyDamageSurface.NumberVertex[,] grid, string text, float centerY,
        float lineHeight, float lineWidth, float stretch)
    {
        glyphs.Clear();
        int left = int.MaxValue;
        int right = int.MinValue;
        int bottom = int.MaxValue;
        int top = int.MinValue;
        int advance = 0;
        foreach (char character in text)
        {
            if (!font.GetCharacterInfo(character, out var glyph, FontSize))
                font.GetCharacterInfo('?', out glyph, FontSize);

            glyphs.Add(glyph);
            if (glyph.maxX > glyph.minX && glyph.maxY > glyph.minY)
            {
                left = Mathf.Min(left, advance + glyph.minX);
                right = Mathf.Max(right, advance + glyph.maxX);
                bottom = Mathf.Min(bottom, glyph.minY);
                top = Mathf.Max(top, glyph.maxY);
            }
            advance += glyph.advance;
        }
        if (right <= left || top <= bottom)
            return;

        float widthScale = lineWidth / (right - left);
        float scaleY = Mathf.Min(widthScale, lineHeight / (top - bottom));
        float scaleX = Mathf.Min(widthScale, scaleY * stretch);
        float pen = -(left + right) * .5f * scaleX;
        float baseline = centerY - (bottom + top) * .5f * scaleY;
        foreach (var glyph in glyphs)
        {
            if (glyph.maxX > glyph.minX && glyph.maxY > glyph.minY)
            {
                var min = new Vector2(pen + glyph.minX * scaleX, baseline + glyph.minY * scaleY);
                var max = new Vector2(pen + glyph.maxX * scaleX, baseline + glyph.maxY * scaleY);
                ProjectGlyph(grid, glyph, min, max);
            }
            pen += glyph.advance * scaleX;
        }
    }

    private void ProjectGlyph(TrackBodyDamageSurface.NumberVertex[,] grid, CharacterInfo glyph, Vector2 min, Vector2 max)
    {
        var padding = Vector2.one * EffectPadding;
        var paddedMin = min - padding;
        var paddedMax = max + padding;
        var atlasMin = Vector2.Min(glyph.uvBottomLeft, glyph.uvTopRight);
        var atlasMax = Vector2.Max(glyph.uvBottomLeft, glyph.uvTopRight);
        var bounds = new Vector4(atlasMin.x, atlasMin.y, atlasMax.x, atlasMax.y);
        var horizontal = glyph.uvBottomRight - glyph.uvBottomLeft;
        var vertical = glyph.uvTopLeft - glyph.uvBottomLeft;
        var size = max - min;
        var shadow = horizontal * (ShadowOffset.x / size.x) + vertical * (ShadowOffset.y / size.y);
        for (int row = 0; row < Height.Length - 1; row++)
        {
            if (Height[row + 1] < paddedMin.y || Height[row] > paddedMax.y)
                continue;

            for (int column = 0; column < Along.Length - 1; column++)
            {
                var a = grid[row, column];
                var b = grid[row + 1, column];
                var c = grid[row + 1, column + 1];
                var d = grid[row, column + 1];
                bool increasing = a.Ink.x < d.Ink.x;
                if (Mathf.Max(a.Ink.x, d.Ink.x) < paddedMin.x || Mathf.Min(a.Ink.x, d.Ink.x) > paddedMax.x)
                    continue;

                AddTriangle(a, increasing ? b : c, increasing ? c : b);
                AddTriangle(a, increasing ? c : d, increasing ? d : c);
            }
        }

        void AddTriangle(TrackBodyDamageSurface.NumberVertex a, TrackBodyDamageSurface.NumberVertex b,
            TrackBodyDamageSurface.NumberVertex c)
        {
            polygon.Clear();
            polygon.Add(a);
            polygon.Add(b);
            polygon.Add(c);
            TrackBodyDamageSurface.ClipNumberPolygon(polygon, clip, paddedMin, paddedMax);
            if (polygon.Count < 3)
                return;

            int start = points.Count;
            foreach (var vertex in polygon)
            {
                float u = (vertex.Ink.x - min.x) / size.x;
                float v = (vertex.Ink.y - min.y) / size.y;
                points.Add(vertex.Point);
                uvs.Add(glyph.uvBottomLeft + horizontal * u + vertical * v);
                glyphBounds.Add(bounds);
                shadowOffsets.Add(shadow);
            }
            for (int index = 1; index + 1 < polygon.Count; index++)
            {
                triangles.Add(start);
                triangles.Add(start + index);
                triangles.Add(start + index + 1);
            }
        }
    }

    private void OnDestroy()
    {
        foreach (var door in doors)
            Destroy(door.Mesh);
        if (material != null)
            Destroy(material);
    }
}
