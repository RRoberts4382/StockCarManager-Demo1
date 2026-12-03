using UnityEngine;
using UnityEngine.Rendering;

internal static class TrackPortableToilet
{
    // The imported prefab is centred at its footprint, with its door facing +Z.
    private static readonly Vector3 ModelSize = new(1.2625674f, 2.2699273f, 1.2033147f);
    private static GameObject prefab;

    internal static bool TryPlace(Transform parent, string name, Vector3 floor, Quaternion facing,
        Vector3 size, int layer, bool castsShadow = true)
    {
        if (prefab == null)
            prefab = Resources.Load<GameObject>("Startup/Portable_Toilet");
        if (prefab == null)
            return false;

        var toilet = Object.Instantiate(prefab, parent, false);
        toilet.name = name;
        toilet.transform.SetLocalPositionAndRotation(floor, facing);
        toilet.transform.localScale = new Vector3(size.x / ModelSize.x, size.y / ModelSize.y, size.z / ModelSize.z);
        foreach (var part in toilet.GetComponentsInChildren<Transform>(true))
            part.gameObject.layer = layer;
        if (!castsShadow)
            foreach (var renderer in toilet.GetComponentsInChildren<Renderer>(true))
                renderer.shadowCastingMode = ShadowCastingMode.Off;
        return true;
    }
}
