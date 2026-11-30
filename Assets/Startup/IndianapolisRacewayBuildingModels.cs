using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class IndianapolisBuildingPlacement
    {
        public string resource;
        public Vector2 position;
        public Vector2 facing;
        public bool footingAtSlabBottom;
    }

    [Serializable]
    private sealed class IndianapolisBuildingFinish
    {
        public string name;
        public Color color, emission;
        public float metallic, roughness;
    }

    private bool AddIndianapolisBuildingModel(IndianapolisSceneryFeature feature, Transform venue,
        Func<float, float, float> finishedHeight,
        Dictionary<string, IndianapolisBuildingFinish> finishes, Dictionary<string, Material> palette,
        Vector3? bakedFooting = null)
    {
        var placement = feature.model;
        var asset = Resources.Load<GameObject>("Startup/" + placement.resource);
        if (asset == null)
        {
            Debug.LogWarning($"Indianapolis building model {placement.resource} could not be loaded.");
            return false;
        }

        var root = asset.transform;
        var transforms = root.GetComponentsInChildren<Transform>(true);
        Transform Marker(string name) => Array.Find(transforms, item => item.name == name);
        var footing = Marker("Building Footing");
        var facade = Marker("Building Facade");
        var up = Marker("Building Up");
        if (footing == null || facade == null || up == null || placement.facing.sqrMagnitude < .01f)
        {
            Debug.LogWarning($"Indianapolis building model {placement.resource} is missing its placement axes.");
            return false;
        }

        Vector3 localFooting = root.InverseTransformPoint(footing.position);
        Vector3 localForward = root.InverseTransformPoint(facade.position) - localFooting;
        Vector3 localUp = root.InverseTransformPoint(up.position) - localFooting;
        float modelMetre = localForward.magnitude;
        if (modelMetre < .0001f || Mathf.Abs(localUp.magnitude - modelMetre) > modelMetre * .01f ||
            Mathf.Abs(Vector3.Dot(localForward.normalized, localUp.normalized)) > .01f)
        {
            Debug.LogWarning($"Indianapolis building model {placement.resource} has invalid placement axes.");
            return false;
        }

        Vector3 position;
        if (bakedFooting.HasValue)
            position = bakedFooting.Value;
        else
        {
            float grade = finishedHeight(placement.position.x, placement.position.y);
            foreach (var corner in feature.points)
            {
                float height = finishedHeight(corner.x, corner.y);
                grade = placement.footingAtSlabBottom ? Mathf.Min(grade, height) : Mathf.Max(grade, height);
            }
            // The hut's slab rises from its datum. The garage slab extends below the bay floor.
            grade += placement.footingAtSlabBottom ? -.008f : .006f;
            position = IndianapolisPosition(placement.position, grade);
        }
        var anchor = CreateObject($"IRP {feature.name}", venue).transform;
        anchor.localPosition = customLayout.ToTrackSpace(position);
        anchor.localRotation = Quaternion.LookRotation(IndianapolisPosition(placement.facing, 0f));
        float planScale = (customLayout.ToTrackSpace(Vector3.right) - customLayout.ToTrackSpace(Vector3.zero)).x;
        anchor.localScale = new Vector3(planScale, 1f, planScale);

        var model = Instantiate(asset, anchor, false);
        model.name = placement.resource;
        Quaternion correction = Quaternion.Inverse(Quaternion.LookRotation(localForward, localUp));
        model.transform.SetLocalPositionAndRotation(-(correction * localFooting) / modelMetre, correction);
        model.transform.localScale = Vector3.one / modelMetre;
        foreach (var child in model.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = PreviewLayer;

        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            var slots = renderer.sharedMaterials;
            for (int index = 0; index < slots.Length; index++)
            {
                var imported = slots[index];
                if (imported == null || !finishes.TryGetValue(imported.name, out var finish))
                {
                    Debug.LogWarning($"Indianapolis building model {placement.resource} has an unmapped material slot {index + 1}.");
                    continue;
                }
                if (!palette.TryGetValue(finish.name, out var paint))
                {
                    paint = MakeMaterial(finish.color);
                    paint.name = finish.name;
                    paint.SetFloat("_Metallic", finish.metallic);
                    paint.SetFloat("_Smoothness", 1f - finish.roughness);
                    if (finish.emission.maxColorComponent > 0f)
                    {
                        paint.SetColor("_EmissionColor", finish.emission);
                        paint.EnableKeyword("_EMISSION");
                    }
                    palette.Add(finish.name, paint);
                }
                slots[index] = paint;
            }
            renderer.sharedMaterials = slots;
        }
        return true;
    }
}
