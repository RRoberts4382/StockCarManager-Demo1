using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private static readonly int RvBannerBaseColor = Shader.PropertyToID("_BaseColor");
    private readonly List<OvalRvBanner> ovalRvBanners = new();
    private Transform ovalRvBannerGroup;
    private Mesh ovalRvBannerMesh;
    private Material ovalRvBannerMaterial;

    private sealed class OvalRvBanner
    {
        public MeshRenderer Fabric;
        public TextMesh Number;
        public float Width;
        public float Height;
        public int RosterSeed;
    }

    private void AddTrackFacingRvBanner(string venue, IowaParkingSpace space, Bounds rearPanel, int rosterSeed,
        string fabricName = "RV rear banner")
    {
        float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, space.Center);
        Vector3 trackward = customLayout.Sample(station, out _, out _) - space.Center;
        trackward.y = 0f;
        Vector3 rear = Vector3.ProjectOnPlane(space.Heading * Vector3.back, Vector3.up).normalized;
        if (Vector3.Dot(rear, trackward.normalized) < .65f)
            return;

        if (ovalRvBannerGroup == null)
        {
            ovalRvBannerGroup = CreateObject(venue + " RV rear fan banners", transform).transform;
            ovalRvBannerMaterial = MakeMaterial(Color.white);
            ovalRvBannerMaterial.SetFloat("_Smoothness", .08f);
            ovalRvBannerMesh = BuildOvalRvBannerMesh();
            roadMeshes.Add(ovalRvBannerMesh);
        }

        const float coverage = .75f;
        float height = rearPanel.size.y * coverage;
        float width = rearPanel.size.x - .07f;
        // The rear bounds include the window's outward projection.
        Vector3 center = new Vector3(rearPanel.center.x, rearPanel.max.y - height * .5f, rearPanel.center.z - .009f);
        var banner = CreateObject(fabricName, ovalRvBannerGroup).transform;
        banner.SetLocalPositionAndRotation(space.Center + space.Heading * center, space.Heading);
        var fabric = CreateObject("Fabric", banner);
        fabric.transform.localScale = new Vector3(width, height, 1f);
        fabric.AddComponent<MeshFilter>().sharedMesh = ovalRvBannerMesh;
        var renderer = fabric.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { ovalRvBannerMaterial, ovalRvBannerMaterial };
        renderer.shadowCastingMode = ShadowCastingMode.Off;

        var label = CreateObject("Favorite car number", banner);
        var number = label.AddComponent<TextMesh>();
        number.anchor = TextAnchor.MiddleCenter;
        number.alignment = TextAlignment.Center;
        number.fontSize = 80;
        number.characterSize = 1f;
        ovalRvBanners.Add(new OvalRvBanner
        {
            Fabric = renderer, Number = number, Width = width, Height = height, RosterSeed = rosterSeed
        });
        banner.gameObject.SetActive(false);
    }

    private void ApplyOvalRvBannerNumbers(CarSimulationContext context)
    {
        if (ovalRvBanners.Count == 0)
            return;

        var roster = new List<int>(context.Cars.Count);
        for (int i = 0; i < context.Cars.Count; i++)
        {
            if (context.Cars[i] is { } entry && !string.IsNullOrWhiteSpace(entry.DisplayCarNumber))
                roster.Add(i);
        }
        if (roster.Count == 0)
        {
            ovalRvBannerGroup.gameObject.SetActive(false);
            return;
        }

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
            return;
        var properties = new MaterialPropertyBlock();
        ovalRvBannerGroup.gameObject.SetActive(true);
        foreach (var banner in ovalRvBanners)
        {
            int car = roster[banner.RosterSeed % roster.Count];
            var entry = context.Cars[car];
            (Color HoodAndTrunk, Color RoofAndSides) colors = car < renderedCarPaint.Length ? renderedCarPaint[car]
                : entry.car?.Paint ?? entry.teamPaint ?? TeamLivery(entry.carNumber);
            properties.SetColor(RvBannerBaseColor, colors.RoofAndSides);
            banner.Fabric.SetPropertyBlock(properties, 0);
            properties.SetColor(RvBannerBaseColor, colors.HoodAndTrunk);
            banner.Fabric.SetPropertyBlock(properties, 1);

            TextMesh number = banner.Number;
            var label = number.transform;
            label.parent.gameObject.SetActive(true);
            number.font = font;
            CarNumberFonts.Apply(number, entry.car?.PaintStyle);
            number.text = entry.DisplayCarNumber;
            number.color = CarNumberFonts.ContrastColor(colors.RoofAndSides);
            var renderer = number.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GetCarDecalMaterial(number.font);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Bounds ink = CarNumberInkBounds(number, renderer.localBounds);
            float fit = Mathf.Min((banner.Width - .24f) / Mathf.Max(.01f, ink.size.x),
                banner.Height * .72f / Mathf.Max(.01f, ink.size.y));
            label.localScale = Vector3.one * fit;
            label.localPosition = Vector3.back * .005f - ink.center * fit;
        }
    }

    private static Mesh BuildOvalRvBannerMesh()
    {
        // Two narrow hems share the accent finish around the main fabric panel.
        var vertices = new Vector3[12];
        var values = new[] { -.5f, -.405f, .405f, .5f };
        for (int i = 0; i < 3; i++)
        {
            int vertex = i * 4;
            vertices[vertex] = new Vector3(-.5f, values[i], 0f);
            vertices[vertex + 1] = new Vector3(-.5f, values[i + 1], 0f);
            vertices[vertex + 2] = new Vector3(.5f, values[i + 1], 0f);
            vertices[vertex + 3] = new Vector3(.5f, values[i], 0f);
        }
        var mesh = new Mesh { name = "RV rear fan banner fabric", vertices = vertices, subMeshCount = 2 };
        mesh.SetTriangles(new[] { 4, 5, 6, 4, 6, 7 }, 0, false);
        mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3, 8, 9, 10, 8, 10, 11 }, 1, false);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
