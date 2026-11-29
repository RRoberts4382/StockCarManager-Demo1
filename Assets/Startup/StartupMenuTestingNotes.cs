using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class StartupMenu
{
    private const string TestingNotesFileName = "Testing Notes.txt";
    private static readonly Encoding TestingNotesEncoding = new UTF8Encoding(false, true);
    private Button testingNotesButton;
    private VisualElement testingNotesDialog;
    private bool testingNotesWasPaused;

    private void OpenTestingNotesDialog()
    {
        if (testingNotesDialog != null || trackSnapshotDialog != null || trackScreen.parent == null ||
            !trackScreen.enabledInHierarchy)
            return;

        string path = Path.Combine(Application.persistentDataPath, TestingNotesFileName);
        var overlay = new VisualElement { name = "testingNotesDialog" };
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = CareerSetup.CreateDialog(overlay, "Testing Notes");
        dialog.style.width = 520;

        var notes = SettingsFormStyle.StyleField(new TextField("Notes and comments")
        {
            name = "testingNotes",
            multiline = true,
            verticalScrollerVisibility = ScrollerVisibility.Auto
        });
        notes.style.height = 240;
        notes.style.whiteSpace = WhiteSpace.Normal;
        var input = notes.Q(className: "unity-base-text-field__input");
        input.style.whiteSpace = WhiteSpace.Normal;
        input.Query<TextElement>().ForEach(text =>
        {
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.minWidth = 0;
        });
        dialog.Add(notes);

        var status = SettingsFormStyle.Label(TestingNotesFileName, "settings-note");
        status.tooltip = path;
        status.style.minHeight = 34;
        dialog.Add(status);

        var actions = new VisualElement();
        actions.AddToClassList("settings-footer");
        var clear = SettingsFormStyle.Button("Clear", () =>
        {
            notes.value = string.Empty;
            notes.Focus();
        });
        clear.tooltip = "Clear the draft. Use Save to keep it empty.";
        var save = SettingsFormStyle.Button("Save", SaveAndClose, primary: true);
        save.tooltip = "Save testing notes to disk and close.";
        var cancel = SettingsFormStyle.Button("Cancel", () => CloseTestingNotesDialog());
        cancel.tooltip = "Close and discard unsaved edits.";
        actions.Add(clear);
        actions.Add(save);
        actions.Add(cancel);
        dialog.Add(actions);

        try
        {
            notes.SetValueWithoutNotify(ReadTestingNotes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DecoderFallbackException)
        {
            Debug.LogWarning($"Could not load testing notes from {path}: {error.Message}");
            SettingsFormStyle.SetValidationMessage(status, "Could not read testing notes. Close and try again.", true);
            notes.SetEnabled(false);
            clear.SetEnabled(false);
            save.SetEnabled(false);
        }

        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            CloseTestingNotesDialog();
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);

        testingNotesDialog = overlay;
        testingNotesWasPaused = sessionPaused;
        ReleaseTrackPointer();
        HideTrackIconTooltip();
        PauseSession();
        trackScreen.SetEnabled(false);
        trackScreen.parent.Add(overlay);
        if (notes.enabledSelf)
            notes.Focus();
        else
            cancel.Focus();

        void SaveAndClose()
        {
            try
            {
                WriteTestingNotes(path, notes.value);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or EncoderFallbackException)
            {
                Debug.LogWarning($"Could not save testing notes to {path}: {error.Message}");
                SettingsFormStyle.SetValidationMessage(status, "Could not save testing notes. Your draft is still open.", true);
                notes.Focus();
                return;
            }
            CloseTestingNotesDialog();
        }
    }

    private void CloseTestingNotesDialog(bool restorePlayback = true)
    {
        if (testingNotesDialog == null)
            return;

        testingNotesDialog.RemoveFromHierarchy();
        testingNotesDialog = null;
        trackScreen.SetEnabled(true);
        if (restorePlayback)
        {
            sessionPaused = testingNotesWasPaused;
            ApplySessionPlayback();
            nextTrackCameraCut = Time.unscaledTimeAsDouble + CameraCycleIntervalSeconds;
            testingNotesButton.Focus();
        }
    }

    private static string ReadTestingNotes(string path)
    {
        try
        {
            return File.ReadAllText(path, TestingNotesEncoding);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return string.Empty;
        }
    }

    private static void WriteTestingNotes(string path, string text)
    {
        string folder = Path.GetDirectoryName(path);
        Directory.CreateDirectory(folder);
        string temporary = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, text, TestingNotesEncoding);
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static void MarkDevelopmentButton(Button button)
    {
        button.AddToClassList("settings-development-button");
        var styles = Resources.Load<StyleSheet>("Settings/SettingsControls");
        if (styles != null && !button.styleSheets.Contains(styles))
            button.styleSheets.Add(styles);
    }

    private static void DrawTestingNotesIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(13, 3));
        painter.LineTo(new Vector2(4, 3));
        painter.LineTo(new Vector2(4, 19));
        painter.LineTo(new Vector2(16, 19));
        painter.LineTo(new Vector2(16, 13));
        painter.MoveTo(new Vector2(7, 7));
        painter.LineTo(new Vector2(11, 7));
        painter.MoveTo(new Vector2(7, 10));
        painter.LineTo(new Vector2(9, 10));
        painter.MoveTo(new Vector2(9, 15));
        painter.LineTo(new Vector2(10, 11));
        painter.LineTo(new Vector2(18, 3));
        painter.LineTo(new Vector2(21, 6));
        painter.LineTo(new Vector2(13, 14));
        painter.ClosePath();
    }
}
