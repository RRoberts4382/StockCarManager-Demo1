using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class ExorcistPaceCarVisual
{
    private const string CarResource = "Startup/ExorcistPaceCar";
    private const string BarResource = "Startup/ExorcistLightBar";
    private const string LeftLampMaterial = "Yellow LEDs - vehicle left";
    private const string RightLampMaterial = "Yellow LEDs - vehicle right";
    private const float CamaroLengthMetres = 4.82435894f;
    private const float TrackCarLength = 2.9f;
    private static readonly Vector3 RoofMount = new(0f, 1.34f, -0.40f);
    private static readonly Color FlashYellow = new(5.5f, 3.795f, .00055f, 1f);
    private static readonly Color DimYellow = new(.35f, .20f, .029f, 1f);
    private static readonly int LampColor = Shader.PropertyToID("_BaseColor");

    private enum Bank { Off, Left, Right }

    private readonly LODGroup lodGroup;
    private readonly RaceWheelAnimation wheels;
    private readonly List<(Renderer Renderer, int Level)> wheelLods;
    private readonly MeshRenderer leftLamps;
    private readonly MeshRenderer rightLamps;
    private readonly MaterialPropertyBlock lampProperties = new();
    private Bank activeBank;

    private ExorcistPaceCarVisual(LODGroup lodGroup, RaceWheelAnimation wheels,
        List<(Renderer Renderer, int Level)> wheelLods, MeshRenderer leftLamps, MeshRenderer rightLamps, int detailIndex)
    {
        this.lodGroup = lodGroup;
        this.wheels = wheels;
        this.wheelLods = wheelLods;
        this.leftLamps = leftLamps;
        this.rightLamps = rightLamps;
        SetDetail(detailIndex);
        ApplyLamp(leftLamps, false);
        ApplyLamp(rightLamps, false);
    }

    internal bool LightsOn => activeBank != Bank.Off;

    internal static ExorcistPaceCarVisual TryCreate(Transform parent, int layer, int detailIndex, string trackName)
    {
        var carAsset = Resources.Load<GameObject>(CarResource);
        var barAsset = Resources.Load<GameObject>(BarResource);
        if (carAsset == null || barAsset == null || !carAsset.TryGetComponent<LODGroup>(out var assetLods) ||
            assetLods.lodCount != 5)
            return null;

        var car = UnityEngine.Object.Instantiate(carAsset, parent, false);
        car.name = "Exorcist Camaro";
        // The showroom-scale assets share a metre-based origin. Fit them together to the track car length.
        car.transform.localScale = Vector3.one * (TrackCarLength / CamaroLengthMetres);
        var bar = UnityEngine.Object.Instantiate(barAsset, car.transform, false);
        bar.name = "Yellow roof light bar";
        bar.transform.SetLocalPositionAndRotation(RoofMount, Quaternion.Euler(0f, 180f, 0f));

        MeshRenderer leftLamps = null;
        MeshRenderer rightLamps = null;
        foreach (var renderer in bar.GetComponentsInChildren<MeshRenderer>())
        {
            var material = renderer.sharedMaterial;
            if (material == null || (material.name != LeftLampMaterial && material.name != RightLampMaterial))
                continue;

            // Determine the side from the mounted mesh after the FBX axis conversion.
            if (parent.InverseTransformPoint(renderer.bounds.center).x < 0f)
                leftLamps = renderer;
            else
                rightLamps = renderer;
        }

        if (leftLamps == null || rightLamps == null)
        {
            car.SetActive(false);
            UnityEngine.Object.Destroy(car);
            return null;
        }

        var renderers = car.GetComponentsInChildren<MeshRenderer>();
        ApplyBodyPaintToShell(renderers);
        foreach (var renderer in renderers)
        {
            renderer.gameObject.layer = layer;
            // The quarter-panel overlay intersects the shell on lower LODs. Keep the livery stripe-free.
            if (renderer.name is "SCM_chassis_de_001" or "SCM_stripe_lf__001" or "SCM_stripe_rf__001")
                renderer.forceRenderingOff = true;
        }
        ExorcistPaceCarLettering.Add(car.transform, trackName, layer);
        var lods = car.GetComponent<LODGroup>();
        var wheelLods = NameWheelCorners(parent, lods.GetLODs());
        return new ExorcistPaceCarVisual(lods, RaceWheelAnimation.Bind(parent), wheelLods, leftLamps, rightLamps, detailIndex);
    }

    private static void ApplyBodyPaintToShell(MeshRenderer[] renderers)
    {
        Material bodyPaint = null;
        foreach (var renderer in renderers)
        {
            var material = renderer.sharedMaterial;
            if (material != null && material.name.StartsWith("PaceCar_BodyPaint_", StringComparison.Ordinal))
            {
                bodyPaint = material;
                break;
            }
        }

        if (bodyPaint == null)
            return;

        // The main chassis mesh includes the roof and quarter panels. The named chassis subparts are mechanical.
        const string shellPrefix = "SCM_chassis_";
        foreach (var renderer in renderers)
        {
            string name = renderer.name;
            if (name.StartsWith(shellPrefix, StringComparison.Ordinal) &&
                int.TryParse(name.AsSpan(shellPrefix.Length), out _))
                renderer.sharedMaterial = bodyPaint;
        }
    }

    internal void SetDetail(int detailIndex)
    {
        int level = lodGroup.lodCount - 1 - Mathf.Clamp(detailIndex, 0, lodGroup.lodCount - 1);
        lodGroup.ForceLOD(level);
        // Wheel animation reparents the tires and front brakes to steering pivots on the pace root.
        foreach (var wheel in wheelLods)
            wheel.Renderer.enabled = wheel.Level == level;
    }

    internal void SampleWheels(Transform paceCar) => wheels?.Sample(paceCar, false);

    internal void PresentWheels() => wheels?.Present();

    internal void SetLights(bool enabled, float elapsed)
    {
        var bank = enabled ? FlashBankAt(elapsed) : Bank.Off;
        if (bank == activeBank)
            return;

        activeBank = bank;
        ApplyLamp(leftLamps, bank == Bank.Left);
        ApplyLamp(rightLamps, bank == Bank.Right);
    }

    private void ApplyLamp(MeshRenderer renderer, bool illuminated)
    {
        lampProperties.SetColor(LampColor, illuminated ? FlashYellow : DimYellow);
        renderer.SetPropertyBlock(lampProperties);
    }

    private static Bank FlashBankAt(float elapsed)
    {
        const float bankDuration = .730f;
        float phase = elapsed % (2f * bankDuration);
        bool right = phase >= bankDuration;
        float bankTime = right ? phase - bankDuration : phase;
        // Three 105 ms flashes, with 90 ms between flashes and 235 ms between banks.
        bool lit = bankTime is >= 0f and < .105f or >= .195f and < .300f or >= .390f and < .495f;
        return lit ? (right ? Bank.Right : Bank.Left) : Bank.Off;
    }

    private static List<(Renderer Renderer, int Level)> NameWheelCorners(Transform car, LOD[] levels)
    {
        var wheelLods = new List<(Renderer Renderer, int Level)>(levels.Length * 8);
        for (int level = 0; level < levels.Length; level++)
        {
            foreach (var renderer in levels[level].renderers)
            {
                bool tire = renderer.name.StartsWith("SCM_wheels", StringComparison.Ordinal);
                bool brake = renderer.name.StartsWith("SCM_hub_", StringComparison.Ordinal);
                if (!tire && !brake)
                    continue;

                Vector3 center = car.InverseTransformPoint(renderer.bounds.center);
                string axle = center.z > 0f ? "Ft" : "Rr";
                string side = center.x < 0f ? "Left" : "Right";
                string part = tire ? "Wheel" : "WheelBrake";
                renderer.name = $"Exorcist.{part}.{axle}.{side}.{level}";
                wheelLods.Add((renderer, level));
            }
        }
        return wheelLods;
    }
}
