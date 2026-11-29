using UnityEngine;

public sealed partial class TrackPreview
{
    private AudioClip pitTireGunClip;
    private AudioSource[,] pitTireGunSources;
    private AudioClip[] pitRepairClips;
    private PitRepairVoice[] pitRepairVoices;
    private readonly System.Random pitRepairRandom = new System.Random();

    private enum PitRepairTool { Hammer, Grinder, Saw, PryBar }

    private sealed class PitRepairVoice
    {
        internal readonly AudioSource Source;
        internal float NextCue;
        internal PitRepairTool? LastTool;

        internal PitRepairVoice(AudioSource source) => Source = source;

        internal void Stop()
        {
            Source.Stop();
            NextCue = 0f;
            LastTool = null;
        }
    }

    private void LoadPitAudio(string seriesId, string carModel)
    {
        bool cup = string.IsNullOrEmpty(seriesId)
            ? carModel is "ChevroletCupCamaro" or "FordCupMustang" or "ToyotaCupCamry"
            : seriesId == "nascar-cup";
        pitTireGunClip = Resources.Load<AudioClip>(cup ? "Startup/PitAirGunCenterLock" : "Startup/PitAirGunFiveLug");
        pitRepairClips ??= new[]
        {
            Resources.Load<AudioClip>("Startup/PitRepairHammer"),
            Resources.Load<AudioClip>("Startup/PitRepairGrinder"),
            Resources.Load<AudioClip>("Startup/PitRepairSaw"),
            Resources.Load<AudioClip>("Startup/PitRepairPryBar")
        };
    }

    private void UpdatePitAudio()
    {
        if (pitStops == null || sessionSpeed == 0)
            return;

        bool audible = sessionSpeed == 1 && raceCamera != null && raceCamera.enabled;
        Transform camera = audible ? raceCamera.transform : null;
        for (int i = 0; i < cars.Length; i++)
        {
            int cues = pitTireGunClip == null ? 0 :
                pitStops.TakeTireGunCues(i, pitTrackFacingSide ??= PitTrackFacingSide, pitTireGunClip.length);
            if (!audible)
                continue;

            for (int tire = 0; tire < 4; tire++)
                UpdatePitTireGunSource(i, tire, (cues & (1 << tire)) != 0, camera);
            UpdatePitRepairSource(i, camera);
        }
    }

    private void UpdatePitTireGunSource(int index, int tire, bool play, Transform camera)
    {
        var source = pitTireGunSources?[index, tire];
        if (!play && (source == null || !source.isPlaying))
            return;

        bool front = tire < 2;
        float side = (tire & 1) == 0 ? -1f : 1f;
        float axle = RearAxleHeading.CenterToRearAxle * (front ? 1f : -1f);
        Vector3 localTire = raceWheels[index]?.TireContact(front, side) ??
            new Vector3(side * FormationHalfWheelTrack, 0f, axle);
        var car = cars[index];
        Vector3 offset = car.TransformPoint(localTire) - camera.position;
        float distance = offset.magnitude;
        float near = 1f - Mathf.SmoothStep(0f, 1f, distance / 55f);
        play &= near > 0f && car.gameObject.activeInHierarchy;
        if (source == null)
        {
            if (!play)
                return;
            source = CreatePitAudioSource(car);
            pitTireGunSources ??= new AudioSource[cars.Length, 4];
            pitTireGunSources[index, tire] = source;
        }

        SetPitAudioMix(source, .5f * near, near, offset, distance, camera);
        if (play)
        {
            source.clip = pitTireGunClip;
            source.Play();
        }
    }

    private void UpdatePitRepairSource(int index, Transform camera)
    {
        var voice = pitRepairVoices?[index];
        var car = cars[index];
        if (!pitStops.TryGetRepairPhase(index, out float points, out float elapsed, out float remaining) ||
            !car.gameObject.activeInHierarchy)
        {
            if (voice?.LastTool != null)
                voice.Stop();
            return;
        }

        Vector3 offset = car.position - camera.position;
        float distance = offset.magnitude;
        float near = 1f - Mathf.SmoothStep(0f, 1f, distance / 55f);
        if (near > 0f && remaining > .18f &&
            (voice == null || !voice.Source.isPlaying && elapsed >= voice.NextCue))
        {
            var tool = ChoosePitRepairTool(points, remaining, voice?.LastTool, pitRepairRandom);
            var clip = pitRepairClips[(int)tool];
            if (clip != null)
            {
                if (voice == null)
                {
                    voice = new PitRepairVoice(CreatePitAudioSource(car));
                    pitRepairVoices ??= new PitRepairVoice[cars.Length];
                    pitRepairVoices[index] = voice;
                }
                voice.LastTool = tool;
                voice.NextCue = elapsed + clip.length + .45f + .85f * (float)pitRepairRandom.NextDouble();
                voice.Source.clip = clip;
                voice.Source.Play();
            }
        }

        if (voice?.LastTool is not PitRepairTool playingTool)
            return;
        float gain = playingTool switch
        {
            PitRepairTool.Grinder => .43f,
            PitRepairTool.Saw => .50f,
            PitRepairTool.PryBar => .90f,
            _ => .62f
        };
        float endFade = Mathf.Clamp01(remaining / .18f);
        SetPitAudioMix(voice.Source, gain * near * endFade, near, offset, distance, camera);
    }

    private static PitRepairTool ChoosePitRepairTool(float points, float remaining, PitRepairTool? lastTool,
        System.Random random)
    {
        if (remaining < 1.25f)
            return PitRepairTool.Hammer;

        float severity = Mathf.InverseLerp(12f, 30f, points);
        PitRepairTool tool = random.NextDouble() < Mathf.Lerp(.88f, .40f, severity) ? PitRepairTool.Hammer :
            severity == 0f ? PitRepairTool.PryBar : (PitRepairTool)random.Next(1, 4);
        if (severity >= .5f && tool == lastTool)
            tool = (PitRepairTool)(((int)tool + random.Next(1, 4)) % 4);
        return tool;
    }

    private static AudioSource CreatePitAudioSource(Transform car)
    {
        var source = car.gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        return source;
    }

    private static void SetPitAudioMix(AudioSource source, float volume, float near, Vector3 offset, float distance,
        Transform camera)
    {
        source.volume = volume;
        source.panStereo = .75f * Vector3.Dot(offset, camera.right) / Mathf.Max(3f, distance);
        source.priority = Mathf.RoundToInt(Mathf.Lerp(164f, 56f, near));
    }

    private void ApplyPitAudioSpeed(int speed)
    {
        if (speed > 1)
        {
            StopPitAudio();
            return;
        }
        if (pitTireGunSources != null)
            foreach (var source in pitTireGunSources)
                PauseOrResume(source);
        if (pitRepairVoices != null)
            foreach (var voice in pitRepairVoices)
                PauseOrResume(voice?.Source);

        void PauseOrResume(AudioSource source)
        {
            if (speed == 0)
                source?.Pause();
            else
                source?.UnPause();
        }
    }

    private void StopPitAudio()
    {
        if (pitTireGunSources != null)
            foreach (var source in pitTireGunSources)
                source?.Stop();
        if (pitRepairVoices != null)
            foreach (var voice in pitRepairVoices)
                voice?.Stop();
    }
}
