using UnityEngine;

internal static class TrackMapOrientation
{
    internal const int Samples = 320;

    internal static Vector2 PlanPoint(Vector3 position) => new Vector2(position.x, -position.z);

    internal static Vector2 Rotate(Vector2 point, Vector2 down) =>
        new Vector2(point.x * down.y - point.y * down.x, Vector2.Dot(point, down));

    internal static Vector2 FindDown(Vector2[] centerline, Vector3 finish, Vector3 forward, float lapLength)
    {
        Vector2 finishPoint = PlanPoint(finish);
        Vector2 heading = PlanPoint(forward).normalized;
        Vector2 down = heading == Vector2.zero ? Vector2.up : new Vector2(-heading.y, heading.x);
        float gap = BottomGap(down);
        float oppositeGap = BottomGap(-down);
        if (oppositeGap < gap)
        {
            down = -down;
            gap = oppositeGap;
        }

        // Keep the finish straight horizontal when it already sits at the bottom within sampling tolerance.
        if (gap <= lapLength * 0.001f)
            return down;

        // On recessed straights, find the angle that leaves the least track below the finish.
        for (int degrees = 0; degrees < 360; degrees++)
        {
            float angle = degrees * Mathf.Deg2Rad;
            Vector2 candidate = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            float candidateGap = BottomGap(candidate);
            if (candidateGap < gap)
            {
                down = candidate;
                gap = candidateGap;
            }
        }

        return down;

        float BottomGap(Vector2 direction)
        {
            float furthest = 0f;
            foreach (var point in centerline)
                furthest = Mathf.Max(furthest, Vector2.Dot(point - finishPoint, direction));
            return furthest;
        }
    }
}
