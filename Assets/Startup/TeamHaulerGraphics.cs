using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private Material teamWrapMaterial;
    private Font teamWordFont, teamNumberFont;

    private void BuildTeamHaulerGraphics(TeamHauler hauler, SessionCarResult entry, SponsorBrand sponsor,
        Color primary, Color secondary, Color trim)
    {
        if (teamWrapMaterial == null)
        {
            var shader = Resources.Load<Shader>("Startup/TeamHaulerWrap");
            if (shader == null) return;
            teamWrapMaterial = new Material(shader) { name = "Team hauler printed graphics" };
            materials.Add(teamWrapMaterial);
        }
        Font fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        teamWordFont ??= Resources.Load<Font>("Fonts/EncodeSansExpanded-Black") ?? fallback;
        teamNumberFont ??= Resources.Load<Font>("Fonts/RacingSansOne-Regular") ?? fallback;
        var graphics = CreateObject("Trailer team graphics", hauler.Trailer).transform;
        hauler.Graphics = graphics;
        Color dark = Color.Lerp(Color.black, primary, .27f);
        Color white = new Color32(255, 247, 233, 255);
        Color accentInk = trim.grayscale > .48f ? trim : white;
        string sponsorName = sponsor?.Name.ToUpperInvariant();
        Texture carArt = null;
        if (hauler.GraphicsLayout == 2 && hauler.LiftCar != null &&
            SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
        {
            hauler.CarArtwork = new CarThumbnails(256);
            carArt = hauler.CarArtwork.Get(entry.car, sponsor == null ? System.Array.Empty<string>() : new[] { sponsor.Id },
                transparentBackground: true, retainOrbitScene: false, displayNumber: entry.carNumber,
                track: definition, displayNumberText: entry.DisplayCarNumber, lowerCamera: true);
        }

        var panel = new PrintedPanels();
        for (int side = -1; side < 2; side += 2)
        {
            var rotation = Quaternion.Euler(0f, -90f * side, 0f);
            Vector3 Location(float station, float height, float offset) => new Vector3(side * (1.295f + offset), height, station);

            void Panel(Color color, float depth, params Vector2[] points) => panel.Add(side, depth, color, points);
            void Text(string value, float station, float height, float width, float textHeight, Color color, Font font) =>
                AddHaulerText(graphics, value, Location(station, height, .019f), rotation, width, textHeight, color, font);
            void Image(string name, Texture texture, float station, float height, float width, float imageHeight) =>
                AddHaulerImage(hauler, name, texture, Location(station, height, .013f), rotation, width, imageHeight);

            if (hauler.GraphicsLayout == 0)
            {
                Panel(dark, .003f, new(.50f, 1.58f), new(15.81f, 1.58f), new(15.23f, 2.19f), new(2.88f, 2.19f));
                Panel(trim, .003f, new(.48f, 2.23f), new(10.95f, 2.23f), new(12.65f, 3.81f), new(1.11f, 3.81f));
                Panel(secondary, .006f, new(.64f, 2.30f), new(10.93f, 2.30f), new(12.44f, 3.74f), new(1.17f, 3.74f));
                Panel(trim, .007f, new(1.03f, 1.66f), new(13.71f, 1.66f), new(15.51f, 1.99f), new(13.54f, 1.77f), new(1.60f, 1.77f));
                Image("Side sponsor logo", sponsor?.Logo, 1.89f, 3.01f, 1.44f, 1.44f);
                Text(sponsorName, 6.98f, 3.02f, 8.10f, 1.05f, accentInk, teamWordFont);
                Text(entry.DisplayCarNumber, 13.78f, 2.94f, 3.13f, 1.54f, white, teamNumberFont);
            }
            else if (hauler.GraphicsLayout == 1)
            {
                Panel(trim, .003f, new(.51f, 1.57f), new(3.95f, 1.57f), new(7.57f, 3.92f), new(.51f, 3.92f));
                Panel(dark, .003f, new(4.44f, 1.58f), new(15.86f, 1.58f), new(15.86f, 2.46f), new(10.11f, 2.61f), new(8.40f, 3.92f));
                Panel(secondary, .007f, new(4.21f, 1.58f), new(4.75f, 1.58f), new(8.40f, 3.92f), new(7.84f, 3.92f));
                Panel(secondary, .004f, new(8.90f, 3.59f), new(15.89f, 3.59f), new(15.89f, 3.90f), new(8.51f, 3.90f));
                Panel(trim, .007f, new(6.77f, 1.77f), new(15.83f, 1.77f), new(15.83f, 1.89f), new(7.49f, 1.89f));
                Text(entry.DisplayCarNumber, 2.82f, 2.75f, 3.35f, 1.72f, dark, teamNumberFont);
                Image("Side sponsor logo", sponsor?.Logo, 8.33f, 2.80f, 1.45f, 1.45f);
                Text(sponsorName, 12.36f, 2.80f, 6.28f, .82f, white, teamWordFont);
            }
            else
            {
                Panel(dark, .003f, new(1.28f, 1.56f), new(14.88f, 1.56f), new(15.81f, 2.17f),
                    new(15.81f, 3.42f), new(12.32f, 3.92f), new(2.31f, 3.92f));
                Panel(secondary, .004f, new(2.30f, 1.57f), new(7.54f, 1.57f), new(14.96f, 3.91f), new(9.52f, 3.91f));
                Panel(primary, .006f, new(1.51f, 1.69f), new(4.53f, 1.69f), new(12.49f, 3.83f), new(9.53f, 3.83f));
                Panel(trim, .008f, new(3.56f, 1.69f), new(3.86f, 1.69f), new(11.29f, 3.83f), new(10.99f, 3.83f));
                Panel(trim, .008f, new(10.39f, 1.76f), new(15.54f, 1.76f), new(15.72f, 1.85f), new(10.63f, 1.85f));
                Image("Side sponsor logo", sponsor?.Logo, 13.12f, 3.40f, .97f, .97f);
                if (carArt != null)
                    Image("Matching team car artwork", carArt, 6.89f, 2.71f, 7.70f, 2.26f);
                int split = sponsorName?.LastIndexOf(' ') ?? -1;
                if (split > 0)
                {
                    Text(sponsorName[..split], 13.11f, 2.70f, 4.05f, .53f, white, teamWordFont);
                    Text(sponsorName[(split + 1)..], 13.11f, 2.13f, 4.69f, .57f, white, teamWordFont);
                }
                else
                    Text(sponsorName, 13.11f, 2.49f, 4.69f, .74f, white, teamWordFont);
                Text(entry.DisplayCarNumber, 1.98f, 2.89f, 2.65f, 1.45f, white, teamNumberFont);
            }
        }

        AddHaulerMesh(hauler, "Trailer side wrap", panel.Mesh, teamWrapMaterial);
        var roof = Quaternion.Euler(90, 0, 0);
        const float roofHeight = 4.113f;
        AddHaulerText(graphics, entry.DisplayCarNumber, new Vector3(0, roofHeight, 13.98f), roof,
            2.17f, 2.4f, white, teamNumberFont);
        AddHaulerImage(hauler, "Roof sponsor logo", sponsor?.Logo, new Vector3(0, roofHeight, 9.98f), roof, 2.22f, 2.22f);
        AddHaulerText(graphics, sponsorName, new Vector3(0, roofHeight, 5.08f),
            roof * Quaternion.Euler(0, 0, 90), 6.23f, 1.82f, white, teamWordFont);
        var lod = graphics.gameObject.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(.036f, graphics.GetComponentsInChildren<Renderer>()) });
        lod.RecalculateBounds();
    }

    private static void AddHaulerText(Transform parent, string value, Vector3 position, Quaternion rotation,
        float width, float height, Color color, Font font)
    {
        if (string.IsNullOrWhiteSpace(value) || font == null) return;
        var item = CreateObject(value, parent).transform;
        var text = item.gameObject.AddComponent<TextMesh>();
        text.text = value;
        text.font = font;
        text.fontSize = 70;
        text.characterSize = .1f;
        text.anchor = TextAnchor.MiddleCenter;
        text.color = color;
        var face = item.GetComponent<MeshRenderer>();
        face.sharedMaterial = GetCarDecalMaterial(font);
        face.shadowCastingMode = ShadowCastingMode.Off;
        face.receiveShadows = false;
        Bounds ink = CarNumberInkBounds(text, face.localBounds);
        float fit = Mathf.Min(width / Mathf.Max(.001f, ink.size.x), height / Mathf.Max(.001f, ink.size.y));
        item.localScale = Vector3.one * fit;
        item.SetLocalPositionAndRotation(position - rotation * (ink.center * fit), rotation);
        item.gameObject.AddComponent<CarNumberEffects>().Bind(text, face, true, true,
            CarNumberFonts.ContrastColor(color), new Color32(12, 15, 20, 235));
    }

    private void AddHaulerImage(TeamHauler hauler, string name, Texture image, Vector3 center, Quaternion rotation,
        float width, float height)
    {
        if (image == null) return;
        float aspect = (float)image.width / image.height;
        width = Mathf.Min(width, height * aspect);
        height = Mathf.Min(height, width / aspect);
        var mesh = new Mesh { name = name };
        mesh.vertices = new[] { new Vector3(-width, -height) * .5f, new Vector3(width, -height) * .5f,
            new Vector3(width, height) * .5f, new Vector3(-width, height) * .5f };
        mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
        mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        var renderer = AddHaulerMesh(hauler, name, mesh, teamWrapMaterial);
        renderer.transform.SetLocalPositionAndRotation(center, rotation);
        var block = new MaterialPropertyBlock();
        block.SetTexture("_MainTex", image);
        renderer.SetPropertyBlock(block);
    }

    private static MeshRenderer AddHaulerMesh(TeamHauler hauler, string name, Mesh mesh, Material material)
    {
        var obj = CreateObject(name, hauler.Graphics);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        hauler.ArtworkResources.Add(mesh);
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    private sealed class PrintedPanels
    {
        private readonly List<Vector3> vertices = new();
        private readonly List<Color> colors = new();
        private readonly List<Vector3> normals = new();
        private readonly List<int> indices = new();

        internal void Add(int side, float depth, Color color, Vector2[] points)
        {
            int start = vertices.Count;
            foreach (var point in points)
            {
                vertices.Add(new Vector3(side * (1.295f + depth), point.y, point.x));
                colors.Add(color);
                normals.Add(Vector3.right * side);
            }
            for (int i = 1; i + 1 < points.Length; i++)
            {
                indices.Add(start);
                indices.Add(start + i);
                indices.Add(start + i + 1);
            }
        }

        internal Mesh Mesh
        {
            get
            {
                var mesh = new Mesh { name = "Team hauler printed panels" };
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetNormals(normals);
                mesh.SetTriangles(indices, 0);
                return mesh;
            }
        }
    }
}
