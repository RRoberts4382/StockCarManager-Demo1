using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float UnloadedBodyRoll = 2f;
    private const float LoadedBodyRoll = -2f;
    // Clearance on the normalized 2.9 m display car, measured from its wheel contact plane.
    private const float UnderbodyClearance = .062f;
    private readonly struct TrackBump
    {
        public readonly float LapFraction;
        public readonly float LengthMeters;
        public readonly float CompressionMeters;

        public TrackBump(float lapFraction, float lengthMeters, float compressionMeters)
        {
            LapFraction = lapFraction;
            LengthMeters = lengthMeters;
            CompressionMeters = compressionMeters;
        }
    }

    private TrackBump[] trackBumps = Array.Empty<TrackBump>();
    private float fullBumpCompressionSpeed;

    private void PrepareTrackBumps(TrackDefinition track)
    {
        // Layout stations follow the track datum rather than the session's start/finish line.
        trackBumps = track.id switch
        {
            LasVegasTrackId => new TrackBump[] { new(.221f, 16f, .022f), new(.257f, 18f, .049f), new(.288f, 14f, .031f) },
            TexasTrackId => new TrackBump[] { new(.690f, 16f, .028f), new(.754f, 17f, .049f), new(.819f, 15f, .034f) },
            PoconoTrackId => new TrackBump[] { new(.480f, 16f, .048f), new(.501f, 14f, .031f) },
            // COTA Turn 1 braking, the esses, and braking at the end of the back straight.
            CotaTrackId => new TrackBump[] { new(.061f, 14f, .032f), new(.204f, 14f, .035f), new(.510f, 19f, .044f) },
            DoverTrackId => new TrackBump[] { new(.123f, 17f, .036f), new(.393f, 15f, .027f),
                new(.623f, 18f, .042f), new(.893f, 16f, .029f) },
            _ => CreateSeededTrackBumps(track.id, lapLength)
        };
        float ovalSpeed = Mathf.Lerp(22f, 55f, Mathf.InverseLerp(.25f, 1.25f, track.lengthMiles));
        fullBumpCompressionSpeed = track.majorStyle == "Road" ? 38f : track.surface == "Dirt" ? Mathf.Min(ovalSpeed, 32f) : ovalSpeed;
    }

    private static TrackBump[] CreateSeededTrackBumps(int trackId, float length)
    {
        // Keep the same bumps each lap and across sessions, without consuming race randomness.
        var random = new System.Random(unchecked(trackId * 16777619));
        var bumps = new TrackBump[random.Next(1, 3)];
        for (int i = 0; i < bumps.Length; i++)
        {
            float station = bumps.Length == 1
                ? Mathf.Lerp(.08f, .86f, (float)random.NextDouble())
                : .08f + i * .44f + .34f * (float)random.NextDouble();
            float width = Mathf.Min(length * .08f, Mathf.Lerp(11f, 19f, (float)random.NextDouble()));
            float compression = Mathf.Lerp(.024f, .045f, (float)random.NextDouble());
            bumps[i] = new TrackBump(station, width, compression);
        }

        return bumps;
    }

    private struct BodySuspension
    {
        public float CorneringLoad;
        public float Heave, Pitch;
        public bool Scraping;
        public CornerYaw BodyYaw;
        public float Roll => Mathf.Lerp(UnloadedBodyRoll, LoadedBodyRoll, CorneringLoad);

        public Pose LocalYawPose(Vector3 yawPivot)
        {
            Quaternion rotation = Quaternion.AngleAxis(BodyYaw.Degrees, Vector3.up);
            return new Pose(yawPivot - rotation * yawPivot, rotation);
        }

        public Pose LocalBodyPose(Pose yaw) =>
            new Pose(yaw.position + Vector3.up * Heave, yaw.rotation * Quaternion.Euler(Pitch, 0f, Roll));
    }

    private struct CornerYaw
    {
        private const float EntryThreshold = .12f;
        private const float ExitThreshold = .055f;
        private const float ChancePerPhase = .35f;
        internal const float MaximumDegrees = 5f;
        private const float MinimumDuration = .46f;
        private const float MaximumDuration = 3.04f;
        private const float MaximumStartDelay = .08f;
        private const float SlowdownStartSpeed = 35f; // About 78 mph.
        private const float FullSlowdownSpeed = 85f; // About 190 mph.
        private const float MaximumDurationScale = 2f;
        public const float ExitLookAhead = MaximumDuration + MaximumStartDelay;

        private int turnDirection;
        private bool exitConsidered;
        private float amplitude, elapsed, duration, startDelay, yawScale;

        private bool Active => elapsed < duration;
        public float Degrees
        {
            get
            {
                if (!Active || elapsed <= 0f)
                    return 0f;
                float envelope = Mathf.Sin(Mathf.PI * elapsed / duration);
                return amplitude * envelope * envelope * yawScale;
            }
        }

        public void Advance(float currentTurn, float turnAhead, float speed, float seconds, System.Random random,
            bool roadCourse, float signedCurvature)
        {
            if (!roadCourse && currentTurn >= 0f)
            {
                this = default;
                return;
            }

            // A pulse can outlast a bend. End it on a reversal so its old sign
            // cannot swing the rear toward the apex of the next bend.
            if (roadCourse && Active && amplitude * signedCurvature < 0f)
                elapsed = duration;

            // Ramp out through zero curvature. Unity's signed yaw turns the
            // nose toward the corner and moves the rear in the opposite direction.
            const float fullYawCurvature = .00015f;
            yawScale = roadCourse
                ? Mathf.SmoothStep(0f, 1f, Mathf.Abs(signedCurvature) / fullYawCurvature)
                : Mathf.SmoothStep(0f, 1f, -currentTurn / EntryThreshold);
            if (Active)
            {
                float delay = Mathf.Min(startDelay, seconds);
                startDelay -= delay;
                float speedBlend = Mathf.InverseLerp(SlowdownStartSpeed, FullSlowdownSpeed, speed);
                float durationScale = Mathf.SmoothStep(1f, MaximumDurationScale, speedBlend);
                // Slow the pulse clock so speed changes never jump to another yaw angle.
                elapsed = Mathf.Min(duration, elapsed + (seconds - delay) / durationScale);
            }

            // The lower exit threshold keeps shallow changes in curvature from retriggering an entry.
            if (turnDirection * currentTurn <= ExitThreshold)
            {
                int nextDirection = Mathf.Abs(currentTurn) >= EntryThreshold ? (int)Mathf.Sign(currentTurn) : 0;
                if (turnDirection != nextDirection)
                {
                    turnDirection = nextDirection;
                    exitConsidered = false;
                    if (turnDirection != 0 && !Active)
                        TryStart(random, roadCourse, signedCurvature);
                }
                return;
            }

            if (!exitConsidered && !Active && turnDirection * turnAhead <= ExitThreshold)
            {
                exitConsidered = true;
                TryStart(random, roadCourse, signedCurvature);
            }
        }

        private void TryStart(System.Random random, bool roadCourse, float signedCurvature)
        {
            if ((roadCourse && turnDirection * signedCurvature <= 0f) || random.NextDouble() >= ChancePerPhase)
                return;

            // Left turns are negative, so the rear swings right around the front axle.
            amplitude = turnDirection * Mathf.Lerp(1f, MaximumDegrees, (float)random.NextDouble());
            duration = Mathf.Lerp(MinimumDuration, MaximumDuration, (float)random.NextDouble());
            elapsed = 0f;
            startDelay = MaximumStartDelay * (float)random.NextDouble();
        }
    }

    private struct ContactWiggle
    {
        private const float Damping = 4.5f;
        private const float AngularFrequency = 14f;
        private const float MaximumLateralKick = 4.5f;

        private float velocity;
        public float Offset { get; private set; }

        public void Kick(float signedClosingSpeed, bool sideContact)
        {
            // A bumper tap produces a smaller lateral kick than a hit to the door.
            float response = sideContact ? .60f : .32f;
            velocity = Mathf.Clamp(velocity + signedClosingSpeed * response, -MaximumLateralKick, MaximumLateralKick);
        }

        public void Advance(float seconds)
        {
            if (Offset == 0f && velocity == 0f)
                return;

            // Integrate the damped rebound over the simulation step, including at accelerated playback.
            float phase = AngularFrequency * seconds;
            float decay = Mathf.Exp(-Damping * seconds);
            float cosine = decay * Mathf.Cos(phase);
            float sine = decay * Mathf.Sin(phase);
            float previous = Offset;
            Offset = previous * cosine + (velocity + Damping * previous) * sine / AngularFrequency;
            velocity = velocity * cosine - (Damping * velocity +
                (Damping * Damping + AngularFrequency * AngularFrequency) * previous) * sine / AngularFrequency;
            if (Mathf.Abs(Offset) < .0003f && Mathf.Abs(velocity) < .004f)
                this = default;
        }
    }

    private readonly ContactWiggle[] contactWiggles = new ContactWiggle[CarCount];
    private readonly BodySuspension[] bodySuspensions = new BodySuspension[CarCount];
    private readonly VehicleCollision001.CornerYawSweep[] cornerYawSweeps = new VehicleCollision001.CornerYawSweep[CarCount];
    // Keep the yaw timing on its own random sequence.
    private readonly System.Random bodyYawRandom = new System.Random(Guid.NewGuid().GetHashCode());
    private ParticleSystem underbodySparks;

    private float RandomYawEngineRpmBoost(int index)
    {
        float maximumBoost = carTypes[index]?.randomYawEngineRpmBoost ?? 0f;
        float yaw = bodySuspensions[index].BodyYaw.Degrees;
        return maximumBoost * Mathf.Clamp01(Mathf.Abs(yaw) / CornerYaw.MaximumDegrees);
    }

    private void ResetBodySuspension()
    {
        Array.Clear(bodySuspensions, 0, bodySuspensions.Length);
        Array.Clear(contactWiggles, 0, contactWiggles.Length);
        Array.Clear(cornerYawSweeps, 0, cornerYawSweeps.Length);
        underbodySparks?.Clear(false);
    }

    private void KickContactWiggle(VehicleCollision001.BodyImpact impact)
    {
        if (impact.Second < 0 || impact.ClosingSpeed <= 0f)
            return;

        const float centeredContact = .02f;
        float firstOffset = impact.FirstOffset.x;
        float secondOffset = impact.SecondOffset.x;
        // A centered bumper tap has no clear lateral direction. Give the pair opposite reactions.
        float firstDirection = Mathf.Abs(firstOffset) >= centeredContact ? -Mathf.Sign(firstOffset)
            : Mathf.Abs(secondOffset) >= centeredContact ? Mathf.Sign(secondOffset)
            : ((impact.First + impact.Second) & 1) == 0 ? 1f : -1f;
        float secondDirection = Mathf.Abs(secondOffset) >= centeredContact ? -Mathf.Sign(secondOffset) : -firstDirection;
        if (!crashes[impact.First].Active)
            contactWiggles[impact.First].Kick(firstDirection * impact.ClosingSpeed, impact.FirstSide);
        if (!crashes[impact.Second].Active)
            contactWiggles[impact.Second].Kick(secondDirection * impact.ClosingSpeed, impact.SecondSide);
    }

    private (float Start, float Length)[] ovalYawTurns = Array.Empty<(float, float)>();

    private void PrepareOvalYawTurns(TrackDefinition track)
    {
        if (track.majorStyle != "Oval")
            return;
        if (customLayout == null)
        {
            ovalYawTurns = new[] { (straightLength, turnLength), (2f * straightLength + turnLength, turnLength) };
            return;
        }

        Vector3 Heading(float distance)
        {
            customLayout.Sample(Mathf.Repeat(distance, lapLength), out var tangent, out _);
            return tangent;
        }

        var (frontStart, frontEnd) = VehicleBehavior004.FrontstretchRange(track, lapLength, Heading);
        ovalYawTurns = VehicleBehavior004.MainTurns(lapLength, customLayout.InsideSign, Heading,
            frontStart * lapLength, Mathf.Repeat(frontEnd - frontStart, 1f) * lapLength);
    }

    private float ConstrainYawTurn(float distance, float turn)
    {
        if (definition.majorStyle != "Oval")
            return turn;
        if (turn >= 0f)
            return 0f;

        foreach (var (start, length) in ovalYawTurns)
        {
            float fromStart = Mathf.Repeat(distance - start, lapLength);
            if (fromStart >= length)
                continue;

            // Fade within the corner so yaw reaches zero before the straight.
            float shoulder = Mathf.Min(35f, length * .12f);
            float edgeDistance = Mathf.Min(fromStart, length - fromStart);
            return turn * Mathf.SmoothStep(0f, 1f, edgeDistance / shoulder);
        }
        return 0f;
    }

    private void AdvanceCornerYaw(float seconds)
    {
        for (int i = 0; i < cars.Length; i++)
        {
            cornerYawSweeps[i] = default;
            if (!cars[i].gameObject.activeSelf)
                continue;

            var traffic = isQualifying ? (i == 0 ? qualifying?.Car : null) : trafficCars?[i];
            float distance = traffic?.TrackDistance ?? sessionDistances[i];
            float speed = SessionRun.CurrentSpeed(i);
            bool onTrack = CanUseBodySuspension(i, traffic) && !SessionRun.Finished(i);
            bool canStartYaw = onTrack && speed > 8f;
            float ahead = distance + speed * CornerYaw.ExitLookAhead;
            float turn = canStartYaw ? ConstrainYawTurn(distance, SessionRun.TireHandlingTurnAt(distance)) : 0f;
            float turnAhead = canStartYaw ? ConstrainYawTurn(ahead, SessionRun.TireHandlingTurnAt(ahead)) : 0f;
            ref var yaw = ref bodySuspensions[i].BodyYaw;
            float startYaw = yaw.Degrees;
            bool roadCourse = definition.majorStyle == "Road";
            float signedCurvature = roadCourse && canStartYaw ? SessionRun.SignedTrackCurvatureAt(distance) : 0f;
            yaw.Advance(turn, turnAhead, speed, seconds, bodyYawRandom, roadCourse, signedCurvature);
            if (roadCourse ? startYaw * signedCurvature <= 0f : turn >= 0f)
                startYaw = 0f;
            var visuals = carVisualLods[i];
            bool bodyYaws = onTrack && visuals?.Current?.SupportsBodyTravel == true;
            var pivot = visuals?.BodyYawPivot ?? Vector3.zero;
            float halfWidth = raceCarHalfWidths[i] > 0f ? raceCarHalfWidths[i] : VehicleCollision001.ContactWidth * .5f;
            cornerYawSweeps[i] = new VehicleCollision001.CornerYawSweep(
                bodyYaws ? startYaw : 0f, bodyYaws ? yaw.Degrees : 0f, new Vector2(pivot.x, pivot.z), halfWidth);
        }
    }

    private bool CanUseBodySuspension(int index, TrackPitTraffic.Car traffic) =>
        traffic?.InPit != true && traffic?.ApronEntryActive != true && traffic?.ApronExitActive != true &&
        (traffic?.FlatTireLaneBlend ?? 0f) == 0f && !crashes[index].Active && !SessionRun.Retired(index) &&
        !iowaRecoveredCars[index].HasValue && (index != 0 || !NorthWilkesboroGarageOffPitRoute) &&
        (raceStart == null || raceReleased);

    private void SampleBodySuspension()
    {
        // Follow the changing load with the same time response at every playback speed.
        float rollResponse = 1f - Mathf.Exp(-SessionStep / .22f);
        float pitchResponse = 1f - Mathf.Exp(-SessionStep / .14f);
        float minimumBumpSpeed = fullBumpCompressionSpeed * (30f / 55f);
        for (int i = 0; i < cars.Length; i++)
        {
            if (!cars[i].gameObject.activeSelf)
                continue;

            ref var suspension = ref bodySuspensions[i];
            var traffic = isQualifying ? (i == 0 ? qualifying?.Car : null) : trafficCars?[i];
            float distance = traffic?.TrackDistance ?? sessionDistances[i];
            float speed = SessionRun.CurrentSpeed(i);
            bool onTrack = CanUseBodySuspension(i, traffic);
            float load = onTrack ? SessionRun.VisualCorneringLoadAt(distance, speed) : 0f;
            suspension.CorneringLoad = Mathf.Lerp(suspension.CorneringLoad, load, rollResponse);
            bool underDriverControl = !crashes[i].Active && !SessionRun.Retired(i) && !SessionRun.Finished(i);
            float pitch = underDriverControl ? PedalPitch(SessionRun.ThrottleInput(i), SessionRun.BrakeInput(i)) : 0f;
            suspension.Pitch = Mathf.Lerp(suspension.Pitch, pitch, pitchResponse);

            suspension.Heave = 0f;
            float peakBumpCompression = 0f;
            if (onTrack && speed > minimumBumpSpeed)
            {
                float bumpLoad = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(minimumBumpSpeed, fullBumpCompressionSpeed, speed));
                suspension.Heave = SampleTrackBumpHeave(distance, out peakBumpCompression) * bumpLoad;
                peakBumpCompression *= bumpLoad;
            }

            bool wasScraping = suspension.Scraping;
            suspension.Scraping = false;
            if (suspension.Heave >= 0f)
                continue;

            var visual = carVisualLods[i].Current;
            if (!visual.SupportsBodyTravel)
                continue;

            Pose yawPose = suspension.LocalYawPose(carVisualLods[i].BodyYawPivot);
            Pose bodyPose = suspension.LocalBodyPose(yawPose);
            var vehicle = SessionRun.Vehicle(i);
            var setup = SessionRun.SetupForCar(i);
            float halfWidth = raceCarHalfWidths[i] * .76f;
            float lowestClearance = float.PositiveInfinity;
            float contactPressureDrop = 0f;
            float compressionWeight = Mathf.Clamp01(-suspension.Heave / .02f);
            float contactPressureLoss = 0f;
            Vector3 contact = Vector3.zero;
            for (int corner = 0; corner < 4; corner++)
            {
                bool right = (corner & 1) != 0;
                float coldPressure = VehicleSpeed003.ColdPressure(setup, corner, vehicle?.GetTire(corner));
                float pressureLoss = Mathf.Clamp01((1f - coldPressure / (right ? 46f : 28f)) / .35f);
                // Probe the corners of the splitter and floor against the wheel contact plane.
                var point = bodyPose.position + bodyPose.rotation *
                    new Vector3(right ? halfWidth : -halfWidth, UnderbodyClearance, corner < 2 ? 1.10f : -.96f);
                float pressureDrop = .008f * pressureLoss * compressionWeight;
                float clearance = point.y - pressureDrop;
                if (clearance >= lowestClearance)
                    continue;

                lowestClearance = clearance;
                contact = point;
                contactPressureLoss = pressureLoss;
                contactPressureDrop = pressureDrop;
            }

            float remainingCompression = Mathf.Max(0f, peakBumpCompression + suspension.Heave);
            suspension.Heave -= contactPressureDrop;
            suspension.Scraping = lowestClearance <= 0f;
            if (!suspension.Scraping)
                continue;

            suspension.Heave -= lowestClearance;
            if (!wasScraping)
            {
                float yaw = looseSetupYawAngles[i];
                Vector3 axle = visual.Wheels?.FrontAxleCenter ?? Vector3.forward * RearAxleHeading.CenterToRearAxle;
                contact.y = 0f;
                contact = axle + Quaternion.AngleAxis(yaw, Vector3.up) * (contact - axle);
                // The first touch can be shallow even when the car is still compressing.
                PlayUnderbodyContactAudio(i, contact, remainingCompression - lowestClearance);
                if (TrackSkyIsNight && raceCamera.enabled)
                    EmitUnderbodySparks(cars[i], contact, speed, contactPressureLoss);
            }
        }
    }

    private static float PedalPitch(float throttle, float brake)
    {
        // Positive pitch about local right tips the nose down. Braking has the stronger response.
        return 1.7f * brake - .65f * throttle * (1f - brake);
    }

    private float SampleTrackBumpHeave(float distance, out float peakCompression)
    {
        peakCompression = 0f;
        float station = Mathf.Repeat(distance, lapLength);
        foreach (var bump in trackBumps)
        {
            float progress = (station - bump.LapFraction * lapLength) / bump.LengthMeters;
            if (progress is < 0f or >= 1f)
                continue;

            // A smooth compression followed by a smaller rebound, both returning to rest.
            const float reboundStart = .60f;
            bool compressing = progress < reboundStart;
            if (compressing)
                peakCompression = bump.CompressionMeters;
            float phase = compressing ? progress / reboundStart : (progress - reboundStart) / (1f - reboundStart);
            float envelope = Mathf.Sin(Mathf.PI * phase);
            return envelope * envelope * bump.CompressionMeters * (compressing ? -1f : .28f);
        }

        return 0f;
    }

    private Func<int, int> pitTrackFacingSide;

    private int PitTrackFacingSide(int index)
    {
        if (customLayout == null)
            return 1;

        var car = cars[index];
        Vector3 position = car.localPosition;
        float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, position);
        float halfWidth = RoadWidths(station).x * .5f;
        float nearLane = Mathf.Clamp(TrackLaneAtPoint(station, position), -halfWidth, halfWidth);
        Vector3 towardTrack = TrackPoint(station, nearLane, out _, out _) - position;
        Vector3 carRight = car.localRotation * Vector3.right;
        float side = towardTrack.x * carRight.x + towardTrack.z * carRight.z;
        if (Mathf.Abs(side) < .001f)
        {
            towardTrack = TrackPoint(station, 0f, out _, out _) - position;
            side = towardTrack.x * carRight.x + towardTrack.z * carRight.z;
        }
        return side < 0f ? -1 : 1;
    }

    private Pose PitJackPose(int index, CarVisual visual)
    {
        float lift = pitStops?.TireJackLift(index, pitTrackFacingSide ??= PitTrackFacingSide) ?? 0f;
        if (lift == 0f)
            return Pose.identity;

        float side = Mathf.Sign(lift);
        float halfTireSpan = Mathf.Max(.3f, raceCarHalfWidths[index] * .8f);
        float tireSpan = 2f * halfTireSpan;
        Vector3 pivot = Vector3.left * (side * halfTireSpan);
        Vector3 axis = Vector3.forward;
        var wheels = visual.Wheels;
        if (wheels?.TireContact(true, -side) is Vector3 front &&
            wheels.TireContact(false, -side) is Vector3 rear && front.z - rear.z > .05f)
        {
            // The two tires opposite the jack stay planted on the pit surface.
            pivot = (front + rear) * .5f;
            axis = (front - rear).normalized;
            if (wheels.TireContact(true, side) is Vector3 liftedFront &&
                wheels.TireContact(false, side) is Vector3 liftedRear)
                tireSpan = Mathf.Max(.3f, Mathf.Abs((liftedFront.x + liftedRear.x) * .5f - pivot.x));
        }

        const float fullLiftMeters = .12f;
        float angle = Mathf.Asin(Mathf.Min(.25f, fullLiftMeters * Mathf.Abs(lift) / tireSpan)) * Mathf.Rad2Deg;
        Quaternion rotation = Quaternion.AngleAxis(side * angle, axis);
        return new Pose(pivot - rotation * pivot, rotation);
    }

    private void PresentBodySuspension(int index, CarVisual visual)
    {
        if (!visual.SupportsBodyTravel)
            return;

        var suspension = bodySuspensions[index];
        Pose yaw = suspension.LocalYawPose(carVisualLods[index].BodyYawPivot);
        Pose pose = suspension.LocalBodyPose(yaw);
        visual.Body.SetLocalPositionAndRotation(pose.position, pose.rotation);

        // Rear tires follow the yaw about the front axle while retaining their pavement height.
        visual.Wheels?.PresentRearYaw(yaw);
        if (visual.FallbackRearTires != null)
            visual.FallbackRearTires.SetLocalPositionAndRotation(yaw.position + yaw.rotation * visual.FallbackRearTiresCenter,
                yaw.rotation);
    }

    private void PresentBodySuspension()
    {
        for (int i = 0; i < cars.Length; i++)
            if (cars[i] != null && cars[i].gameObject.activeSelf && carVisualLods[i]?.Current is CarVisual visual)
                PresentBodySuspension(i, visual);

        if (UsesWatkinsGlenGeometry)
            PresentWatkinsKerbContacts();

        if (raceCamera != null && raceCamera.enabled && ViewAngle is (CameraAngle.Hood or CameraAngle.InCar))
            ApplyCameraPose();

        if (underbodySparks == null)
            return;

        if (!TrackSkyIsNight)
            underbodySparks.Clear(false);
        else if (sessionSpeed != 0 && raceCamera.enabled)
            underbodySparks.Simulate(Time.deltaTime, false, false, false);
    }

    private void EmitUnderbodySparks(Transform car, Vector3 contact, float speed, float pressureLoss)
    {
        if (underbodySparks == null)
        {
            if (!LoadFireworkMaterial())
                return;
            underbodySparks = CreateTrackSparkEmitter("Underbody scrape sparks", transform, 192, .9f,
                ParticleSystemRenderMode.Stretch);
            var renderer = underbodySparks.GetComponent<ParticleSystemRenderer>();
            renderer.velocityScale = .015f;
            renderer.lengthScale = 2f;
        }

        Vector3 origin = car.TransformPoint(contact + Vector3.up * .008f);
        int count = 5 + Mathf.RoundToInt(3f * pressureLoss);
        for (int i = 0; i < count; i++)
        {
            float spread = i / (float)(count - 1);
            underbodySparks.Emit(new ParticleSystem.EmitParams
            {
                position = origin,
                // Carry some car velocity so the short streaks trail the moving contact point.
                velocity = car.TransformDirection(new Vector3(Mathf.Lerp(-2f, 2f, spread), .7f + .22f * (i % 3),
                    speed * .78f - 4f - 3f * spread)),
                startColor = Color.Lerp(new Color(1f, .82f, .44f), new Color(1f, .43f, .13f), spread),
                startSize = Mathf.Lerp(.035f, .015f, spread),
                startLifetime = Mathf.Lerp(.11f, .19f, spread)
            }, 1);
        }
    }
}
