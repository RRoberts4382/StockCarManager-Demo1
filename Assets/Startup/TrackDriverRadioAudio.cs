using System.Collections.Generic;
using UnityEngine;

internal sealed class TrackDriverRadioAudio
{
    private const string ResourcePath = "Startup/DriverRadio/";
    private const float EngineBedGain = .16f;
    internal const float VoiceGain = .72f;
    internal const string PitReleaseCall = "GO! GO! GO!";
    private readonly AudioSource voice;
    private readonly AudioSource staticBed;
    private readonly AudioSource squelch;
    private readonly TrackEngineAudio.EngineVoice engine;
    private readonly Dictionary<string, string> recordings = new(System.StringComparer.Ordinal);
    private readonly Dictionary<string, string> crewRecordings = new(System.StringComparer.Ordinal);
    private readonly Dictionary<string, string> spotterRecordings = new(System.StringComparer.Ordinal);
    private readonly Dictionary<string, AudioClip> loadedClips = new(System.StringComparer.Ordinal);
    private enum Speaker { Driver, CrewChief, Spotter }
    private readonly Queue<(AudioClip Clip, Speaker Speaker, float Gain)> pending = new();
    private RaceSessionRun activeRun;
    private double speechEnd;
    private Speaker currentSpeaker;

    private bool IsPlaying => activeRun != null;
    internal bool IsBusy => IsPlaying || squelch.isPlaying;

    [System.Serializable]
    private sealed class RecordingCatalog
    {
        public Recording[] lines;
        public Recording[] crewLines;
        public Recording[] spotterLines;
    }

    [System.Serializable]
    private sealed class Recording
    {
        public string text;
        public string id;
    }

    internal TrackDriverRadioAudio(Transform parent)
    {
        var radio = new GameObject("Driver radio");
        radio.transform.SetParent(parent, false);
        voice = MakeSource(radio, VoiceGain);
        staticBed = MakeSource(radio, .34f);
        staticBed.clip = Resources.Load<AudioClip>(ResourcePath + "Static");
        staticBed.loop = true;
        squelch = MakeSource(radio, .48f);
        squelch.clip = Resources.Load<AudioClip>(ResourcePath + "Squelch");
        LoadCatalog();

        if (TrackEngineAudio.TryLoadLoops(out var onThrottle, out var offThrottle))
        {
            var engineBed = new GameObject("Driver radio engine");
            engineBed.transform.SetParent(radio.transform, false);
            engine = new TrackEngineAudio.EngineVoice(engineBed.transform, onThrottle, offThrottle);

            // Unity audio filters need an AudioSource on the object first.
            var highPass = engineBed.AddComponent<AudioHighPassFilter>();
            if (highPass != null)
                highPass.cutoffFrequency = 100f;
            var lowPass = engineBed.AddComponent<AudioLowPassFilter>();
            if (lowPass != null)
                lowPass.cutoffFrequency = 1450f;
        }
    }

    private void LoadCatalog()
    {
        var asset = Resources.Load<TextAsset>(ResourcePath + "Lines");
        if (asset == null)
            return;

        RecordingCatalog catalog;
        try
        {
            catalog = JsonUtility.FromJson<RecordingCatalog>(asset.text);
        }
        catch (System.ArgumentException)
        {
            return;
        }
        IndexRecordings(catalog?.lines, recordings);
        IndexRecordings(catalog?.crewLines, crewRecordings);
        IndexRecordings(catalog?.spotterLines, spotterRecordings);
    }

    private static void IndexRecordings(Recording[] lines, Dictionary<string, string> index)
    {
        if (lines == null)
            return;

        foreach (var line in lines)
            if (!string.IsNullOrEmpty(line?.text) && !string.IsNullOrEmpty(line.id))
                index[line.text] = line.id;
    }

    private AudioClip LoadClip(string name)
    {
        if (!loadedClips.TryGetValue(name, out var clip))
        {
            clip = Resources.Load<AudioClip>(ResourcePath + name);
            loadedClips[name] = clip;
        }
        return clip;
    }

    private AudioClip LoadCrewClip(string message, string speaker)
    {
        if (message == null || !crewRecordings.TryGetValue(message, out string id))
            return null;

        string prefix = speaker == "Roger" ? "Crew" : "Crew" + speaker;
        return LoadClip(prefix + id);
    }

    internal bool TryPlay(RaceSessionRun run, IReadOnlyList<string> lines, float driverGain,
        string crewMessage, string crewVoice, float crewGain)
    {
        if (IsBusy)
            return false;

        var crewClip = LoadCrewClip(crewMessage, crewVoice);
        if (lines.Count == 0 && crewClip == null)
            return false;

        string speaker = string.Equals(run.PlayerDriverGender, "Woman", System.StringComparison.OrdinalIgnoreCase)
            ? "Sarah" : "David";
        var clips = new AudioClip[lines.Count];
        for (int i = 0; i < lines.Count; i++)
        {
            if (!recordings.TryGetValue(lines[i], out string id))
                return false;

            clips[i] = LoadClip(speaker + id);
            if (clips[i] == null)
                return false;
        }

        activeRun = run;

        if (crewClip != null)
            pending.Enqueue((crewClip, Speaker.CrewChief, crewGain));
        foreach (var clip in clips)
            pending.Enqueue((clip, Speaker.Driver, driverGain));

        BeginTransmission();
        return true;
    }

    internal void PreloadPitRelease(string speaker) => LoadCrewClip(PitReleaseCall, speaker);

    internal bool TryPlayPitRelease(RaceSessionRun run, string speaker, float gain)
    {
        if (IsBusy)
            return false;

        var clip = LoadCrewClip(PitReleaseCall, speaker);
        if (clip == null)
            return false;

        activeRun = run;
        pending.Enqueue((clip, Speaker.CrewChief, gain));
        BeginTransmission(immediate: true);
        return true;
    }

    internal bool TryPlayRolloutRadioCheck(RaceSessionRun run, (string Line, string Voice, float Gain) crew,
        (string Line, string Voice, float Gain) spotter)
    {
        if (IsBusy)
            return false;

        var crewClip = crew.Gain > 0f ? LoadCrewClip(crew.Line, crew.Voice) : null;
        var spotterClip = spotter.Gain > 0f && spotterRecordings.TryGetValue(spotter.Line, out string spotterId)
            ? LoadClip("Spotter" + spotter.Voice + spotterId) : null;
        if (crewClip == null && spotterClip == null)
            return false;

        activeRun = run;
        if (crewClip != null)
            pending.Enqueue((crewClip, Speaker.CrewChief, crew.Gain));
        if (spotterClip != null)
            pending.Enqueue((spotterClip, Speaker.Spotter, spotter.Gain));
        BeginTransmission();
        return true;
    }

    internal bool TryPlaySpotter(RaceSessionRun run, SpotterCall call, string speaker, float gain)
    {
        if (IsBusy)
            return false;

        // Resolve the green clip during the lead-in so it can start on the flag frame.
        string prefix = "Spotter" + speaker;
        if (call == SpotterCall.PaceCarOff)
            LoadClip(prefix + SpotterCall.Green);
        var clip = LoadClip(prefix + call);
        if (clip == null)
            return false;

        activeRun = run;
        pending.Enqueue((clip, Speaker.Spotter, gain));
        BeginTransmission(immediate: call == SpotterCall.Green || PlayerSpotter.IsWreckCautionCall(call));
        return true;
    }

    private void BeginTransmission(bool immediate = false)
    {
        if (staticBed.clip != null)
            staticBed.Play();
        if (!immediate && squelch.clip != null)
            squelch.Play();
        double now = AudioSettings.dspTime;
        PlayNext(immediate ? now : now + .15d, immediate);
    }

    internal void Update(RaceSessionRun run)
    {
        if (!IsPlaying)
            return;
        if (run == null || run.Session != activeRun.Session)
        {
            Stop();
            return;
        }

        if (AudioSettings.dspTime >= speechEnd)
        {
            if (pending.Count > 0)
            {
                bool speakerChanged = currentSpeaker != pending.Peek().Speaker;
                if (speakerChanged && squelch.clip != null)
                    squelch.Play();
                PlayNext(AudioSettings.dspTime + (speakerChanged ? .45d : .045d));
            }
            else
            {
                Stop();
                if (squelch.clip != null)
                    squelch.Play();
                return;
            }
        }

        double rpm = run.EngineRpm(0);
        if (currentSpeaker != Speaker.Driver || rpm <= 0d)
        {
            engine?.Stop();
        }
        else if (engine != null)
        {
            engine.Update(run.TransmissionGear(0), run.ThrottleInput(0),
                Mathf.Min(Time.unscaledDeltaTime, .05f), TrackEngineAudio.PitchForRpm(rpm), 0f, EngineBedGain);
            engine.Play(1f, 0);
        }
    }

    internal void Stop()
    {
        activeRun = null;
        currentSpeaker = Speaker.Driver;
        pending.Clear();
        voice.Stop();
        voice.clip = null;
        staticBed.Stop();
        squelch.Stop();
        engine?.Stop();
    }

    private void PlayNext(double start, bool immediate = false)
    {
        var next = pending.Dequeue();
        currentSpeaker = next.Speaker;
        voice.clip = next.Clip;
        voice.volume = VoiceGain * next.Gain;
        speechEnd = start + (double)voice.clip.samples / voice.clip.frequency;
        if (immediate)
            voice.Play();
        else
            voice.PlayScheduled(start);
    }

    private static AudioSource MakeSource(GameObject owner, float gain)
    {
        var source = owner.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.priority = 15;
        source.volume = gain;
        return source;
    }
}
