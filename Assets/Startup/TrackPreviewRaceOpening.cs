using UnityEngine;

public sealed partial class TrackPreview
{
    private const double AnnouncerCueSeconds = .65;
    private const double AdditionalRolloutDelaySeconds = 4.0;
    private AudioSource raceCrowdSource;
    private bool raceCrowdOpening;
    private AudioSource raceOpeningSource;
    private AudioClip raceStartCommand;
    private AudioClip raceStarter;
    private bool raceOpeningPending;
    private bool raceCommandPlayed;
    private bool raceStarterPlayed;

    private void BeginRaceOpening(bool isRace)
    {
        raceOpeningSource?.Stop();
        raceCrowdSource?.Stop();
        raceCrowdOpening = isRace;
        raceOpeningPending = isRace;
        raceCommandPlayed = false;
        raceStarterPlayed = false;
        if (!isRace)
            return;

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

        const float announcerGain = .9f;
        float announcerVolume = GameSettings.TrackAnnouncerVolume;
        if (raceOpeningSource != null && raceOpeningSource.clip == raceStartCommand && raceOpeningSource.isPlaying)
        {
            if (announcerVolume > 0f)
                raceOpeningSource.volume = announcerGain * announcerVolume;
            else
                raceOpeningSource.Stop();
        }

        if (!raceCommandPlayed && elapsed >= AnnouncerCueSeconds)
        {
            raceCommandPlayed = true;
            if (announcerVolume > 0f && raceStartCommand != null && elapsed < starterCue)
                PlayRaceOpeningClip(raceStartCommand, announcerGain * announcerVolume);
        }

        if (!raceStarterPlayed && elapsed >= starterCue)
        {
            raceStarterPlayed = true;
            if (raceStarter != null && elapsed < openingDelay)
                PlayRaceOpeningClip(raceStarter, .425f * TrackEngineAudio.Volume);
        }

        SessionRun.EnginesRunning = elapsed >= idleCue || elapsed >= openingDelay;
        raceStart?.UpdateOpening(elapsed, openingDelay);
        raceOpeningPending = elapsed < openingDelay;
        return true;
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

    private void PlayRaceOpeningClip(AudioClip clip, float volume)
    {
        raceOpeningSource.clip = clip;
        raceOpeningSource.volume = volume;
        raceOpeningSource.Play();
    }
}
