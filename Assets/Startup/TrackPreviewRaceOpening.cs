using UnityEngine;

public sealed partial class TrackPreview
{
    private const double AnnouncerCueSeconds = .65;
    private const float TrackAnnouncerGain = .9f;
    private const double AdditionalRolloutDelaySeconds = 4.0;
    private AudioSource raceCrowdSource;
    private bool raceCrowdOpening;
    private AudioSource raceOpeningSource;
    private AudioClip raceStartCommand;
    private AudioClip raceStarter;
    private bool raceOpeningPending;
    private bool raceCommandPlayed;
    private bool raceStarterPlayed;
    private string previousRaceStatusAnnouncement;
    private string pendingRaceStatusAnnouncement;
    private bool playingRaceStatusAnnouncement;
    internal System.Func<bool> CanPlayAnnouncerSpeech { get; set; }
    internal bool AnnouncerSpeechPlaying => raceOpeningSource != null && raceOpeningSource.isPlaying &&
        (playingRaceStatusAnnouncement || raceOpeningSource.clip == raceStartCommand);
    private bool initialRolloutRadioCheckPending;
    private bool initialGreenSpotterCallPending;
    private bool initialPaceCarOffCalled;
    private float? initialGreenDriverCallStation;

    internal SpotterCall ConsumeRaceFlagSpotterCall()
    {
        if (!initialGreenSpotterCallPending)
            return stages?.ConsumeFlagSpotterCall() ?? SpotterCall.None;

        if (raceReleased)
        {
            initialGreenSpotterCallPending = false;
            return TrackState == SessionTrackState.TrackOpen ? SpotterCall.Green : SpotterCall.None;
        }

        if (!initialPaceCarOffCalled && raceStart.PaceReturning)
        {
            initialPaceCarOffCalled = true;
            return SpotterCall.PaceCarOff;
        }

        return SpotterCall.None;
    }

    internal bool TryConsumeInitialRolloutRadioCheck()
    {
        if (!initialRolloutRadioCheckPending || !AwaitingInitialRaceGreen ||
            raceStart.State != SessionTrackState.Pacing || !raceStart.OnTrackFieldLead.HasValue)
            return false;

        initialRolloutRadioCheckPending = false;
        return true;
    }

    internal bool TryConsumeInitialGreenDriverCall()
    {
        if (initialGreenDriverCallStation is not float station || !AwaitingInitialRaceGreen ||
            raceStart.State != SessionTrackState.Pacing ||
            raceStart.OnTrackFieldLead is not float lead || lead < station)
            return false;

        initialGreenDriverCallStation = null;
        return true;
    }

    private void BeginRaceOpening(bool isRace)
    {
        raceOpeningSource?.Stop();
        raceCrowdSource?.Stop();
        raceCrowdOpening = isRace;
        raceOpeningPending = isRace;
        raceCommandPlayed = false;
        raceStarterPlayed = false;
        previousRaceStatusAnnouncement = null;
        pendingRaceStatusAnnouncement = null;
        playingRaceStatusAnnouncement = false;
        initialRolloutRadioCheckPending = isRace && raceStart != null;
        initialGreenSpotterCallPending = initialRolloutRadioCheckPending;
        initialPaceCarOffCalled = false;
        initialGreenDriverCallStation = null;
        if (!isRace)
            return;

        if (raceStart != null && lapLength > 0f)
        {
            var (first, last) = LocateBackstretch();
            // Use the final backstretch before the initial green, even if it wraps across station zero.
            float lapOffset = lapLength * Mathf.Floor((raceStart.GreenDistance - last) / lapLength);
            initialGreenDriverCallStation = (first + last) * .5f + lapOffset;
        }

        SessionRun.EnginesRunning = false;
        engineAudio?.Stop();
        if (raceOpeningSource != null)
            return;

        raceStartCommand = Resources.Load<AudioClip>("Startup/RaceStartAnnouncer");
        raceStarter = Resources.Load<AudioClip>("Startup/RaceEngineStarter");
        raceOpeningSource = gameObject.AddComponent<AudioSource>();
        raceOpeningSource.playOnAwake = false;
        raceOpeningSource.spatialBlend = 0f;
        raceOpeningSource.priority = 32;

        raceCrowdSource = gameObject.AddComponent<AudioSource>();
        raceCrowdSource.clip = Resources.Load<AudioClip>("Startup/RaceCrowdCheering");
        raceCrowdSource.playOnAwake = false;
        raceCrowdSource.loop = true;
        raceCrowdSource.spatialBlend = 0f;
        raceCrowdSource.priority = 90;
    }

    private bool UpdateRaceOpening()
    {
        if (!raceOpeningPending)
            return false;
        if (raceCamera == null || !raceCamera.enabled)
            return true;

        double now = Time.unscaledTimeAsDouble;
        trackClosedSince ??= now;
        double elapsed = now - trackClosedSince.Value;
        double starterCue = AnnouncerCueSeconds + (raceStartCommand != null ? raceStartCommand.length : 0f) + .08;
        double idleCue = starterCue + (raceStarter != null ? raceStarter.length * .8 : 0d);
        double openingDelay = System.Math.Max(TrackState001RaceStart.OpeningDelay,
            starterCue + (raceStarter != null ? raceStarter.length : 0f) + .10) + AdditionalRolloutDelaySeconds;

        float announcerVolume = GameSettings.TrackAnnouncerVolume;
        if (raceOpeningSource != null && raceOpeningSource.clip == raceStartCommand && raceOpeningSource.isPlaying)
        {
            if (announcerVolume > 0f)
                raceOpeningSource.volume = TrackAnnouncerGain * announcerVolume;
            else
                raceOpeningSource.Stop();
        }

        if (!raceCommandPlayed && elapsed >= AnnouncerCueSeconds)
        {
            raceCommandPlayed = true;
            if (announcerVolume > 0f && raceStartCommand != null && elapsed < starterCue && CanPlayAnnouncerSpeech?.Invoke() != false)
                PlayRaceAudio(raceStartCommand, TrackAnnouncerGain * announcerVolume);
        }

        if (!raceStarterPlayed && elapsed >= starterCue)
        {
            raceStarterPlayed = true;
            if (raceStarter != null && elapsed < openingDelay)
                PlayRaceAudio(raceStarter, .425f * TrackEngineAudio.Volume);
        }

        SessionRun.EnginesRunning = elapsed >= idleCue || elapsed >= openingDelay;
        raceStart?.UpdateOpening(elapsed, openingDelay);
        raceOpeningPending = elapsed < openingDelay;
        return true;
    }

    private static string RaceStatusAnnouncement(SessionTrackState? state, bool underCaution) => state switch
    {
        SessionTrackState.RedFlag => "TrackAnnouncerRedFlag",
        SessionTrackState.StageComplete => "TrackAnnouncerStageComplete",
        SessionTrackState.FinishUnderCaution => "TrackAnnouncerFinishUnderCaution",
        SessionTrackState.Checkered => "TrackAnnouncerCheckeredFlag",
        _ when underCaution => "TrackAnnouncerYellowFlag",
        SessionTrackState.WhiteFlag => "TrackAnnouncerWhiteFlag",
        _ => null
    };

    internal void UpdateRaceStatusAnnouncement()
    {
        if (SessionRun?.IsRace != true || raceOpeningPending || raceOpeningSource == null ||
            raceCamera == null || !raceCamera.enabled || sessionSpeed == 0)
            return;

        string announcement = RaceStatusAnnouncement(TrackState, IsUnderCaution);
        if (announcement != previousRaceStatusAnnouncement)
        {
            previousRaceStatusAnnouncement = announcement;
            pendingRaceStatusAnnouncement = announcement;
        }

        float volume = TrackAnnouncerGain * GameSettings.TrackAnnouncerVolume;
        if (playingRaceStatusAnnouncement && raceOpeningSource.isPlaying)
        {
            if (volume > 0f)
            {
                raceOpeningSource.volume = volume;
                return;
            }

            raceOpeningSource.Stop();
        }
        playingRaceStatusAnnouncement = false;

        if (volume <= 0f)
            pendingRaceStatusAnnouncement = null;
        if (pendingRaceStatusAnnouncement == null || AnnouncerSpeechPlaying || CanPlayAnnouncerSpeech?.Invoke() == false)
            return;

        var clip = Resources.Load<AudioClip>("Startup/" + pendingRaceStatusAnnouncement);
        pendingRaceStatusAnnouncement = null;
        if (clip != null)
        {
            PlayRaceAudio(clip, volume);
            playingRaceStatusAnnouncement = true;
        }
    }

    private void UpdateRaceCrowdAudio()
    {
        if (raceCrowdSource == null || raceCrowdSource.clip == null ||
            raceCamera == null || !raceCamera.enabled || sessionSpeed == 0)
            return;

        if (raceCrowdOpening && (raceStart == null
            ? !raceOpeningPending
            : raceStart.OnTrackFieldLead.HasValue || raceReleased))
            raceCrowdOpening = false;

        float target = 0f;
        if (winnerBurnoutActive)
        {
            float remaining = BurnoutDuration + BurnoutSettleTime - winnerBurnoutTime;
            target = .42f * Mathf.Clamp01(remaining / 1.8f);
        }
        else if (raceCrowdOpening)
        {
            bool announcing = raceOpeningSource.isPlaying && raceOpeningSource.clip == raceStartCommand;
            target = announcing ? .12f : .26f;
        }

        if (target > 0f && !raceCrowdSource.isPlaying)
        {
            raceCrowdSource.volume = target;
            raceCrowdSource.Play();
        }
        else if (raceCrowdSource.isPlaying)
        {
            // Fade more slowly once the field has reached the racing surface.
            float rate = target == 0f && !winnerBurnoutFinished ? .11f : .65f;
            raceCrowdSource.volume = Mathf.MoveTowards(
                raceCrowdSource.volume, target, rate * Time.unscaledDeltaTime);
            if (raceCrowdSource.volume <= 0f)
                raceCrowdSource.Stop();
        }
    }

    private void PlayRaceAudio(AudioClip clip, float volume)
    {
        raceOpeningSource.clip = clip;
        raceOpeningSource.volume = volume;
        raceOpeningSource.Play();
    }
}
