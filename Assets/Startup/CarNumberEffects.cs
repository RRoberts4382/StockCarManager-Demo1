using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class CarNumberEffects : MonoBehaviour
{
    internal const string RendererName = "Race number effects";
    private static readonly Vector2[] OutlineDirections =
    {
        Vector2.right, Vector2.left, Vector2.up, Vector2.down,
        new Vector2(.7071f, .7071f), new Vector2(.7071f, -.7071f),
        new Vector2(-.7071f, .7071f), new Vector2(-.7071f, -.7071f)
    };

    internal readonly struct Layer
    {
        internal readonly Vector2 Offset;
        internal readonly Color32 Color;

        internal Layer(Vector2 offset, Color32 color)
        {
            Offset = offset;
            Color = color;
        }
    }

    private readonly List<CharacterInfo> glyphs = new(4);
    private readonly List<Vector3> points = new();
    private readonly List<Vector2> coordinates = new();
    private readonly List<Color32> colors = new();
    private readonly List<int> triangles = new();
    private TextMesh text;
    private MeshRenderer face;
    private MeshRenderer background;
    private Mesh mesh;
    private Layer[] layers = System.Array.Empty<Layer>();
    private bool outline, shadow, atlasDirty;
    private Color32? outlineColor;
    private Color32? dropShadowColor;

    internal IReadOnlyList<Layer> Layers => layers;
    internal Vector2 Padding { get; private set; }
    internal Color32 ResolvedOutlineColor => outlineColor ?? (Color32)CarNumberFonts.ContrastColor(text.color);

    internal void Bind(TextMesh number, MeshRenderer renderer, bool drawOutline, bool drawShadow, Color32? outlineTint = null, Color32? shadowTint = null)
    {
        text = number;
        face = renderer;
        outline = drawOutline;
        shadow = drawShadow;
        outlineColor = outlineTint;
        dropShadowColor = shadowTint;

        var child = new GameObject(RendererName) { layer = gameObject.layer };
        child.transform.SetParent(transform, false);
        mesh = new Mesh { name = RendererName };
        mesh.MarkDynamic();
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        background = child.AddComponent<MeshRenderer>();
        background.sharedMaterial = face.sharedMaterial;
        background.sortingOrder = face.sortingOrder - 1;
        background.shadowCastingMode = ShadowCastingMode.Off;
        background.receiveShadows = false;
        Rebuild();
    }

    internal void SetProjected(bool projected)
    {
        if (background != null)
            background.enabled = !projected;
    }

    private void OnEnable()
    {
        Font.textureRebuilt += OnAtlasRebuilt;
        atlasDirty = true;
    }

    private void OnDisable() => Font.textureRebuilt -= OnAtlasRebuilt;
    private void OnAtlasRebuilt(Font font)
    {
        if (text != null && text.font == font)
            atlasDirty = true;
    }

    private void LateUpdate()
    {
        if (atlasDirty && text != null)
            Rebuild();
    }

    private void OnDestroy()
    {
        if (mesh != null)
            Destroy(mesh);
    }

    private void Rebuild()
    {
        if (text.font != null)
            text.font.RequestCharactersInTexture(text.text, text.fontSize, text.fontStyle);
        atlasDirty = false;
        if (!TryReadGlyphLine(text, face.localBounds, glyphs, out float units, out Vector2 baseline))
            return;

        float em = text.fontSize * units;
        Color contrast = CarNumberFonts.ContrastColor(text.color);
        int outlineLayers = outline ? OutlineDirections.Length : 0;
        layers = new Layer[outlineLayers + (shadow ? 1 : 0)];
        int index = 0;
        if (shadow)
        {
            Color shadowColor = dropShadowColor ?? (Color32)contrast;
            shadowColor.a = .75f;
            layers[index++] = new Layer(new Vector2(.048f, -.048f) * em, shadowColor);
        }
        if (outline)
        {
            Color32 tint = ResolvedOutlineColor;
            foreach (var direction in OutlineDirections)
                layers[index++] = new Layer(direction * (.024f * em), tint);
        }
        Padding = Vector2.one * ((shadow ? .048f : .024f) * em);

        points.Clear();
        coordinates.Clear();
        colors.Clear();
        triangles.Clear();
        foreach (var layer in layers)
        {
            float pen = baseline.x;
            foreach (var glyph in glyphs)
            {
                var min = new Vector2(pen + glyph.minX * units, baseline.y + glyph.minY * units);
                var max = new Vector2(pen + glyph.maxX * units, baseline.y + glyph.maxY * units);
                pen += glyph.advance * units;
                if (max.x <= min.x || max.y <= min.y)
                    continue;
                int first = points.Count;
                AddVertex(min, glyph.uvBottomLeft);
                AddVertex(new Vector2(min.x, max.y), glyph.uvTopLeft);
                AddVertex(max, glyph.uvTopRight);
                AddVertex(new Vector2(max.x, min.y), glyph.uvBottomRight);
                triangles.Add(first);
                triangles.Add(first + 1);
                triangles.Add(first + 2);
                triangles.Add(first);
                triangles.Add(first + 2);
                triangles.Add(first + 3);

                void AddVertex(Vector2 position, Vector2 uv)
                {
                    position += layer.Offset;
                    points.Add(new Vector3(position.x, position.y, 0f));
                    coordinates.Add(uv);
                    colors.Add(layer.Color);
                }
            }
        }
        mesh.Clear();
        mesh.SetVertices(points);
        mesh.SetUVs(0, coordinates);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
    }

    // Use the same glyph baseline for the flat effects and the number projected over dents.
    internal static bool TryReadGlyphLine(TextMesh text, Bounds line, List<CharacterInfo> glyphs,
        out float units, out Vector2 baseline)
    {
        units = 0f;
        baseline = default;
        if (text.font == null || !TrackPreview.TryGetCarNumberAscent(text, out float ascent))
            return false;

        glyphs.Clear();
        int advance = 0;
        foreach (char character in text.text)
        {
            if (!text.font.GetCharacterInfo(character, out var glyph, text.fontSize, text.fontStyle))
                return false;
            advance += glyph.advance;
            glyphs.Add(glyph);
        }
        if (advance <= 0 || line.size.x <= 0f)
            return false;

        units = line.size.x / advance;
        baseline = new Vector2(line.min.x, line.max.y - ascent * units);
        return true;
    }
}
