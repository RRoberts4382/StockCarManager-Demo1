using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class IowaSpectatorDetail : MonoBehaviour
{
    // Keep detail near the view even in orthographic cameras, where screen-size LOD alone
    // would select the same crowd model across the entire track.
    private const float EnterDistance = 38f;
    private const float ExitDistance = 43f;
    private const string ResourceRoot = "Startup/CGTraderIowa/";
    private readonly List<Swap> swaps = new();
    private Camera view;

    private sealed class Swap
    {
        internal readonly GameObject Original;
        internal readonly GameObject Detailed;
        internal readonly Vector3 Position;

        internal Swap(GameObject original, GameObject detailed, Vector3 position)
        {
            Original = original;
            Detailed = detailed;
            Position = position;
        }
    }

    internal static GameObject[] LoadModels(bool seated)
    {
        var models = Resources.LoadAll<GameObject>(ResourceRoot + (seated ? "Seated" : "Fans"));
        Array.Sort(models, (a, b) => string.CompareOrdinal(a.name, b.name));
        return models;
    }

    internal void Initialize(Camera camera) => view = camera;

    internal bool TryAdd(GameObject[] models, uint seed, GameObject original, Vector3 position,
        Vector3 facing, float seatHeight = 0f, bool benchSeat = false)
    {
        if (models.Length == 0)
            return false;

        var source = models[seed % (uint)models.Length];
        if (!source.TryGetComponent<LODGroup>(out var sourceLod) || sourceLod.lodCount == 0)
            return false;

        var model = Instantiate(source, transform, false);
        model.name = "CGTrader spectator " + source.name;
        var group = model.GetComponent<LODGroup>();
        var lods = group.GetLODs();
        if (lods[0].renderers.Length == 0)
        {
            Destroy(model);
            return false;
        }

        // This camera-distance swap owns the fallback. Keep only the imported near mesh active.
        group.enabled = false;
        uint lightLayers = original.GetComponent<Renderer>().renderingLayerMask;
        for (int level = 0; level < lods.Length; level++)
            foreach (var renderer in lods[level].renderers)
            {
                renderer.gameObject.layer = original.layer;
                renderer.renderingLayerMask = lightLayers;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.enabled = level == 0;
            }

        model.transform.localRotation = Quaternion.LookRotation(facing, Vector3.up);
        if (seatHeight > 0f || benchSeat)
        {
            // The prepared seated figures have a ground pivot. Move their pelvis onto the bench.
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            foreach (var renderer in lods[0].renderers)
            {
                Matrix4x4 intoModel = model.transform.worldToLocalMatrix * renderer.localToWorldMatrix;
                Bounds bounds = renderer.localBounds;
                float center = intoModel.MultiplyPoint3x4(bounds.center).x;
                float extent = Mathf.Abs(intoModel.m00) * bounds.extents.x +
                    Mathf.Abs(intoModel.m01) * bounds.extents.y + Mathf.Abs(intoModel.m02) * bounds.extents.z;
                min = Mathf.Min(min, center - extent);
                max = Mathf.Max(max, center + extent);
            }
            float seatedScale = Mathf.Min(.78f, .45f / Mathf.Max(.01f, max - min));
            model.transform.localScale *= seatedScale;
            position += facing * .07f + Vector3.up * (seatHeight - group.size * .44f * seatedScale);
        }
        model.transform.localPosition = position;
        model.SetActive(false);
        swaps.Add(new Swap(original, model, position + Vector3.up * .75f));
        return true;
    }

    private void LateUpdate() => UpdateForCamera();

    internal void UpdateForCamera()
    {
        if (view == null)
            return;
        Vector3 cameraPosition = view.transform.position;
        foreach (var swap in swaps)
        {
            Vector3 position = transform.TransformPoint(swap.Position);
            float distance = swap.Detailed.activeSelf ? ExitDistance : EnterDistance;
            bool close = (position - cameraPosition).sqrMagnitude < distance * distance;
            if (close)
            {
                Vector3 screen = view.WorldToViewportPoint(position);
                close = screen.z > 0f && screen.x is > -.08f and < 1.08f && screen.y is > -.08f and < 1.08f;
            }
            if (close == swap.Detailed.activeSelf)
                continue;
            swap.Original.SetActive(!close);
            swap.Detailed.SetActive(close);
        }
    }
}
