using UnityEngine;

public sealed partial class TrackPreview
{
    private const float TireSlideAudioRange = 80f;
    private const float TireSlideMixGain = .46f;
    private const float TireSlideReleaseSeconds = .72f;
    private const float TireSlideStoppedSpeed = .10f;
    private (float Strength, float Speed)[] tireSlideSignals;
    private TireSlideVoice[] tireSlideVoices;
    private AudioClip tireSlideClip;
    private float[] tireSlideSamples;
    private int tireSlideSampleRate;
    private bool triedTireSlideClip;

    private sealed class TireSlideVoice
    {
        internal readonly AudioSource Source;
        internal readonly TireSlideSynthesis Synthesis;
        internal bool Playing;
        internal bool Sliding;
        internal float Gain;
        internal double LastSlidingTime;

        internal TireSlideVoice(AudioSource source, TireSlideSynthesis synthesis)
        {
            Source = source;
            Synthesis = synthesis;
        }

        internal void Stop()
        {
            if (Playing)
                Source.Stop();
            Synthesis.Reset();
            Playing = Sliding = false;
            Gain = 0f;
        }
    }

    private void UpdateTireSlideAudio()
    {
        if (sessionSpeed == 0)
            return;
        if (tireSlideSignals == null || SessionRun == null || SessionRun.Complete ||
            raceCamera == null || !raceCamera.enabled || CarNoiseVolume <= 0f)
        {
            if (tireSlideVoices != null)
                StopTireSlideAudio();
            return;
        }

        var camera = raceCamera.transform;
        double now = Time.unscaledTimeAsDouble;
        float gainStep = Mathf.Min(Time.unscaledDeltaTime, .05f) * 8f;
        for (int i = 0; i < tireSlideSignals.Length; i++)
        {
            var voice = tireSlideVoices?[i];
            var (strength, speed) = tireSlideSignals[i];
            // A stationary car cannot sustain a skid, even while the release sample is playing.
            if (speed <= TireSlideStoppedSpeed)
            {
                if (voice?.Playing == true)
                    voice.Stop();
                continue;
            }

            Vector3 offset = cars[i].position - camera.position;
            float distance = offset.magnitude;
            bool audible = cars[i].gameObject.activeSelf && distance < TireSlideAudioRange;
            bool sliding = strength >= (voice?.Sliding == true ? .020f : .045f);
            if (voice?.Playing != true && (!audible || !sliding))
                continue;

            if (voice == null)
            {
                voice = CreateTireSlideVoice(i);
                if (voice == null)
                    return;
            }

            if (sliding && audible)
            {
                voice.LastSlidingTime = now;
                float targetGain = Mathf.Lerp(.22f, 1f, strength);
                voice.Gain = voice.Playing ? Mathf.MoveTowards(voice.Gain, targetGain, gainStep) : targetGain;
            }
            else if (now - voice.LastSlidingTime > TireSlideReleaseSeconds)
            {
                voice.Stop();
                continue;
            }

            voice.Sliding = sliding && audible;
            float range = Mathf.Clamp01(1f - distance / TireSlideAudioRange);
            float speedGain = Mathf.InverseLerp(TireSlideStoppedSpeed, 1.6f, speed);
            voice.Source.volume = CarNoiseVolume * TireSlideMixGain * range * range * voice.Gain * speedGain;
            voice.Source.panStereo = .75f * Vector3.Dot(offset, camera.right) / Mathf.Max(3f, distance);
            voice.Source.priority = Mathf.RoundToInt(Mathf.Lerp(172f, 55f, range));
            if (!voice.Playing)
            {
                voice.Synthesis.Reset();
                voice.Synthesis.SetSliding(voice.Sliding);
                voice.Source.Play();
                voice.Playing = true;
            }
            else
            {
                voice.Synthesis.SetSliding(voice.Sliding);
            }
        }
    }

    private void PreloadTireSlideAudio()
    {
        if (triedTireSlideClip)
            return;
        triedTireSlideClip = true;
        var clip = Resources.Load<AudioClip>("Startup/TireSlideAsphalt");
        if (clip == null || clip.channels != 1 || !TireSlideSynthesis.CanUse(clip.samples, clip.frequency))
            return;

        var samples = new float[clip.samples];
        if (clip.GetData(samples, 0))
        {
            tireSlideClip = clip;
            tireSlideSampleRate = AudioSettings.outputSampleRate;
            tireSlideSamples = TireSlideSynthesis.Resample(samples, clip.frequency, tireSlideSampleRate);
        }
    }

    private TireSlideVoice CreateTireSlideVoice(int index)
    {
        if (tireSlideSamples == null)
            return null;

        var synthesis = new TireSlideSynthesis(tireSlideSamples, tireSlideSampleRate, index + 8123);
        var emitter = new GameObject("Tire slide audio");
        emitter.transform.SetParent(transform, false);
        var source = emitter.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.dopplerLevel = 0f;
        // A preloaded clip drives the source. The filter replaces its samples directly in the mixer.
        source.clip = tireSlideClip;
        source.loop = true;
        emitter.AddComponent<TireSlideAudioFilter>().Bind(synthesis);
        var voice = new TireSlideVoice(source, synthesis);
        tireSlideVoices ??= new TireSlideVoice[cars.Length];
        tireSlideVoices[index] = voice;
        return voice;
    }

    private void ApplyTireSlideAudioSpeed(int previous, int next)
    {
        if (tireSlideVoices == null)
            return;
        double shift = next != 0 && previous == 0 && pausedAt.HasValue
            ? Time.unscaledTimeAsDouble - pausedAt.Value : 0;
        foreach (var voice in tireSlideVoices)
        {
            if (voice?.Playing != true)
                continue;
            if (next == 0)
                voice.Source.Pause();
            else if (previous == 0)
            {
                voice.LastSlidingTime += shift;
                voice.Source.UnPause();
            }
        }
    }

    private void StopTireSlideAudio()
    {
        if (tireSlideVoices == null)
            return;
        foreach (var voice in tireSlideVoices)
            if (voice?.Playing == true)
                voice.Stop();
    }

    private void DestroyTireSlideAudio()
    {
        if (tireSlideVoices == null)
            return;
        foreach (var voice in tireSlideVoices)
        {
            if (voice == null)
                continue;
            voice.Stop();
            Destroy(voice.Source.gameObject);
        }
        tireSlideVoices = null;
    }
}
