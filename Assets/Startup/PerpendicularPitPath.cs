using UnityEngine;

// Distance along a low-speed rear-axle path, expressed in pit-road metres.
// The same geometry can be driven in either direction without changing body heading.
internal sealed class PerpendicularPitPath
{
    internal const float TurnAngle = Mathf.PI * .5f;
    private readonly float stallDistance, stallLane, travelLane, side, radius, straight;
    internal float StartDistance { get; }
    internal float Length { get; }

    internal PerpendicularPitPath(float stallDistance, float stallLane, float travelLane, float radius)
    {
        this.stallDistance = stallDistance;
        this.stallLane = stallLane;
        this.travelLane = travelLane;
        side = Mathf.Sign(stallLane - travelLane);
        float depth = Mathf.Abs(stallLane - travelLane) - RearAxleHeading.CenterToRearAxle;
        this.radius = Mathf.Min(radius, depth);
        straight = depth - this.radius;
        StartDistance = stallDistance - this.radius + RearAxleHeading.CenterToRearAxle;
        Length = this.radius * TurnAngle + straight;
    }

    internal (float Distance, float Lane, float Yaw) Sample(float travel)
    {
        if (travel <= 0f) return (StartDistance, travelLane, 0f);
        if (travel >= Length) return (stallDistance, stallLane, side * 90f);
        float arcLength = radius * TurnAngle;
        float angle = Mathf.Min(travel / radius, TurnAngle);
        float axle = RearAxleHeading.CenterToRearAxle;
        return (stallDistance - radius * (1f - Mathf.Sin(angle)) + axle * Mathf.Cos(angle),
            travelLane + side * (radius * (1f - Mathf.Cos(angle)) +
                Mathf.Max(0f, travel - arcLength) + axle * Mathf.Sin(angle)),
            side * angle * Mathf.Rad2Deg);
    }
}
