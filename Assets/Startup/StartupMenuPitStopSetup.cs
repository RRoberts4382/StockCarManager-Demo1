using System;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class StartupMenu
{
    private static readonly string[] PitTireNames = { "Left front", "Right front", "Left rear", "Right rear" };
    private static readonly Color PitTitleBlue = new Color32(0, 155, 221, 255);
    private const string PitCardWithWork = "pit-setup-card-with-work";
    private PitSetupPlan playerPitSetup = new PitSetupPlan();
    private RaceSession playerPitSetupSession;
    private VisualElement pitSetupOverlay;

    private bool PitSettingsOpen => pitSetupOverlay != null;

    private void OpenPitSettings()
    {
        var preview = trackPreview;
        var run = preview?.SessionRun;
        if (run == null || activeSession == null || sessionInGarage || PitSettingsOpen ||
            trackScreen.parent == null || !trackScreen.enabledInHierarchy)
            return;

        EnsurePlayerPitSetup(run);
        float currentHeight = preview.PlayerPitRearTrackBarHeight;
        bool editable = preview.CanRequestPlayerPit || preview.CanEditQueuedPlayerPit;
        var draft = playerPitSetup.Copy();
        var overlay = PitSetupElement("overlay");
        overlay.name = "pitStopSetupDialog";
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var style = Resources.Load<StyleSheet>("Settings/PitStopSetup");
        if (style != null)
            overlay.styleSheets.Add(style);

        var dialog = PitSetupElement("dialog");
        dialog.AddToClassList("settings-confirmation-dialog");
        overlay.Add(dialog);

        var header = PitSetupElement("header");
        var wrench = PitSetupElement("icon");
        wrench.pickingMode = PickingMode.Ignore;
        wrench.style.color = PitTitleBlue;
        DrawTrackIcon(wrench, DrawPitSettingsIcon);
        header.Add(wrench);
        header.Add(PitSetupLabel("Pit Stop Setup", "title"));
        dialog.Add(header);

        var body = PitSetupElement("body");
        dialog.Add(body);
        body.Add(PitSetupLabel("Tires", "section-title"));
        var corners = PitSetupElement("corner-grid");
        var left = PitSetupElement("corner-column");
        var right = PitSetupElement("corner-column");
        var car = run.Vehicle(0);
        var refreshTires = new Action[PitTireNames.Length];
        for (int i = 0; i < PitTireNames.Length; i++)
        {
            var corner = CreatePitTireCard(draft, i, Mathf.Clamp01(car?.GetTire(i)?.wear ?? 0f),
                editable, out refreshTires[i]);
            (i % 2 == 0 ? left : right).Add(corner);
        }
        corners.Add(left);
        corners.Add(CreatePitCarColumn(draft, refreshTires, editable));
        corners.Add(right);
        body.Add(corners);

        body.Add(PitSetupLabel("Fuel and adjustments", "section-title"));
        var services = PitSetupElement("services");
        float tankCapacity = (float)SessionFuel.TankCapacity;
        double currentFuel = run.Fuel(0);
        string FuelEstimate(float gallons) =>
            $"{currentFuel:F1} to {RaceSessionRun.FuelAfterAdding(currentFuel, gallons):F1} gal";

        var fuel = CreatePitServiceCard("Fuel to add", PitSetupIcon.Fuel, "Tank estimate",
            FuelEstimate(draft.FuelGallons), (draft.FuelGallons, 0f, tankCapacity, .5f, "gal"),
            editable, value => draft.FuelGallons = value, formatContext: FuelEstimate);
        fuel.tooltip = "Current fuel and estimated fuel after adding this amount. The estimate uses the current tank level.";
        services.Add(fuel);
        float repairableDamage = Mathf.Max(0f, run.PitRepairableDamage(0));
        draft.RepairPoints = run.ClampPitRepairPoints(0, draft.RepairPoints);
        var repair = CreatePitServiceCard("Damage to repair", PitSetupIcon.Repair, "Current damage",
            $"{FormatRepairPoints(repairableDamage)}%",
            (draft.RepairPoints, 0f, repairableDamage, 1f, "%"), editable && repairableDamage > 0f,
            value => draft.RepairPoints = value, formatValue: FormatRepairPoints);
        repair.SetEnabled(repairableDamage > 0f);
        services.Add(repair);
        var trackBar = CreatePitServiceCard("Rear track bar height", PitSetupIcon.TrackBar, "Current height",
            $"{currentHeight:F1} in", (draft.RearTrackBarHeight ?? currentHeight,
                RaceSessionRun.MinimumPitRearTrackBarHeight, RaceSessionRun.MaximumPitRearTrackBarHeight, .1f, "in"),
            editable && preview.CanAdjustPlayerPitRearTrackBar,
            value => draft.RearTrackBarHeight = Mathf.Approximately(value, currentHeight) ? null : value,
            unchangedValue: currentHeight);
        trackBar.AddToClassList("pit-setup-service-last");
        services.Add(trackBar);
        body.Add(services);

        var actions = PitSetupElement("footer");
        actions.AddToClassList("settings-confirmation-actions");
        var status = PitSetupLabel(editable ? string.Empty : "Pit setup is unavailable right now.", "validation");
        actions.Add(status);
        var cancel = SettingsFormStyle.Button("Cancel", () => ClosePitSettings());
        cancel.tooltip = "Close the pit setup and discard the draft.";
        actions.Add(cancel);
        var save = SettingsFormStyle.Button("Save setup", null, primary: true);
        save.clicked += SaveSetup;
        save.AddToClassList("pit-setup-action-primary");
        save.tooltip = "Save the pit setup. Use the radio to call the stop.";
        save.SetEnabled(editable);
        actions.Add(save);
        dialog.Add(actions);

        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            ClosePitSettings();
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);

        pitSetupOverlay = overlay;
        ReleaseTrackPointer();
        HideTrackIconTooltip();
        trackScreen.SetEnabled(false);
        trackScreen.parent.Add(overlay);
        ApplySessionPlayback();
        (editable ? save : cancel).Focus();

        void SaveSetup()
        {
            if (trackPreview?.SessionRun != run || !(preview.CanRequestPlayerPit || preview.CanEditQueuedPlayerPit))
            {
                status.text = "Pit setup is unavailable right now.";
                save.SetEnabled(false);
                cancel.Focus();
                return;
            }
            playerPitSetup = draft;
            UpdatePlayerPitRequest(queue: false);
            ClosePitSettings();
        }
    }

    private void ClosePitSettings(bool restorePlayback = true)
    {
        if (!PitSettingsOpen)
            return;

        pitSetupOverlay.RemoveFromHierarchy();
        pitSetupOverlay = null;
        trackScreen.SetEnabled(true);
        if (!restorePlayback)
            return;

        ApplySessionPlayback();
        nextTrackCameraCut = Time.unscaledTimeAsDouble + CameraCycleIntervalSeconds;
        pitSettingsButton.Focus();
    }

    private void EnsurePlayerPitSetup(RaceSessionRun run)
    {
        // The timing run can be recreated at the initial green flag.
        if (playerPitSetupSession == activeSession)
            return;

        playerPitSetupSession = activeSession;
        playerPitSetup.RearTrackBarHeight = null;
        var car = run.Vehicle(0);
        var setup = run.SetupForCar(0);
        for (int i = 0; i < PitTireNames.Length; i++)
            playerPitSetup.Pressures[i] = VehicleSpeed003.ColdPressure(setup, i, car?.GetTire(i));
    }

    private void UpdatePlayerPitRequest(bool queue)
    {
        var preview = trackPreview;
        var run = preview?.SessionRun;
        if (run == null || !(queue ? preview.CanRequestPlayerPit : preview.CanEditQueuedPlayerPit))
            return;

        EnsurePlayerPitSetup(run);
        var plan = playerPitSetup;
        float? height = plan.RearTrackBarHeight;
        if (!preview.CanAdjustPlayerPitRearTrackBar || height == preview.PlayerPitRearTrackBarHeight)
            height = null;
        if (queue)
            preview.RequestPlayerPit(plan.FuelGallons, plan.TireMask, plan.RepairPoints, plan.Pressures, height);
        else
            preview.EditPlayerPitRequest(plan.FuelGallons, plan.TireMask, plan.RepairPoints, plan.Pressures, height);
    }

    private static VisualElement CreatePitTireCard(PitSetupPlan draft, int index, float wear, bool editable,
        out Action refresh)
    {
        string tire = PitTireNames[index];
        var card = PitSetupElement("corner-card");
        var heading = PitSetupElement("corner-heading");
        heading.Add(CreatePitSetupIcon(PitSetupIcon.Tire));
        heading.Add(PitSetupLabel(tire, "corner-name"));
        var wearLabel = PitSetupLabel($"<b>{wear * 100f:F0}%</b> worn", "corner-wear");
        wearLabel.enableRichText = true;
        heading.Add(wearLabel);
        card.Add(heading);

        var choices = PitSetupElement("choice");
        var keep = new Button() { text = "Keep", tooltip = $"Keep the {tire.ToLowerInvariant()} tire." };
        keep.AddToClassList("pit-setup-choice-button");
        var replace = new Button() { text = "Change", tooltip = $"Replace the {tire.ToLowerInvariant()} tire at the pit stop." };
        replace.AddToClassList("pit-setup-choice-button");
        replace.AddToClassList("pit-setup-choice-change");
        choices.Add(keep);
        choices.Add(replace);
        choices.SetEnabled(editable);
        card.Add(choices);

        var pressureHeading = PitSetupElement("pressure-heading");
        pressureHeading.Add(CreatePitSetupIcon(PitSetupIcon.Gauge));
        pressureHeading.Add(PitSetupLabel("Starting pressure", "pressure-label"));
        pressureHeading.tooltip = "Cold pressure for the replacement tire.";
        card.Add(pressureHeading);

        var pressure = CreatePitStepper($"{tire.ToLowerInvariant()} starting pressure", "psi", draft.Pressures[index],
            10f, 60f, .5f, value => draft.Pressures[index] = value);
        card.Add(pressure);
        keep.clicked += () => Choose(false);
        replace.clicked += () => Choose(true);
        refresh = RefreshChoice;
        RefreshChoice();
        return card;

        void Choose(bool change)
        {
            int bit = 1 << index;
            if (change) draft.TireMask |= bit;
            else draft.TireMask &= ~bit;
            RefreshChoice();
        }

        void RefreshChoice()
        {
            bool changing = (draft.TireMask & (1 << index)) != 0;
            keep.EnableInClassList("pit-setup-choice-selected", !changing);
            replace.EnableInClassList("pit-setup-choice-selected", changing);
            card.EnableInClassList(PitCardWithWork, changing);
            SetPitStepperEnabled(pressure, editable && changing);
        }
    }

    private static VisualElement CreatePitServiceCard(string title, PitSetupIcon icon, string detail, string current,
        (float Value, float Min, float Max, float Step, string Unit) setting, bool editable, Action<float> changed,
        float unchangedValue = 0f, Func<float, string> formatValue = null, Func<float, string> formatContext = null)
    {
        var card = PitSetupElement("service-card");
        var heading = PitSetupElement("service-heading");
        heading.Add(CreatePitSetupIcon(icon));
        heading.Add(new Label(title));
        card.Add(heading);
        var contextValue = PitSetupLabel(current, "service-value");
        var stepper = CreatePitStepper(title.ToLowerInvariant(), setting.Unit, setting.Value, setting.Min, setting.Max,
            setting.Step, value =>
            {
                changed(value);
                RefreshBorder(value);
                if (formatContext != null)
                    contextValue.text = formatContext(value);
            }, formatValue);
        card.Add(stepper);
        SetPitStepperEnabled(stepper, editable);
        RefreshBorder(setting.Value);

        var context = PitSetupElement("service-context");
        context.Add(new Label(detail));
        context.Add(contextValue);
        card.Add(context);
        return card;

        void RefreshBorder(float value) =>
            card.EnableInClassList(PitCardWithWork, !Mathf.Approximately(value, unchangedValue));
    }

    private static void SetPitStepperEnabled(VisualElement stepper, bool enabled)
    {
        stepper.SetEnabled(enabled);
        stepper.EnableInClassList("pit-setup-stepper-disabled", !enabled);
    }

    private static string FormatRepairPoints(float points) =>
        points > 0f && points < .05f ? "<0.1" : points.ToString("0.#");

    private static VisualElement CreatePitStepper(string setting, string unit, float value, float minimum, float maximum,
        float step, Action<float> changed, Func<float, string> formatValue = null)
    {
        value = float.IsFinite(value) ? Mathf.Clamp(value, minimum, maximum) : minimum;
        string format = step >= 1f ? "F0" : "F1";
        float scale = step >= 1f ? 1f : 10f;
        var row = PitSetupElement("stepper");
        var display = PitSetupElement("stepper-display");
        var reading = PitSetupLabel(FormatValue(), "stepper-value");
        display.Add(reading);
        display.Add(PitSetupLabel(unit, "stepper-unit"));
        var down = PitStepButton($"Decrease {setting}.", increase: false);
        var up = PitStepButton($"Increase {setting}.", increase: true);
        down.clicked += () => Adjust(-step);
        up.clicked += () => Adjust(step);
        row.Add(down);
        row.Add(display);
        row.Add(up);
        RefreshButtons();
        return row;

        void Adjust(float delta)
        {
            value = Mathf.Clamp(Mathf.Round((value + delta) * scale) / scale, minimum, maximum);
            reading.text = FormatValue();
            changed(value);
            RefreshButtons();
        }

        string FormatValue() => formatValue?.Invoke(value) ?? value.ToString(format);

        void RefreshButtons()
        {
            down.SetEnabled(value > minimum);
            up.SetEnabled(value < maximum);
        }
    }

    private static Button PitStepButton(string tooltip, bool increase)
    {
        var button = new Button { tooltip = tooltip };
        button.AddToClassList("pit-setup-stepper-button");
        button.generateVisualContent += context =>
        {
            var painter = context.painter2D;
            Vector2 center = button.contentRect.center;
            float direction = increase ? 1f : -1f;
            painter.strokeColor = button.resolvedStyle.color;
            painter.lineWidth = 1.5f;
            painter.lineJoin = LineJoin.Round;
            painter.lineCap = LineCap.Round;
            painter.BeginPath();
            painter.MoveTo(center + new Vector2(-4f, 2.5f * direction));
            painter.LineTo(center + new Vector2(0, -2f * direction));
            painter.LineTo(center + new Vector2(4f, 2.5f * direction));
            painter.Stroke();
        };
        return button;
    }

    private static VisualElement CreatePitCarColumn(PitSetupPlan draft, Action[] refreshTires, bool editable)
    {
        var column = PitSetupElement("car-column");
        column.Add(CreatePitCarDiagram());
        var changeAll = SettingsFormStyle.Button("Change 4 Tires", () =>
        {
            draft.TireMask = (1 << PitTireNames.Length) - 1;
            foreach (var refresh in refreshTires)
                refresh();
        });
        changeAll.tooltip = "Mark all four tires for replacement at the pit stop.";
        changeAll.AddToClassList("pit-setup-change-all");
        changeAll.SetEnabled(editable);
        column.Add(changeAll);
        return column;
    }

    private static VisualElement CreatePitCarDiagram()
    {
        var panel = PitSetupElement("car-panel");
        panel.pickingMode = PickingMode.Ignore;
        panel.generateVisualContent += context =>
        {
            Rect rect = panel.contentRect;
            var painter = context.painter2D;
            painter.strokeColor = new Color32(49, 73, 92, 255);
            painter.lineWidth = 1f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.center.x, rect.yMin));
            painter.LineTo(new Vector2(rect.center.x, rect.yMax));
            foreach (float axle in new[] { .27f, .79f })
            {
                float y = rect.yMin + rect.height * axle;
                painter.MoveTo(new Vector2(rect.xMin, y));
                painter.LineTo(new Vector2(rect.xMax, y));
            }
            painter.Stroke();
        };
        panel.Add(PitSetupLabel("Front", "car-label"));
        var art = new Image
        {
            image = Resources.Load<Texture2D>("Startup/PitStopCarDiagram"),
            scaleMode = ScaleMode.ScaleToFit,
            pickingMode = PickingMode.Ignore
        };
        art.AddToClassList("pit-setup-car-art");
        panel.Add(art);
        return panel;
    }

    private enum PitSetupIcon { Tire, Gauge, Fuel, Repair, TrackBar }

    private static VisualElement CreatePitSetupIcon(PitSetupIcon shape)
    {
        var icon = PitSetupElement("icon");
        icon.pickingMode = PickingMode.Ignore;
        icon.generateVisualContent += context =>
        {
            var painter = context.painter2D;
            Rect rect = icon.contentRect;
            float scale = Mathf.Min(rect.width, rect.height) / 24f;
            if (scale <= 0f) return;
            Vector2 Point(float x, float y) => rect.center + new Vector2(x - 12f, y - 12f) * scale;

            painter.lineWidth = Mathf.Max(1f, 1.7f * scale);
            painter.lineJoin = LineJoin.Round;
            painter.lineCap = LineCap.Round;
            painter.strokeColor = shape switch
            {
                PitSetupIcon.Gauge => new Color32(139, 219, 255, 255),
                PitSetupIcon.Fuel => new Color32(115, 214, 169, 255),
                PitSetupIcon.Repair => new Color32(255, 191, 124, 255),
                PitSetupIcon.TrackBar => new Color32(216, 162, 255, 255),
                _ => new Color32(229, 237, 245, 255)
            };

            switch (shape)
            {
                case PitSetupIcon.Tire:
                    Ring(12, 12, 9);
                    Ring(12, 12, 5);
                    Line((12, 7), (12, 17));
                    Line((8, 10), (16, 14));
                    Line((8, 14), (16, 10));
                    break;
                case PitSetupIcon.Gauge:
                    Ring(12, 12, 9);
                    Line((12, 14), (16, 8));
                    Line((7, 17), (17, 17));
                    break;
                case PitSetupIcon.Fuel:
                    Line((3, 20), (3, 4), (14, 4), (14, 20), (3, 20));
                    Line((3, 10), (14, 10));
                    Line((14, 12), (17, 12), (17, 18), (21, 18), (21, 8), (18, 5));
                    break;
                case PitSetupIcon.Repair:
                    Line((11, 9), (3, 17), (2, 19), (4, 21), (6, 20), (14, 12));
                    Line((11, 9), (8, 6), (11, 3), (15, 3), (18, 6), (17, 7), (21, 11),
                        (18, 14), (15, 11), (14, 12), (11, 9));
                    break;
                case PitSetupIcon.TrackBar:
                    Line((7.5f, 14.6f), (16.5f, 9.4f));
                    Ring(5, 16, 2.75f);
                    Ring(19, 8, 2.75f);
                    break;
            }

            void Line(params (float X, float Y)[] points)
            {
                painter.BeginPath();
                painter.MoveTo(Point(points[0].X, points[0].Y));
                for (int i = 1; i < points.Length; i++)
                    painter.LineTo(Point(points[i].X, points[i].Y));
                painter.Stroke();
            }

            void Ring(float x, float y, float radius)
            {
                painter.BeginPath();
                painter.Arc(Point(x, y), radius * scale, Angle.Degrees(0), Angle.Degrees(360));
                painter.ClosePath();
                painter.Stroke();
            }
        };
        return icon;
    }

    private static VisualElement PitSetupElement(string style)
    {
        var element = new VisualElement();
        element.AddToClassList($"pit-setup-{style}");
        return element;
    }

    private static Label PitSetupLabel(string text, string style) => SettingsFormStyle.Label(text, $"pit-setup-{style}");

    private sealed class PitSetupPlan
    {
        internal int TireMask;
        internal float[] Pressures = new float[4];
        internal float FuelGallons = (float)SessionFuel.TankCapacity;
        internal float RepairPoints;
        internal float? RearTrackBarHeight;

        internal PitSetupPlan Copy()
        {
            var draft = (PitSetupPlan)MemberwiseClone();
            draft.Pressures = (float[])Pressures.Clone();
            return draft;
        }
    }
}
