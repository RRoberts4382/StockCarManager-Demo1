using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class RaceWheelAnimation
{
    private readonly Wheel[] wheels;
    private Vector3 previousPosition;
    private Quaternion previousRotation;
    private Quaternion presentedRearYaw = Quaternion.identity;
    private bool initialized;

    private RaceWheelAnimation(Wheel[] wheels)
    {
        this.wheels = wheels;
        Vector3 frontCenterSum = Vector3.zero;
        int frontCount = 0;
        foreach (var wheel in wheels)
        {
            if (!wheel.Front) continue;
            frontCenterSum += wheel.Center;
            frontCount++;
        }
        FrontAxleCenter = frontCount >= 2 ? frontCenterSum / frontCount :
            Vector3.forward * RearAxleHeading.CenterToRearAxle;
    }

    internal Vector3 FrontAxleCenter { get; }
    internal bool HasFourCorners =>
        TireContact(true, -1f).HasValue && TireContact(true, 1f).HasValue &&
        TireContact(false, -1f).HasValue && TireContact(false, 1f).HasValue;

    internal Vector3? TireContact(bool front, float side)
    {
        foreach (var wheel in wheels)
        {
            if (wheel.Front == front && wheel.Center.x * side > 0f)
                return wheel.Center - Vector3.up * wheel.Radius;
        }

        return null;
    }

    internal bool TryGetTireSidewall(bool front, float side, out Vector3 center, out float radius, out float rotation)
    {
        foreach (var wheel in wheels)
        {
            if (wheel.Front != front || wheel.Center.x * side <= 0f) continue;
            center = wheel.Center + wheel.SurfaceOffset + wheel.Steer.localRotation * (Vector3.right * (side * wheel.HalfWidth));
            radius = wheel.Radius;
            rotation = wheel.Angle * Mathf.Deg2Rad * side;
            return true;
        }
        center = default;
        radius = rotation = 0f;
        return false;
    }

    internal static void ApplyFrontAxleYaw(Transform car, Vector3 frontAxle, float yawDegrees)
    {
        Quaternion rotation = car.localRotation;
        Vector3 pivot = car.localPosition + rotation * frontAxle;
        Quaternion yawed = rotation * Quaternion.AngleAxis(yawDegrees, Vector3.up);
        car.SetLocalPositionAndRotation(pivot - yawed * frontAxle, yawed);
    }

    public static RaceWheelAnimation Bind(Transform car, bool detachRearBrakes = false)
    {
        var renderers = car.GetComponentsInChildren<MeshRenderer>();
        var wheels = new List<Wheel>(4);
        foreach (var renderer in renderers)
        {
            if (renderer.name.IndexOf(".Wheel.", StringComparison.Ordinal) < 0)
                continue;

            Bounds bounds = BoundsInCar(car, renderer);
            if (bounds.extents.y <= 0.01f)
                continue;

            bool front = renderer.name.IndexOf(".Wheel.Ft.", StringComparison.Ordinal) >= 0;
            var steer = new GameObject(renderer.name + " Steering").transform;
            steer.SetParent(car, false);
            steer.localPosition = bounds.center;
            var spin = new GameObject(renderer.name + " Spin").transform;
            spin.SetParent(steer, false);
            renderer.transform.SetParent(spin, true);

            if (front || detachRearBrakes)
            {
                string brakeName = renderer.name.Replace(".Wheel.", ".WheelBrake.");
                var brake = Array.Find(renderers, item => item.name == brakeName);
                if (brake != null)
                    brake.transform.SetParent(steer, true);
            }

            wheels.Add(new Wheel(renderer.name, steer, spin, bounds.extents.y, bounds.extents.x, front));
        }

        return wheels.Count == 0 ? null : new RaceWheelAnimation(wheels.ToArray());
    }

    public void Reset()
    {
        initialized = false;
        PresentSurfaceLift(null);
        foreach (var wheel in wheels)
        {
            wheel.Angle = 0f;
            wheel.SteeringAngle = 0f;
            wheel.FilteredSteering = 0f;
        }
        Present();
    }

    public void Sample(Transform car, bool sliding, float steeringBlend = 0f) =>
        SampleMotion(car, sliding, steeringBlend, alignFrontWheelsToTravel: false);

    internal void SampleTireYaw(Transform car) =>
        SampleMotion(car, sliding: false, steeringBlend: 0f, alignFrontWheelsToTravel: true);

    private void SampleMotion(Transform car, bool sliding, float steeringBlend, bool alignFrontWheelsToTravel)
    {
        Vector3 position = car.localPosition;
        Quaternion rotation = car.localRotation;
        Vector3 movement = position - previousPosition;
        Quaternion oldRotation = previousRotation;
        previousPosition = position;
        previousRotation = rotation;
        // Ignore grid placement, pit resets and other discontinuities.
        if (!initialized || movement.sqrMagnitude > 100f)
        {
            initialized = true;
            foreach (var wheel in wheels)
            {
                wheel.SteeringAngle = 0f;
                wheel.FilteredSteering = 0f;
            }
            return;
        }

        if (movement.sqrMagnitude < 0.00000001f)
            return;

        Quaternion toMidpoint = Quaternion.Inverse(Quaternion.Slerp(oldRotation, rotation, 0.5f));
        var delta = toMidpoint * movement;
        var from = toMidpoint * oldRotation;
        var to = toMidpoint * rotation;
        float axleSteering = 0f;
        if (alignFrontWheelsToTravel)
        {
            Vector3 axleTravel = movement + (rotation * FrontAxleCenter - oldRotation * FrontAxleCenter);
            Vector3 localTravel = Quaternion.Inverse(rotation) * axleTravel;
            axleSteering = Mathf.Atan2(localTravel.x, localTravel.z) * Mathf.Rad2Deg;
        }
        foreach (var wheel in wheels)
        {
            Vector3 center = wheel.Center;
            Vector3 travel = delta + to * center - from * center;
            float distance = travel.z;
            if (wheel.Front)
            {
                float direction = Mathf.Sign(distance);
                if (alignFrontWheelsToTravel)
                    wheel.SteeringAngle = wheel.FilteredSteering = axleSteering;
                else
                {
                    // The inside front contact patch takes a tighter arc and needs more lock.
                    float steering = sliding ? 0f : Mathf.Clamp(
                        Mathf.Atan2(travel.x * direction, Mathf.Abs(distance)) * Mathf.Rad2Deg, -40f, 40f);
                    // Filter brief pose changes by distance, independent of playback speed.
                    wheel.FilteredSteering = sliding || steeringBlend <= 0f ? steering :
                        Mathf.Lerp(wheel.FilteredSteering, steering, 1f - Mathf.Exp(-movement.magnitude / 16f));
                    wheel.SteeringAngle = Mathf.Lerp(steering, wheel.FilteredSteering, steeringBlend);
                }
                if (!sliding)
                    distance = new Vector2(travel.x, distance).magnitude * direction;
            }
            wheel.Angle = Mathf.Repeat(wheel.Angle + distance / wheel.Radius * Mathf.Rad2Deg, 360f);
        }
    }

    public void CopyMotionFrom(RaceWheelAnimation source, bool copySurfaceOffset = false)
    {
        if (source == null)
        {
            Reset();
            return;
        }

        initialized = source.initialized;
        previousPosition = source.previousPosition;
        previousRotation = source.previousRotation;
        foreach (var wheel in wheels)
        {
            Wheel prior = null;
            foreach (var candidate in source.wheels)
            {
                if (candidate.Name != wheel.Name)
                    continue;
                prior = candidate;
                break;
            }
            if (copySurfaceOffset)
            {
                Vector3 offset = prior?.SurfaceOffset ?? Vector3.zero;
                wheel.Steer.localPosition += offset - wheel.SurfaceOffset;
                wheel.SurfaceOffset = offset;
            }
            wheel.Angle = prior?.Angle ?? 0f;
            wheel.SteeringAngle = prior?.SteeringAngle ?? 0f;
            wheel.FilteredSteering = prior?.FilteredSteering ?? 0f;
        }
        Present();
    }

    public float FrontSteeringAngle
    {
        get
        {
            float sum = 0f;
            int count = 0;
            foreach (var wheel in wheels)
            {
                if (!wheel.Front)
                    continue;
                sum += wheel.SteeringAngle;
                count++;
            }
            return count == 0 ? 0f : sum / count;
        }
    }

    internal void CenterFrontSteering()
    {
        foreach (var wheel in wheels)
        {
            if (!wheel.Front)
                continue;

            wheel.SteeringAngle = 0f;
            wheel.FilteredSteering = 0f;
        }
    }

    internal void SpinBurnoutTires(float seconds)
    {
        foreach (var wheel in wheels)
            if (!wheel.Front)
                wheel.Angle = Mathf.Repeat(wheel.Angle + 2200f * seconds, 360f);
    }

    public void Present(float visualBodyYaw = 0f)
    {
        foreach (var wheel in wheels)
        {
            float steering = wheel.SteeringAngle - visualBodyYaw;
            if (wheel.Front && steering != wheel.PresentedSteering)
            {
                wheel.Steer.localRotation = Quaternion.Euler(0f, steering, 0f);
                wheel.PresentedSteering = steering;
            }
            if (wheel.Angle != wheel.PresentedAngle)
            {
                wheel.Spin.localRotation = Quaternion.Euler(wheel.Angle, 0f, 0f);
                wheel.PresentedAngle = wheel.Angle;
            }
        }
    }

    internal void PresentRearYaw(Pose yaw)
    {
        if (presentedRearYaw.Equals(yaw.rotation))
            return;

        presentedRearYaw = yaw.rotation;
        foreach (var wheel in wheels)
            if (!wheel.Front)
                wheel.Steer.SetLocalPositionAndRotation(yaw.position + yaw.rotation * wheel.Center + wheel.SurfaceOffset, yaw.rotation);
    }

    internal (float FrontLeft, float FrontRight, float RearLeft, float RearRight)
        PresentSurfaceLift(Func<Vector3, float> heightAtContact)
    {
        (float FrontLeft, float FrontRight, float RearLeft, float RearRight) corners = default;
        foreach (var wheel in wheels)
        {
            if (heightAtContact == null && wheel.SurfaceOffset == Vector3.zero)
                continue;

            var steer = wheel.Steer;
            var parent = steer.parent;
            Vector3 basePosition = steer.localPosition - wheel.SurfaceOffset;
            wheel.SurfaceOffset = Vector3.zero;
            if (heightAtContact != null)
            {
                Vector3 contact = basePosition - steer.localRotation * (Vector3.up * wheel.Radius);
                // Sample the full contact width so a tire straddling the outer
                // kerb edge still rests on the raised portion under its tread.
                Vector3 tread = steer.localRotation * (Vector3.right * wheel.HalfWidth);
                float lift = 0f;
                for (int sample = -2; sample <= 2; sample++)
                    lift = Mathf.Max(lift, heightAtContact(parent.TransformPoint(contact + tread * (sample * .5f))));
                wheel.SurfaceOffset = parent.InverseTransformVector(Vector3.up * lift);
                if (wheel.Front)
                {
                    if (wheel.Center.x < 0f) corners.FrontLeft = lift;
                    else corners.FrontRight = lift;
                }
                else
                {
                    if (wheel.Center.x < 0f) corners.RearLeft = lift;
                    else corners.RearRight = lift;
                }
            }
            steer.localPosition = basePosition + wheel.SurfaceOffset;
        }
        return corners;
    }

    private static Bounds BoundsInCar(Transform car, MeshRenderer renderer)
    {
        var meshBounds = renderer.localBounds;
        var toCar = car.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
        var bounds = new Bounds(toCar.MultiplyPoint3x4(meshBounds.min), Vector3.zero);
        for (int corner = 1; corner < 8; corner++)
        {
            var point = new Vector3((corner & 1) == 0 ? meshBounds.min.x : meshBounds.max.x,
                (corner & 2) == 0 ? meshBounds.min.y : meshBounds.max.y,
                (corner & 4) == 0 ? meshBounds.min.z : meshBounds.max.z);
            bounds.Encapsulate(toCar.MultiplyPoint3x4(point));
        }
        return bounds;
    }

    private sealed class Wheel
    {
        public readonly string Name;
        public readonly Transform Steer;
        public readonly Transform Spin;
        public readonly Vector3 Center;
        public readonly float Radius, HalfWidth;
        public readonly bool Front;
        public float Angle;
        public float SteeringAngle;
        public float FilteredSteering;
        public float PresentedAngle;
        public float PresentedSteering;
        public Vector3 SurfaceOffset;

        public Wheel(string name, Transform steer, Transform spin, float radius, float halfWidth, bool front)
        {
            Name = name;
            Steer = steer;
            Spin = spin;
            Center = steer.localPosition;
            Radius = radius;
            HalfWidth = halfWidth;
            Front = front;
        }
    }
}
