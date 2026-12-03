using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class KansasGisImportedSeats
    {
        public float seatHeight;
        public KansasGisImportedSeatStrip[] strips;
    }

    [Serializable]
    private sealed class KansasGisImportedSeatStrip
    {
        public int section, count;
        public Vector3 start, end, forwardStart, forwardEnd;
    }

    private void RegisterKansasGisBakedAttendance()
    {
        if (grandstandScenery == null)
            return;

        var attendance = grandstandScenery.AddComponent<GrandstandAttendance>();
        attendance.RegisterImportedSeats = RegisterSeats;

        void RegisterSeats()
        {
            var asset = Resources.Load<TextAsset>("Startup/KansasGisPrototypeSeatStrips");
            var layout = asset == null ? null : JsonUtility.FromJson<KansasGisImportedSeats>(asset.text);
            if (layout?.strips is not { Length: > 0 } || !float.IsFinite(layout.seatHeight) || layout.seatHeight <= 0f ||
                !Array.TrueForAll(layout.strips, ValidStrip))
            {
                Debug.LogError("Kansas’s baked grandstand seat strips are missing or invalid.", this);
                return;
            }

            foreach (var strip in layout.strips)
            {
                Vector3 start = customLayout.ToTrackSpace(strip.start);
                Vector3 end = customLayout.ToTrackSpace(strip.end);
                float length = strip.count > 1 ? (end - start).magnitude : 1f;
                float spacing = strip.count > 1 ? length / (strip.count - 1) : 0f;
                float first = strip.count > 1 ? -.5f * length : 0f;
                var seats = new GrandstandMeshBuilder.SeatStrip(new Vector3(first, layout.seatHeight, 0f), strip.count, spacing);
                attendance.Register($"Kansas grandstand section {strip.section:D2}", seats, start, end,
                    -strip.forwardStart.normalized, -strip.forwardEnd.normalized, length);
            }
        }

        static bool ValidStrip(KansasGisImportedSeatStrip strip) => strip != null && strip.section > 0 && strip.count > 0 &&
            float.IsFinite(strip.start.sqrMagnitude) && float.IsFinite(strip.end.sqrMagnitude) &&
            (strip.count == 1 || (strip.start - strip.end).sqrMagnitude > .01f) &&
            float.IsFinite(strip.forwardStart.sqrMagnitude) && strip.forwardStart.sqrMagnitude > .9f &&
            float.IsFinite(strip.forwardEnd.sqrMagnitude) && strip.forwardEnd.sqrMagnitude > .9f;
    }
}
