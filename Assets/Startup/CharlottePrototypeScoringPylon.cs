using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class CharlotteScoringPylonPlacement
    {
        public Vector3 position;
        public Vector3 trackSidePoint;
    }

    private void AddCharlottePrototypeScoringPylon()
    {
        var asset = Resources.Load<TextAsset>("Startup/CharlottePrototypeScoringPylon");
        var placement = asset == null ? null : JsonUtility.FromJson<CharlotteScoringPylonPlacement>(asset.text);
        if (placement == null)
        {
            Debug.LogError("Charlotte GIS prototype is missing its scoring pylon placement.", this);
            return;
        }

        Vector3 position = customLayout.ToTrackSpace(placement.position);
        Vector3 towardTrack = Vector3.ProjectOnPlane(customLayout.ToTrackSpace(placement.trackSidePoint) - position, Vector3.up);
        if (towardTrack.sqrMagnitude < .01f)
        {
            Debug.LogError("Charlotte GIS prototype scoring pylon needs a track-facing direction.", this);
            return;
        }

        BuildScoringPylon(position, towardTrack, positions: 20, timedLapsOnly: true);
    }
}
