using System;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private void ReplaceDoverPortableToilets(GameObject venue)
    {
        foreach (var old in venue.GetComponentsInChildren<MeshRenderer>())
        {
            if (old.name != "Portable toilet" && !old.name.StartsWith("Portable toilet.", StringComparison.Ordinal))
                continue;

            Bounds bounds = old.localBounds;
            Matrix4x4 toTrack = transform.worldToLocalMatrix * old.localToWorldMatrix;
            Vector3 floor = toTrack.MultiplyPoint3x4(bounds.center);
            Vector3 x = toTrack.MultiplyVector(Vector3.right * bounds.size.x);
            Vector3 y = toTrack.MultiplyVector(Vector3.up * bounds.size.y);
            Vector3 z = toTrack.MultiplyVector(Vector3.forward * bounds.size.z);
            var size = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            floor.y -= size.y * .5f;

            // These fixtures were plain boxes. Face the new doors toward the pit walkway.
            float distance = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, floor);
            float approach = TrackPoint(distance, 0f, out _, out _).z - floor.z;
            Vector3 front = approach >= 0f ? Vector3.forward : Vector3.back;
            if (TrackPortableToilet.TryPlace(transform, old.name, floor, Quaternion.LookRotation(front), size,
                PreviewLayer, old.shadowCastingMode != ShadowCastingMode.Off))
                old.enabled = false;
        }
    }
}
