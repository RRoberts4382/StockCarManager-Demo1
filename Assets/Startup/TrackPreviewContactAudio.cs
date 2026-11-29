using UnityEngine;

public sealed partial class TrackPreview
{
    internal const int DefaultCarNoisePercent = 80;
    internal static float CarNoiseVolume { get; set; } = DefaultCarNoisePercent / 100f;
    private const float ContactAudioRange = 65f;
    private const float ContactMixGain = .5f;

    private enum ContactAudioChannel { Bumper, Underbody, Count }
    private enum ContactSound { BumperTap, BumperHit, LightBottomOut, HeavyBottomOut }
    private static readonly string[] ContactSoundResources =
    {
        "Startup/TrackBumperTap", "Startup/TrackBumperHit",
        "Startup/TrackBottomOutLight", "Startup/TrackBottomOutHeavy"
    };
    private readonly AudioClip[] contactClips = new AudioClip[ContactSoundResources.Length];
    private ContactAudioVoice[,] contactVoices;

    private sealed class ContactAudioVoice
    {
        internal readonly AudioSource Source;
        internal readonly Transform Car;
        internal Vector3 LocalPoint;
        internal float Gain;

        internal ContactAudioVoice(AudioSource source, Transform car)
        {
            Source = source;
            Car = car;
        }
    }

    private void PlayBumpAudio(int index, Vector3 localPoint, float impactSpeed)
    {
        if (!(impactSpeed > 0f))
            return;

        const float heavyImpactSpeed = 4f;
        var sound = impactSpeed >= heavyImpactSpeed ? ContactSound.BumperHit : ContactSound.BumperTap;
        float gain = Mathf.Lerp(.34f, .56f, Mathf.InverseLerp(0f, 10f, impactSpeed));
        PlayTrackContactAudio(index, localPoint, sound, ContactAudioChannel.Bumper, gain, .16f);
    }

    private void PlayUnderbodyContactAudio(int index, Vector3 localPoint, float peakDepth)
    {
        const float heavyBottomOutDepth = .012f;
        var sound = peakDepth >= heavyBottomOutDepth ? ContactSound.HeavyBottomOut : ContactSound.LightBottomOut;
        float gain = Mathf.Lerp(.39f, .55f, Mathf.InverseLerp(0f, .025f, peakDepth));
        PlayTrackContactAudio(index, localPoint, sound, ContactAudioChannel.Underbody, gain, .60f);
    }

    private void PlayTrackContactAudio(int index, Vector3 localPoint, ContactSound sound, ContactAudioChannel channel,
        float gain, float retriggerSeconds)
    {
        if (sessionSpeed != 1 || raceCamera == null || !raceCamera.enabled || CarNoiseVolume <= 0f)
            return;

        var camera = raceCamera.transform;
        var car = cars[index];
        Vector3 offset = car.TransformPoint(localPoint) - camera.position;
        if (offset.sqrMagnitude >= ContactAudioRange * ContactAudioRange)
            return;

        var voice = contactVoices?[index, (int)channel];
        if (voice != null && voice.Source.isPlaying && voice.Source.time < retriggerSeconds)
            return;

        var clip = contactClips[(int)sound] ??= Resources.Load<AudioClip>(ContactSoundResources[(int)sound]);
        if (clip == null)
            return;

        if (voice == null)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            voice = new ContactAudioVoice(source, car);
            contactVoices ??= new ContactAudioVoice[cars.Length, (int)ContactAudioChannel.Count];
            contactVoices[index, (int)channel] = voice;
        }

        voice.LocalPoint = localPoint;
        voice.Gain = gain;
        MixContactVoice(voice, offset, camera);
        voice.Source.clip = clip;
        voice.Source.Play();
    }

    private void UpdateContactAudio()
    {
        if (contactVoices == null || sessionSpeed != 1 || raceCamera == null || !raceCamera.enabled)
            return;

        var camera = raceCamera.transform;
        foreach (var voice in contactVoices)
        {
            if (voice?.Source.isPlaying != true)
                continue;
            Vector3 offset = voice.Car.TransformPoint(voice.LocalPoint) - camera.position;
            MixContactVoice(voice, offset, camera);
        }
    }

    private static void MixContactVoice(ContactAudioVoice voice, Vector3 offset, Transform camera)
    {
        float distance = offset.magnitude;
        float remainingRange = Mathf.Clamp01(1f - distance / ContactAudioRange);
        float distanceGain = remainingRange * remainingRange;
        voice.Source.volume = ContactMixGain * CarNoiseVolume * distanceGain * voice.Gain;
        voice.Source.panStereo = .75f * Vector3.Dot(offset, camera.right) / Mathf.Max(3f, distance);
        voice.Source.priority = Mathf.RoundToInt(Mathf.Lerp(164f, 56f, distanceGain));
    }

    private void ApplyContactAudioSpeed(int speed)
    {
        if (speed > 1)
        {
            StopContactAudio();
            return;
        }
        if (contactVoices == null)
            return;
        foreach (var voice in contactVoices)
        {
            if (speed == 0)
                voice?.Source.Pause();
            else
                voice?.Source.UnPause();
        }
    }

    private void StopContactAudio()
    {
        if (contactVoices == null)
            return;
        foreach (var voice in contactVoices)
            voice?.Source.Stop();
    }
}
