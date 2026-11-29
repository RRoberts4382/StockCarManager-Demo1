using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed partial class TrackPreview
{
    private const int CockpitWheelLayer = 27;
    private const uint SteeringWheelLightingLayer = 1u << 7;
    private static readonly Vector3 WheelViewPosition = new(.035f, -.162f, .36f);
    private Camera modelSteeringWheelCamera;
    private Transform modelSteeringWheelMount;
    private Transform modelSteeringWheelPivot;
    private bool steeringWheelModelRequested;
    private int modelSteeringCar = -1;
    private float modelSteeringAngle, modelSteeringVelocity;

    private void PresentModelSteeringWheel()
    {
        bool show = raceCamera != null && raceCamera.enabled &&
            ViewAngle == CameraAngle.InCar;
        if (!show)
        {
            if (modelSteeringWheelMount != null && modelSteeringWheelMount.gameObject.activeSelf)
                modelSteeringWheelMount.gameObject.SetActive(false);
            if (modelSteeringWheelCamera != null)
                modelSteeringWheelCamera.enabled = false;
            modelSteeringCar = -1;
            return;
        }

        if (modelSteeringWheelMount == null)
        {
            if (steeringWheelModelRequested)
                return;

            steeringWheelModelRequested = true;
            var model = Resources.Load<GameObject>("Startup/CockpitSteeringWheelModel");
            if (model == null)
            {
                Debug.LogWarning("The cockpit steering wheel model is missing.", this);
                return;
            }

            modelSteeringWheelMount = CreateObject("Cockpit wheel mount", raceCamera.transform).transform;
            modelSteeringWheelMount.localRotation = Quaternion.Euler(12f, 0f, 0f);
            modelSteeringWheelPivot = CreateObject("Cockpit wheel steering pivot", modelSteeringWheelMount).transform;
            var wheel = Instantiate(model, modelSteeringWheelPivot, false);
            ConfigureModelSteeringWheelCamera();
            bool useOverlay = modelSteeringWheelCamera != null;
            foreach (var renderer in wheel.GetComponentsInChildren<Renderer>(true))
            {
                renderer.gameObject.layer = useOverlay ? CockpitWheelLayer : MainViewCarLayer;
                renderer.renderingLayerMask = useOverlay ? SteeringWheelLightingLayer : 1u | BristolLightingLayer;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        if (!modelSteeringWheelMount.gameObject.activeSelf)
            modelSteeringWheelMount.gameObject.SetActive(true);

        if (modelSteeringWheelCamera != null)
            modelSteeringWheelCamera.enabled = true;

        Vector3 fittedPosition = SelectedCarType.steeringWheelPosition;
        // Express the approved car-local wheel center relative to the driver eye.
        modelSteeringWheelMount.localPosition = fittedPosition == Vector3.zero ? WheelViewPosition :
            fittedPosition - onboardCameraOffsets[SelectedCarIndex].DriverEye;
        float target = SteeringWheelAngle;
        if (modelSteeringCar != SelectedCarIndex)
        {
            modelSteeringCar = SelectedCarIndex;
            modelSteeringAngle = target;
            modelSteeringVelocity = 0f;
        }
        modelSteeringAngle = Mathf.SmoothDamp(modelSteeringAngle, target, ref modelSteeringVelocity,
            .18f, 360f, Time.unscaledDeltaTime);
        modelSteeringWheelPivot.localRotation = Quaternion.AngleAxis(-modelSteeringAngle, Vector3.forward);
    }

    private void ConfigureModelSteeringWheelCamera()
    {
        var stack = raceCamera.GetUniversalAdditionalCameraData().cameraStack;
        if (stack == null)
            return;

        // Composite the cockpit wheel over the main view without drawing it in the mirror.
        modelSteeringWheelCamera = CreateObject("Cockpit wheel camera", raceCamera.transform).AddComponent<Camera>();
        modelSteeringWheelCamera.cullingMask = 1 << CockpitWheelLayer;
        modelSteeringWheelCamera.fieldOfView = raceCamera.fieldOfView;
        modelSteeringWheelCamera.aspect = raceCamera.aspect;
        modelSteeringWheelCamera.nearClipPlane = .035f;
        modelSteeringWheelCamera.farClipPlane = 2f;
        var cameraData = modelSteeringWheelCamera.GetUniversalAdditionalCameraData();
        cameraData.renderType = CameraRenderType.Overlay;
        cameraData.renderShadows = false;
        stack.Add(modelSteeringWheelCamera);

        var light = CreateObject("Cockpit wheel light", modelSteeringWheelMount).AddComponent<Light>();
        light.gameObject.layer = CockpitWheelLayer;
        light.type = LightType.Directional;
        light.cullingMask = 1 << CockpitWheelLayer;
        light.GetUniversalAdditionalLightData().renderingLayers = SteeringWheelLightingLayer;
        light.transform.localRotation = Quaternion.Euler(30f, -24f, 0f);
        light.intensity = 1.5f;
    }
}
