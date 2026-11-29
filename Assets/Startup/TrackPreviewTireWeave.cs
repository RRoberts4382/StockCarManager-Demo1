using UnityEngine;

public sealed partial class TrackPreview
{
    private const float TireWeaveLobeSeconds = .85f;
    private const float TireWeaveDuration = 4f * TireWeaveLobeSeconds;
    private const float TireWeaveClearance = .15f;

    private struct TireWeave
    {
        public float Wait;
        public float Elapsed;
        public float Offset;
        public float LateralSpeed;
        public float LaneSlope;
        public bool Active;
    }

    private TireWeave[] formationTireWeaves;
    private System.Random tireWeaveRandom;
    private float formationWeaveEnd;
    private float cautionWeaveEnd;
    private float cautionWeavePitEntry;
    private bool cautionWeaveSession;
    private float[] cautionWeaveLateralG;

    private void PrepareFormationTireWeaves()
    {
        formationTireWeaves = null;
        cautionWeaveLateralG = null;
        cautionWeaveSession = false;
        if (raceStart == null)
            return;

        // Keep weave scheduling independent of the race simulation's random stream.
        tireWeaveRandom = new System.Random(Mathf.RoundToInt(simulation.Session.weather.variationPhase * 100000f) ^ definition.id);
        formationTireWeaves = new TireWeave[cars.Length];
        cautionWeaveLateralG = new float[cars.Length];
        ResetTireWeaveSchedule();
        formationWeaveEnd = FinalFormationWeaveEnd(raceStart.PacePitEntry);
    }

    private void ResetTireWeaveSchedule()
    {
        for (int i = 0; i < formationTireWeaves.Length; i++)
            formationTireWeaves[i] = new TireWeave { Wait = 1f + (float)tireWeaveRandom.NextDouble() * 8f };
    }

    private float FinalFormationWeaveEnd(float pitEntry)
    {
        float approach = pitEntry - Mathf.Min(65f, lapLength * .12f);
        if (definition.majorStyle != "Oval")
            return approach;

        float stripe = definition.StartFinishFraction * lapLength;
        float finalLapStart = stripe + Mathf.Floor((pitEntry - stripe) / lapLength) * lapLength;
        if (customLayout == null)
        {
            float turnThree = 2f * straightLength + Mathf.PI * turnRadius;
            return Mathf.Min(approach, finalLapStart + Mathf.Repeat(turnThree - stripe, lapLength));
        }

        // Sample the authored racing surface after halfway, looking for the sustained
        // bend from the backstretch into the final pair of oval turns.
        float step = Mathf.Clamp(lapLength / 480f, 2f, 8f);
        float threshold = step * Mathf.Rad2Deg / Mathf.Max(turnRadius, 1f) * .35f;
        float searchStart = finalLapStart + lapLength * .5f;
        float searchEnd = Mathf.Min(approach, finalLapStart + lapLength * .86f);
        for (float station = searchStart; station + 2f * step <= searchEnd; station += step)
        {
            if (FormationHeadingChange(station, step) >= threshold &&
                FormationHeadingChange(station + step, step) >= threshold &&
                FormationHeadingChange(station + 2f * step, step) >= threshold)
                return station;
        }

        return Mathf.Min(approach, finalLapStart + lapLength * .72f);
    }

    private float FormationHeadingChange(float station, float step)
    {
        TrackPoint(station, 0f, out Vector3 before, out _);
        TrackPoint(station + step, 0f, out Vector3 after, out _);
        before.y = after.y = 0f;
        return Vector3.Angle(before, after);
    }

    private float AdvanceFormationTireWeave(int index, (bool OnPitRoad, float Distance, float Lane) grid,
        float speed, float seconds)
    {
        bool onRacingSurface = !grid.OnPitRoad && grid.Distance >= pitTraffic.ExitDistance +
            Mathf.Max(formationMergeLength, FormationSeamLength) + 10f;
        float lane = FormationTrackLane(grid.Distance, drivingLanesReady ? drivingLanes[index] : grid.Lane);
        return AdvanceTireWeave(index, onRacingSurface, grid.Distance, lane, Mathf.Sign(grid.Lane),
            formationWeaveEnd, speed, seconds);
    }

    private void AdvanceCautionTireWeaves(float seconds)
    {
        if (cautionWeaveLateralG == null)
            return;

        if (stages?.IsCaution != true)
        {
            if (cautionWeaveSession)
            {
                ResetTireWeaveSchedule();
                System.Array.Clear(cautionWeaveLateralG, 0, cautionWeaveLateralG.Length);
                cautionWeaveSession = false;
            }
            return;
        }

        if (!cautionWeaveSession)
        {
            ResetTireWeaveSchedule();
            cautionWeavePitEntry = float.NaN;
            cautionWeaveSession = true;
        }
        if (stages.PacePitEntry != cautionWeavePitEntry)
        {
            cautionWeavePitEntry = stages.PacePitEntry;
            cautionWeaveEnd = FinalFormationWeaveEnd(cautionWeavePitEntry);
        }

        for (int i = 0; i < cars.Length; i++)
        {
            var car = trafficCars[i];
            bool eligible = stages.CanWarmTires && cars[i].gameObject.activeSelf &&
                !car.InPit && !car.InGarage && !car.Retired && !crashes[i].Active &&
                !SessionRun.Finished(i) && !SessionRun.HasTerminalFailure(i) &&
                SessionRun.FlatTireMask(i) == 0 && !car.ApronEntryActive && !car.ApronExitActive &&
                car.TrackDistance - car.LastExit > 45f;
            float lane = drivingLanes[i];
            cautionWeaveLateralG[i] = AdvanceTireWeave(i, eligible, car.TrackDistance, lane, 0f,
                cautionWeaveEnd, SessionRun.CurrentSpeed(i), seconds);
        }
    }

    private float AdvanceTireWeave(int index, bool eligible, float distance, float lane, float side,
        float weaveEnd, float speed, float seconds)
    {
        ref TireWeave weave = ref formationTireWeaves[index];
        float previousOffset = weave.Offset;
        float previousLateralSpeed = weave.LateralSpeed;
        weave.Offset = 0f;

        if (eligible && distance < weaveEnd && speed >= 10f)
        {
            if (!weave.Active)
            {
                weave.Wait -= seconds;
                if (weave.Wait <= 0f &&
                    weaveEnd - distance > Mathf.Max(speed, TrackState001RaceStart.PaceSpeed) * TireWeaveDuration + 4f)
                {
                    weave.Active = true;
                    weave.Elapsed = 0f;
                }
            }

            if (weave.Active)
            {
                weave.Elapsed += seconds;
                if (weave.Elapsed >= TireWeaveDuration)
                {
                    weave.Active = false;
                    weave.Wait = 7f + (float)tireWeaveRandom.NextDouble() * 14f;
                }
                else
                {
                    float halfWidth = Mathf.Max(raceCarHalfWidths[index], VehicleCollision001.ContactWidth * .5f);
                    weave.Offset = FormationWeaveOffset(weave.Elapsed, side, lane,
                        RoadWidths(distance).x * .5f, halfWidth);
                }
            }
        }
        else
        {
            if (weave.Active)
                weave.Wait = 7f + (float)tireWeaveRandom.NextDouble() * 14f;
            weave.Active = false;
        }

        weave.LateralSpeed = (weave.Offset - previousOffset) / seconds;
        weave.LaneSlope = speed >= 10f ? Mathf.Clamp(weave.LateralSpeed / speed, -.12f, .12f) : 0f;
        return eligible ? Mathf.Clamp((weave.LateralSpeed - previousLateralSpeed) / (seconds * 9.80665f), -.65f, .65f) : 0f;
    }

    private static float FormationWeaveOffset(float elapsed, float side, float lane, float roadHalf, float carHalf)
    {
        float lobe = elapsed / TireWeaveLobeSeconds;
        int index = Mathf.FloorToInt(lobe);
        bool outward = index % 2 == 0;
        float clearance = carHalf + TireWeaveClearance;
        // Reserve each half for opening double-file rows. Single-file caution
        // traffic uses both directions within the same pavement clearance.
        float direction = (side == 0f ? 1f : side) * (outward ? 1f : -1f);
        float room = side != 0f && !outward ? side * lane - clearance : roadHalf - direction * lane - clearance;
        float amplitude = Mathf.Clamp(room, 0f, outward || side == 0f ? .85f : .42f);
        float shape = Mathf.Sin(Mathf.PI * (lobe - index));
        return direction * amplitude * shape * shape;
    }
}
