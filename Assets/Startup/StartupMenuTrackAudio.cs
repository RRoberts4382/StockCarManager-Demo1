using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class StartupMenu
{
    private Button trackAudioButton;
    private VisualElement trackAudioDialog;
    private bool trackAudioWasPaused;
    private double nextRoutineDriverComment;
    private ulong driverOpponentsAhead;
    private double? driverLeadingSince;
    private bool driverAnnouncedLead;
    private int fastDriverLaps;

    private static readonly string[] CrewRolloutCheckLines =
    {
        "Radio check, spotter.",
        "Spotter, how do you copy?",
        "You got me up there, spotter?",
        "Spotter, give me a radio check.",
        "Checking in, spotter. You hear me okay?",
    };

    private static readonly string[] SpotterRolloutCheckLines =
    {
        "Loud and clear.",
        "I copy you. Coming through clear.",
        "Got you five by five.",
        "Yep, I hear you just fine.",
        "Copy. I've got you clear up here.",
    };

    private static readonly string[] InitialGreenRadioLines =
    {
        "All right, guys. I appreciate all the work you put into this car this week. Let's have a great race.",
        "Hey, everybody back there, thanks for getting this thing ready. Let's go have ourselves a good race.",
        "I know how hard you all worked on this car. I appreciate it. Now let's go racing.",
        "One more thing before we go green. Thanks for all the hours you put in this week. Let's make 'em count.",
        "Thanks for giving me a good car, everybody. I know what went into it. Let's go have some fun.",
    };

    private static readonly string[] PassingRadioLines =
    {
        "We're picking them off one at a time. This thing's hooked up!",
        "That's a few more behind us. Keep 'em coming!",
        "I can put this car anywhere. We're driving right through this pack.",
        "This thing gets off the corner so good. That's where I'm getting them.",
    };

    private static readonly string[] LeadingRadioLines =
    {
        "Clean air, finally! Let's keep it up front.",
        "We're out front! Nice work on this car, guys.",
        "It feels good to see nothing but track up here.",
        "We've got the lead. Let's make them come get us.",
    };

    private static readonly string[] FastPaceRadioLines =
    {
        "This thing's turning right where I want it. Great job, guys.",
        "We've got some speed in this thing. I can keep running these laps.",
        "I'm hitting my marks and the car's doing everything I ask.",
        "The balance is right there. This is fun to drive.",
    };

    private void OpenTrackAudio()
    {
        if (trackAudioDialog != null || !trackScreen.enabledInHierarchy || trackScreen.parent == null)
            return;

        var overlay = new VisualElement { name = "trackAudioDialog" };
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = CareerSetup.CreateDialog(overlay, "Track Audio");
        dialog.style.width = 620;
        dialog.Q<Label>(className: "settings-group-heading").style.color = (Color)new Color32(0, 155, 221, 255);

        string[] roles = { "Master", "Driver", "Crew Chief", "Spotter" };
        var draft = new (bool Messages, bool Audio, int Volume, int Frequency)[roles.Length];

        var headings = AudioSettingsRow(dialog);
        headings.style.marginTop = 8;
        headings.Add(AudioSettingsLabel("Channel", 84));
        headings.Add(AudioSettingsLabel("Messages", 76));
        headings.Add(AudioSettingsLabel("Audio", 62));
        headings.Add(AudioSettingsLabel("Volume", 152));
        headings.Add(AudioSettingsLabel("Frequency", 150));

        for (int i = 0; i < roles.Length; i++)
        {
            int index = i;
            string role = roles[i];
            var channel = (GameSettings.RadioChannel)i;
            draft[i] = settings.ReadTrackAudio(channel);

            var row = AudioSettingsRow(dialog);
            row.style.minHeight = 40;
            row.Add(AudioSettingsLabel(role, 84));
            AudioSwitch(row, 76, draft[i].Messages, $"{role} messages in the radio log.",
                value => draft[index].Messages = value);
            AudioSwitch(row, 62, draft[i].Audio, channel == GameSettings.RadioChannel.Master
                ? "Enable all game audio." : $"Enable {role.ToLowerInvariant()} audio.",
                value => draft[index].Audio = value);
            AudioSlider(row, 152, draft[i].Volume, 100, $"{role} volume.",
                value => $"{value}%", value => draft[index].Volume = value);
            if (channel is GameSettings.RadioChannel.Driver or GameSettings.RadioChannel.Spotter)
            {
                string hint = channel == GameSettings.RadioChannel.Driver
                    ? "Low: replies only. Medium: also pre-race and handling comments. High: also performance and incident calls."
                    : "Adjust routine spotter call frequency. Traffic and safety warnings are always called.";
                AudioSlider(row, 150, draft[i].Frequency, 2, hint,
                    value => ((GameSettings.SpotterCallFrequency)value).ToString(),
                    value => draft[index].Frequency = value);
            }
        }

        var actions = new VisualElement();
        actions.AddToClassList("settings-confirmation-actions");
        actions.style.flexDirection = FlexDirection.Row;
        var cancel = SettingsFormStyle.Button("Cancel", () => CloseTrackAudio());
        cancel.tooltip = "Discard these audio settings changes.";
        var save = SettingsFormStyle.Button("Save", () =>
        {
            settings.SaveTrackAudio(draft);
            foreach (var message in trackRadioLog.contentContainer.Children())
                if (message.userData is GameSettings.RadioChannel channel)
                    message.style.display = settings.RadioMessagesEnabled(channel) ? DisplayStyle.Flex : DisplayStyle.None;
            CloseTrackAudio();
        }, primary: true);
        save.tooltip = "Save Track View audio and message settings.";
        actions.Add(cancel);
        actions.Add(save);
        dialog.Add(actions);

        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            CloseTrackAudio();
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);
        trackAudioDialog = overlay;
        trackAudioWasPaused = sessionPaused;
        ReleaseTrackPointer();
        HideTrackIconTooltip();
        PauseSession();
        trackScreen.SetEnabled(false);
        trackScreen.parent.Add(overlay);
        save.Focus();
    }

    private void CloseTrackAudio(bool restorePlayback = true)
    {
        if (trackAudioDialog == null)
            return;

        trackAudioDialog.RemoveFromHierarchy();
        trackAudioDialog = null;
        trackScreen.SetEnabled(true);
        if (!restorePlayback)
            return;

        sessionPaused = trackAudioWasPaused;
        ApplySessionPlayback();
        nextTrackCameraCut = Time.unscaledTimeAsDouble + CameraCycleIntervalSeconds;
        trackAudioButton.Focus();
    }

    private static VisualElement AudioSettingsRow(VisualElement parent)
    {
        var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
        parent.Add(row);
        return row;
    }

    private static Label AudioSettingsLabel(string text, float width) => new Label(text)
    {
        style = { width = width, flexShrink = 0, marginLeft = 0, paddingLeft = 0 }
    };

    private static void AudioSwitch(VisualElement row, float width, bool value, string hint, System.Action<bool> changed)
    {
        var toggle = SettingsFormStyle.PillSwitch(string.Empty, value);
        toggle.style.width = width;
        toggle.style.flexShrink = 0;
        toggle.style.marginLeft = 0;
        toggle.tooltip = hint;
        toggle.RegisterValueChangedCallback(evt => changed(evt.newValue));
        row.Add(toggle);
    }

    private static void AudioSlider(VisualElement row, float width, int value, int maximum, string hint,
        System.Func<int, string> display, System.Action<int> changed)
    {
        var cell = AudioSettingsRow(row);
        cell.style.width = width;
        cell.style.flexShrink = 0;
        var slider = new SliderInt(0, maximum) { value = value, tooltip = hint };
        slider.style.flexGrow = 1;
        slider.style.minWidth = 0;
        slider.style.marginLeft = 0;
        var text = AudioSettingsLabel(display(value), 53);
        text.pickingMode = PickingMode.Ignore;
        text.style.paddingLeft = 5;
        slider.RegisterValueChangedCallback(evt =>
        {
            text.text = display(evt.newValue);
            changed(evt.newValue);
        });
        cell.Add(slider);
        cell.Add(text);
    }

    private ulong ObservePositiveDriverPosition(int position, double now)
    {
        if (position == 1)
            driverLeadingSince ??= now;
        else
        {
            driverLeadingSince = null;
            driverAnnouncedLead = false;
        }

        var (ahead, behind) = trackPreview.RacingOpponentsByProgress();
        ulong passes = driverOpponentsAhead & behind;
        driverOpponentsAhead = ahead;
        return passes;
    }

    private string[] PositiveDriverLines(RaceSessionRun run, double now, bool gainingPositions)
    {
        if (trackPreview.MapCarCount <= 1)
            return null;

        if (!driverAnnouncedLead && run.PlayerCompletedGreenFlagLap &&
            driverLeadingSince is double since && now - since >= 3d)
        {
            driverAnnouncedLead = true;
            return LeadingRadioLines;
        }

        if (gainingPositions)
        {
            // Count each rival once and only include passes observed on the racing surface.
            ulong recentlyPassed = 0;
            foreach (var sample in driverPositionSamples)
                if (sample.Time > lastDriverIncidentTime)
                    recentlyPassed |= sample.PassedCars;
            int passes = 0;
            for (; recentlyPassed != 0; recentlyPassed &= recentlyPassed - 1)
                if (++passes == 4)
                    return PassingRadioLines;
        }

        return fastDriverLaps >= 2 ? FastPaceRadioLines : null;
    }

    private void PreparePitReleaseRadio()
    {
        var crew = settings.CrewChiefRadio;
        if (!crew.Enabled || crew.Volume <= 0)
            return;

        driverRadioAudio ??= new TrackDriverRadioAudio(transform);
        driverRadioAudio.PreloadPitRelease(crew.Voice);
    }

    private void ReportPlayerRacePitDeparture(RaceSessionRun run)
    {
        AppendRadioMessage(RadioSpeaker.Crew, TrackDriverRadioAudio.PitReleaseCall);
        var crew = settings.CrewChiefRadio;
        if (!crew.Enabled || crew.Volume <= 0 || sessionPlaybackSpeed > 1)
            return;

        PlayOrQueueRadio(run, () =>
        {
            driverRadioAudio ??= new TrackDriverRadioAudio(transform);
            driverRadioAudio.TryPlayPitRelease(run, crew.Voice, crew.Volume / 100f);
        }, waitSeconds: 0d);
    }

    private void ReportInitialRolloutRadioCheck(RaceSessionRun run)
    {
        if (sessionPaused || !TrackRadioReady || !trackPreview.TryConsumeInitialRolloutRadioCheck())
            return;

        string crewLine = CrewRolloutCheckLines[driverRadioRandom.Next(CrewRolloutCheckLines.Length)];
        string spotterLine = SpotterRolloutCheckLines[driverRadioRandom.Next(SpotterRolloutCheckLines.Length)];
        AppendRadioMessage(RadioSpeaker.Crew, crewLine);
        AppendRadioMessage(RadioSpeaker.Spotter, spotterLine);

        if (sessionPlaybackSpeed > 1)
            return;

        var crew = settings.CrewChiefRadio;
        var spotter = settings.SpotterRadio;
        float crewGain = crew.Enabled ? crew.Volume / 100f : 0f;
        float spotterGain = spotter.Enabled ? spotter.Volume / 100f : 0f;
        if (crewGain <= 0f && spotterGain <= 0f)
            return;

        driverRadioAudio ??= new TrackDriverRadioAudio(transform);
        driverRadioAudio.TryPlayRolloutRadioCheck(run,
            (crewLine, crew.Voice, crewGain), (spotterLine, spotter.Voice, spotterGain));
    }

    private void ReportInitialGreenDriverCall()
    {
        if (sessionPaused || settings.DriverFrequency == GameSettings.DriverCallFrequency.Low ||
            !TrackRadioReady || !trackPreview.TryConsumeInitialGreenDriverCall())
            return;

        ShowDriverMessage(InitialGreenRadioLines[driverRadioRandom.Next(InitialGreenRadioLines.Length)]);
    }

    private void ReportRoutineDriverHandling(RaceSessionRun run)
    {
        if (settings.DriverFrequency == GameSettings.DriverCallFrequency.Low ||
            !trackPreview.IsUnderGreen || !run.PlayerCompletedGreenFlagLap ||
            run.Finished(0) || run.Retired(0) || run.FlatTireMask(0) != 0)
            return;

        double now = run.PreciseElapsed;
        if (nextRoutineDriverComment == 0d)
            nextRoutineDriverComment = now + driverRadioRandom.Next(45, 91);
        if (now < nextRoutineDriverComment || now - lastDriverIncidentTime <= 5d)
            return;

        ShowDriverMessage(DriverHandlingReply(run));
        nextRoutineDriverComment = now + driverRadioRandom.Next(45, 91);
    }
}
