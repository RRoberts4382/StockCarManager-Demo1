using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed partial class TrackPreview
{
    private const int CharlotteVideoWidth = 600;
    private const int CharlotteVideoHeight = 231;
    private const double CharlotteVideoFrameInterval = 1d / 15d;
    private static readonly int CharlotteVideoBaseMap = Shader.PropertyToID("_BaseMap");
    private readonly Plane[] charlotteVideoVisibilityFrustum = new Plane[6];
    private Camera charlotteVideoCamera;
    private RenderTexture charlotteVideoTexture;
    private UniversalRenderPipeline.SingleCameraRequest charlotteVideoRequest;
    private readonly List<MeshRenderer> trackVideoFaces = new();
    private Material trackVideoPicture;
    private int charlotteVideoShot = -1;
    private double nextCharlotteVideoFrame;
    private int trackVideoWidth, trackVideoHeight;
    private string trackVideoVenue;

    [Serializable]
    private sealed class CharlotteVideoLayout
    {
        public CharlotteVideoSite screen;
    }

    [Serializable]
    private sealed class CharlotteVideoSite
    {
        public Vector3 position, outward;
        public float width, height, leftSupportBase, rightSupportBase;
        public string name;
    }

    private void AddCharlottePrototypeVideoScreen()
    {
        var placement = Resources.Load<TextAsset>("Startup/CharlottePrototypeVideoScreen");
        var site = placement == null ? null : JsonUtility.FromJson<CharlotteVideoLayout>(placement.text)?.screen;
        AddTrackVideoScreen(site, "Charlotte", CharlotteVideoWidth, CharlotteVideoHeight);
    }

    private void AddTrackVideoScreen(CharlotteVideoSite site, string venue, int width, int height)
    {
        var shader = Resources.Load<Shader>("Startup/TrackVideoScreen");
        if (site == null || shader == null)
        {
            Debug.LogError($"{venue} GIS prototype video screen is missing its placement data or shader.", this);
            return;
        }

        Vector3 outward = Vector3.ProjectOnPlane(site.outward, Vector3.up);
        if (site.width <= 0f || site.height <= 0f || outward.sqrMagnitude < .01f)
        {
            Debug.LogError($"{venue} GIS prototype video screen has invalid placement data.", this);
            return;
        }

        trackVideoVenue = venue;
        trackVideoWidth = width;
        trackVideoHeight = height;
        var screen = CreateObject(site.name ?? $"{venue} backstretch video board", transform).transform;
        Vector3 center = customLayout.ToTrackSpace(site.position);
        screen.SetLocalPositionAndRotation(center, Quaternion.LookRotation(-outward));

        float halfWidth = site.width * .5f;
        float halfHeight = site.height * .5f;
        var steel = MakeMaterial(new Color32(38, 44, 51, 255));
        var concrete = MakeMaterial(new Color32(142, 140, 130, 255));
        Box("Video board housing", screen, new Vector3(0f, 0f, -.6325f),
            new Vector3(site.width + .8f, site.height + .8f, 1.235f), steel);
        AddSupport(-site.width * .30f, site.leftSupportBase);
        AddSupport(site.width * .30f, site.rightSupportBase);

        var mesh = new Mesh
        {
            name = $"{venue} backstretch display face",
            vertices = new[]
            {
                new Vector3(-halfWidth, -halfHeight, 0f),
                new Vector3(halfWidth, -halfHeight, 0f),
                new Vector3(halfWidth, halfHeight, 0f),
                new Vector3(-halfWidth, halfHeight, 0f)
            },
            triangles = new[] { 0, 1, 2, 0, 2, 3 },
            // A spectator in front looks along -Z, so local +X is the left edge of the picture.
            uv = new[] { Vector2.right, Vector2.zero, Vector2.up, Vector2.one }
        };
        mesh.RecalculateBounds();
        roadMeshes.Add(mesh);
        if (trackVideoPicture == null)
        {
            trackVideoPicture = new Material(shader) { name = $"{venue} live Leader camera picture" };
            materials.Add(trackVideoPicture);
        }
        var picture = CreateObject("Live Leader camera display", screen);
        picture.AddComponent<MeshFilter>().sharedMesh = mesh;
        var face = picture.AddComponent<MeshRenderer>();
        face.sharedMaterial = trackVideoPicture;
        face.shadowCastingMode = ShadowCastingMode.Off;
        face.receiveShadows = false;
        trackVideoFaces.Add(face);

        void AddSupport(float x, float footingBase)
        {
            const float z = -.9f;
            const float footingHeight = .24f;
            float foot = footingBase - center.y;
            float steelBase = foot + footingHeight;
            float top = -halfHeight + .1f;
            Box("Video board footing", screen, new Vector3(x, foot + footingHeight * .5f, z),
                new Vector3(1.6f, footingHeight, 1.35f), concrete);
            Box("Video board support", screen, new Vector3(x, (steelBase + top) * .5f, z),
                new Vector3(.82f, top - steelBase, .68f), steel);
        }
    }

    private Camera PrepareCharlotteVideoFrame()
    {
        if (trackVideoFaces.Count == 0 || raceCamera == null || !raceCamera.enabled ||
            Time.unscaledTimeAsDouble < nextCharlotteVideoFrame ||
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            return null;

        nextCharlotteVideoFrame = Time.unscaledTimeAsDouble + CharlotteVideoFrameInterval;
        var spectator = raceCamera.transform;
        GeometryUtility.CalculateFrustumPlanes(raceCamera, charlotteVideoVisibilityFrustum);
        bool visible = false;
        foreach (var face in trackVideoFaces)
        {
            if (!IsVisible(face))
                continue;
            visible = true;
            break;
        }
        if (!visible)
            return null;

        int leader = LeaderCameraCarIndex;
        if (UsesMichiganGisPrototype && TimingRun is { IsRace: false } timing)
        {
            foreach (var entry in timing.FastestLaps())
            {
                if (!float.IsFinite(entry.FastestLap) || entry.FastestLap <= 0f)
                    continue;
                leader = timing.IndexOfCar(entry);
                break;
            }
        }
        if (cars == null || (uint)leader >= (uint)cars.Length ||
            cars[leader] == null || !cars[leader].gameObject.activeInHierarchy)
            return null;
        if (tvCameraPositions == null)
            ConfigureTracksideCameras();
        if (charlotteVideoCamera == null)
            CreateCharlotteVideoCamera();
        if (!RenderPipeline.SupportsRenderRequest(charlotteVideoCamera, charlotteVideoRequest) ||
            !charlotteVideoTexture.IsCreated() && !charlotteVideoTexture.Create())
            return null;

        charlotteVideoCamera.backgroundColor = TrackSkyColor;
        ApplyTvCameraPose(charlotteVideoCamera, leader, 1f, ref charlotteVideoShot);
        return charlotteVideoCamera;

        bool IsVisible(MeshRenderer renderer)
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                return false;
            var face = renderer.transform;
            Vector3 towardSpectator = raceCamera.orthographic ? -spectator.forward : spectator.position - face.position;
            return Vector3.Dot(face.forward, towardSpectator) > 0f &&
                GeometryUtility.TestPlanesAABB(charlotteVideoVisibilityFrustum, renderer.bounds);
        }
    }

    private void CreateCharlotteVideoCamera()
    {
        charlotteVideoTexture = new RenderTexture(trackVideoWidth, trackVideoHeight, 24)
        {
            name = $"{trackVideoVenue} Leader camera feed",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        charlotteVideoRequest = new UniversalRenderPipeline.SingleCameraRequest { destination = charlotteVideoTexture };
        charlotteVideoCamera = CreateObject($"{trackVideoVenue} video board camera", transform).AddComponent<Camera>();
        charlotteVideoCamera.enabled = false;
        charlotteVideoCamera.targetTexture = charlotteVideoTexture;
        charlotteVideoCamera.aspect = (float)trackVideoWidth / trackVideoHeight;
        charlotteVideoCamera.cullingMask = RearViewMask;
        charlotteVideoCamera.nearClipPlane = .3f;
        charlotteVideoCamera.farClipPlane = Mathf.Max(600f, orbitOffset.magnitude * 2f);
        charlotteVideoCamera.allowHDR = false;
        charlotteVideoCamera.allowMSAA = false;
        charlotteVideoCamera.GetUniversalAdditionalCameraData().renderShadows = false;
        ConfigureTrackSky(charlotteVideoCamera);
    }

    private void RenderCharlotteVideoFrame(Camera camera)
    {
        if (camera == null)
            return;

        var line = UsesMichiganGisPrototype ? preferredLineRenderer : null;
        bool previousLineHidden = line != null && line.forceRenderingOff;
        if (line != null)
            line.forceRenderingOff = true;

        // Keep the display out of its own shot, including while it still shows the previous frame.
        foreach (var face in trackVideoFaces)
            face.forceRenderingOff = true;
        try
        {
            RenderPipeline.SubmitRenderRequest(camera, charlotteVideoRequest);
            trackVideoPicture.SetTexture(CharlotteVideoBaseMap, charlotteVideoTexture);
        }
        finally
        {
            foreach (var face in trackVideoFaces)
                face.forceRenderingOff = false;
            if (line != null)
                line.forceRenderingOff = previousLineHidden;
            if (rearViewCamera == null || !rearViewCamera.enabled)
                HideRearViewCarLods();
        }
    }

    private void ReleaseCharlotteVideoScreen()
    {
        if (charlotteVideoTexture == null)
            return;

        if (charlotteVideoCamera != null)
            charlotteVideoCamera.targetTexture = null;
        charlotteVideoTexture.Release();
        Destroy(charlotteVideoTexture);
    }
}
