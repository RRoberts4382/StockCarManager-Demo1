using UnityEngine;

internal sealed class TrackEngineAudio
{
    private const int ReferenceRpm = 4000; // Both recorded loops were pitch-normalized to this speed.
    private const int CharlotteReferenceRpm = 8230;
    private const float NearDistanceMeters = 18f;
    private const float EngineGain = 0.52f;
    private const float MixGainLimit = 0.9f;
    private const float ShiftCutSeconds = 0.11f;
    internal static float Volume { get; set; } = 1f;

    private readonly EngineVoice[] voices;
    private readonly int loopSamples;
    private readonly bool useCharlotteLoop;
    private readonly System.Func<int, float> randomYawRpmBoost;

    internal TrackEngineAudio(Transform[] cars, System.Func<int, float> randomYawRpmBoost)
    {
        this.randomYawRpmBoost = randomYawRpmBoost;
        AudioClip onThrottle = Resources.Load<AudioClip>("Startup/CupCharlotteContinuous");
        AudioClip offThrottle = null;
        useCharlotteLoop = onThrottle != null;
        if (!useCharlotteLoop && !TryLoadLoops(out onThrottle, out offThrottle))
        {
            Debug.LogWarning("The stock car engine needs a matched pair of on- and off-throttle audio loops.");
            voices = System.Array.Empty<EngineVoice>();
            return;
        }

        loopSamples = onThrottle.samples;
        voices = new EngineVoice[cars.Length];
        for (int i = 0; i < cars.Length; i++)
            voices[i] = new EngineVoice(cars[i], onThrottle, offThrottle);
    }

    internal void Update(Transform[] cars, RaceSessionRun run, Transform camera)
    {
        float totalGain = 0f;
        float elapsed = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        for (int i = 0; i < voices.Length; i++)
        {
            var voice = voices[i];
            double rpm = run.EngineRpm(i);
            if (!cars[i].gameObject.activeSelf || rpm <= 0.0)
            {
                voice.Stop();
                continue;
            }

            Vector3 direction = cars[i].position - camera.position;
            float distance = direction.magnitude;
            float distanceGain = DistanceGain(distance);
            float pan = 0.75f * Vector3.Dot(direction, camera.right) / Mathf.Max(3f, distance);
            double audibleRpm = rpm + randomYawRpmBoost(i);
            float pitch = useCharlotteLoop ? (float)(audibleRpm / CharlotteReferenceRpm) : PitchForRpm(audibleRpm);
            voice.Update(run.TransmissionGear(i), run.ThrottleInput(i), elapsed, pitch, pan, distanceGain);
            totalGain += voice.Gain;
        }

        float mixGain = totalGain > MixGainLimit ? MixGainLimit / totalGain : 1f;
        for (int i = 0; i < voices.Length; i++)
        {
            if (voices[i].Gain > 0f)
                voices[i].Play(mixGain, i * 7919 % loopSamples);
        }
    }

    internal void Stop()
    {
        foreach (var voice in voices)
            voice.Stop();
    }

    internal static bool TryLoadLoops(out AudioClip onThrottle, out AudioClip offThrottle)
    {
        onThrottle = Resources.Load<AudioClip>("Startup/StockCarEngineOnThrottle");
        offThrottle = Resources.Load<AudioClip>("Startup/StockCarEngineOffThrottle");
        return onThrottle != null && offThrottle != null &&
            onThrottle.samples == offThrottle.samples && onThrottle.frequency == offThrottle.frequency;
    }

    internal static float PitchForRpm(double rpm) => (float)(rpm / ReferenceRpm);
    internal static float DistanceGain(float meters) => NearDistanceMeters / (NearDistanceMeters + meters);

    internal sealed class EngineVoice
    {
        private readonly AudioSource loaded;
        private readonly AudioSource coast;
        private bool playing;
        private int gear;
        private float blend;
        private float shiftCut;
        internal float Gain { get; private set; }

        internal EngineVoice(Transform car, AudioClip onThrottle, AudioClip offThrottle)
        {
            loaded = MakeSource(car, onThrottle);
            coast = offThrottle != null ? MakeSource(car, offThrottle) : null;
        }

        private static AudioSource MakeSource(Transform car, AudioClip clip)
        {
            var source = car.gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            // The track camera supplies distance and pan, even when Unity's listener is elsewhere.
            source.spatialBlend = 0f;
            source.dopplerLevel = 0f;
            return source;
        }

        internal void Update(int nextGear, float throttle, float elapsed, float pitch, float pan, float distanceGain)
        {
            Gain = EngineGain * distanceGain;
            loaded.panStereo = pan;
            loaded.priority = Mathf.RoundToInt(Mathf.Lerp(180f, 48f, distanceGain));
            if (coast == null)
            {
                float pitchWeight = 1f - Mathf.Exp(-elapsed / 0.016f);
                float throttleWeight = 1f - Mathf.Exp(-elapsed / 0.055f);
                loaded.pitch = playing ? Mathf.Lerp(loaded.pitch, pitch, pitchWeight) : pitch;
                float target = Mathf.Clamp01(throttle);
                blend = playing ? Mathf.Lerp(blend, target, throttleWeight) : target;
                return;
            }

            if (playing && nextGear > gear)
                shiftCut = ShiftCutSeconds;
            gear = nextGear;
            float targetBlend = shiftCut > 0f ? 0f : Mathf.Clamp01(throttle);
            blend = playing ? Mathf.MoveTowards(blend, targetBlend, elapsed * (targetBlend < blend ? 18f : 10f)) : targetBlend;
            shiftCut = Mathf.Max(0f, shiftCut - elapsed);
            loaded.pitch = coast.pitch = pitch;
            coast.panStereo = pan;
            coast.priority = loaded.priority;
        }

        internal void Play(float mixGain, int sampleOffset)
        {
            float volume = Gain * mixGain * Volume;
            if (coast == null)
            {
                loaded.volume = volume * (0.58f + 0.42f * blend);
                if (!playing)
                {
                    loaded.timeSamples = sampleOffset;
                    loaded.PlayScheduled(AudioSettings.dspTime + 0.03);
                    playing = true;
                }
                return;
            }

            loaded.volume = volume * blend;
            coast.volume = volume * (1f - blend) * 0.8f;
            if (playing)
                return;

            // Start at the same DSP time and sample so the blend does not double the pitch.
            double start = AudioSettings.dspTime + 0.03;
            loaded.timeSamples = coast.timeSamples = sampleOffset;
            loaded.PlayScheduled(start);
            coast.PlayScheduled(start);
            playing = true;
        }

        internal void Stop()
        {
            if (playing)
            {
                if (loaded != null)
                    loaded.Stop();
                if (coast != null)
                    coast.Stop();
            }
            playing = false;
            shiftCut = 0f;
            Gain = 0f;
        }
    }
}
