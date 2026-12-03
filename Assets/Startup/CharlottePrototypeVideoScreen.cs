using System;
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
    private MeshRenderer charlotteVideoFace;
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
        var screen = CreateObject($"{venue} backstretch video board", transform).transform;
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
        var material = new Material(shader) { name = $"{venue} live Leader camera picture" };
        materials.Add(material);
        var picture = CreateObject("Live Leader camera display", screen);
        picture.AddComponent<MeshFilter>().sharedMesh = mesh;
        charlotteVideoFace = picture.AddComponent<MeshRenderer>();
        charlotteVideoFace.sharedMaterial = material;
        charlotteVideoFace.shadowCastingMode = ShadowCastingMode.Off;
        charlotteVideoFace.receiveShadows = false;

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
        if (charlotteVideoFace == null || raceCamera == null || !raceCamera.enabled ||
            Time.unscaledTimeAsDouble < nextCharlotteVideoFrame ||
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            return null;

        nextCharlotteVideoFrame = Time.unscaledTimeAsDouble + CharlotteVideoFrameInterval;
        var face = charlotteVideoFace.transform;
        var spectator = raceCamera.transform;
        Vector3 towardSpectator = raceCamera.orthographic ? -spectator.forward : spectator.position - face.position;
        if (Vector3.Dot(face.forward, towardSpectator) <= 0f)
            return null;
        GeometryUtility.CalculateFrustumPlanes(raceCamera, charlotteVideoVisibilityFrustum);
        if (!GeometryUtility.TestPlanesAABB(charlotteVideoVisibilityFrustum, charlotteVideoFace.bounds))
            return null;

        int leader = LeaderCameraCarIndex;
        if (cars[leader] == null || !cars[leader].gameObject.activeInHierarchy)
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

        // Keep the display out of its own shot, including while it still shows the previous frame.
        bool previous = charlotteVideoFace.forceRenderingOff;
        charlotteVideoFace.forceRenderingOff = true;
        try
        {
            RenderPipeline.SubmitRenderRequest(camera, charlotteVideoRequest);
            charlotteVideoFace.sharedMaterial.SetTexture(CharlotteVideoBaseMap, charlotteVideoTexture);
        }
        finally
        {
            charlotteVideoFace.forceRenderingOff = previous;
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
