using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

internal enum CarPaintScheme
{
    Classic, SpeedStripe, Sweep, Apex, SideFlash,
    Beltline, Diagonal, ReverseDiagonal, Chevron, Rebound,
    Wave, Ribbon, Taper, Triad, Ladder,
    Velocity, Gridlock, Switchback, FrontClip, RearClip,
    Horizon, SplitRail, TailFin, Overdrive, Afterburn
}

internal static class CarNumberFonts
{
    private static readonly (string Name, string Path)[] Faces =
    {
        ("Google Sans", "Fonts/GoogleSans/GoogleSans-Regular"),
        ("Racing Sans One", "Fonts/RacingSansOne-Regular"),
        ("Story Script", "Fonts/StoryScript-Regular"),
        ("Open Sans", "Fonts/OpenSans/OpenSans-Regular"),
        ("Alfa Slab One", "Fonts/AlfaSlabOne-Regular"),
        ("Audiowide", "Fonts/Audiowide-Regular"),
        ("Encode Sans Expanded", "Fonts/EncodeSansExpanded-Regular"),
        ("Encode Sans Expanded Black", "Fonts/EncodeSansExpanded-Black"),
        ("Encode Sans Expanded Bold", "Fonts/EncodeSansExpanded-Bold"),
        ("Encode Sans Expanded Extra Bold", "Fonts/EncodeSansExpanded-ExtraBold"),
        ("Encode Sans Expanded Extra Light", "Fonts/EncodeSansExpanded-ExtraLight"),
        ("Encode Sans Expanded Light", "Fonts/EncodeSansExpanded-Light"),
        ("Encode Sans Expanded Medium", "Fonts/EncodeSansExpanded-Medium"),
        ("Encode Sans Expanded Semi Bold", "Fonts/EncodeSansExpanded-SemiBold"),
        ("Encode Sans Expanded Thin", "Fonts/EncodeSansExpanded-Thin"),
        ("Passion One", "Fonts/PassionOne-Regular"),
        ("Passion One Black", "Fonts/PassionOne-Black"),
        ("Passion One Bold", "Fonts/PassionOne-Bold"),
    };
    public static readonly string[] Names = Array.ConvertAll(Faces, face => face.Name);
    public static string Canonical(string name) => System.Array.IndexOf(Names, name) >= 0 ? name : Names[0];
    public static Font Load(string name, bool bold = false, bool italic = false)
    {
        if (Canonical(name) == "Open Sans")
        {
            string face = bold ? (italic ? "BoldItalic" : "Bold") : (italic ? "Italic" : "Regular");
            return Resources.Load<Font>("Fonts/OpenSans/OpenSans-" + face);
        }
        return Resources.Load<Font>(Faces[Array.IndexOf(Names, Canonical(name))].Path);
    }
    public static void Apply(Label label, CarPaintStyle? paint)
    {
        var font = Load(paint?.NumberFont, paint?.NumberBold ?? true, paint?.NumberItalic ?? false);
        if (font != null)
            label.style.unityFontDefinition = FontDefinition.FromFont(font);
        label.style.unityFontStyleAndWeight = Style(paint);
    }

    public static void Apply(TextMesh label, CarPaintStyle? paint)
    {
        label.font = Load(paint?.NumberFont, paint?.NumberBold ?? true, paint?.NumberItalic ?? false) ?? label.font;
        label.fontStyle = Style(paint);
    }

    private static FontStyle Style(CarPaintStyle? paint)
    {
        if (paint?.NumberFont == "Open Sans")
            return FontStyle.Normal;
        bool bold = paint?.NumberBold ?? true;
        bool italic = paint?.NumberItalic ?? false;
        return bold ? (italic ? FontStyle.BoldAndItalic : FontStyle.Bold)
            : (italic ? FontStyle.Italic : FontStyle.Normal);
    }

    public static Color ContrastColor(Color background)
    {
        Color linear = background.linear;
        float luminance = .2126f * linear.r + .7152f * linear.g + .0722f * linear.b;
        // Equal contrast against black and white occurs at this relative luminance.
        return luminance >= .1791288f ? Color.black : Color.white;
    }

}

internal readonly struct CarPaintStyle
{
    internal static IReadOnlyList<CarPaintScheme> Schemes { get; } =
        Array.AsReadOnly((CarPaintScheme[])Enum.GetValues(typeof(CarPaintScheme)));

    public readonly CarPaintScheme Scheme;
    public readonly Color32 Primary;
    public readonly Color32 Secondary;
    public readonly Color32 Trim;
    public readonly bool HasTrim;
    public readonly Color32? NumberColor;
    public readonly Color32? NumberOutlineColor;
    public readonly Color32? DropShadowColor;
    public readonly bool ShowContingencyStickers;
    public readonly string NumberFont;
    public readonly bool NumberBold;
    public readonly bool NumberItalic;
    public readonly bool NumberOutline;
    public readonly bool NumberDropShadow;
    public readonly CarPaintTemplateAssignment Template;

    public CarPaintStyle(CarPaintScheme scheme, Color32 primary, Color32 secondary, Color32 trim, bool hasTrim,
        Color32? numberColor = null, string numberFont = null, bool numberBold = true, bool numberItalic = false,
        CarPaintTemplateAssignment template = default,
        bool numberOutline = false, bool numberDropShadow = false,
        Color32? numberOutlineColor = null, bool showContingencyStickers = false, Color32? dropShadowColor = null)
    {
        Scheme = scheme;
        Primary = primary;
        Secondary = secondary;
        Trim = trim;
        HasTrim = hasTrim;
        NumberColor = numberColor;
        NumberOutlineColor = numberOutlineColor;
        DropShadowColor = dropShadowColor;
        ShowContingencyStickers = showContingencyStickers;
        NumberFont = CarNumberFonts.Canonical(numberFont);
        NumberBold = numberBold;
        NumberItalic = numberItalic;
        NumberOutline = numberOutline;
        NumberDropShadow = numberDropShadow;
        Template = template;
    }

    public CarPaintStyle WithTemplate(CarPaintTemplateAssignment template) =>
        new CarPaintStyle(Scheme, Primary, Secondary, Trim, HasTrim, NumberColor, NumberFont, NumberBold, NumberItalic,
            template, NumberOutline, NumberDropShadow, NumberOutlineColor, ShowContingencyStickers, DropShadowColor);

    public void ApplyTo(TeamCar car)
    {
        car.paintScheme = Scheme;
        car.primaryPaint = GameColorPicker.Hex(Primary);
        car.secondaryPaint = GameColorPicker.Hex(Secondary);
        car.trimPaint = HasTrim ? GameColorPicker.Hex(Trim) : null;
        car.numberPaint = NumberColor is Color32 numberColor ? GameColorPicker.Hex(numberColor) : null;
        car.numberOutlinePaint = NumberOutlineColor is Color32 outlineColor ? GameColorPicker.Hex(outlineColor) : null;
        car.showContingencyStickers = ShowContingencyStickers;
        car.numberFont = NumberFont;
        car.numberBold = NumberBold;
        car.numberItalic = NumberItalic;
        car.numberOutline = NumberOutline;
        car.numberDropShadow = NumberDropShadow;
        car.numberDropShadowPaint = DropShadowColor is Color32 shadowColor ? GameColorPicker.Hex(shadowColor) : null;
        car.paintTemplate = Template;
    }

    public bool HasWrap => Scheme != CarPaintScheme.Classic || HasTrim;

    public static string SchemeName(CarPaintScheme scheme) => scheme switch
    {
        CarPaintScheme.SpeedStripe => "Speed Stripe",
        CarPaintScheme.SideFlash => "Side Flash",
        CarPaintScheme.ReverseDiagonal => "Reverse Diagonal",
        CarPaintScheme.FrontClip => "Front Clip",
        CarPaintScheme.RearClip => "Rear Clip",
        CarPaintScheme.SplitRail => "Split Rail",
        CarPaintScheme.TailFin => "Tail Fin",
        _ => scheme.ToString()
    };

    public Color32 ColorAt(Vector3 carLocal, bool hoodTrunk) => ColorAt(Project(carLocal), hoodTrunk);

    public static Vector2 Project(Vector3 point)
    {
        float length = Mathf.Clamp01((1.45f - point.z) / 2.9f);
        float height = Mathf.Clamp01((point.y - 0.12f) / 0.94f);
        float center = 1f - Mathf.Clamp01(Mathf.Abs(point.x) / 0.82f);
        return new Vector2(length, height * 0.74f + center * 0.26f);
    }

    public Texture2D BuildTexture()
    {
        const int width = 512;
        const int height = 256;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
        {
            name = $"{SchemeName(Scheme)} paint",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear
        };
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = ColorAt(new Vector2((x + 0.5f) / width, (y + 0.5f) / height), false);
        texture.SetPixels32(pixels);
        texture.Apply(true, true);
        return texture;
    }

    private Color32 ColorAt(Vector2 uv, bool hoodTrunk)
    {
        float u = uv.x;
        float v = uv.y;
        switch (Scheme)
        {
            case CarPaintScheme.SpeedStripe:
                // A bright pinstripe separates a wide belt from the body color.
                float belt = v - (0.23f + 0.14f * u);
                if (belt >= -0.05f && belt < 0.06f)
                    return Secondary;
                return belt >= 0.06f && belt < 0.084f ? Trim : Primary;
            case CarPaintScheme.Sweep:
                float sweep = v - (0.22f + 0.63f * u * u);
                return sweep < 0f ? Secondary : sweep < 0.032f ? Trim : Primary;
            case CarPaintScheme.Apex:
                float apex = v - (0.17f + 0.72f * Mathf.Abs(u - 0.58f));
                if (apex >= 0f && apex < 0.029f)
                    return Trim;
                if (u > 0.63f && v > 0.24f && v < 0.58f && Mathf.Repeat(u * 8.5f - v * 1.9f, 1f) < 0.19f)
                    return Trim;
                return apex < 0f ? Secondary : Primary;
            case CarPaintScheme.SideFlash:
                float flash = v - (0.12f + 0.62f * u);
                if (flash > -0.03f && flash < 0.025f)
                    return Trim;
                return flash <= -0.03f || flash is > 0.12f and < 0.2f ? Secondary : Primary;
            case CarPaintScheme.Beltline:
                return Split(v - 0.31f, 0.026f);
            case CarPaintScheme.Diagonal:
                return Split(v - (0.12f + 0.64f * u), 0.047f);
            case CarPaintScheme.ReverseDiagonal:
                return Split(v - (0.72f - 0.59f * u), 0.041f);
            case CarPaintScheme.Chevron:
                return Split(v - (0.66f - 0.85f * Mathf.Abs(u - 0.5f)), 0.032f);
            case CarPaintScheme.Rebound:
                return Split(v - (0.27f + 0.57f * Mathf.Abs(u - 0.31f)), 0.046f);
            case CarPaintScheme.Wave:
                return Split(v - (0.43f + 0.16f * Mathf.Sin(u * 2f * Mathf.PI)), 0.04f);
            case CarPaintScheme.Ribbon:
                return Banded(v - (0.33f + 0.13f * Mathf.Sin(u * Mathf.PI)), 0.085f, 0.025f);
            case CarPaintScheme.Taper:
                return Banded(v - (0.22f + 0.27f * u), 0.025f + 0.13f * u, 0.027f);
            case CarPaintScheme.Triad:
                return Split(u + 0.29f * v - 0.63f, 0.12f);
            case CarPaintScheme.Ladder:
                return v < 0.25f ? Secondary
                    : v < 0.56f && Mathf.Repeat(u * 9f - v * 1.3f, 1f) < 0.18f ? Trim : Primary;
            case CarPaintScheme.Velocity:
                return v < 0.22f ? Secondary
                    : v < 0.59f && u > 0.5f && Mathf.Repeat(u * 12f - v * 4f, 1f) < 0.22f ? Trim : Primary;
            case CarPaintScheme.Gridlock:
                if (u > 0.63f && v > 0.22f && v < 0.56f &&
                    ((Mathf.FloorToInt((u - v * 0.22f) * 19f) + Mathf.FloorToInt(v * 17f)) & 1) == 0)
                    return Trim;
                return Split(v - 0.39f, 0.024f);
            case CarPaintScheme.Switchback:
                return Split(v - (0.22f + 0.45f * Mathf.PingPong(u * 2.2f, 1f)), 0.03f);
            case CarPaintScheme.FrontClip:
                return Split(u - (0.29f + 0.27f * v), 0.044f);
            case CarPaintScheme.RearClip:
                return Split((0.74f - 0.24f * v) - u, 0.05f);
            case CarPaintScheme.Horizon:
                return v < 0.18f ? Secondary : v < 0.215f || v is > 0.51f and < 0.545f ? Trim : Primary;
            case CarPaintScheme.SplitRail:
                return Banded(Mathf.Abs(v - (0.36f + 0.13f * u)) - 0.12f, 0.036f, 0.025f);
            case CarPaintScheme.TailFin:
                return Banded(v - (0.22f + 0.62f * u * u * u), 0.095f, 0.032f);
            case CarPaintScheme.Overdrive:
                return u < 0.14f || u > 0.85f ? Split(v - 0.37f, 0.04f)
                    : Banded(v - (0.29f + 0.16f * u), 0.057f, 0.036f);
            case CarPaintScheme.Afterburn:
                return Split(v - (0.19f + 0.62f * u + 0.065f * Mathf.Sin(u * 8f * Mathf.PI)), 0.034f);
            default:
                if (hoodTrunk)
                    return Primary;
                return HasTrim && v is >= 0.12f and <= 0.17f ? Trim : Secondary;
        }
    }

    private Color32 Split(float offset, float trimWidth) =>
        offset < 0f ? Secondary : offset < trimWidth ? Trim : Primary;

    private Color32 Banded(float offset, float halfWidth, float trimWidth)
    {
        float distance = Mathf.Abs(offset);
        return distance < halfWidth ? Secondary : distance < halfWidth + trimWidth ? Trim : Primary;
    }

    public static bool Apply(Transform car, Material primary, Material secondary, CarPaintStyle paint,
        Action<Texture2D> retainTexture, Texture2D template = null, Texture2D generatedTexture = null)
    {
        if (template == null && (!paint.HasWrap || retainTexture == null))
            return false;

        bool classic = template == null && paint.Scheme == CarPaintScheme.Classic;
        var paintedMeshes = new List<MeshFilter>();
        foreach (var filter in car.GetComponentsInChildren<MeshFilter>())
        {
            if (!filter.TryGetComponent<MeshRenderer>(out var renderer) ||
                !Array.Exists(renderer.sharedMaterials, material => material == secondary || (!classic && material == primary)))
                continue;
            if (filter.sharedMesh == null || !filter.sharedMesh.isReadable)
                return false;
            paintedMeshes.Add(filter);
        }
        if (paintedMeshes.Count == 0)
            return false;

        foreach (var filter in paintedMeshes)
            ProjectMesh(car, filter);

        var texture = template ?? generatedTexture ?? paint.BuildTexture();
        if (template == null && generatedTexture == null)
            retainTexture(texture);
        SetPaintTexture(secondary);
        if (!classic)
            SetPaintTexture(primary);
        return true;

        void SetPaintTexture(Material material)
        {
            material.color = Color.white;
            material.SetTexture("_BaseMap", texture);
        }
    }

    private static readonly Dictionary<(Mesh Mesh, Matrix4x4 ToCar), Mesh> ProjectedMeshes = new();

    private static void ProjectMesh(Transform car, MeshFilter filter)
    {
        var toCar = Matrix4x4.identity;
        for (var node = filter.transform; node != car; node = node.parent)
            toCar = Matrix4x4.TRS(node.localPosition, node.localRotation, node.localScale) * toCar;
        var source = filter.sharedMesh;
        var key = (source, toCar);
        if (!ProjectedMeshes.TryGetValue(key, out var mesh) || mesh == null)
        {
            var positions = source.vertices;
            var coordinates = new Vector2[positions.Length];
            for (int i = 0; i < positions.Length; i++)
                coordinates[i] = Project(toCar.MultiplyPoint3x4(positions[i]));
            mesh = Object.Instantiate(source);
            mesh.uv = coordinates;
            mesh.UploadMeshData(true);
            ProjectedMeshes[key] = mesh;
        }
        filter.sharedMesh = mesh;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetProjectedMeshes()
    {
        foreach (var mesh in ProjectedMeshes.Values)
            if (mesh != null)
                Object.Destroy(mesh);
        ProjectedMeshes.Clear();
    }
}

internal static class CarPaintEditor
{
    public static void Open(VisualElement parent, TeamCar car, string[] sponsors,
        System.Func<TeamCar, string> savePaint, System.Action saved = null, bool careerDraft = false)
    {
        var paintPreviewThumbnails = CarThumbnails.CreateLargePreview(tighterOrbit: true);
        var original = car.PaintStyle;
        string originalNumber = car.DisplayNumber;
        var previewCar = car.CopyForEditing();
        var number = SettingsFormStyle.StyleField(new TextField
        {
            value = originalNumber,
            maxLength = TeamCar.MaximumNumberLength,
            tooltip = "Enter up to three letters or digits."
        });
        number.AddToClassList("paint-scheme-number-input");
        var showNumberError = SettingsFormStyle.InlineError(number);
        bool validateNumber = false;
        var overlay = new VisualElement();
        SettingsFormStyle.Apply(overlay);
        var paintStyles = Resources.Load<StyleSheet>("Startup/Startup");
        if (paintStyles != null) overlay.styleSheets.Add(paintStyles);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = MakeDialog(careerDraft ? "Car Paint Scheme" : $"Paint Scheme · Chassis # {car.chassisNumber}");
        overlay.Add(dialog);
        dialog.AddToClassList("paint-scheme-dialog");
        var content = new VisualElement();
        content.AddToClassList("paint-scheme-body");
        var previewColumn = new VisualElement();
        previewColumn.AddToClassList("paint-scheme-car");
        content.Add(previewColumn);
        var preview = paintPreviewThumbnails.CreateOrbitPreview();
        previewColumn.Add(preview);
        var controls = new VisualElement();
        controls.AddToClassList("paint-scheme-controls");
        content.Add(controls);
        dialog.Add(content);
        var error = SettingsFormStyle.Label("", "settings-validation-summary");
        var draft = car.PaintStyle;
        Button saveButton = null;
        saveButton = SettingsFormStyle.Button(careerDraft ? "Apply Paint Scheme" : "Save Paint Scheme", Save, primary: true);
        Action refreshAvailability = null;
        var (schemeButton, updateAvailability) = BuildControls(controls, overlay, dialog, () => previewCar, sponsors, draft, style =>
        {
            draft = style.WithTemplate(draft.Template);
            UpdatePreview();
        }, error, () => draft.Template.IsAssigned, numberInput: number);
        refreshAvailability = updateAvailability;
        var templatePicker = new AssignedTemplateControl(selection =>
        {
            draft = draft.WithTemplate(selection);
            UpdatePreview();
        });
        templatePicker.SetSelection(draft.Template);
        previewColumn.Add(templatePicker);
        error.AddToClassList("paint-scheme-validation");
        dialog.Add(error);
        var footer = new VisualElement();
        footer.AddToClassList("settings-footer");
        footer.Add(SettingsFormStyle.Button("Cancel", RequestClose));
        footer.Add(saveButton);
        number.RegisterValueChangedCallback(_ => UpdatePreview());
        number.RegisterCallback<FocusOutEvent>(_ =>
        {
            validateNumber = true;
            RefreshNumberValidation();
        });
        dialog.Add(footer);
        parent.Add(overlay);
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape || !dialog.enabledSelf) return;
            RequestClose();
            evt.StopPropagation();
        });
        schemeButton.Focus();
        UpdatePreview();

        void UpdatePreview()
        {
            if (RefreshNumberValidation())
                previewCar.playerRaceNumberText = number.value.ToUpperInvariant();
            refreshAvailability?.Invoke();
            preview.image = paintPreviewThumbnails.Get(previewCar, sponsors, draft, transparentBackground: true);
            SettingsFormStyle.SetValidationMessage(error, null, false);
        }
        bool RefreshNumberValidation()
        {
            bool valid = TeamCar.IsValidCarNumber(number.value);
            showNumberError(validateNumber && !valid ? TeamCar.NumberValidationMessage : null);
            saveButton.SetEnabled(valid);
            return valid;
        }
        void Close()
        {
            overlay.RemoveFromHierarchy();
            paintPreviewThumbnails.Dispose();
        }
        void RequestClose()
        {
            bool changed = !draft.Equals(original) || !string.Equals(originalNumber, number.value, StringComparison.OrdinalIgnoreCase);
            if (!changed) { Close(); return; }
            var warning = new VisualElement();
            warning.AddToClassList("settings-confirmation-overlay");
            var box = MakeDialog("Unsaved changes");
            box.Add(SettingsFormStyle.Label("Save or discard changes to this car's paint scheme.", "settings-note"));
            var actions = new VisualElement();
            actions.AddToClassList("settings-footer");
            actions.Add(SettingsFormStyle.Button("Keep Editing", () => { warning.RemoveFromHierarchy(); dialog.SetEnabled(true); }));
            actions.Add(SettingsFormStyle.Button("Discard and Go Back", Close));
            var saveAndBack = SettingsFormStyle.Button("Save and Go Back", () =>
            {
                warning.RemoveFromHierarchy(); dialog.SetEnabled(true); Save();
            }, primary: true);
            saveAndBack.SetEnabled(TeamCar.IsValidCarNumber(number.value));
            actions.Add(saveAndBack);
            box.Add(actions);
            warning.Add(box);
            dialog.SetEnabled(false);
            overlay.Add(warning);
            warning.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                warning.RemoveFromHierarchy(); dialog.SetEnabled(true); evt.StopPropagation();
            });
            actions.Q<Button>()?.Focus();
        }
        void Save()
        {
            validateNumber = true;
            if (!RefreshNumberValidation())
                return;
            var previous = (car.primaryPaint, car.secondaryPaint, car.trimPaint, car.paintScheme, car.numberPaint,
                car.numberFont, car.numberBold, car.numberItalic, car.numberOutline, car.numberDropShadow,
                car.playerRaceNumberText, car.paintTemplate, car.numberOutlinePaint, car.showContingencyStickers, car.numberDropShadowPaint);
            draft.ApplyTo(car);
            car.playerRaceNumberText = number.value.ToUpperInvariant();
            string saveError = savePaint(car);
            if (saveError != null)
            {
                (car.primaryPaint, car.secondaryPaint, car.trimPaint, car.paintScheme, car.numberPaint,
                    car.numberFont, car.numberBold, car.numberItalic, car.numberOutline, car.numberDropShadow,
                    car.playerRaceNumberText, car.paintTemplate, car.numberOutlinePaint, car.showContingencyStickers, car.numberDropShadowPaint) = previous;
                SettingsFormStyle.SetValidationMessage(error, saveError, true);
                return;
            }
            Close(); saved?.Invoke();
        }
    }

    internal static (Button SchemeButton, Action RefreshAvailability) BuildControls(VisualElement controls, VisualElement popupHost, VisualElement underlay,
        Func<TeamCar> currentCar, string[] sponsors, CarPaintStyle original, Action<CarPaintStyle> changed, Label error,
        Func<bool> templateSelected, VisualElement numberInput = null)
    {
        var schemes = CarPaintStyle.Schemes;
        int schemeIndex = 0;
        for (int i = 0; i < schemes.Count; i++)
            if (schemes[i] == original.Scheme) { schemeIndex = i; break; }
        var face = original.NumberColor ?? (Color32)CarNumberFonts.ContrastColor(original.Secondary);
        var contrast = (Color32)CarNumberFonts.ContrastColor(face);
        var colors = new[]
        {
            original.Primary, original.Secondary, original.Trim, face,
            original.NumberOutlineColor ?? contrast, original.DropShadowColor ?? contrast
        };
        bool hasNumberColor = original.NumberColor.HasValue;
        bool hasOutlineColor = original.NumberOutlineColor.HasValue;
        bool hasShadowColor = original.DropShadowColor.HasValue;
        bool showContingencyStickers = original.ShowContingencyStickers;
        string numberFont = original.NumberFont;
        bool numberBold = original.NumberBold;
        bool numberItalic = original.NumberItalic;
        bool numberOutline = original.NumberOutline;
        bool numberDropShadow = original.NumberDropShadow;
        bool hasTrim = original.HasTrim;
        var paintGroup = AddGroup(controls, "Paint Scheme");
        var schemeButton = SettingsFormStyle.Button(CarPaintStyle.SchemeName(schemes[schemeIndex]), null);
        schemeButton.name = "paint-scheme-selection";
        schemeButton.tooltip = "Preview and choose a paint scheme on this car.";
        AddRow(paintGroup, "Style", schemeButton);

        var primary = AddColor(paintGroup, "Primary Color", 0);
        var secondary = AddColor(paintGroup, "Secondary Color", 1);
        var trim = AddColor(paintGroup, "Trim Color", 2);
        var stickers = SettingsFormStyle.PillSwitch("", showContingencyStickers);
        stickers.name = "paint-contingency-stickers";
        stickers.RegisterValueChangedCallback(evt =>
        {
            showContingencyStickers = evt.newValue;
            UpdatePreview();
        });
        AddRow(paintGroup, "Contingency Stickers", stickers, fixedWidth: false);

        var numberGroup = AddGroup(controls, "Car Number");
        Label number = null;
        if (numberInput == null)
        {
            number = SettingsFormStyle.Label("", "paint-scheme-number");
            number.tooltip = "The race number assigned to this car.";
            numberInput = number;
        }
        AddRow(numberGroup, "Number", numberInput);

        var fontButton = SettingsFormStyle.Button(numberFont, null);
        fontButton.tooltip = "Choose a bundled, licensed font for the car numbers.";
        fontButton.style.width = 218;
        fontButton.style.fontSize = 13;
        AddRow(numberGroup, "Font", fontButton);
        var effects = new VisualElement();
        effects.AddToClassList("settings-row");
        effects.AddToClassList("paint-scheme-effects");
        AddRow(numberGroup, "Effects", effects, fixedWidth: false);

        AddEffectToggle(effects, "Bold", "Toggle bold lettering for the car numbers.",
            numberBold, enabled => numberBold = enabled);
        AddEffectToggle(effects, "Italic", "Toggle italic lettering for the car numbers.",
            numberItalic, enabled => numberItalic = enabled);
        AddEffectToggle(effects, "Outline", "Toggle a border around the car numbers.",
            numberOutline, enabled => numberOutline = enabled);
        AddEffectToggle(effects, "Drop Shadow",
            "Toggle a drop shadow behind the car numbers.", numberDropShadow,
            enabled => numberDropShadow = enabled);
        AddColor(numberGroup, "Number Color", 3);
        var outlineColor = AddColor(numberGroup, "Number Outline Color", 4);
        var shadowColor = AddColor(numberGroup, "Drop Shadow Color", 5);
        fontButton.clicked += ChooseNumberFont;
        schemeButton.clicked += ChooseScheme;
        RefreshAvailability();
        return (schemeButton, RefreshAvailability);

        void RefreshAvailability()
        {
            var car = currentCar();
            bool hasFenders = ContingencyStickers.SupportsModel(car?.modelResource);
            stickers.SetEnabled(hasFenders);
            stickers.tooltip = hasFenders ? "Show the contingency sticker sheets on the front fenders."
                : "This open-wheel car has no front fenders.";
            if (number != null)
                number.text = car?.DisplayNumber ?? "";

            bool useSchemeColors = !templateSelected();
            schemeButton.SetEnabled(useSchemeColors);
            primary.SetEnabled(useSchemeColors);
            secondary.SetEnabled(useSchemeColors);
            trim.SetEnabled(useSchemeColors);
            outlineColor.SetEnabled(numberOutline);
            shadowColor.SetEnabled(numberDropShadow);
        }

        void UpdatePreview()
        {
            SettingsFormStyle.SetValidationMessage(error, null, false);
            changed(CurrentStyle(schemes[schemeIndex]));
        }

        CarPaintStyle CurrentStyle(CarPaintScheme scheme) =>
            new CarPaintStyle(scheme, colors[0], colors[1], colors[2], hasTrim,
                hasNumberColor ? colors[3] : (Color32?)null, numberFont, numberBold, numberItalic,
                numberOutline: numberOutline, numberDropShadow: numberDropShadow,
                numberOutlineColor: hasOutlineColor ? colors[4] : (Color32?)null,
                showContingencyStickers: showContingencyStickers, dropShadowColor: hasShadowColor ? colors[5] : (Color32?)null);

        void AddEffectToggle(VisualElement container, string label, string tooltip, bool enabled, Action<bool> update)
        {
            var button = SettingsFormStyle.Button(label, null);
            button.tooltip = tooltip;
            button.EnableInClassList("settings-tab-current", enabled);
            button.clicked += () =>
            {
                enabled = !enabled;
                update(enabled);
                button.EnableInClassList("settings-tab-current", enabled);
                UpdatePreview();
            };
            container.Add(button);
        }

        Button AddColor(VisualElement container, string label, int index)
        {
            var button = SettingsFormStyle.Button(ColorLabel(), null);
            button.AddToClassList("car-paint-color-button");
            if (index == 2) button.name = "paint-trim-color";
            if (index == 3) button.name = "paint-number-color";
            if (index == 4) button.name = "paint-number-outline-color";
            if (index == 5) button.name = "paint-drop-shadow-color";
            button.tooltip = index switch
            {
                4 => "Choose the color used when Outline is enabled.",
                5 => "Choose the color used when Drop Shadow is enabled.",
                _ => "Choose the car's " + label.ToLowerInvariant() + "."
            };
            var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
            swatch.AddToClassList("car-paint-swatch");
            swatch.style.backgroundColor = (Color)colors[index];
            button.Add(swatch);
            button.clicked += () =>
            {
                try
                {
                    GameColorPicker.Open(popupHost, colors[index], ApplyColor);
                }
                catch (System.InvalidOperationException ex)
                {
                    SettingsFormStyle.SetValidationMessage(error, ex.Message, true);
                }
            };
            button.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.button != 1 || !button.enabledInHierarchy)
                    return;
                var menu = new GenericDropdownMenu();
                menu.AddItem("Copy Color", false, () => GUIUtility.systemCopyBuffer = GameColorPicker.Hex(colors[index]));
                if (GameColorPicker.TryHex(GUIUtility.systemCopyBuffer.Trim(), out _))
                    menu.AddItem("Paste Color", false, PasteColor);
                else
                    menu.AddDisabledItem("Paste Color", false);
                menu.DropDown(button.worldBound, button, DropdownMenuSizeMode.Auto);
                evt.StopPropagation();
            });

            void PasteColor()
            {
                if (button.enabledInHierarchy && GameColorPicker.TryHex(GUIUtility.systemCopyBuffer.Trim(), out var pasted))
                    ApplyColor(pasted);
            }

            AddRow(container, label, button);
            return button;

            void ApplyColor(Color32 chosen)
            {
                colors[index] = chosen;
                hasTrim |= index == 2;
                hasNumberColor |= index == 3;
                hasOutlineColor |= index == 4;
                hasShadowColor |= index == 5;
                swatch.style.backgroundColor = (Color)chosen;
                button.text = ColorLabel();
                UpdatePreview();
            }

            string ColorLabel() => (index == 3 && !hasNumberColor) || (index == 4 && !hasOutlineColor) ||
                (index == 5 && !hasShadowColor) ? "Automatic" : GameColorPicker.Hex(colors[index]);
        }
        void ChooseNumberFont()
        {
            var picker = new VisualElement();
            picker.AddToClassList("settings-confirmation-overlay");
            var box = MakeDialog("Choose car number font");
            box.style.maxHeight = new Length(85, LengthUnit.Percent);
            var list = new ScrollView(ScrollViewMode.Vertical);
            list.style.flexShrink = 1;
            list.style.minHeight = 0;
            list.style.maxHeight = 400;
            box.Add(list);
            string previewNumber = currentCar()?.DisplayNumber ?? "";
            Color previewFill = hasNumberColor ? (Color)colors[3] : CarNumberFonts.ContrastColor(colors[1]);
            Color effectContrast = CarNumberFonts.ContrastColor(previewFill);
            Color previewOutline = hasOutlineColor ? (Color)colors[4] : effectContrast;
            Color previewShadow = hasShadowColor ? (Color)colors[5] : effectContrast;
            previewShadow.a = .75f;
            foreach (string name in CarNumberFonts.Names)
            {
                var button = SettingsFormStyle.Button("", () =>
                {
                    numberFont = name;
                    fontButton.text = name;
                    UpdatePreview();
                    ClosePicker();
                });
                button.style.flexDirection = FlexDirection.Row;
                button.style.justifyContent = Justify.SpaceBetween;
                button.style.alignItems = Align.Center;
                button.style.minHeight = 43;
                var sample = new Label(previewNumber) { pickingMode = PickingMode.Ignore };
                sample.style.fontSize = 24;
                sample.style.color = previewFill;
                if (numberOutline)
                {
                    sample.style.unityTextOutlineWidth = 1;
                    sample.style.unityTextOutlineColor = previewOutline;
                }
                if (numberDropShadow)
                {
                    sample.style.textShadow = new TextShadow
                    {
                        color = previewShadow,
                        offset = new Vector2(2f, 2f),
                        blurRadius = 0f
                    };
                }
                sample.style.unityTextAlign = TextAnchor.MiddleLeft;
                sample.style.unityFontDefinition = FontDefinition.FromFont(CarNumberFonts.Load(name, numberBold, numberItalic));
                sample.style.unityFontStyleAndWeight = name == "Open Sans" ? FontStyle.Normal : numberBold ?
                    (numberItalic ? FontStyle.BoldAndItalic : FontStyle.Bold) :
                    (numberItalic ? FontStyle.Italic : FontStyle.Normal);
                var fontName = new Label(name) { pickingMode = PickingMode.Ignore };
                fontName.style.unityTextAlign = TextAnchor.MiddleRight;
                button.Add(sample);
                button.Add(fontName);
                button.tooltip = "Use " + name + " for car numbers.";
                list.Add(button);
            }
            var footer = new VisualElement();
            footer.AddToClassList("settings-footer");
            footer.Add(SettingsFormStyle.Button("Cancel", ClosePicker));
            box.Add(footer);
            picker.Add(box);
            underlay.SetEnabled(false);
            popupHost.Add(picker);
            box.Q<Button>()?.Focus();
            picker.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                ClosePicker(); evt.StopPropagation();
            });
            void ClosePicker()
            {
                picker.RemoveFromHierarchy(); underlay.SetEnabled(true); fontButton.Focus();
            }
        }
        void ChooseScheme()
        {
            var car = currentCar();
            if (car == null) return;
            var thumbnails = new CarThumbnails(tighterOrbit: true);
            var picker = new VisualElement();
            picker.AddToClassList("settings-confirmation-overlay");
            var box = MakeDialog("Choose paint scheme");
            box.style.width = 700;
            box.style.maxHeight = new Length(90, LengthUnit.Percent);
            var list = new ScrollView(ScrollViewMode.Vertical);
            list.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            list.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            list.style.height = 350;
            list.style.flexShrink = 1;
            list.contentContainer.style.flexDirection = FlexDirection.Row;
            list.contentContainer.style.flexWrap = Wrap.Wrap;
            box.Add(list);
            var actions = new VisualElement();
            actions.AddToClassList("settings-footer");
            actions.Add(SettingsFormStyle.Button("Cancel", ClosePicker));
            box.Add(actions);
            picker.Add(box);
            underlay.SetEnabled(false);
            popupHost.Add(picker);
            // Static picker previews own their textures; they must not replace the orbit preview.
            picker.RegisterCallback<DetachFromPanelEvent>(_ => thumbnails.Dispose());
            picker.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                ClosePicker(); evt.StopPropagation();
            });
            Button selectedRow = null;
            for (int i = 0; i < schemes.Count; i++)
            {
                int selected = i;
                var row = SettingsFormStyle.Button("", () =>
                {
                    schemeIndex = selected;
                    schemeButton.text = CarPaintStyle.SchemeName(schemes[selected]);
                    UpdatePreview(); ClosePicker();
                });
                row.AddToClassList("team-paint-choice");
                if (i == schemeIndex)
                {
                    row.AddToClassList("team-paint-choice-selected");
                    selectedRow = row;
                }
                row.tooltip = "Use " + CarPaintStyle.SchemeName(schemes[i]) + ".";
                var image = new Image
                {
                    image = thumbnails.Get(car, sponsors,
                        CurrentStyle(schemes[i]),
                        cacheScope: "paint-scheme-" + schemes[i], transparentBackground: true, retainOrbitScene: false),
                    scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore
                };
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.paddingLeft = 3;
                row.style.paddingRight = 8;
                image.style.flexGrow = 1;
                image.style.flexBasis = 0;
                image.style.minWidth = 0;
                image.style.alignSelf = Align.Stretch;
                row.Add(image);
                var name = SettingsFormStyle.Label(CarPaintStyle.SchemeName(schemes[i]), "settings-note");
                name.pickingMode = PickingMode.Ignore;
                name.style.flexShrink = 0;
                name.style.whiteSpace = WhiteSpace.NoWrap;
                name.style.unityTextAlign = TextAnchor.MiddleRight;
                name.style.marginLeft = 4;
                name.style.marginTop = name.style.marginBottom = 0;
                row.Add(name);
                list.Add(row);
            }
            if (selectedRow != null)
            {
                selectedRow.Focus();
                list.RegisterCallback<GeometryChangedEvent>(RevealSelection);
                void RevealSelection(GeometryChangedEvent evt)
                {
                    list.UnregisterCallback<GeometryChangedEvent>(RevealSelection);
                    list.schedule.Execute(() => list.ScrollTo(selectedRow));
                }
            }
            void ClosePicker()
            {
                picker.RemoveFromHierarchy(); underlay.SetEnabled(true); schemeButton.Focus();
            }
        }
    }

    private static VisualElement AddGroup(VisualElement parent, string title)
    {
        var group = new VisualElement();
        group.AddToClassList("paint-scheme-group");
        group.EnableInClassList("paint-scheme-group-following", parent.childCount > 0);
        var heading = new VisualElement { pickingMode = PickingMode.Ignore };
        heading.AddToClassList("paint-scheme-group-heading");
        var start = new VisualElement();
        start.AddToClassList("paint-scheme-rule-start");
        heading.Add(start);
        heading.Add(SettingsFormStyle.Label(title, "panel-title"));
        var end = new VisualElement();
        end.AddToClassList("paint-scheme-rule-end");
        heading.Add(end);
        group.Add(heading);
        parent.Add(group);
        return group;
    }

    private static void AddRow(VisualElement parent, string label, VisualElement control, bool fixedWidth = true)
    {
        var row = new VisualElement();
        row.AddToClassList("paint-scheme-row");
        row.Add(SettingsFormStyle.Label(label, "paint-scheme-label"));
        if (fixedWidth)
            control.AddToClassList("paint-scheme-value");
        row.Add(control);
        parent.Add(row);
    }

    internal sealed class AssignedTemplateControl : VisualElement
    {
        private readonly Label fileName;

        public AssignedTemplateControl(Action<CarPaintTemplateAssignment> changed)
        {
            AddToClassList("assigned-paint-template");
            var clear = SettingsFormStyle.Button("Clear Template", () =>
            {
                SetSelection(default);
                changed(default);
            });
            clear.tooltip = "Remove the custom paint assignment from this car.";
            Add(clear);

            fileName = SettingsFormStyle.Label("", "settings-note");
            fileName.style.whiteSpace = WhiteSpace.NoWrap;
            fileName.style.overflow = Overflow.Hidden;
            fileName.style.textOverflow = TextOverflow.Ellipsis;
            Add(fileName);
        }

        public void SetSelection(CarPaintTemplateAssignment selection)
        {
            fileName.text = selection.IsAssigned ? Path.GetFileName(selection.fileName) : "";
            fileName.tooltip = selection.IsAssigned ? fileName.text : null;
            style.display = selection.IsAssigned ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    private static VisualElement MakeDialog(string title)
    {
        var box = new VisualElement();
        box.AddToClassList("settings-confirmation-dialog");
        box.style.backgroundColor = (Color)new Color32(16, 21, 30, 255);
        var trim = new StyleColor(new Color32(0, 155, 221, 255));
        box.style.borderTopColor = box.style.borderBottomColor =
            box.style.borderLeftColor = box.style.borderRightColor = trim;
        box.Add(SettingsFormStyle.Label(title, "settings-group-heading"));
        return box;
    }
}
