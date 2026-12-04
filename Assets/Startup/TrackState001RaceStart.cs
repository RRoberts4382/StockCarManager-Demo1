using System;
using UnityEngine;

internal sealed class TrackState001RaceStart
{
    internal const double OpeningDelay = 5.0;
    internal float PaceSpeed { get; }
    private const float FormationPositionVariation = .55f;
    private const float VariationFadeDistance = 120f;
    private const float RolloutAcceleration = 3.4f;
    private const float FirstRowReactionSeconds = .45f;
    private const float FollowingRowReactionSeconds = .30f;
    private const float PackUpPitSpeedFraction = .74f;
    private const float PackUpSpreadTolerance = 2.5f;
    private const float MaxClosingSpeed = 6f;
    private const float PaceGapAllowance = 2.5f;

    private struct FormationRow
    {
        public float Station;
        public float PreviousStation;
        public float Speed;
    }
    private readonly TrackPitTraffic pit;
    private readonly int[] slots;
    private readonly float rowSpacing;
    private readonly float lightsOffAt;
    private readonly float peelOffAt;
    private readonly float greenAt;
    private readonly float parkingDistance;
    private readonly FormationRow[] formationRows;
    private readonly float positionVariation;
    private float progress;
    private float rolloutSeconds;
    private float fieldLead;
    private float paceLead;
    private float flashTime;
    private float paceSpeed;
    private float pitReturnSpeed;
    private bool fieldPacked;
    private float previousFieldLead;
    private float previousFlashTime;
    private TrackPitTraffic.Car returningPaceCar;

    public SessionTrackState State { get; private set; } = SessionTrackState.TrackClosed;
    public int SecondsUntilRelease { get; private set; } = (int)OpeningDelay;
    internal bool OneToGo => State == SessionTrackState.Pacing && paceLead >= lightsOffAt;
    internal bool PaceLightsEnabled => paceLead < lightsOffAt;
    internal float PaceLightTime => flashTime;
    public bool LightsVisible => PaceLightsEnabled && flashTime % 0.5f < 0.25f;
    internal bool PaceReturning => returningPaceCar != null;
    internal float PacePitEntry => peelOffAt;
    internal Func<float, bool, float> PaceBaySpeedLimit { get; set; }
    public float TimingStartLine { get; }
    public float FormationProgress => progress;
    internal float GreenDistance => greenAt;
    internal float? OnTrackFieldLead => formationRows[0].Station >= pit.RouteLength ? fieldLead : null;

    public float RacingSpeed(float targetSpeed, float secondsSinceGreen) =>
        Mathf.Lerp(PaceSpeed, targetSpeed, Mathf.Clamp01(secondsSinceGreen / 3f));

    public TrackState001RaceStart(TrackPitTraffic pit, int[] slots, float startLine,
        float lapLength, float zoneStart, float zoneEnd, System.Random random, float paceTargetSpeed)
    {
        this.pit = pit;
        this.slots = slots;
        PaceSpeed = paceTargetSpeed;
        int rows = (slots.Length + 1) / 2;
        rowSpacing = Math.Min(4.5f, pit.RoadLength / (rows + 2));
        positionVariation = Mathf.Clamp((rowSpacing - VehicleCollision001.ContactLength - .15f) * .5f,
            0f, FormationPositionVariation);
        formationRows = new FormationRow[rows];
        // Center the race grid on the through lane, with the pace car one row ahead.
        float gridHalfLength = (rows - 1) * rowSpacing * .5f;
        float pitRoadMidpoint = (pit.RoadStart + pit.RoadEnd) * .5f;
        progress = pitRoadMidpoint + gridHalfLength + rowSpacing;
        for (int row = 0; row < rows; row++)
        {
            float station = progress - (row + 1) * rowSpacing;
            formationRows[row].Station = formationRows[row].PreviousStation = station;
        }
        fieldLead = ToTrackDistance(formationRows[0].Station);
        parkingDistance = pit.ParkingDistance;

        lightsOffAt = NextAtOrAfter(pit.ExitDistance, startLine, lapLength);
        peelOffAt = NextAtOrAfter(lightsOffAt, pit.EntryDistance, lapLength);
        float restart = zoneStart + (zoneEnd - zoneStart) * (float)random.NextDouble();
        greenAt = NextAtOrAfter(peelOffAt + 0.01f, startLine + restart, lapLength);
        TimingStartLine = NextAtOrAfter(greenAt, startLine, lapLength);
    }

    private static float NextAtOrAfter(float distance, float marker, float lapLength) =>
        marker + Mathf.Ceil((distance - marker) / lapLength) * lapLength;

    public void UpdateOpening(double visibleSeconds, double openingDelay = OpeningDelay)
    {
        flashTime = (float)visibleSeconds;
        SecondsUntilRelease = Math.Max(0, (int)Math.Ceiling(openingDelay - visibleSeconds));
        if (visibleSeconds >= openingDelay)
            State = SessionTrackState.Pacing;
    }

    public void Advance(float seconds)
    {
        previousFlashTime = flashTime;
        flashTime += seconds;
        if (State == SessionTrackState.Pacing)
        {
            previousFieldLead = fieldLead;
            rolloutSeconds += seconds;

            // Keep the pace car below the pit limit while the staggered rows close up.
            // Hold that speed until the tail has cleared the pit exit as well.
            float tailGap = progress - formationRows.Length * rowSpacing - formationRows[^1].Station;
            if (rolloutSeconds >= RowReactionDelay(formationRows.Length - 1) &&
                tailGap <= PackUpSpreadTolerance)
                fieldPacked = true;
            float packUpSpeed = Mathf.Min(PaceSpeed, pit.SpeedLimit * PackUpPitSpeedFraction);
            float paceTarget = fieldPacked && formationRows[^1].Station >= pit.RouteLength ? PaceSpeed : packUpSpeed;
            if (progress >= pit.RouteLength && returningPaceCar == null)
            {
                float leadGap = progress - formationRows[0].Station - rowSpacing;
                float correction = (PaceGapAllowance - leadGap) * .9f;
                paceTarget = Mathf.Min(paceTarget, Mathf.Max(packUpSpeed, formationRows[0].Speed + correction));
            }
            if (PaceBaySpeedLimit != null)
                paceTarget = Mathf.Min(paceTarget, PaceBaySpeedLimit(progress, false));
            float aheadPreviousStation = progress;
            progress += RolloutTravel(progress, rolloutSeconds, seconds, paceTarget, ref paceSpeed);
            paceLead = ToTrackDistance(progress);

            float aheadSpeed = paceSpeed;
            float nextStation = progress - rowSpacing;
            float greenStation = pit.RouteLength + greenAt - pit.ExitDistance;
            for (int row = 0; row < formationRows.Length; row++)
            {
                ref FormationRow formation = ref formationRows[row];
                formation.PreviousStation = formation.Station;
                float rowSeconds = rolloutSeconds - RowReactionDelay(row);
                float gap = Mathf.Max(0f, aheadPreviousStation - rowSpacing - formation.PreviousStation);
                float target = Mathf.Min(PaceSpeed, aheadSpeed + Mathf.Min(gap * .9f, MaxClosingSpeed));
                float travel = RolloutTravel(formation.Station, rowSeconds, seconds, target, ref formation.Speed);
                float limit = row == 0 ? Mathf.Min(nextStation, greenStation) : nextStation;
                formation.Station = Mathf.Min(formation.Station + travel, Mathf.Max(formation.Station, limit));
                if (formation.Station < formation.PreviousStation + travel)
                    formation.Speed = (formation.Station - formation.PreviousStation) / seconds;
                nextStation = formation.Station - rowSpacing;
                aheadPreviousStation = formation.PreviousStation;
                aheadSpeed = formation.Speed;
            }
            fieldLead = formationRows[0].Station >= greenStation
                ? greenAt : ToTrackDistance(formationRows[0].Station);
            if (returningPaceCar == null && paceLead >= peelOffAt)
            {
                returningPaceCar = new TrackPitTraffic.Car { TrackDistance = peelOffAt, InPit = true };
                pitReturnSpeed = paceSpeed;
                seconds = Mathf.Clamp((paceLead - peelOffAt) / paceSpeed, 0f, seconds);
            }
            if (fieldLead >= greenAt)
                State = SessionTrackState.TrackOpen;
        }

        if (returningPaceCar != null)
        {
            float previousReturnSpeed = pitReturnSpeed;
            float returnTarget = Mathf.Min(PaceSpeed, pit.SpeedLimit);
            if (PaceBaySpeedLimit != null)
                returnTarget = Mathf.Min(returnTarget, PaceBaySpeedLimit(returningPaceCar.PitDistance, true));
            pitReturnSpeed = Mathf.MoveTowards(pitReturnSpeed, returnTarget,
                RolloutAcceleration * seconds);
            pit.Advance(returningPaceCar, seconds, (previousReturnSpeed + pitReturnSpeed) * .5f, parkingDistance);
        }
    }

    public (bool OnPitRoad, float Distance, float Lane) GridPosition(int index, float lane)
    {
        int slot = slots[index];
        int row = slot / 2;
        float distance = formationRows[row].Station;
        float side = slot % 2 == 0 ? -lane : lane;
        // Both cars in a row drift together, keeping the two lanes apart.
        float pitLane = lane > 0f
            ? side + PitVariationBlend(distance, rolloutSeconds - RowReactionDelay(row)) *
                PaceSpeedVariation(row, flashTime, Mathf.Min(.08f, lane * .1f))
            : side;
        return distance < pit.RouteLength ? (true, distance, pitLane)
            : (false, ToTrackDistance(distance) + FormationVariation(index, distance, fieldLead, flashTime), side);
    }

    private float ToTrackDistance(float station) => pit.ExitDistance + (station - pit.RouteLength);

    private static float RowReactionDelay(int row) => FirstRowReactionSeconds + row * FollowingRowReactionSeconds;

    private float RolloutTravel(float station, float movingSeconds, float stepSeconds, float targetSpeed, ref float speed)
    {
        float seconds = Mathf.Clamp(movingSeconds, 0f, stepSeconds);
        bool onPitRoad = pit.HoldsPitSpeedAt(station);
        if (onPitRoad)
        {
            targetSpeed = Mathf.Min(pit.SpeedLimit, targetSpeed);
            float variation = .0125f + PaceSpeedVariation(0, flashTime + 3f, .0125f);
            targetSpeed *= 1f - PitVariationBlend(station, movingSeconds) * variation;
        }

        float previousSpeed = speed;
        speed = Mathf.Min(onPitRoad ? pit.SpeedLimit : PaceSpeed,
            Mathf.MoveTowards(speed, targetSpeed, RolloutAcceleration * seconds));
        return (previousSpeed + speed) * .5f * seconds;
    }

    private float PitVariationBlend(float distance, float movingSeconds)
    {
        float room = Mathf.Min(distance - pit.RoadStart, pit.RoadEnd - distance);
        return Mathf.SmoothStep(0f, 1f, room / 12f) * Mathf.SmoothStep(0f, 1f, movingSeconds);
    }

    internal float PacedMeters(int index)
    {
        FormationRow row = formationRows[slots[index] / 2];
        float previousVariation = FormationVariation(index, row.PreviousStation, previousFieldLead, previousFlashTime);
        float currentVariation = FormationVariation(index, row.Station, fieldLead, flashTime);
        return Mathf.Max(0f, row.Station - row.PreviousStation + currentVariation - previousVariation);
    }

    private float FormationVariation(int index, float distance, float lead, float time)
    {
        float leavingPit = Mathf.SmoothStep(0f, 1f, (distance - pit.RouteLength) / VariationFadeDistance);
        float approachingGreen = Mathf.SmoothStep(0f, 1f, (greenAt - lead) / VariationFadeDistance);
        return PaceSpeedVariation(index, time, positionVariation) * leavingPit * approachingGreen;
    }

    internal static float PaceSpeedVariation(int index, float elapsed, float amplitude) =>
        amplitude * Mathf.Sin(elapsed * (.21f + .014f * (index % 5)) + index * 2.399963f);

    public (bool OnPitRoad, float Distance, float ParkingBlend) PacePosition()
    {
        if (returningPaceCar != null)
            return (true, returningPaceCar.PitDistance,
                Mathf.Clamp01(1f - (parkingDistance - returningPaceCar.PitDistance) / 8f));
        return progress < pit.RouteLength ? (true, progress, 0f) : (false, paceLead, 0f);
    }
}
