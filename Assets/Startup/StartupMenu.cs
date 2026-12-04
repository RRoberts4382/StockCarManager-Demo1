using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

public sealed partial class StartupMenu : MonoBehaviour
{
    private int[] chassisManufacturers = System.Array.Empty<int>();
    private static readonly ChassisType[] NewChassisTypes =
        (ChassisType[])System.Enum.GetValues(typeof(ChassisType));
    private TeamCar selectedCarsChassis;
    private TeamCar newChassisDraft;
    private bool newManufacturerSelected;
    private bool newChassisTypeSelected;
    private int usedCarSort;
    private static readonly string[] UsedCarSortLabels =
        { "Price: Low to High", "Price: High to Low", "Condition: Best First", "Condition: Worst First" };
    private int? usedManufacturerFilter;
    private ChassisType? usedTypeFilter;
    private long? usedMaxPriceFilter;
    private const string TrackCameraAnglePreference = "StockCarManager.TrackCameraAngle";
    private const string PreferredLinePreference = "StockCarManager.Settings.PreferredLineVisible";
    private const string MarblesPreference = "StockCarManager.Settings.MarblesEnabled";
    private const string LooseCarSkidMarksPreference = "StockCarManager.Settings.LooseCarSkidMarksEnabled";
    private const string RubberBuildupPreference = "StockCarManager.Settings.RubberBuildupEnabled";
    private const double CameraCycleIntervalSeconds = 8d;
    private static readonly TrackPreview.CameraAngle[] TrackCameraChoices =
    {
        TrackPreview.CameraAngle.Player, TrackPreview.CameraAngle.Chase, TrackPreview.CameraAngle.RearChase,
        TrackPreview.CameraAngle.Hood, TrackPreview.CameraAngle.InCar, TrackPreview.CameraAngle.TV,
        TrackPreview.CameraAngle.Leader, TrackPreview.CameraAngle.Spotter, TrackPreview.CameraAngle.PitBox,
        TrackPreview.CameraAngle.Overhead, TrackPreview.CameraAngle.Cycle
    };
    private PanelSettings panel;
    private GameSettings settings;
    private Coroutine displayChange;
    private VisualElement settingsReturnScreen;
    private Button settingsReturnButton;
    private Button loadCareerButton;
    private Button continueCareerButton;
    private CareerSetup.SavedCareer latestSavedCareer;
    private VisualElement continueCareerError;
    private bool continuingCareer;
    private ScrollView savedCareerList;
    private VisualElement careerPickerDialog;
    private Button newCareerButton;
    private CareerSetup careerSetup;
    private Career activeCareer;
    private readonly TeamMailView teamMail = new TeamMailView();
    private ScheduledRace activeRace;
    private RaceSession activeSession;
    private bool sessionInGarage;
    private bool garageVisitPending;
    private bool garageCarParked;
    private double trackFpsWarmupUntil;
    private bool developmentPractice;
    private bool developmentPracticeFromSchedule;
    private Career developmentPracticeCareer;
    private VisualElement developmentTrackPicker;
    private Toggle developmentSessionTime;
    private const string DevelopmentTrackPreference = "SCM.DevelopmentPractice.TrackId";
    private const string DevelopmentCarPreference = "SCM.DevelopmentPractice.CarModel";
    private List<TrackCatalog.Entry> developmentTracks;
    private List<(string Model, string Name)> developmentCars;
    private RaceEventView raceEventView;
    private ScheduledRace selectedEvent;
    private Button addTeamCarButton;
    private CarComponent? maintenanceComponent;
    private Employee maintenanceEmployee;
    private readonly Dictionary<VisualElement, bool> carOptionsUnderlayStates = new();
    private readonly Dictionary<VisualElement, bool> maintenanceUnderlayStates = new();
    private bool showingWorkInProgress;
    private readonly CarThumbnails carThumbnails = new CarThumbnails();
    private readonly CarThumbnails largeCarPreviews = CarThumbnails.CreateLargePreview();
    private readonly ShopCarPicker shopCarPicker = new ShopCarPicker();
    private readonly TeamShopPreview teamShopPreview = new TeamShopPreview();
    private readonly ScheduleHaulerBackground scheduleHauler = new ScheduleHaulerBackground();
    private readonly TeamShopExteriorBackground teamShopExterior = new TeamShopExteriorBackground();
    private const int GaragePhotoBlurPixels = 12;
    private RenderTexture financesBackground;
    private RenderTexture carsBackground;
    private Texture2D teamColorDesign;
    private RenderTexture teamColorBackground;
    private string teamColorBackgroundKey;
    private const int ShopBackgroundBlurPixels = 8;
    private System.Action pendingDismissal;
    private readonly EmployeePortraits employeePortraits = new EmployeePortraits();
    private static readonly EmployeeRole[] EmployeeRoles =
        System.Enum.GetValues(typeof(EmployeeRole)).Cast<EmployeeRole>()
            .Where(role => role != EmployeeRole.Driver).ToArray();
    private int previewCarNumber;
    private Button startRaceButton;
    private Button simulateEventButton;
    private Button scheduleTestSessionButton;
    private TrackOutlineView scheduleTrackOutline;
    private Button trackSettingsButton;
    private Label playerPitStatus;
    private static readonly int[] SessionPlaybackSpeeds = { 1, 2, 4, 8, 16, 200 };
    private int sessionPlaybackSpeed = 1;
    private bool sessionPaused;
    private System.Action closeTrackOptionPicker;
    private Button playSessionButton;
    private Button playbackSpeedButton;
    private Button pauseSessionButton;
    private Label cautionReasonLabel;
    private VisualElement throttleDisplay, brakeDisplay, fuelDisplay;
    private VisualElement throttleFill, brakeFill, fuelFill;
    private static readonly string[] FooterTireCorners = { "LeftFront", "RightFront", "LeftRear", "RightRear" };
    private static readonly string[] FooterTireLabels = { "Left front", "Right front", "Left rear", "Right rear" };
    private static readonly int[] TrackTireWearRates = { 1, 2, 4, 8 };
    private readonly VisualElement[] footerTires = new VisualElement[4];
    private readonly VisualElement[] footerTireFills = new VisualElement[4];
    private readonly float[] footerTireWear = new float[4];
    private Label drivingInputMph, drivingInputRpm, drivingInputGear;
    private VisualElement practiceFlags;
    private VisualElement primaryPracticeFlag;
    private VisualElement blackPracticeFlag;
    private Label practiceStateLabel;
    private Label luckyDogLabel;
    private VisualElement checkeredFlag;
    private SessionTrackState? displayedTrackState;
    private bool displayedOneToGo;
    private ScrollView trackTimingRows;
    private VisualElement trackStandings;
    private Button toggleTrackStandingsButton;
    private Button scoringColumnButton;
    private VisualElement scoringColumnIcon;
    private enum ScoringColumn { Interval, Mph, LastLap, BestLap }
    private ScoringColumn scoringColumn;
    private Label scoringSession, scoringSessionRemaining, scoringRaceLap, scoringRaceRemaining;
    private VisualElement scoringRaceLine, scoringRaceProgress, scoringFlag;
    private RaceSessionRun scoringProgressRun;
    private int scoringProgressLaps, scoringProgressTarget;
    private (SessionTrackState? State, bool BeforeGreen)? scoringFlagState;
    private static readonly Color ScoringGreen = new Color32(66, 199, 100, 255);
    private static readonly Color ScoringYellow = new Color32(255, 215, 53, 255);
    private static readonly Color ScoringRed = new Color32(226, 66, 66, 255);
    private Button pitSettingsButton;
    private Button cycleTrackCameraButton;
    private Button driverRadioButton;
    private enum RadioSpeaker { Crew, Driver, Spotter }
    private ScrollView trackRadioLog;
    private readonly PlayerSpotter playerSpotter = new();
    private TrackDriverRadioAudio driverRadioAudio;
    private readonly Queue<(RaceSessionRun Run, double Deadline, System.Action Play)> pendingRadioMessages = new();
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    private DriverRadioSpeech driverRadioSpeech;
#endif
    private VisualElement driverPaceIndicator;
    private static readonly (DriverPaceMode Mode, string Label, Color32 Color)[] DriverPaceChoices =
    {
        (DriverPaceMode.FullSpeed, "Full Speed", new Color32(240, 75, 75, 255)),
        (DriverPaceMode.Normal, "Normal", new Color32(87, 213, 104, 255)),
        (DriverPaceMode.SaveTires, "Save Tires", new Color32(255, 236, 63, 255)),
        (DriverPaceMode.SaveFuel, "Save Fuel", new Color32(255, 177, 54, 255))
    };
    private static readonly string[] AlreadyFullSpeedReplies =
    {
        "I'm flat out already. What the hell else do you want?",
        "The pedal's on the floor. There ain't another inch in it.",
        "This is all she's got. You want more, give me more motor.",
        "I'm wringing its damn neck as it is. This thing won't go any faster."
    };
    private readonly float?[] driverHandlingByPhase = new float?[3];
    private bool driverWasUnderCaution;
    private RaceSessionRun driverIncidentRun;
    private int reportedDriverFlats;
    private int reportedDriverWrecks;
    private string reportedDriverFailure;
    private double lastDriverIncidentTime;
    private readonly System.Random driverRadioRandom = new();
    private static readonly string[] PitRadioAcknowledgments =
    {
        "10-4, I'll be in next time.",
        "Copy. Pitting next time by.",
        "Will do. See you on pit road.",
        "Got it. I'll bring it in.",
        "Roger that. Coming to you next lap."
    };
    private const double DriverPerformanceCallCooldown = 45d;
    private const double DriverPositionWindow = 20d;
    private readonly Queue<(double Time, int Position, ulong PassedCars)> driverPositionSamples = new();
    private RaceSessionRun driverPaceRun;
    private double nextDriverPositionSample;
    private double nextDriverPerformanceCall;
    private double nextRealTimeDriverPerformanceCall;
    private int observedDriverGreenLaps;
    private int observedDriverPitStops;
    private int slowDriverLaps;
    private float latestDriverGreenLap;
    private float driverPreStopLap;
    private float driverPostStopLapTotal;
    private int driverPostStopLaps;
    private static readonly string[] LosingPositionsRadioLines =
    {
        "I'm getting passed on both sides. What the hell did you send me out here with?",
        "There goes another one. You guys put a race setup in this thing or just whatever was lying around?",
        "We've gone backward every corner since the restart. Somebody on that box better have an idea.",
        "They're driving by me like I'm on pit road. This setup's a damn joke.",
        "I can hold my line all day. It doesn't matter when this heap won't get off the corner.",
        "Everybody else found speed at the last stop. What'd we do, take ours out?"
    };
    private static readonly string[] SlowPaceRadioLines =
    {
        "I'm flat on the floor and they're still pulling away. Check the damn motor.",
        "This thing's got all the get-up-and-go of the damn pace car.",
        "You want me to catch the guy ahead? Give me a car that can catch him.",
        "I can hear the motor working. I'd love to know where all that effort's going.",
        "Who picked this gear? I'm running out of straightaway before this thing gets moving.",
        "Don't tell me what the lap time was. Tell me what you're going to do about it."
    };
    private static readonly string[] WorseAfterStopRadioLines =
    {
        "Whatever you changed, put it back. It was bad before. Now it's undrivable.",
        "You said that adjustment would free it up. The front end still won't turn.",
        "You sure those were stickers? Feels like you put the damn scuffs back on.",
        "It was tight coming in and now it's trying to kill me coming off. Hell of an adjustment.",
        "I asked for a little help in the middle. You managed to screw up both ends."
    };
    private Label trackCameraAngle;
    private TrackPreview.CameraAngle trackCameraSelection;
    private bool raceStartFireworksWereActive;
    private bool usingFireworksSpotter;
    private double nextTrackCameraCut;
    private const long TrackIconTooltipDelayMs = 350;
    private Label trackIconTooltip;
    private VisualElement hoveredTrackIcon;
    private Vector2 trackIconHoverPosition;
    private IVisualElementScheduledItem pendingTrackIconTooltip;
    private bool trackStandingsExpanded = true;
    private int displayedTimingRevision = -1;
    private int displayedFocusedCarIndex = -1;
    private float nextStandingsRefresh;
    private readonly Dictionary<SessionCarResult, string> scoringDriverNames = new Dictionary<SessionCarResult, string>();
    private float scoringStandingsWidth;
    private const float ScoringPositionArrowDuration = 1.5f;
    private readonly Dictionary<SessionCarResult, (int Position, int Direction, float Until)> scoringPositions =
        new Dictionary<SessionCarResult, (int, int, float)>();
    private readonly List<(VisualElement Row, Label Position, Label Car, Label Driver, Label Value)> timingCells =
        new List<(VisualElement, Label, Label, Label, Label)>();
    private Button quitButton;
    private Button backButton;
    private Button garageQuitButton;
    private Button[] garageTabs;
    private System.Action[] garageTabActions;
    private VisualElement[] garagePages;
    private VisualElement titleScreen;
    private VisualElement garageScreen;
    private VisualElement trackScreen;
    private const string TrackFpsPreference = "StockCarManager.Settings.ShowTrackFps";
    private Label trackFpsLabel;
    private bool showTrackFps;
    private double fpsSampleStart;
    private int fpsSampleFrames;
    private VisualElement raceViewport;
    private VisualElement trackCockpit, cockpitMirrorImage;
    private CarTypeDefinition cockpitCarType;
    private TrackSessionMap trackSessionMap;
    private Button returnToGarageButton;
    private TrackPreview trackPreview;
    private TrackCatalog catalog;
    private TrackCatalog.Entry previewTrack;
    private Button snapshotButton;
    private Label snapshotStatus;
    private VisualElement trackSnapshotDialog;
    private System.Threading.CancellationTokenSource snapshotSaveCancellation;
    private int dragPointerId = -1;
    private int trackDragButton;
    private bool rotateTrackDrag;
    private Vector2 dragStart;
    private Vector2 previousPointerPosition;
    private bool isDragging;

    private void Awake()
    {
        var layout = Resources.Load<VisualTreeAsset>("Startup/Startup");
        var garageLayout = Resources.Load<VisualTreeAsset>("Startup/Garage");
        var trackLayout = Resources.Load<VisualTreeAsset>("Startup/Track");
        var theme = Resources.Load<ThemeStyleSheet>("Startup/StartupTheme");
        if (layout == null || garageLayout == null || trackLayout == null || theme == null)
        {
            Debug.LogError("A menu layout or theme is missing.", this);
            return;
        }

        panel = ScriptableObject.CreateInstance<PanelSettings>();
        panel.themeStyleSheet = theme;
        panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panel.referenceResolution = new Vector2Int(1280, 720);
        panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        panel.match = 0.5f;

        var view = new GameObject("Menu UI");
        view.SetActive(false);
        view.transform.SetParent(transform, false);
        var document = view.AddComponent<UIDocument>();
        document.panelSettings = panel;
        document.visualTreeAsset = layout;
        view.SetActive(true);

        var root = document.rootVisualElement;
        catalog = new TrackCatalog();
        garageLayout.CloneTree(root);
        trackLayout.CloneTree(root);
        titleScreen = root.Q("titleScreen");
        BindTitleIcons(titleScreen);
        developmentTrackPicker = root.Q("developmentTrackPicker");
        SettingsFormStyle.Apply(developmentTrackPicker);
        developmentTrackPicker.style.display = DisplayStyle.None;
        var testPracticeButton = titleScreen.Q<Button>("testPracticeButton");
        testPracticeButton.clicked += () => ShowDevelopmentTrackPicker();
        developmentTrackPicker.Q<Button>("backFromDevelopmentPractice").clicked += () =>
        {
            developmentTrackPicker.style.display = DisplayStyle.None;
            titleScreen.style.display = DisplayStyle.Flex;
            testPracticeButton.Focus();
        };
        developmentTrackPicker.Q<Button>("exitDevelopmentPractice").clicked += Quit;
        var practiceTrack = developmentTrackPicker.Q<DropdownField>("developmentTracks");
        RevealSelectedTrackOnOpen(practiceTrack);
        var practiceCar = developmentTrackPicker.Q<DropdownField>("developmentCars");
        developmentSessionTime = SettingsFormStyle.StyleField(
            SettingsFormStyle.PillSwitch("Time of day", labelAbove: true));
        developmentSessionTime.text = "Day";
        developmentSessionTime.tooltip = "Choose whether the test session starts during the day or under the lights.";
        developmentSessionTime.style.display = DisplayStyle.None;
        developmentSessionTime.style.alignSelf = Align.FlexStart;
        developmentSessionTime.style.flexGrow = 0;
        developmentSessionTime.style.flexShrink = 0;
        developmentSessionTime.RegisterValueChangedCallback(evt =>
            developmentSessionTime.text = evt.newValue ? "Night" : "Day");
        practiceCar.parent.Insert(practiceCar.parent.IndexOf(practiceCar) + 1, developmentSessionTime);
        var startPractice = developmentTrackPicker.Q<Button>("startDevelopmentPractice");
        var startTestRace = developmentTrackPicker.Q<Button>("startDevelopmentRace");
        practiceTrack.RegisterValueChangedCallback(_ =>
        {
            int index = practiceTrack.index;
            TrackCatalog.Entry track = index >= 0 && index < developmentTracks.Count
                ? developmentTracks[index] : null;
            UpdateDevelopmentSessionTime(track);
            if (track == null)
                return;

            PlayerPrefs.SetInt(DevelopmentTrackPreference, track.Definition.id);
            PlayerPrefs.Save();
        });
        startPractice.clicked += () => StartSelectedDevelopmentSession(RaceSessionKind.Practice);
        startTestRace.clicked += () => StartSelectedDevelopmentSession(RaceSessionKind.Race);

        void StartSelectedDevelopmentSession(RaceSessionKind kind)
        {
            int trackIndex = practiceTrack.index;
            int carIndex = practiceCar.index;
            if (trackIndex >= 0 && trackIndex < developmentTracks.Count &&
                carIndex >= 0 && carIndex < developmentCars.Count)
                StartDevelopmentSession(developmentTracks[trackIndex], developmentCars[carIndex].Model, kind);
        }
        garageScreen = root.Q("garageScreen");
        BindTeamHeaderIcons(garageScreen);
        AddGarageStyles(garageScreen);
        var dismissal = garageScreen.Q("fireEmployeePrompt");
        dismissal.RemoveFromHierarchy();
        garageScreen.Add(dismissal);
        dismissal.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            CancelFireEmployee(); evt.StopPropagation();
        });
        garageScreen.Query<VisualElement>(className: "team-home-panel").ForEach(SettingsFormStyle.StylePanel);
        garageScreen.style.display = DisplayStyle.None;

        trackScreen = root.Q("trackScreen");
        trackFpsLabel = trackScreen.Q<Label>("trackFpsLabel");
        SetTrackFpsVisible(PlayerPrefs.GetInt(TrackFpsPreference, 1) != 0);
        trackScreen.style.display = DisplayStyle.None;
        raceViewport = trackScreen.Q("raceViewport");
        trackCockpit = trackScreen.Q("trackCockpit");
        cockpitMirrorImage = trackScreen.Q("cockpitMirrorImage");
        trackSessionMap = new TrackSessionMap(trackScreen.Q("trackMapWidget"));
        trackTimingRows = trackScreen.Q<ScrollView>("trackTimingRows");
        trackStandings = trackScreen.Q("trackStandings");
        toggleTrackStandingsButton = trackScreen.Q<Button>("toggleTrackStandings");
        toggleTrackStandingsButton.clicked += ToggleTrackStandings;
        scoringColumnButton = trackScreen.Q<Button>("scoringColumnButton");
        scoringColumnIcon = scoringColumnButton.Q(className: "track-icon-art");
        scoringColumnButton.clicked += CycleScoringColumn;
        DrawButtonIcon(scoringColumnButton, DrawScoringColumnIcon);
        UpdateScoringColumnButton();
        scoringSession = trackScreen.Q<Label>("scoringSession");
        scoringSessionRemaining = trackScreen.Q<Label>("scoringSessionRemaining");
        scoringRaceLine = trackScreen.Q("scoringRaceLine");
        scoringRaceLap = trackScreen.Q<Label>("scoringRaceLap");
        scoringRaceRemaining = trackScreen.Q<Label>("scoringRaceRemaining");
        scoringRaceProgress = trackScreen.Q("scoringRaceProgress");
        scoringRaceProgress.generateVisualContent += DrawScoringProgress;
        scoringFlag = trackScreen.Q("scoringFlag");
        pitSettingsButton = trackScreen.Q<Button>("pitSettingsButton");
        pitSettingsButton.clicked += OpenPitSettings;
        DrawButtonIcon(pitSettingsButton, DrawPitSettingsIcon);
        trackCameraAngle = trackScreen.Q<Label>("trackCameraAngle");
        cycleTrackCameraButton = trackScreen.Q<Button>("cycleTrackCameraButton");
        cycleTrackCameraButton.clicked += OpenTrackCameraMenu;
        DrawButtonIcon(cycleTrackCameraButton, DrawSnapshotIcon);
        driverRadioButton = trackScreen.Q<Button>("driverRadioButton");
        trackRadioLog = trackScreen.Q<ScrollView>("trackRadioLog");
        trackAudioButton = trackScreen.Q<Button>("trackAudioButton");
        trackAudioButton.clicked += OpenTrackAudio;
        driverRadioButton.clicked += OpenDriverRadioMenu;
        DrawButtonIcon(driverRadioButton, DrawDriverRadioIcon);
        trackIconTooltip = trackScreen.Q<Label>("trackIconTooltip");
        trackScreen.RegisterCallback<PointerMoveEvent>(UpdateTrackIconTooltip, TrickleDown.TrickleDown);
        trackScreen.RegisterCallback<PointerDownEvent>(HideTrackIconTooltip, TrickleDown.TrickleDown);
        trackScreen.RegisterCallback<PointerLeaveEvent>(HideTrackIconTooltip);
        trackSettingsButton = trackScreen.Q<Button>("trackSettingsButton");
        trackSettingsButton.clicked += OpenTrackSettings;
        playerPitStatus = trackScreen.Q<Label>("playerPitStatus");
        practiceFlags = trackScreen.Q("practiceFlags");
        primaryPracticeFlag = practiceFlags.Q("primaryPracticeFlag");
        blackPracticeFlag = practiceFlags.Q("blackPracticeFlag");
        practiceStateLabel = practiceFlags.Q<Label>();
        luckyDogLabel = trackScreen.Q<Label>("luckyDogLabel");
        checkeredFlag = practiceFlags.Q("checkeredFlag");
        for (int row = 0; row < 2; row++)
        {
            var stripe = new VisualElement { style = { flexDirection = FlexDirection.Row, flexGrow = 1 } };
            for (int column = 0; column < 4; column++)
            {
                stripe.Add(new VisualElement
                {
                    style = { flexGrow = 1, backgroundColor = (row + column) % 2 == 0 ? Color.white : Color.black }
                });
            }
            checkeredFlag.Add(stripe);
        }
        playSessionButton = trackScreen.Q<Button>("playSessionButton");
        playSessionButton.clicked += PlaySession;
        playbackSpeedButton = trackScreen.Q<Button>("playbackSpeedButton");
        playbackSpeedButton.clicked += OpenPlaybackSpeedMenu;
        pauseSessionButton = trackScreen.Q<Button>("pauseSessionButton");
        pauseSessionButton.clicked += PauseSession;
        cautionReasonLabel = trackScreen.Q<Label>("cautionReasonLabel");
        startRaceButton = garageScreen.Q<Button>("startRaceButton");
        startRaceButton.clicked += OpenSelectedEvent;
        simulateEventButton = garageScreen.Q<Button>("simulateEventButton");
        simulateEventButton.clicked += SimulateEvent;
        scheduleTestSessionButton = garageScreen.Q<Button>("scheduleTestSessionButton");
        scheduleTestSessionButton.clicked += StartSelectedTestSession;
        garageScreen.Q<Button>("simulateSeasonButton").clicked += SimulateSeasonTemporary;
        garageScreen.Q<Button>("eventCarPicker").clicked += ShowRaceCarPicker;
        garageScreen.Q<Button>("carOptionsClose").clicked += CloseCarOptions;
        garageScreen.Q("carOptionsOverlay").RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            CloseCarOptions();
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);
        scheduleTrackOutline = new TrackOutlineView(garageScreen.Q("scheduleTrackOutline"));
        addTeamCarButton = garageScreen.Q<Button>("addTeamCarButton");
        addTeamCarButton.clicked += OpenCarMarket;
        garageScreen.Q<Button>("recruitEmployeeButton").clicked += OpenRecruitment;
        garageScreen.Q<Button>("recruitDriverButton").clicked += OpenDriverRecruitment;
        garageScreen.Q<Button>("workInProgressToggle").clicked += () =>
        {
            showingWorkInProgress = !showingWorkInProgress;
            CancelFireEmployee();
            DisplayEmployeeWorkInProgress();
        };
        garageScreen.Q<Button>("recruitmentBackButton").clicked += CloseRecruitment;
        garageScreen.Q("recruitmentPage").RegisterCallback<KeyDownEvent>(evt =>
        { if (evt.keyCode == KeyCode.Escape) { CloseRecruitment(); evt.StopPropagation(); } });
        garageScreen.Q<Button>("recruitmentPositionSelect").clicked += OpenRecruitmentRoleSelection;
        garageScreen.Q<Button>("recruitmentSortSelect").clicked += OpenRecruitmentSortSelection;
        garageScreen.Q<Button>("cancelFireEmployeeButton").clicked += CancelFireEmployee;
        garageScreen.Q<Button>("confirmFireEmployeeButton").clicked += () => pendingDismissal?.Invoke();
        garageScreen.Q<Button>("carMarketBackButton").clicked += CloseCarMarket;
        garageScreen.Q<Button>("carMaintenanceBackButton").clicked += CloseCarMaintenance;
        garageScreen.Q("carMaintenancePage").RegisterCallback<KeyDownEvent>(evt =>
        { if (evt.keyCode == KeyCode.Escape) { CloseCarMaintenance(); evt.StopPropagation(); } });
        garageScreen.Q<Button>("usedCarSortButton").clicked += OpenUsedCarSort;
        garageScreen.Q<Button>("usedCarFilterButton").clicked += OpenUsedCarFilters;
        garageScreen.Q<Button>("usedCarClearFilterButton").clicked += ClearUsedCarFilters;
        DrawButtonIcon(garageScreen.Q<Button>("usedCarFilterButton"), p =>
        {
            p.MoveTo(new Vector2(2, 3)); p.LineTo(new Vector2(20, 3)); p.LineTo(new Vector2(13, 11));
            p.LineTo(new Vector2(13, 19)); p.LineTo(new Vector2(9, 17)); p.LineTo(new Vector2(9, 11)); p.ClosePath();
        });
        DrawButtonIcon(garageScreen.Q<Button>("usedCarClearFilterButton"), p =>
        {
            p.MoveTo(new Vector2(5, 5)); p.LineTo(new Vector2(17, 17));
            p.MoveTo(new Vector2(17, 5)); p.LineTo(new Vector2(5, 17));
        });
        garageScreen.Q<Button>("carPurchaseNewTab").clicked += () => SelectCarPurchaseTab(false);
        garageScreen.Q<Button>("carPurchaseUsedTab").clicked += () => SelectCarPurchaseTab(true);
        garageScreen.Q("carMarketPage").RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            CloseCarMarket(); evt.StopPropagation();
        });
        throttleDisplay = trackScreen.Q("footerThrottle");
        brakeDisplay = trackScreen.Q("footerBrake");
        fuelDisplay = trackScreen.Q("footerFuel");
        throttleFill = trackScreen.Q("footerThrottleFill");
        brakeFill = trackScreen.Q("footerBrakeFill");
        fuelFill = trackScreen.Q("footerFuelFill");
        for (int i = 0; i < footerTires.Length; i++)
        {
            int corner = i;
            string name = "footerTire" + FooterTireCorners[i];
            footerTires[i] = trackScreen.Q(name);
            footerTireFills[i] = trackScreen.Q(name + "Fill");
            ComponentWearGradient.Apply(footerTireFills[i], () => footerTireWear[corner], vertical: true);
        }
        drivingInputMph = trackScreen.Q<Label>("footerMph");
        drivingInputRpm = trackScreen.Q<Label>("footerRpm");
        drivingInputGear = trackScreen.Q<Label>("footerGear");
        driverPaceIndicator = TrackIndicatorIcon(tireWear: true, size: 30f);
        driverPaceIndicator.AddToClassList("track-driver-pace-indicator");
        driverPaceIndicator.AddToClassList("track-icon-tooltip-target");
        trackScreen.Q("trackDrivingInstruments").Insert(0, driverPaceIndicator);
        UpdateDriverPaceIndicator(DriverPaceMode.Normal);
        raceViewport.RegisterCallback<GeometryChangedEvent>(TrackViewportGeometryChanged);
        raceViewport.RegisterCallback<WheelEvent>(ZoomTrack);
        raceViewport.RegisterCallback<PointerDownEvent>(BeginTrackPointer);
        raceViewport.RegisterCallback<PointerMoveEvent>(MoveTrackPointer);
        raceViewport.RegisterCallback<PointerUpEvent>(EndTrackPointer);
        raceViewport.RegisterCallback<PointerCaptureOutEvent>(LoseTrackPointer);
        snapshotButton = trackScreen.Q<Button>("snapshotButton");
        snapshotStatus = trackScreen.Q<Label>("snapshotStatus");
        snapshotButton.clicked += OpenTrackSnapshotDialog;
        DrawSnapshotButtonIcon(snapshotButton);
        testingNotesButton = trackScreen.Q<Button>("testingNotesButton");
        testingNotesButton.clicked += OpenTestingNotesDialog;
        MarkDevelopmentButton(testingNotesButton);
        DrawButtonIcon(testingNotesButton, DrawTestingNotesIcon);
        returnToGarageButton = trackScreen.Q<Button>("returnToGarageButton");
        returnToGarageButton.clicked += ReturnToGarage;
        DrawButtonIcon(returnToGarageButton, DrawLeaveSessionIcon);

        loadCareerButton = titleScreen.Q<Button>("loadCareerButton");
        continueCareerButton = titleScreen.Q<Button>("continueCareerButton");
        savedCareerList = titleScreen.Q<ScrollView>("savedCareerList");
        newCareerButton = titleScreen.Q<Button>("newCareerButton");
        careerSetup = new CareerSetup(catalog, ShowTeam, CloseCareerSetup);
        careerSetup.View.styleSheets.Insert(0, Resources.Load<StyleSheet>("Startup/Startup"));
        careerSetup.View.style.display = DisplayStyle.None;
        root.Add(careerSetup.View);
        loadCareerButton.clicked += ToggleSavedCareers;
        continueCareerButton.clicked += ContinueCareer;
        BuildCareerPicker(root);
        RefreshLoadCareerButton();
        newCareerButton.clicked += OpenCareerSetup;
        quitButton = titleScreen.Q<Button>("quitButton");
        backButton = garageScreen.Q<Button>("backButton");
        garageQuitButton = garageScreen.Q<Button>("garageQuitButton");
        string[] garagePageNames = { "home", "mail", "cars", "shop", "employees", "schedule", "results", "finances", "standings" };
        garageTabs = garagePageNames.Select(name => garageScreen.Q<Button>(name + "Tab")).ToArray();
        garagePages = garagePageNames.Select(name => garageScreen.Q(name + "Page")).ToArray();
        garageTabActions = new System.Action[garageTabs.Length];
        for (int i = 0; i < garageTabs.Length; i++)
        {
            int page = i;
            garageTabActions[i] = () => DisplayGaragePage(page);
            garageTabs[i].clicked += garageTabActions[i];
        }
        DisplayGaragePage(0);
        backButton.clicked += ShowTitle;
        quitButton.clicked += Quit;
        garageQuitButton.clicked += Quit;
        garageScreen.Q<Button>("nextDayButton").clicked += () => ConfirmAdvanceCareerDate(1);
        var nextWeek = garageScreen.Q<Button>("nextWeekButton");
        var weekToggle = garageScreen.Q<Button>("toggleNextWeekButton");
        nextWeek.clicked += () =>
        {
            SetNextWeekVisible(false);
            weekToggle.Focus();
            ConfirmAdvanceCareerDate(7);
        };
        weekToggle.clicked += () => SetNextWeekVisible(nextWeek.style.display != DisplayStyle.Flex);
        garageScreen.RegisterCallback<PointerDownEvent>(evt =>
        {
            if (nextWeek.style.display == DisplayStyle.Flex && evt.target is VisualElement target &&
                target != nextWeek && !nextWeek.Contains(target) && target != weekToggle && !weekToggle.Contains(target))
                SetNextWeekVisible(false);
        }, TrickleDown.TrickleDown);
        garageScreen.Q<Button>("cancelSkipRaceButton").clicked += CloseSkipRacePrompt;
        garageScreen.Q<Button>("confirmSkipRaceButton").clicked += ConfirmSkipRace;

        settings = new GameSettings(root, ApplyDisplaySettings, CloseSettings, SaveTeamSettings);
        settings.RadioAudioChanged += StopDriverSpeech;
        settings.CarLodChanged += level =>
        {
            if (trackPreview != null && trackPreview.SupportsCarDetail && trackPreview.SetCarDetail(level - 1))
                trackFpsWarmupUntil = Time.unscaledTimeAsDouble + 1;
        };
        settings.TrackMsaaSamplesChanged += samples =>
        {
            if (trackPreview == null)
                return;

            trackPreview.SetTrackMsaaSamples(samples);
            trackFpsWarmupUntil = Time.unscaledTimeAsDouble + 1;
        };
        settings.ScreenView.style.display = DisplayStyle.None;
        root.Add(settings.ScreenView);
        raceEventView = new RaceEventView(() => StartNextSession(false), () => StartNextSession(true), LeaveRaceEvent,
            settings.RestorePalette, () => activeCareer?.TeamColors ?? (default, default));
        raceEventView.Screen.styleSheets.Add(Resources.Load<StyleSheet>("Startup/Startup"));
        AddGarageStyles(raceEventView.Screen);
        raceEventView.Screen.style.display = DisplayStyle.None;
        root.Add(raceEventView.Screen);
        BindStartupSettings(root);
        settings.RestorePalette();
        ApplyDisplaySettings();
    }

    private static void AddGarageStyles(VisualElement screen)
    {
        screen.AddToClassList("garage-styled");
        var sheet = Resources.Load<StyleSheet>("Startup/GarageStyles");
        if (sheet != null) screen.styleSheets.Add(sheet);
    }

    private static void BindTeamHeaderIcons(VisualElement screen)
    {
        var typography = Resources.Load<StyleSheet>("Fonts/GoogleSans/SettingsTypography");
        if (typography != null) screen.styleSheets.Add(typography);
        var tooltipStyles = Resources.Load<StyleSheet>("Settings/SettingsControls");
        if (tooltipStyles != null)
            screen.styleSheets.Add(tooltipStyles);
        SettingsFormStyle.AddHoverTooltips(screen);

        DrawButtonIcon(screen.Q<Button>("backButton"), DrawStartupHomeIcon);
        DrawButtonIcon(screen.Q<Button>("garageQuitButton"), DrawLeaveSessionIcon);
    }

    private static void DrawStartupHomeIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(2, 10));
        painter.LineTo(new Vector2(11, 2));
        painter.LineTo(new Vector2(20, 10));
        painter.MoveTo(new Vector2(5, 8));
        painter.LineTo(new Vector2(5, 20));
        painter.LineTo(new Vector2(9, 20));
        painter.LineTo(new Vector2(9, 13));
        painter.LineTo(new Vector2(13, 13));
        painter.LineTo(new Vector2(13, 20));
        painter.LineTo(new Vector2(17, 20));
        painter.LineTo(new Vector2(17, 8));
    }

    private static void BindTitleIcons(VisualElement title)
    {
        var tooltips = Resources.Load<StyleSheet>("Settings/SettingsControls");
        if (tooltips != null)
            title.styleSheets.Add(tooltips);
        SettingsFormStyle.AddHoverTooltips(title);
        DrawButtonIcon(title.Q<Button>("testPracticeButton"), DrawPracticeFlagIcon);
        DrawButtonIcon(title.Q<Button>("titleSettingsButton"), DrawSettingsSlidersIcon);
        DrawButtonIcon(title.Q<Button>("quitButton"), DrawLeaveSessionIcon);
    }

    private static void DrawPracticeFlagIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(5, 20));
        painter.LineTo(new Vector2(5, 3));
        painter.LineTo(new Vector2(18, 3));
        painter.LineTo(new Vector2(15, 7));
        painter.LineTo(new Vector2(18, 11));
        painter.LineTo(new Vector2(5, 11));
        painter.MoveTo(new Vector2(9, 3));
        painter.LineTo(new Vector2(9, 11));
        painter.MoveTo(new Vector2(5, 7));
        painter.LineTo(new Vector2(15, 7));
    }

    private static void DrawSettingsSlidersIcon(Painter2D painter)
    {
        for (int row = 0; row < 3; row++)
        {
            float y = 5 + 6 * row;
            float knob = row == 1 ? 14 : 8;
            painter.MoveTo(new Vector2(3, y));
            painter.LineTo(new Vector2(19, y));
            painter.MoveTo(new Vector2(knob, y - 2));
            painter.LineTo(new Vector2(knob, y + 2));
        }
    }

    private void BindStartupSettings(VisualElement root)
    {
        var startupButton = titleScreen.Q<Button>("titleSettingsButton");
        var menu = new VisualElement { name = "startupSettingsMenu" };
        SettingsFormStyle.Apply(menu);
        menu.style.display = DisplayStyle.None;
        var frame = new VisualElement();
        frame.AddToClassList("settings-frame");
        frame.style.maxWidth = 480;
        menu.Add(frame);

        var header = new VisualElement();
        header.AddToClassList("settings-header");
        header.Add(SettingsFormStyle.Label("Settings", "settings-title"));
        frame.Add(header);

        var options = new VisualElement();
        options.AddToClassList("settings-group");
        var body = new ScrollView();
        body.AddToClassList("settings-scroll");
        body.Add(options);
        frame.Add(body);

        var footer = new VisualElement();
        footer.AddToClassList("settings-footer");
        footer.style.justifyContent = Justify.FlexEnd;
        footer.Add(SettingsFormStyle.Button("Back", () =>
        {
            menu.style.display = DisplayStyle.None;
            titleScreen.style.display = DisplayStyle.Flex;
            RefreshLoadCareerButton();
            startupButton.Focus();
        }));
        frame.Add(footer);
        root.Add(menu);

        var settingsPages = new System.Collections.Generic.List<VisualElement>();
        var seriesButton = SettingsFormStyle.Button("Series Settings", null);
        var carTypeButton = SettingsFormStyle.Button("Car Type Settings", null);

        var series = new SeriesSettings(catalog, () => ShowMenu(seriesButton));
        var cars = new CarTypeSettings(() => ShowMenu(carTypeButton));

        AddPage(seriesButton, series.Screen, series.Open);
        AddPage(carTypeButton, cars.Screen, cars.Open);
        var manufacturerButton = SettingsFormStyle.Button("Manufacturer Settings", null);
        manufacturerButton.tooltip = "Add, rename, or delete manufacturers and import their logos.";
        var manufacturers = new ManufacturerSettings(() => ShowMenu(manufacturerButton));
        AddPage(manufacturerButton, manufacturers.Screen, manufacturers.Open);
        var trackButton = SettingsFormStyle.Button("Track Settings", null);
        trackButton.tooltip = "Edit track names, logos, and attributes.";
        var tracks = new TrackNameSettings(catalog, () => ShowMenu(trackButton));
        AddPage(trackButton, tracks.Screen, tracks.Open);
        AddSettingsGroup("Display", "Adjust the window, screen size, car detail, and anti-aliasing.", GameSettings.SettingsTab.Display);
        AddSettingsGroup("Simulation", "Choose simulation models, the pace vehicle, and practice conditions.", GameSettings.SettingsTab.Simulation);
        AddSettingsGroup("Audio", "Adjust radio voices, volume, and spotter message frequency.", GameSettings.SettingsTab.Audio);
        AddSettingsGroup("Color Scheme", "Customize the game's interface colors.", GameSettings.SettingsTab.ColorScheme);
        var team = SettingsFormStyle.Button("Team", null);
        team.tooltip = "Choose a saved career and edit its team name, manufacturer, supplier, and colors.";
        team.clicked += () => OpenTeamSettingsPicker(menu, team);
        options.Add(team);
        var rivals = SettingsFormStyle.Button("Rivals", null);
        rivals.tooltip = "Edit the shared rival roster for each racing series.";
        rivals.clicked += () => RivalRosterSettings.Open(menu, rivals, PlayerNumbersForSeries);
        options.Add(rivals);

        void AddSettingsGroup(string label, string tooltip, GameSettings.SettingsTab tab)
        {
            var button = SettingsFormStyle.Button(label, null);
            button.tooltip = tooltip;
            button.clicked += () => OpenSettings(menu, button, tab);
            options.Add(button);
        }

        startupButton.clicked += () => ShowMenu(seriesButton);

        void ShowMenu(Button focus)
        {
            foreach (var page in settingsPages)
                page.style.display = DisplayStyle.None;
            titleScreen.style.display = DisplayStyle.None;
            menu.style.display = DisplayStyle.Flex;
            focus.Focus();
        }

        void AddPage(Button button, VisualElement screen, System.Action open)
        {
            options.Add(button);
            settingsPages.Add(screen);
            screen.style.display = DisplayStyle.None;
            root.Add(screen);
            button.clicked += () =>
            {
                menu.style.display = DisplayStyle.None;
                screen.style.display = DisplayStyle.Flex;
                open();
            };
        }
    }

    private static void RevealSelectedTrackOnOpen(DropdownField picker)
    {
        // The dropdown menu is attached to the panel, outside the picker hierarchy.
        picker.panel?.visualTree.RegisterCallback<FocusInEvent>(OnMenuFocused, TrickleDown.TrickleDown);
        picker.RegisterCallback<AttachToPanelEvent>(evt =>
            evt.destinationPanel.visualTree.RegisterCallback<FocusInEvent>(OnMenuFocused, TrickleDown.TrickleDown));
        picker.RegisterCallback<DetachFromPanelEvent>(evt =>
            evt.originPanel.visualTree.UnregisterCallback<FocusInEvent>(OnMenuFocused, TrickleDown.TrickleDown));

        void OnMenuFocused(FocusInEvent evt)
        {
            if (evt.target is not VisualElement focused)
                return;

            var list = focused as ScrollView ?? focused.GetFirstAncestorOfType<ScrollView>();
            if (list?.contentContainer.userData is not GenericDropdownMenu menu || menu.targetElement != picker)
                return;

            int selected = picker.index;
            if (selected >= 0 && selected < menu.contentContainer.childCount)
                list.ScrollTo(menu.contentContainer[selected]);
        }
    }

    private void ShowDevelopmentTrackPicker(string message = null)
    {
        catalog.Refresh();
        var dropdown = developmentTrackPicker.Q<DropdownField>("developmentTracks");
        var carDropdown = developmentTrackPicker.Q<DropdownField>("developmentCars");
        var start = developmentTrackPicker.Q<Button>("startDevelopmentPractice");
        developmentTracks = catalog.Entries.ToList();
        int savedId = PlayerPrefs.GetInt(DevelopmentTrackPreference, -1);
        int selected = developmentTracks.IndexOf(catalog.Find(savedId));
        bool tracksAvailable = developmentTracks.Count > 0;
        var choices = developmentTracks.Select(entry => entry.Definition.name).ToList();
        foreach (var group in developmentTracks.Select((entry, index) => (entry, index)).GroupBy(item => item.entry.Definition.name))
        {
            if (group.Count() > 1)
                foreach (var item in group)
                    choices[item.index] = item.entry.ToString();
        }
        dropdown.choices = choices;
        dropdown.SetValueWithoutNotify(tracksAvailable ? choices[Mathf.Max(0, selected)] : string.Empty);
        dropdown.SetEnabled(tracksAvailable);
        UpdateDevelopmentSessionTime(tracksAvailable ? developmentTracks[Mathf.Max(0, selected)] : null);

        developmentCars = CarTypeDefinition.AvailableModels();
        string savedModel = PlayerPrefs.GetString(DevelopmentCarPreference, "Impala");
        int carIndex = developmentCars.FindIndex(car => car.Model == savedModel);
        bool carsAvailable = developmentCars.Count > 0;
        carDropdown.choices = developmentCars.Select(car => car.Name).ToList();
        carDropdown.SetValueWithoutNotify(carsAvailable ? carDropdown.choices[Mathf.Max(0, carIndex)] : string.Empty);
        carDropdown.SetEnabled(carsAvailable);

        bool available = tracksAvailable && carsAvailable;
        start.SetEnabled(available);
        developmentTrackPicker.Q<Button>("startDevelopmentRace").SetEnabled(available);

        var status = developmentTrackPicker.Q<Label>("developmentPracticeStatus");
        status.text = message ?? (!tracksAvailable ? "No tracks were found." : !carsAvailable ? "No cars were found." : string.Empty);
        status.style.display = string.IsNullOrEmpty(status.text) ? DisplayStyle.None : DisplayStyle.Flex;
        titleScreen.style.display = DisplayStyle.None;
        developmentTrackPicker.style.display = DisplayStyle.Flex;
        settings.RestorePalette();
        (available ? start : developmentTrackPicker.Q<Button>("backFromDevelopmentPractice")).Focus();
    }

    private void UpdateDevelopmentSessionTime(TrackCatalog.Entry track) =>
        developmentSessionTime.style.display = TrackPreview.CanRunNightTest(track?.Definition)
            ? DisplayStyle.Flex : DisplayStyle.None;

    private void StartDevelopmentSession(TrackCatalog.Entry track, string modelResource, RaceSessionKind kind)
    {
        var definition = track.Definition;
        bool testRace = kind == RaceSessionKind.Race;
        if (testRace && TestRaceUnavailableReason(definition) is string reason)
        {
            ShowDevelopmentTrackPicker(reason);
            return;
        }

        int developmentTrackId = definition.id;
        PlayerPrefs.SetInt(DevelopmentTrackPreference, developmentTrackId);
        PlayerPrefs.SetString(DevelopmentCarPreference, modelResource);
        PlayerPrefs.Save();
        developmentTrackPicker.style.display = DisplayStyle.None;
        const string pettyBlue = "#009BDD";
        bool useCamaroTestPaint = modelResource == "ChevroletCupCamaro";
        var career = new Career
        {
            teamName = activeCareer?.teamName ?? "Player Team",
            primaryTeamColor = useCamaroTestPaint ? pettyBlue : activeCareer?.primaryTeamColor,
            secondaryTeamColor = useCamaroTestPaint ? pettyBlue : activeCareer?.secondaryTeamColor,
            teamBalance = RaceFinances.StartingBalance,
            drivers = new List<Driver> { CreateTestDriver(developmentTrackId) }
        };
        career.InitializeCars(new System.Random(developmentTrackId), randomizeRivals: true);
        var car = career.cars[0];
        if (useCamaroTestPaint)
            car.primaryPaint = car.secondaryPaint = pettyBlue;
        bool useAceLateModelSetup = TrackPreview.IsAceSpeedway(definition.id) && modelResource == "LateModelStockCar";
        if (testRace || useAceLateModelSetup)
            car.setup = RivalSetup001.Create(definition, car.chassisNumber ?? car.number.ToString(), nominal: useAceLateModelSetup);
        foreach (var entry in career.AllCars)
            entry.modelResource = modelResource;
        BeginTestSession(track, career, car, kind, widenRivalSetups: !useAceLateModelSetup);
    }

    private Driver CreateTestDriver(int trackId) => activeCareer?.Driver is Driver driver
        ? JsonUtility.FromJson<Driver>(JsonUtility.ToJson(driver))
        : Driver.Create(new System.Random(trackId), null);

    private static string TestRaceUnavailableReason(TrackDefinition track)
    {
        if (track.IsPracticeOnly)
            return "Choose Start Practice for this track.";
        return track.pitRoad?.enabled == true ? null : "A test race requires a pit road with an entry and exit.";
    }

    private void BeginTestSession(TrackCatalog.Entry track, Career career, TeamCar car, RaceSessionKind kind,
        bool fromSchedule = false, bool widenRivalSetups = true)
    {
        var definition = track.Definition;
        bool testRace = kind == RaceSessionKind.Race;
        bool usesStallCapacity = definition.practicePrototype ||
            definition.id == TrackPreview.RichmondGisPrototypeTrackId ||
            definition.pitRoad?.perpendicularStalls?.enabled == true;
        int fieldSize = usesStallCapacity ? definition.SessionFieldSize(TrackPreview.CarCount) : TrackPreview.CarCount;
        var entries = fromSchedule && !testRace ? TrackPreview.CreateSoloTimingEntries(car, career)
            : TrackPreview.CreateTimingEntries(car, career, fieldSize);
        if (definition.pitRoad?.Frontstretch != null &&
            !IndependentPitTeamAssignment.TryAssign(definition.pitRoad, entries, out _))
        {
            const string message = "The test field does not fit the two pit roads.";
            if (fromSchedule)
                garageScreen.Q<Label>("scheduleStatus").text = message;
            else
                ShowDevelopmentTrackPicker(message);
            return;
        }
        var session = testRace
            ? new RaceSession { kind = RaceSessionKind.Race, name = "Test Race", laps = RaceSession.TestRaceLaps }
            : new RaceSession { kind = RaceSessionKind.Practice, name = fromSchedule ? "Test Session" : "Practice", minutes = RaceSession.PracticeMinutes };
        var race = new ScheduledRace
        {
            trackId = definition.id,
            trackName = definition.name,
            laps = session.laps,
            carNumber = car.number,
            carChassisNumber = car.chassisNumber,
            sessions = new List<RaceSession> { session }
        };
        if (testRace)
            race.EnsureStages(definition.raceStageLaps);

        var forecast = SessionWeatherForecast.Ensure(session, definition, race);
        if (!fromSchedule && developmentSessionTime.value && TrackPreview.CanRunNightTest(definition))
            forecast.startHour = 20f;
        developmentPracticeCareer = career;
        developmentPractice = true;
        developmentPracticeFromSchedule = fromSchedule;
        OpenTrack(track, session, true, car.number, SessionWeatherForecast.IsNightAt(forecast.startHour), car);
        if (trackPreview.Image == null)
        {
            CloseTrackSession(testPracticeMessage: $"Could not open {session.name.ToLowerInvariant()} at {definition.name}.");
            return;
        }
        if (testRace && !trackPreview.HasSessionPitRoad)
        {
            CloseTrackSession(testPracticeMessage: "A test race requires a pit road with an entry and exit.");
            return;
        }

        titleScreen.style.display = DisplayStyle.None;
        activeRace = race;
        OpenEventGarageView(race, definition, car, fromSchedule ? ActiveSponsorNames() : System.Array.Empty<string>());
        activeSession = session;
        raceEventView.SetRunningSession(session);
        var simulation = new CarSimulationContext(definition, race, session, entries)
        {
            EqualConditionTesting = !testRace && settings.EqualConditionPractice,
            WidenRivalSetupVariation = widenRivalSetups
        };
        if (testRace)
        {
            session.qualifyingOrder = simulation.Cars.Select(entry => entry.carNumber).ToArray();
            var random = new System.Random();
            for (int i = session.qualifyingOrder.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (session.qualifyingOrder[i], session.qualifyingOrder[j]) = (session.qualifyingOrder[j], session.qualifyingOrder[i]);
            }
        }
        trackPreview.BeginSession(simulation, new TrackState001(), settings.SpeedModel, settings.BehaviorModel,
            session.qualifyingOrder, settings.UsePaceTruck, seriesId: career.seriesId);
        raceEventView.EqualConditionTesting = trackPreview.EqualConditionTesting;
        RefreshTrackTiming();
        sessionPlaybackSpeed = 1;
        sessionPaused = false;
        ApplySessionPlayback();
        garageVisitPending = false;
        UpdateSessionLabel();
    }

    private void ApplyDisplaySettings()
    {
        if (displayChange != null)
            StopCoroutine(displayChange);
        displayChange = StartCoroutine(settings.ApplyDisplay());
    }

    private void OpenTeamSettingsPicker(VisualElement menu, Button source)
    {
        var overlay = new VisualElement();
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = CareerSetup.CreateDialog(overlay, "Choose a Career");
        dialog.style.width = 470;
        var list = new ScrollView { verticalScrollerVisibility = ScrollerVisibility.Hidden };
        list.style.maxHeight = 300;
        dialog.Add(list);
        var status = SettingsFormStyle.Label("", "settings-validation-summary");
        status.style.minHeight = 26;
        dialog.Add(status);
        var actions = new VisualElement();
        actions.AddToClassList("settings-row");
        actions.AddToClassList("settings-confirmation-actions");
        actions.style.borderTopColor = (Color)new Color32(0, 155, 221, 255);
        actions.style.borderTopWidth = 1;
        var cancel = SettingsFormStyle.Button("Cancel", Close);
        cancel.tooltip = "Return to Settings without choosing a career.";
        actions.Add(cancel);
        dialog.Add(actions);
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            Close();
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);
        menu.SetEnabled(false);
        menu.parent.Add(overlay);

        try
        {
            var entries = careerSetup.ReadSavedCareers();
            if (entries.Count == 0)
                list.Add(SettingsFormStyle.Label("No saved careers. Start a career to edit its team.", "settings-note"));
            foreach (var entry in entries)
            {
                string season = entry.SeasonYear > 0 ? $"{entry.SeasonYear} " : "";
                var button = SettingsFormStyle.Button($"{entry.teamName} - {season}{entry.seriesName}", () =>
                {
                    try
                    {
                        var career = careerSetup.LoadSavedCareer(entry);
                        if (career.cars[0] == null)
                            throw new IOException("The saved career has no player car.");
                        Close();
                        OpenSettings(menu, source, GameSettings.SettingsTab.TeamColors, career);
                    }
                    catch (System.Exception ex) when (SeriesSettingsStore.IsSettingsError(ex))
                    {
                        SettingsFormStyle.SetValidationMessage(status, "Could not open team settings. " + ex.Message, true);
                    }
                });
                button.tooltip = $"Edit {entry.teamName}. Last saved {entry.LastSaved.ToLocalTime():g}.";
                list.Add(button);
            }
        }
        catch (System.Exception ex) when (SeriesSettingsStore.IsSettingsError(ex))
        {
            SettingsFormStyle.SetValidationMessage(status, "Could not list saved careers. " + ex.Message, true);
        }
        (list.Q<Button>() ?? cancel).Focus();

        void Close()
        {
            overlay.RemoveFromHierarchy();
            menu.SetEnabled(true);
            source.Focus();
        }
    }

    private void OpenSettings(VisualElement screen, Button source, GameSettings.SettingsTab tab, Career career = null)
    {
        settingsReturnScreen = screen;
        settingsReturnButton = source;
        screen.style.display = DisplayStyle.None;
        settings.ScreenView.style.display = DisplayStyle.Flex;
        settings.Open(career, tab);
    }

    private string SaveTeamSettings(Career career, string primary, string secondary, string teamName,
        int manufacturer, EngineSupplier supplier, string logo)
    {
        string previousTeamName = career.teamName;
        string previousLogo = career.teamLogo;
        career.teamLogo = logo;
        var previousSupplier = career.engineSupplier;
        var previousManufacturers = career.cars.Select(car => car.manufacturer).ToArray();
        career.teamName = teamName;
        career.engineSupplier = supplier;
        foreach (var car in career.cars) car.manufacturer = manufacturer;
        string previousPrimary = career.primaryTeamColor;
        string previousSecondary = career.secondaryTeamColor;
        career.primaryTeamColor = primary;
        career.secondaryTeamColor = secondary;
        try
        {
            careerSetup.SaveProgress(career);
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            career.teamName = previousTeamName;
            career.teamLogo = previousLogo;
            career.engineSupplier = previousSupplier;
            for (int i = 0; i < career.cars.Count; i++) career.cars[i].manufacturer = previousManufacturers[i];
            career.primaryTeamColor = previousPrimary;
            career.secondaryTeamColor = previousSecondary;
            return "Could not save team settings. " + ex.Message;
        }

        return null;
    }

    private IEnumerable<int> PlayerNumbersForSeries(RacingSeries series)
    {
        return careerSetup.ReadSavedCareers()
            .Where(career => RacingSeries.CanonicalId(career.seriesId) == series.id)
            .SelectMany(career => career.cars ?? System.Array.Empty<TeamCar>())
            .Where(car => car != null)
            .Select(car => car.number);

    }

    private void CloseSettings()
    {
        settings.RestorePalette();
        settings.ScreenView.style.display = DisplayStyle.None;
        settingsReturnScreen.style.display = DisplayStyle.Flex;
        settingsReturnButton.Focus();
    }

    private void OnDestroy()
    {
        CloseTrackAudio(restorePlayback: false);
        ClosePitSettings(restorePlayback: false);
        CloseTestingNotesDialog(restorePlayback: false);
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        driverRadioSpeech?.Dispose();
#endif
        CloseTrackSnapshotDialog(resume: false);
        raceEventView?.Dispose();
        employeePortraits.Dispose();
        carThumbnails.Dispose();
        largeCarPreviews.Dispose();
        careerSetup?.ClosePreview();
        teamShopPreview.Dispose();
        scheduleHauler.Dispose();
        teamShopExterior.Dispose();
        if (financesBackground != null)
        {
            financesBackground.Release();
            Destroy(financesBackground);
        }
        if (carsBackground != null)
        {
            carsBackground.Release();
            Destroy(carsBackground);
        }
        if (teamColorBackground != null) { teamColorBackground.Release(); Destroy(teamColorBackground); }
        if (teamColorDesign != null) Destroy(teamColorDesign);
        if (playSessionButton != null) playSessionButton.clicked -= PlaySession;
        if (playbackSpeedButton != null) playbackSpeedButton.clicked -= OpenPlaybackSpeedMenu;
        if (pauseSessionButton != null) pauseSessionButton.clicked -= PauseSession;
        if (toggleTrackStandingsButton != null)
            toggleTrackStandingsButton.clicked -= ToggleTrackStandings;
        if (scoringColumnButton != null)
            scoringColumnButton.clicked -= CycleScoringColumn;
        if (scoringRaceProgress != null)
            scoringRaceProgress.generateVisualContent -= DrawScoringProgress;
        if (pitSettingsButton != null)
            pitSettingsButton.clicked -= OpenPitSettings;
        if (driverRadioButton != null)
            driverRadioButton.clicked -= OpenDriverRadioMenu;
        if (cycleTrackCameraButton != null)
        {
            cycleTrackCameraButton.clicked -= OpenTrackCameraMenu;
        }
        if (trackScreen != null)
        {
            HideTrackIconTooltip();
            trackScreen.UnregisterCallback<PointerMoveEvent>(UpdateTrackIconTooltip, TrickleDown.TrickleDown);
            trackScreen.UnregisterCallback<PointerDownEvent>(HideTrackIconTooltip, TrickleDown.TrickleDown);
            trackScreen.UnregisterCallback<PointerLeaveEvent>(HideTrackIconTooltip);
        }
        if (trackSettingsButton != null)
            trackSettingsButton.clicked -= OpenTrackSettings;
        if (startRaceButton != null)
            startRaceButton.clicked -= OpenSelectedEvent;
        if (simulateEventButton != null)
            simulateEventButton.clicked -= SimulateEvent;
        if (scheduleTestSessionButton != null)
            scheduleTestSessionButton.clicked -= StartSelectedTestSession;
        if (addTeamCarButton != null)
            addTeamCarButton.clicked -= OpenCarMarket;
        if (loadCareerButton != null)
            loadCareerButton.clicked -= ToggleSavedCareers;
        if (continueCareerButton != null)
            continueCareerButton.clicked -= ContinueCareer;
        if (newCareerButton != null)
            newCareerButton.clicked -= OpenCareerSetup;
        if (backButton != null)
            backButton.clicked -= ShowTitle;
        if (quitButton != null)
            quitButton.clicked -= Quit;
        if (garageTabs != null)
        {
            for (int i = 0; i < garageTabs.Length; i++)
                garageTabs[i].clicked -= garageTabActions[i];
        }
        if (garageQuitButton != null)
            garageQuitButton.clicked -= Quit;
        if (returnToGarageButton != null)
            returnToGarageButton.clicked -= ReturnToGarage;
        if (snapshotButton != null)
            snapshotButton.clicked -= OpenTrackSnapshotDialog;
        if (testingNotesButton != null)
            testingNotesButton.clicked -= OpenTestingNotesDialog;
        if (raceViewport != null)
        {
            ReleaseTrackPointer();
            raceViewport.UnregisterCallback<GeometryChangedEvent>(TrackViewportGeometryChanged);
            raceViewport.UnregisterCallback<WheelEvent>(ZoomTrack);
            raceViewport.UnregisterCallback<PointerDownEvent>(BeginTrackPointer);
            raceViewport.UnregisterCallback<PointerMoveEvent>(MoveTrackPointer);
            raceViewport.UnregisterCallback<PointerUpEvent>(EndTrackPointer);
            raceViewport.UnregisterCallback<PointerCaptureOutEvent>(LoseTrackPointer);
        }
        if (panel != null)
            Destroy(panel);
    }

    private void DisplayGaragePage(int selected, ScheduledRace resultsEvent = null, TeamMailMessage mailMessage = null,
        bool homeReady = false)
    {
        if (selected < 0)
            return;
        for (int i = 0; i < garagePages.Length; i++)
        {
            bool active = i == selected;
            garagePages[i].style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
            garageTabs[i].EnableInClassList("nav-button-selected", active);
            garageTabs[i].EnableInClassList("settings-tab-current", active);
        }
        garageScreen.Q("carMarketPage").style.display = DisplayStyle.None;
        garageScreen.Q("carMaintenancePage").style.display = DisplayStyle.None;
        garageScreen.Q("recruitmentPage").style.display = DisplayStyle.None;
        garageScreen.Q("garageFooter").SetEnabled(true);
        var body = garageScreen.Q<ScrollView>("garageBody");
        string pageName = garagePages[selected].name;
        bool isHome = pageName == "homePage";
        bool fitBody = isHome || pageName == "financesPage" || pageName == "shopPage" || pageName == "resultsPage" || pageName == "standingsPage";
        body.contentContainer.style.flexGrow = fitBody ? 1 : 0;
        body.verticalScrollerVisibility = fitBody ? ScrollerVisibility.Hidden : ScrollerVisibility.Auto;
        if (isHome && !homeReady) RefreshHomeDashboard();
        UpdateGarageBackground(pageName);
        if (pageName == "shopPage" && activeCareer != null)
            RefreshShopCarPicker();
        if (pageName == "employeesPage" && activeCareer != null)
            DisplayEmployeeWorkInProgress();
        if (activeCareer != null)
            RefreshTeamHeader();
        if (pageName != "employeesPage")
            CancelFireEmployee();
        body.style.display = pageName == "schedulePage" || pageName == "employeesPage" || pageName == "mailPage" || pageName == "standingsPage"
            ? DisplayStyle.None : DisplayStyle.Flex;
        if (pageName == "mailPage" && activeCareer != null)
            teamMail.Show(garagePages[selected], activeCareer, settings.RestorePalette, DeleteSocialPosts,
                MarkMailRead, DeleteMail, RespondToScenario, SocialDriverPortrait, garageScreen, mailMessage);
        if (pageName == "schedulePage")
            RefreshSchedule(selectNext: true);

        if (pageName == "standingsPage")
            DisplayTeamStandings(activeCareer.schedule);
        if (pageName == "resultsPage")
            BuildTeamResults(resultsEvent);
        if (pageName == "financesPage")
            DisplayFinances();
        if (pageName == "carsPage")
            RefreshTeamCars();
        body.scrollOffset = Vector2.zero;
        settings?.RestorePalette();
    }

    private void RefreshHomeDashboard()
    {
        RefreshMailFooterBadge();
        foreach (var _ in BuildHomeDashboard(activeCareer)) { }
    }

    private IEnumerable<float> BuildHomeDashboard(Career career)
    {
        if (career?.schedule == null) yield break;
        var todo = garageScreen.Q<ScrollView>("homeTodoRows");
        todo.Clear();
        int mailCount = career.inbox?.Count ?? 0;
        for (int i = 0; i < mailCount; i++)
        {
            yield return .18f * i / mailCount;
            var mail = career.inbox[i];
            if (mail == null || !string.IsNullOrWhiteSpace(mail.mediaOutletId) ||
                (mail.isRead && !mail.NeedsResponse)) continue;
            var task = AddTask(mail.subject, "mailPage", DrawTodoEmailIcon, navigateOnClick: false);
            task.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.button != 0 || evt.clickCount != 2) return;
                OpenMessage();
                evt.StopPropagation();
            });
            task.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                OpenMessage();
                evt.StopPropagation();
            });
            void OpenMessage() => DisplayGaragePage(
                System.Array.FindIndex(garagePages, page => page.name == "mailPage"), mailMessage: mail);
            task.tooltip = (mail.NeedsResponse ? (mail.BlocksAdvancement ? "Response required: " : "Respond to email: ") : mail.requiresRead && !mail.isRead ? "Reading required: " : "Read email: ") + mail.subject + ". Double-click to open.";
            if (mail.BlocksAdvancement)
            {
                var alert = SettingsFormStyle.Label("!", "team-home-response-alert");
                alert.pickingMode = PickingMode.Ignore;
                task.Add(alert);
            }
        }
        var nextRace = career.schedule.races?.FirstOrDefault(race => !race.completed);
        var nextTrack = nextRace == null ? null :
            catalog.Find(nextRace.trackId)?.Definition;
        if (nextTrack != null)
        {
            var bestChassis = RecommendedHomeChassis(career, nextTrack);
            if (bestChassis != null)
            {
                var task = AddTask($"Chassis {bestChassis.chassisNumber} for race at {nextRace.trackName}",
                    "shopPage", DrawPitSettingsIcon, navigateOnClick: false);
                task.tooltip = $"Double-click to prepare chassis {bestChassis.chassisNumber} in Shop for {nextRace.trackName}.";
                task.RegisterCallback<ClickEvent>(evt =>
                {
                    if (evt.button != 0 || evt.clickCount != 2) return;
                    OpenChassis();
                    evt.StopPropagation();
                });
                task.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                    OpenChassis();
                    evt.StopPropagation();
                });
                void OpenChassis()
                {
                    shopCarPicker.SelectCar(bestChassis);
                    DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "shopPage"));
                }
            }
            else
            {
                string type = TeamCar.DisplayChassisType(nextTrack.TrackCategory);
                var task = AddTask($"Acquire a {type} chassis for race at {nextRace.trackName}",
                    "carsPage", DrawPitSettingsIcon);
                task.tooltip = $"No suitable chassis: your team needs a {type} chassis for {nextRace.trackName}. Open Cars to purchase one.";
            }
        }
        yield return .19f;
        RefreshHomeNextRacePanels(career, nextRace, nextTrack);
        if (!HasDriver(career)) AddTask("Hire a driver for your team.", "employeesPage");
        if (todo.childCount == 0)
            todo.Add(SettingsFormStyle.Label("You're all caught up.", "team-home-note"));

        yield return .35f;
        var recent = garageScreen.Q("homeRecentRaceRows");
        recent.Clear();
        var seasons = (career.completedSeasons ?? Enumerable.Empty<SeasonSchedule>())
            .Where(season => season != career.schedule).Append(career.schedule);
        var races = seasons.SelectMany(season => season.races ?? Enumerable.Empty<ScheduledRace>())
            .Where(race => race.completed).OrderByDescending(race =>
                Career.TryReadDate(race.date, out var date) ? date : System.DateTime.MinValue).Take(3);
        foreach (var race in races)
        {
            var result = race.sessions?.Find(session => session.kind == RaceSessionKind.Race)?.results?
                .Find(race.IsPlayerResult);
            string finish = race.playerSkipped ? "Skipped" : result?.position > 0 ? $"P{result.position}" : "No result";
            var row = SettingsFormStyle.Button("", null);
            row.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.button != 0 || evt.clickCount != 2) return;
                OpenRaceResults();
                evt.StopPropagation();
            });
            row.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                OpenRaceResults();
                evt.StopPropagation();
            });
            void OpenRaceResults() => DisplayGaragePage(
                System.Array.FindIndex(garagePages, page => page.name == "resultsPage"), race);
            row.AddToClassList("team-home-result");
            row.tooltip = "Double-click to view results for " + race.trackName + ".";
            string raceDayMonth = Career.TryReadDate(race.date, out var resultDate)
                ? resultDate.ToString("dd/MM", CultureInfo.InvariantCulture) : "-";
            row.Add(SettingsFormStyle.Label(raceDayMonth, "team-home-result-date"));
            row.Add(SettingsFormStyle.Label(race.trackName, "team-home-track"));
            row.Add(SettingsFormStyle.Label(finish, "team-home-finish"));
            recent.Add(row);
        }
        if (recent.childCount == 0)
            recent.Add(SettingsFormStyle.Label("No completed races yet.", "team-home-note"));

        garageScreen.Q<Label>("homeStandingsHeading").text =
            careerSetup.SeriesName(career) + " Points Standings";
        var rows = garageScreen.Q<ScrollView>("homeStandingsRows");
        var scroll = rows.scrollOffset;
        rows.Clear();
        var totals = new Dictionary<(string Driver, string Team), long>();
        var numbers = new Dictionary<(string Driver, string Team), string>();
        var numberPaint = new Dictionary<(string Driver, string Team), CarPaintStyle>();
        var roster = TrackPreview.CreateTimingEntries(career.cars[0], career);
        foreach (var entry in roster)
        {
            var key = (entry.driverName ?? "Unknown driver", entry.teamName ?? "");
            totals[key] = 0;
            numbers[key] = entry.DisplayCarNumber;
            if (entry.car != null) numberPaint[key] = entry.car.PaintStyle;
        }
        var seasonRaces = career.schedule.races;
        int raceCount = seasonRaces?.Count ?? 0;
        for (int i = 0; i < raceCount; i++)
        {
            yield return .45f + .25f * i / raceCount;
            var race = seasonRaces[i];
            if (!race.completed) continue;
            var results = race.sessions?.Find(session => session.kind == RaceSessionKind.Race)?.results;
            if (results == null) continue;
            foreach (var result in results)
            {
                var key = (result.driverName ?? "Unknown driver", result.teamName ?? "");
                totals[key] = (totals.TryGetValue(key, out var points) ? points : 0) + result.pointsEarned;
                if (!numbers.ContainsKey(key) && result.carNumber > 0)
                    numbers[key] = result.DisplayCarNumber;
                if (result.car != null) numberPaint.TryAdd(key, result.car.PaintStyle);
            }
        }
        int position = 0;
        foreach (var entry in totals.OrderByDescending(entry => entry.Value)
            .ThenBy(entry => entry.Key.Driver, System.StringComparer.OrdinalIgnoreCase))
        {
            yield return .70f + .29f * position / totals.Count;
            var row = new VisualElement();
            row.AddToClassList("team-home-row");
            row.EnableInClassList("team-home-player", entry.Key.Team == career.teamName);
            position++;
            row.Add(SettingsFormStyle.Label(position.ToString(), "team-home-position"));
            var carNumber = SettingsFormStyle.Label(numbers.TryGetValue(entry.Key, out string number)
                ? number : "-", "team-home-car-number");
            if (number != null && numberPaint.TryGetValue(entry.Key, out var paint))
                CarNumberFonts.Apply(carNumber, paint);
            row.Add(carNumber);
            row.Add(SettingsFormStyle.Label(entry.Key.Driver, "team-home-driver"));
            row.Add(SettingsFormStyle.Label(entry.Value == 0 ? "-" : entry.Value.ToString(), "team-home-points"));
            rows.Add(row);
        }
        rows.schedule.Execute(() => rows.scrollOffset = scroll);
        yield return 1f;

        Button AddTask(string text, string pageName, System.Action<Painter2D> drawIcon = null, bool navigateOnClick = true)
        {
            var button = SettingsFormStyle.Button(string.Empty, navigateOnClick ? () =>
                DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == pageName)) : (System.Action)null);
            button.AddToClassList("team-home-task");
            if (drawIcon != null)
            {
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("track-icon-art");
                button.Add(icon);
                DrawButtonIcon(button, drawIcon);
            }
            var label = SettingsFormStyle.Label(text, "team-home-task-text");
            label.pickingMode = PickingMode.Ignore;
            button.Add(label);
            button.tooltip = text;
            todo.Add(button);
            return button;
        }
    }

    private static TeamCar RecommendedHomeChassis(Career career, TrackDefinition track) => track == null ? null :
        career.cars.Where(car => car.chassisType == track.TrackCategory)
            .OrderByDescending(car => CrewChiefMail.TrackScore(car, track))
            .ThenBy(car => car.chassisNumber, System.StringComparer.Ordinal).FirstOrDefault();

    private void RefreshHomeNextRacePanels(Career career, ScheduledRace race, TrackDefinition track)
    {
        var carPanel = garageScreen.Q("homeSuggestedCarPanel");
        var trackPanel = garageScreen.Q("homeNextRacePanel");
        carPanel.Clear();
        trackPanel.Clear();
        var chassisTitle = SettingsFormStyle.Label("Chassis", "team-home-heading");
        carPanel.Add(chassisTitle);
        trackPanel.Add(SettingsFormStyle.Label("Next Race", "team-home-heading"));
        if (race == null)
        {
            carPanel.Add(SettingsFormStyle.Label("No upcoming race.", "team-home-note"));
            trackPanel.Add(SettingsFormStyle.Label("No upcoming race.", "team-home-note"));
            return;
        }
        var car = RecommendedHomeChassis(career, track) ?? career.cars
            .OrderByDescending(candidate => CrewChiefMail.TrackScore(candidate, track))
            .ThenBy(candidate => candidate.chassisNumber, System.StringComparer.Ordinal).FirstOrDefault();
        if (car == null)
        {
            carPanel.Add(SettingsFormStyle.Label("No chassis owned.", "team-home-note"));
        }
        else
        {
            var image = new Image
            {
                image = carThumbnails.Get(car, SponsorNames(career), transparentBackground: true),
                scaleMode = ScaleMode.ScaleToFit,
                tooltip = $"Double-click to open chassis {car.chassisNumber} in Shop."
            };
            image.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.button != 0 || evt.clickCount != 2) return;
                shopCarPicker.SelectCar(car);
                DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "shopPage"));
                evt.StopPropagation();
            });
            image.AddToClassList("team-home-car-preview");
            carPanel.Add(image);
            chassisTitle.text = string.IsNullOrEmpty(car.chassisNumber) ? "Chassis" : $"Chassis {car.chassisNumber}";
            if (track != null && car.chassisType != track.TrackCategory)
                carPanel.Add(SettingsFormStyle.Label(
                    $"{car.ChassisTypeName} chassis - {TeamCar.DisplayChassisType(track.TrackCategory)} needed",
                    "team-home-chassis-mismatch"));
            TeamCarCard.AddComponentRatings(carPanel, car, useIcons: true);
        }
        var identity = new VisualElement();
        identity.AddToClassList("team-home-track-identity");
        var logo = track == null ? null : SeriesSettingsStore.LoadArtwork(track.logo);
        if (logo != null)
        {
            var image = new Image { image = logo, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList("team-home-track-logo");
            identity.Add(image);
        }
        else
        {
            var placeholder = SettingsFormStyle.Label("TRACK", "team-home-track-logo-placeholder");
            placeholder.tooltip = "Track logo not configured.";
            identity.Add(placeholder);
        }
        var details = new VisualElement();
        details.AddToClassList("team-home-race-text");
        details.Add(SettingsFormStyle.Label(race.trackName, "team-home-next-track-name"));
        identity.Add(details);
        trackPanel.Add(identity);
        Detail(RaceDate(race));
        if (track != null)
        {
            var outline = new VisualElement();
            outline.AddToClassList("team-home-track-outline");
            outline.tooltip = "Double-click to open the next race in Schedule.";
            outline.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.button != 0 || evt.clickCount != 2) return;
                DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "schedulePage"));
                evt.StopPropagation();
            });
            trackPanel.Add(outline);
            new TrackOutlineView(outline).SetTrack(track);
        }

        void Detail(string text) => details.Add(SettingsFormStyle.Label(text, "team-home-race-detail"));
    }

    private static void DrawTodoEmailIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(2, 5));
        painter.LineTo(new Vector2(20, 5));
        painter.LineTo(new Vector2(20, 17));
        painter.LineTo(new Vector2(2, 17));
        painter.ClosePath();
        painter.MoveTo(new Vector2(2, 5));
        painter.LineTo(new Vector2(11, 12));
        painter.LineTo(new Vector2(20, 5));
    }

    private void RefreshShopCarPicker()
    {
        var panel = garageScreen.Q("shopCarComponents");
        var status = garageScreen.Q<Label>("shopMaintenanceStatus");
        status.style.display = DisplayStyle.None;
        bool hasDate = Career.TryReadDate(activeCareer.currentDate, out var date);
        var nextRaceDate = NextScheduledRaceDate();
        shopCarPicker.Show(garageScreen.Q("shopCarPicker"), activeCareer.cars, carThumbnails, ActiveSponsorNames(),
            settings.RestorePalette, car => ShopComponentPanel.Show(panel, car, hasDate ? date : (System.DateTime?)null,
                nextRaceDate,
                repair => ShopRepairPortrait(activeCareer.employees?.Find(repair.IsAssignedTo), car.number),
                component => hasDate && CanUpgradeComponent(car, component, date),
                activeCareer.teamBalance,
                component => ConfirmComponentUpgrade(car, component),
                component => OpenCarMaintenance(car, component),
                repair => CancelComponentRepair(car, repair), activeCareer.SeriesRules));
    }

    private System.DateTime? NextScheduledRaceDate()
    {
        var nextRace = activeCareer.schedule?.races?.Find(race => !race.completed);
        return Career.TryReadDate(nextRace?.date, out var raceDate) ? raceDate : null;
    }

    private void DisplayEmployeeWorkInProgress()
    {
        var roster = garageScreen.Q<ScrollView>("employeeRoster");
        var work = garageScreen.Q<ScrollView>("employeeWorkInProgress");
        var toggle = garageScreen.Q<Button>("workInProgressToggle");
        roster.style.display = showingWorkInProgress ? DisplayStyle.None : DisplayStyle.Flex;
        work.style.display = showingWorkInProgress ? DisplayStyle.Flex : DisplayStyle.None;
        toggle.text = showingWorkInProgress ? "Show Employees" : "Work In Progress";
        toggle.EnableInClassList("settings-tab-current", showingWorkInProgress);
        if (!showingWorkInProgress)
        {
            DisplayEmployees(activeCareer);
            return;
        }

        work.Clear();
        System.DateTime? date = Career.TryReadDate(activeCareer.currentDate, out var currentDate) ? currentDate : null;
        var raceDate = NextScheduledRaceDate();
        var sponsors = ActiveSponsorNames();
        foreach (var car in activeCareer.cars)
        {
            if (car.repairs == null)
                continue;
            foreach (var repair in car.repairs)
            {
                var row = new VisualElement();
                row.AddToClassList("employee-work-row");
                var employee = new VisualElement();
                employee.AddToClassList("employee-work-mechanic");
                var assignee = activeCareer.employees?.Find(repair.IsAssignedTo);
                var portrait = ShopRepairPortrait(assignee, car.number);
                if (portrait != null)
                    employee.Add(portrait);
                var name = new Label(repair.AssigneeDisplay);
                name.AddToClassList("employee-work-name");
                var employeeDetails = new VisualElement();
                employeeDetails.AddToClassList("employee-work-details");
                employeeDetails.Add(name);
                if (assignee != null)
                {
                    var role = new Label(assignee.RoleName);
                    role.AddToClassList("employee-work-role");
                    employeeDetails.Add(role);
                }
                employee.Add(employeeDetails);
                row.Add(employee);

                var thumbnail = new Image { image = carThumbnails.Get(car, sponsors), scaleMode = ScaleMode.ScaleToFit };
                thumbnail.AddToClassList("employee-work-car");
                row.Add(thumbnail);
                var chassis = new Label($"Chassis {car.chassisNumber ?? "-"}");
                chassis.AddToClassList("employee-work-chassis");
                row.Add(chassis);

                row.Add(ShopComponentPanel.ComponentIcon(repair.component));
                var progress = new VisualElement();
                progress.AddToClassList("employee-work-progress");
                bool late = ShopComponentPanel.AddRepairProgress(progress, repair, date, raceDate);
                row.Add(progress);
                row.EnableInClassList("employee-work-late", late);
                var openShop = new Button(() =>
                {
                    shopCarPicker.SelectCar(car);
                    DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "shopPage"));
                    garageScreen.Q("shopCarPicker").Q<Button>()?.Focus();
                }) { text = "\u2192", tooltip = $"Open chassis {car.chassisNumber} in Shop" };
                openShop.AddToClassList("settings-button");
                openShop.AddToClassList("employee-work-open-shop");
                row.Add(openShop);
                work.Add(row);
            }
        }
        if (work.childCount == 0)
            work.Add(new Label("No vehicle repairs in progress."));
        settings.RestorePalette();
    }

    private Image ShopRepairPortrait(Employee employee, int liveryNumber)
    {
        var portrait = employee == null ? null : CreateEmployeePortrait(employee, liveryNumber, "employee-portrait");
        portrait?.AddToClassList("shop-repair-portrait");
        return portrait;
    }

    private string MarkMailRead(TeamMailMessage message)
    {
        if (message.isRead)
            return null;

        message.isRead = true;
        string error = SaveMailChange(() => message.isRead = false);
        RefreshMailFooterBadge();
        return error;
    }

    private string DeleteMail(TeamMailMessage[] messages)
    {
        messages = messages.Where(message => !message.BlocksAdvancement).ToArray();
        if (messages.Length == 0)
            return null;

        var previousInbox = activeCareer.inbox;
        var previousDeleted = activeCareer.deletedMailIds;
        var removed = new HashSet<TeamMailMessage>(messages);
        activeCareer.inbox = previousInbox.Where(message => !removed.Contains(message)).ToList();
        activeCareer.deletedMailIds = (previousDeleted ?? Enumerable.Empty<string>())
            .Union(messages.Select(message => message.eventId).Where(id => !string.IsNullOrEmpty(id))).ToList();
        return SaveMailChange(() =>
        {
            activeCareer.inbox = previousInbox;
            activeCareer.deletedMailIds = previousDeleted;
        });
    }

    private string RespondToScenario(TeamMailMessage message, string option, bool useSponsorPaint)
    {
        if (activeCareer?.inbox?.Contains(message) != true || !message.NeedsResponse || !message.scenarioOptions.Contains(option))
            return "This scenario response is no longer available.";

        if (message.seriesChangeYear > 0 && (option == "Change Series" || option == "Yes"))
        {
            garageScreen.style.display = DisplayStyle.None;
            titleScreen.style.display = DisplayStyle.None;
            careerSetup.OpenSeriesChange(activeCareer, message.eventId, message.seriesChangeYear);
            careerSetup.View.style.display = DisplayStyle.Flex;
            return null;
        }

        if (message.seriesChangeYear > 0)
        {
            ConfirmStayInCurrentSeries(message, option);
            return null;
        }

        int choice = System.Array.IndexOf(message.scenarioOptions, option);
        SponsorOffer sponsorOffer = null;
        if (message.scenarioSponsorOffers is { Length: > 0 } offers)
        {
            if (choice >= offers.Length || offers[choice] == null)
                return "This sponsor offer is no longer available.";
            sponsorOffer = offers[choice];
        }
        var sponsorPaint = useSponsorPaint && sponsorOffer != null ? SponsorBrandCatalog.PlayerFor(sponsorOffer.companyId) : null;
        if (useSponsorPaint && sponsorPaint == null)
            return "This sponsor's paint scheme is no longer available.";

        long previousBalance = activeCareer.teamBalance;
        System.Action undoPurchase;
        string responseError = message.scenarioOffer switch
        {
            TeamMailOffer.StaffArrest => StaffArrest.Respond(activeCareer, message, choice, out undoPurchase),
            TeamMailOffer.Merchandising => Merchandising.Accept(activeCareer, message, choice, out undoPurchase),
            TeamMailOffer.PublicAppearance or TeamMailOffer.PodcastAppearance =>
                ScenarioMail.ApplyDriverAppearance(activeCareer, message, choice, out undoPurchase),
            _ => ScenarioMail.ApplyPurchase(activeCareer, message, choice, out undoPurchase)
        };
        if (responseError != null) return responseError;

        message.scenarioResponse = option;
        var previousSponsor = activeCareer.primarySponsor;
        var season = activeCareer.schedule;
        long previousIncome = season.sponsorIncome;
        long previousSigningIncome = season.sponsorSigningIncome;
        if (sponsorOffer != null)
        {
            activeCareer.primarySponsor = new SponsorContract
            {
                offer = sponsorOffer,
                racesRemaining = season.races.Count(race => !race.completed),
                paid = sponsorOffer.signingPayment
            };
            activeCareer.teamBalance += sponsorOffer.signingPayment;
            season.sponsorIncome += sponsorOffer.signingPayment;
            season.sponsorSigningIncome += sponsorOffer.signingPayment;
        }
        var undoSponsorPaint = sponsorPaint != null ? ApplySponsorPaint(activeCareer.cars, sponsorPaint) : null;
        string error = SaveMailChange(() =>
        {
            message.scenarioResponse = null;
            undoPurchase?.Invoke();
            undoSponsorPaint?.Invoke();
            activeCareer.primarySponsor = previousSponsor;
            activeCareer.teamBalance = previousBalance;
            season.sponsorIncome = previousIncome;
            season.sponsorSigningIncome = previousSigningIncome;
        });
        if (error == null)
        {
            RefreshCareerDate();
            RefreshTeamBalance();
            if (message.scenarioOffer == TeamMailOffer.StaffArrest)
            {
                RefreshDriverLabel(activeCareer);
                RefreshSchedule();
            }
        }
        return error;
    }

    private static System.Action ApplySponsorPaint(List<TeamCar> cars, SponsorBrand brand)
    {
        var scheme = brand.CompanyId switch
        {
            1000 => CarPaintScheme.SpeedStripe,
            1001 => CarPaintScheme.Wave,
            1002 => CarPaintScheme.Gridlock,
            1003 => CarPaintScheme.Horizon,
            1004 => CarPaintScheme.TailFin,
            1005 => CarPaintScheme.Beltline,
            1006 => CarPaintScheme.Chevron,
            1007 => CarPaintScheme.ReverseDiagonal,
            1008 => CarPaintScheme.Sweep,
            1009 => CarPaintScheme.SideFlash,
            _ => CarPaintScheme.SpeedStripe
        };
        string primary = GameColorPicker.Hex(brand.Primary);
        string secondary = GameColorPicker.Hex(brand.Secondary);
        string trim = GameColorPicker.Hex(brand.Trim);
        var previous = cars.Where(car => car != null)
            .Select(car => (Car: car, car.paintScheme, car.primaryPaint, car.secondaryPaint, car.trimPaint,
                car.paintTemplate, car.showContingencyStickers)).ToArray();
        foreach (var entry in previous)
        {
            var car = entry.Car;
            car.paintScheme = scheme;
            car.primaryPaint = primary;
            car.secondaryPaint = secondary;
            car.trimPaint = trim;
            car.paintTemplate = default;
            car.showContingencyStickers = true;
        }
        return () =>
        {
            foreach (var entry in previous)
            {
                var car = entry.Car;
                car.paintScheme = entry.paintScheme;
                car.primaryPaint = entry.primaryPaint;
                car.secondaryPaint = entry.secondaryPaint;
                car.trimPaint = entry.trimPaint;
                car.paintTemplate = entry.paintTemplate;
                car.showContingencyStickers = entry.showContingencyStickers;
            }
        };
    }

    private void ConfirmStayInCurrentSeries(TeamMailMessage message, string option)
    {
        var overlay = new VisualElement(); SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement(); dialog.AddToClassList("settings-confirmation-dialog");
        dialog.AddToClassList("used-car-filter-dialog");
        dialog.Add(SettingsFormStyle.Label("Continue in " + activeCareer.seriesName, "settings-group-heading"));
        dialog.Add(SettingsFormStyle.Label(activeCareer.teamName + " will continue into the " + message.seriesChangeYear +
            " season in " + activeCareer.seriesName + " with its current cars and employees. Sponsorships will be reset and fresh offers sent for the upcoming season.", "settings-note"));
        var errorSlot = SettingsFormStyle.ErrorSlot(null); dialog.Add(errorSlot);
        var actions = new VisualElement(); actions.AddToClassList("settings-footer");
        actions.style.justifyContent = Justify.FlexEnd;
        var cancel = SettingsFormStyle.Button("Cancel", Close);
        cancel.tooltip = "Return to the email without confirming a response.";
        var confirm = SettingsFormStyle.Button("Confirm Stay", null, primary: true);
        confirm.tooltip = "Continue into the next season with the current cars and employees.";
        confirm.clicked += () =>
        {
            confirm.SetEnabled(false);
            string error = StayInCurrentSeries(message, option);
            if (error == null) { Close(); return; }
            int index = dialog.IndexOf(errorSlot); errorSlot.RemoveFromHierarchy();
            errorSlot = SettingsFormStyle.ErrorSlot(error); dialog.Insert(index, errorSlot);
            confirm.SetEnabled(true);
        };
        actions.Add(cancel); actions.Add(confirm); dialog.Add(actions); overlay.Add(dialog);
        garageScreen.parent.Add(overlay); garageScreen.SetEnabled(false); cancel.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        { if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); } });
        void Close()
        {
            overlay.RemoveFromHierarchy(); garageScreen.SetEnabled(true);
            garageScreen.Q<Button>("mailTab")?.Focus();
        }
    }

    private string StayInCurrentSeries(TeamMailMessage message, string option)
    {
        try
        {
            var next = activeCareer.CopyForTransaction();
            next.inbox.Find(mail => mail.eventId == message.eventId).scenarioResponse = option;
            if (next.schedule.season < message.seriesChangeYear)
            {
                var ranking = SeasonSponsorRanking(activeCareer, activeCareer.schedule);
                next.previousSeasonRankingYear = next.schedule.season;
                next.previousSeasonRank = ranking.Rank; next.previousSeasonFieldSize = ranking.FieldSize;
                catalog.Refresh();
                next.schedule = careerSetup.GenerateSeason(next, message.seriesChangeYear);
                next.completedSeasons = new List<SeasonSchedule>();
                if (!Career.TryReadDate(next.currentDate, out var date) || date.Year < message.seriesChangeYear)
                    next.SetSeasonStartDate();
                ScenarioMail.SendSeasonStart(next);
            }
            // Retain inventory, roster, and budget while renewing series sponsorship offers.
            ScenarioMail.ResetSeasonSponsorship(next);
            careerSetup.SaveProgress(next); ShowTeam(next);
            DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "schedulePage"));
            return null;
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        { return "Could not continue into the next season. " + ex.Message; }
    }

    private string SaveMailChange(System.Action rollback)
    {
        try
        {
            careerSetup.SaveProgress(activeCareer);
            return null;
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            rollback();
            return "Could not save inbox changes. " + ex.Message;
        }
    }

    private string DeleteSocialPosts(IEnumerable<string> postIds)
    {
        var previous = activeCareer.deletedSocialPostIds;
        activeCareer.deletedSocialPostIds = TeamCommunications.DeletePosts(activeCareer, postIds);
        try
        {
            careerSetup.SaveProgress(activeCareer);
            return null;
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            activeCareer.deletedSocialPostIds = previous;
            return "Could not save changes to the social feed. " + ex.Message;
        }
    }

    private void UpdateGarageBackground(string pageName)
    {
        bool showingShop = pageName == "shopPage";
        bool showingSchedule = pageName == "schedulePage" || pageName == "standingsPage";
        bool showingHome = pageName == "homePage";
        bool showingFinances = pageName == "financesPage";
        bool showingCars = pageName == "carsPage";
        garageScreen.EnableInClassList("garage-shop-background", showingShop);
        garageScreen.EnableInClassList("garage-schedule-background", showingSchedule);
        garageScreen.EnableInClassList("garage-home-background", showingHome);
        garageScreen.EnableInClassList("garage-finances-background", showingFinances);
        garageScreen.EnableInClassList("garage-cars-background", showingCars);
        garageScreen.EnableInClassList("victory-results-background", false);
        var series = activeCareer?.SeriesRules;
        var imagePath = series?.BackgroundFor(pageName);
        bool usesCarsTourDefaults = series?.UsesCarsTourArtworkDefaults == true;
        var carsTourMailArt = usesCarsTourDefaults && pageName == "mailPage" ? SeriesSettingsStore.LoadArtwork(imagePath) : null;
        bool useTeamColorDesign = (pageName == "mailPage" && carsTourMailArt == null) || (showingFinances && !usesCarsTourDefaults);
        garageScreen.EnableInClassList("garage-team-color-background", useTeamColorDesign);
        if (useTeamColorDesign && activeCareer != null)
        {
            teamShopPreview.Dispose();
            GetTeamColorBackground();
            garageScreen.style.backgroundImage = teamColorBackground != null
                ? new StyleBackground(Background.FromRenderTexture(teamColorBackground))
                : new StyleBackground(teamColorDesign);
            return;
        }
        // The generated series-branding tiles are placeholders, not replacements
        // for the original Team page scenes and photographic backgrounds.
        bool originalPageBackground = showingShop || showingSchedule || showingHome || showingFinances || showingCars;
        bool bundledPlaceholder = new[] { "nascar-cup", "craftsman-truck", "oreilly-auto-parts", "tour-modified" }
            .Any(seriesId => imagePath == $"SeriesBranding/{seriesId}/{pageName}");
        var seriesImage = originalPageBackground && bundledPlaceholder ? null :
            carsTourMailArt ?? SeriesSettingsStore.LoadArtwork(imagePath);
        if (seriesImage != null)
        {
            teamShopPreview.Dispose();
            garageScreen.style.backgroundImage = new StyleBackground(seriesImage);
            return;
        }
        if (showingShop)
        {
            teamShopPreview.Render(activeCareer, ActiveSponsorNames());
            var image = teamShopPreview.BackgroundAtBlur(ShopBackgroundBlurPixels);
            garageScreen.style.backgroundImage = image != null
                ? new StyleBackground(Background.FromRenderTexture(image))
                : new StyleBackground(StyleKeyword.Null);
        }
        else
        {
            teamShopPreview.Dispose();
            RenderTexture image = null;
            if (showingSchedule)
                image = scheduleHauler.Render(activeCareer, ActiveSponsorName());
            else if (showingHome)
                image = teamShopExterior.Render(activeCareer);
            else if (showingFinances)
                image = GetGaragePhotoBackground("FinancesBackground", ref financesBackground);
            else if (showingCars)
                image = GetGaragePhotoBackground("CarsBackground", ref carsBackground);
            garageScreen.style.backgroundImage = image != null
                ? new StyleBackground(Background.FromRenderTexture(image))
                : new StyleBackground(StyleKeyword.Null);
        }
        if (pageName == "resultsPage" && activeCareer != null)
            raceEventView.SetVictoryBackground(garageScreen, activeCareer.TeamColors);
    }

    private void GetTeamColorBackground()
    {
        var colors = activeCareer.TeamColors;
        string key = $"{activeCareer.savePath}|{activeCareer.teamName}|{colors.Primary}|{colors.Secondary}";
        if (key == teamColorBackgroundKey && teamColorDesign != null) return;
        if (teamColorBackground != null)
        {
            teamColorBackground.Release(); Destroy(teamColorBackground); teamColorBackground = null;
        }
        if (teamColorDesign != null) Destroy(teamColorDesign);
        teamColorBackgroundKey = key;
        uint hash = 2166136261;
        foreach (char character in key) hash = unchecked((hash ^ character) * 16777619);
        var random = new System.Random(unchecked((int)hash));
        const int width = 1024, height = 576;
        var shapes = new (float X, float Y, float Width, float Height, float Cos, float Sin, Color Color)[12];
        for (int i = 0; i < shapes.Length; i++)
        {
            float angle = (float)(random.NextDouble() * 1.1 - 0.55);
            shapes[i] = ((float)random.NextDouble(), (float)random.NextDouble(),
                0.12f + (float)random.NextDouble() * 0.65f,
                0.025f + (float)random.NextDouble() * 0.18f,
                Mathf.Cos(angle), Mathf.Sin(angle),
                Color.Lerp(colors.Primary, colors.Secondary, (float)random.NextDouble()));
        }
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float u = x / (float)width, v = y / (float)height;
            Color color = Color.Lerp(colors.Primary, colors.Secondary, Mathf.Clamp01(u * 0.65f + v * 0.35f));
            foreach (var shape in shapes)
            {
                float dx = u - shape.X, dy = v - shape.Y;
                float rx = dx * shape.Cos + dy * shape.Sin;
                float ry = -dx * shape.Sin + dy * shape.Cos;
                if (Mathf.Abs(rx) < shape.Width && Mathf.Abs(ry) < shape.Height)
                    color = Color.Lerp(color, shape.Color, 0.82f);
            }
            // Equivalent to a 50%-opaque black overlay, baked before the linear blur.
            color.r *= 0.5f; color.g *= 0.5f; color.b *= 0.5f; color.a = 1;
            pixels[y * width + x] = color;
        }
        teamColorDesign = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Team colors Mail and Finances design", wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
        };
        teamColorDesign.SetPixels32(pixels);
        teamColorDesign.Apply(false, true);
        var shader = Resources.Load<Shader>("Startup/ShopBackgroundBlur");
        if (shader == null || !shader.isSupported) return;
        teamColorBackground = new RenderTexture(width, height, 0)
        {
            name = "Team colors design, 16px blur, 50% darkening", hideFlags = HideFlags.HideAndDontSave
        };
        var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        try { TeamShopPreview.ApplyBackgroundBlur(teamColorDesign, teamColorBackground, material, 16); }
        finally { Destroy(material); }
    }

    private RenderTexture GetGaragePhotoBackground(string resourceName, ref RenderTexture cached)
    {
        if (cached != null)
            return cached;

        var source = Resources.Load<Texture2D>($"Startup/{resourceName}");
        var shader = Resources.Load<Shader>("Startup/ShopBackgroundBlur");
        if (source == null || shader == null || !shader.isSupported)
            return null;

        cached = new RenderTexture(source.width, source.height, 0) { name = $"Blurred {resourceName}" };
        var material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            TeamShopPreview.ApplyBackgroundBlur(source, cached, material, GaragePhotoBlurPixels);
            return cached;
        }
        finally
        {
            Destroy(material);
        }
    }

    private void DisplayFinances()
    {
        var season = activeCareer.schedule;
        var races = season.races ?? new List<ScheduledRace>();
        int finished = races.Count(race => race.completed);
        long annualPayroll = activeCareer.AnnualPayroll;
        long payroll = races.Count > 0 && finished < races.Count
            ? RaceFinances.PayrollInstallment(annualPayroll, races.Count, finished + 1) : 0;
        long winnings = races.Where(race => race.completed && !race.playerSkipped).Sum(race =>
            race.sessions?.Find(session => session.kind == RaceSessionKind.Race)?.results?
                .Find(race.IsPlayerResult)?.winnings ?? 0);

        ShowAmount(garageScreen.Q<Label>("financeBalance"), activeCareer.teamBalance);
        var upcoming = races.FirstOrDefault(race => !race.completed);
        var upcomingCar = EventCar(upcoming) ?? activeCareer.cars.FirstOrDefault();
        var forecast = RaceExpenses.Generate(activeCareer.SeriesRules, activeCareer.EngineSupplierFor(upcomingCar));
        var chargedExpenses = races.Where(race => race.completed && !race.playerSkipped && race.expenses != null)
            .Select(race => race.expenses).ToList();
        long expenseTotal = chargedExpenses.Sum(expenses => (long)expenses.Total);
        ShowAmount(garageScreen.Q<Label>("financeCostPerRace"), -payroll -
            (upcoming != null ? forecast.Total : 0));
        var merchandise = Merchandising.Totals(activeCareer, season.season);
        long netIncome = merchandise.Sales - merchandise.Inventory + winnings + SeasonPrizes.Income(activeCareer) + season.sponsorIncome + season.carSales - season.payrollPaid - season.carPurchases -
            season.componentUpgrades - season.componentRepairs - expenseTotal +
            season.mysteryPalletSaleProceeds - season.mysteryPalletPurchases;
        var averageProfit = garageScreen.Q<Label>("financeAverageProfitPerRace");
        if (finished == 0)
        {
            ShowAmount(averageProfit, 0);
            averageProfit.text = "-";
        }
        else
            ShowAmount(averageProfit, (long)System.Math.Round((decimal)netIncome / finished,
                System.MidpointRounding.AwayFromZero));

        FinanceReport.Render(garageScreen.Q("financeBreakdown"), activeCareer, races, chargedExpenses, payroll, winnings, forecast);

        void ShowAmount(Label label, long amount)
        {
            label.text = amount < 0 ? "-" + RaceFinances.Dollars(-amount) : RaceFinances.Dollars(amount);
            label.EnableInClassList("finance-positive", amount > 0);
            label.EnableInClassList("finance-negative", amount < 0);
        }
    }

    private void BuildTeamResults(ScheduledRace resultsEvent)
    {
        var content = garageScreen.Q("teamResults");
        content.Clear();
        content.Add(SettingsFormStyle.Label($"{activeCareer.schedule.season} Results", "team-home-heading"));
        var events = (activeCareer.schedule.races ?? new List<ScheduledRace>())
            .Where(race => race.completed || race.sessions?.Any(session => session.Completed && session.DisplayResults?.Count > 0) == true)
            .OrderBy(race => race.date, System.StringComparer.Ordinal).ToList();
        if (events.Count == 0)
        {
            AddResultsMessage(content, "No session results recorded for this season yet.");
            RefreshResultsDetails(null);
            return;
        }

        int initialEvent = events.IndexOf(resultsEvent);
        if (initialEvent < 0)
            initialEvent = events.FindLastIndex(race => race.sessions?.Any(session => session.kind == RaceSessionKind.Race && session.Completed) == true);
        int selectedIndex = Mathf.Max(0, initialEvent);
        string EventLabel(ScheduledRace race) => $"{RaceDate(race)} - {race.trackName}";
        var selectors = new VisualElement();
        selectors.AddToClassList("results-selection-row");
        var pickerField = new VisualElement();
        pickerField.AddToClassList("settings-field");
        pickerField.Add(SettingsFormStyle.Label("Race event", "settings-note"));
        var eventPicker = SettingsFormStyle.Button(EventLabel(events[selectedIndex]), null);
        eventPicker.tooltip = "Choose a current-season event with recorded results.";
        pickerField.Add(eventPicker);
        var sessionContent = new VisualElement();
        sessionContent.AddToClassList("team-results-scroll");
        var sessionField = new VisualElement();
        sessionField.AddToClassList("settings-field");
        sessionField.Add(SettingsFormStyle.Label("Session", "settings-note"));
        var sessionPicker = SettingsFormStyle.Button("Race", null);
        sessionPicker.tooltip = "Choose a session from the selected event to view its results.";
        sessionField.Add(sessionPicker);
        selectors.Add(pickerField);
        selectors.Add(sessionField);
        content.Add(selectors);
        content.Add(sessionContent);
        SettingsFormStyle.CheckSelectorListSpacing(pickerField, sessionContent);
        RaceSession selectedSession = null;
        eventPicker.clicked += OpenPicker;
        sessionPicker.clicked += () =>
        {
            var sessions = events[selectedIndex].sessions ?? new List<RaceSession>();
            OpenSelection("Choose session", sessions.Select(SessionLabel).ToList(), sessions.IndexOf(selectedSession), index =>
            {
                SelectSession(sessions[index]);
            }, sessionPicker);
        };
        ResetSession();
        string SessionLabel(RaceSession session) => string.IsNullOrWhiteSpace(session.name) ? session.kind.ToString() : session.name;
        void ResetSession()
        {
            var race = events[selectedIndex];
            selectedSession = race.sessions?.Find(session => session.kind == RaceSessionKind.Race) ?? race.sessions?.FirstOrDefault();
            sessionPicker.text = selectedSession == null ? "No sessions" : SessionLabel(selectedSession);
            sessionPicker.SetEnabled(race.sessions?.Count > 0);
            ShowRaceResults(sessionContent, race, selectedSession, SelectSession);
        }

        void SelectSession(RaceSession session)
        {
            selectedSession = session;
            sessionPicker.text = SessionLabel(session);
            ShowRaceResults(sessionContent, events[selectedIndex], session, SelectSession);
        }

        void OpenPicker() => OpenSelection("Choose race event", events.Select(EventLabel).ToList(), selectedIndex, index =>
        {
            selectedIndex = index;
            eventPicker.text = EventLabel(events[index]);
            ResetSession();
        }, eventPicker);

        void OpenSelection(string title, List<string> labels, int selected, System.Action<int> choose, Button source)
        {
            var overlay = new VisualElement();
            SettingsFormStyle.Apply(overlay);
            overlay.AddToClassList("settings-confirmation-overlay");
            var dialog = new VisualElement();
            dialog.AddToClassList("settings-confirmation-dialog");
            dialog.style.backgroundColor = (Color)new Color32(16, 21, 30, 255);
            var trim = new StyleColor(new Color32(0, 155, 221, 255));
            dialog.style.borderTopColor = dialog.style.borderBottomColor = dialog.style.borderLeftColor = dialog.style.borderRightColor = trim;
            dialog.Add(SettingsFormStyle.Label(title, "settings-group-heading"));
            var list = new ScrollView(ScrollViewMode.Vertical)
            {
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
                horizontalScrollerVisibility = ScrollerVisibility.Hidden
            };
            list.style.maxHeight = 330;
            for (int index = 0; index < labels.Count; index++)
            {
                int chosen = source == eventPicker ? labels.Count - 1 - index : index;
                var row = SettingsFormStyle.Button(labels[chosen], () => { choose(chosen); Close(); });
                row.tooltip = "View results for " + labels[chosen] + ".";
                row.EnableInClassList("settings-tab-current", chosen == selected);
                list.Add(row);
            }
            dialog.Add(list);
            var actions = new VisualElement();
            actions.AddToClassList("settings-footer");
            actions.Add(SettingsFormStyle.Button("Cancel", Close));
            dialog.Add(actions);
            overlay.Add(dialog);
            garageScreen.parent.Add(overlay);
            garageScreen.SetEnabled(false);
            list.Q<Button>()?.Focus();
            overlay.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Escape) return;
                Close(); evt.StopPropagation();
            });
            void Close()
            {
                overlay.RemoveFromHierarchy(); garageScreen.SetEnabled(true); source.Focus();
            }
        }
    }

    private void ShowRaceResults(VisualElement content, ScheduledRace race, RaceSession selectedSession = null, System.Action<RaceSession> selectSession = null)
    {
        content.Clear();
        RefreshResultsDetails(race, selectedSession, selectSession);
        var session = selectedSession ?? race.sessions?.Find(item => item.kind == RaceSessionKind.Race && item.Completed);
        if (session?.results?.Count > 0)
            content.Add(RaceEventView.CreateResultsGrid(session, activeCareer, EventGarageCar(race), scrollRows: true,
                resultTrack: catalog.Find(race.trackId)?.Definition));
        else
            AddResultsMessage(content, "No results recorded for this session.");
        settings?.RestorePalette();
    }

    private void RefreshResultsDetails(ScheduledRace race, RaceSession selectedSession = null, System.Action<RaceSession> selectSession = null)
    {
        var panel = garageScreen.Q("teamResultsDetails");
        panel.Clear();
        panel.Add(SettingsFormStyle.Label("Details", "team-home-heading"));
        var scroll = new ScrollView(ScrollViewMode.Vertical)
        {
            verticalScrollerVisibility = ScrollerVisibility.Hidden,
            horizontalScrollerVisibility = ScrollerVisibility.Hidden
        };
        scroll.AddToClassList("results-details-scroll");
        if (race == null)
        {
            panel.Add(SettingsFormStyle.Label("Select an event to view its details.", "team-home-note"));
            return;
        }
        var track = catalog.Find(race.trackId)?.Definition;
        var trackInfo = new VisualElement();
        trackInfo.AddToClassList("results-fixed-track-info");
        panel.Add(trackInfo);
        var identity = new VisualElement();
        identity.AddToClassList("team-home-track-identity");
        var logo = track == null ? null : SeriesSettingsStore.LoadArtwork(track.logo);
        if (logo != null)
        {
            var image = new Image { image = logo, scaleMode = ScaleMode.ScaleToFit };
            image.AddToClassList("team-home-track-logo"); identity.Add(image);
        }
        else identity.Add(SettingsFormStyle.Label("TRACK", "team-home-track-logo-placeholder"));
        var text = new VisualElement();
        text.style.flexGrow = 1; text.style.flexShrink = 1;
        text.Add(SettingsFormStyle.Label(race.trackName, "team-home-next-track-name"));
        text.Add(SettingsFormStyle.Label(RaceDate(race), "team-home-race-detail"));
        text.Add(SettingsFormStyle.Label(track == null ? $"{race.EffectiveRaceLaps} laps" :
            $"{race.EffectiveRaceLaps} laps - {race.EffectiveRaceLaps * track.lengthMiles:0.##} miles", "team-home-race-detail"));
        identity.Add(text); trackInfo.Add(identity);
        if (track != null)
        {
            var outline = new VisualElement(); outline.AddToClassList("results-details-track");
            trackInfo.Add(outline); new TrackOutlineView(outline).SetTrack(track);
        }
        var eventCar = EventGarageCar(race);
        var roster = TrackPreview.CreateTimingEntries(eventCar ?? activeCareer.cars[0], activeCareer);
        string chassisInfo = race.playerSkipped ? "Team did not participate" : eventCar != null
            ? $"Chassis {eventCar.chassisNumber} - {ManufacturerCatalog.Name(eventCar.manufacturer)} - {eventCar.ChassisTypeName}"
            : !string.IsNullOrWhiteSpace(race.carChassisNumber)
                ? $"Chassis {race.carChassisNumber} - Car details unavailable"
                : "Event chassis not recorded";
        trackInfo.Add(SettingsFormStyle.Label(chassisInfo, "results-event-chassis"));
        panel.Add(scroll);
        foreach (var session in race.sessions ?? Enumerable.Empty<RaceSession>())
        {
            var summary = new VisualElement(); summary.AddToClassList("results-session-summary");
            summary.focusable = true;
            summary.tooltip = "Double-click to view " + (session.name ?? session.kind.ToString()) + " results.";
            summary.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.button != 0 || evt.clickCount != 2) return;
                selectSession?.Invoke(session); evt.StopPropagation();
            });
            summary.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                selectSession?.Invoke(session); evt.StopPropagation();
            });
            summary.EnableInClassList("results-session-current", ReferenceEquals(session, selectedSession));
            var sessionTitle = SettingsFormStyle.Label(session.name ?? session.kind.ToString(), "results-session-name");
            summary.Add(sessionTitle);
            var body = new VisualElement(); body.AddToClassList("results-session-body");
            var performance = new VisualElement(); performance.AddToClassList("results-session-performance");
            body.Add(performance);
            summary.Add(body);
            var player = session.DisplayResults?.Find(race.IsPlayerResult);
            string length = session.minutes > 0 ? $"{session.minutes} minutes" :
                $"{(session.kind == RaceSessionKind.Race ? race.EffectiveRaceLaps : session.laps)} laps";
            sessionTitle.text = $"{session.name ?? session.kind.ToString()} - {length}";
            var results = session.DisplayResults ?? new List<SessionCarResult>();
            var leader = session.kind == RaceSessionKind.Race
                ? results.Where(result => result.position > 0).OrderBy(result => result.position).FirstOrDefault()
                : results.Where(result => result.lapTimes?.Count > 0 && result.FastestLap > 0 &&
                    !float.IsNaN(result.FastestLap) && !float.IsInfinity(result.FastestLap))
                    .OrderBy(result => result.FastestLap).ThenBy(result => result.position).FirstOrDefault();
            if (leader != null)
            {
                var driverLine = new VisualElement(); driverLine.AddToClassList("results-session-driver-line");
                var leaderNumber = SettingsFormStyle.Label($"#{leader.DisplayCarNumber}", "results-session-car-number");
                if (RaceEventView.ResultCar(leader, roster) is TeamCar leaderCar)
                    CarNumberFonts.Apply(leaderNumber, leaderCar.PaintStyle);
                driverLine.Add(leaderNumber);
                driverLine.Add(SettingsFormStyle.Label(leader.driverName ?? leader.carName, "results-session-driver"));
                if (session.kind != RaceSessionKind.Race)
                {
                    driverLine.Add(SettingsFormStyle.Label(RaceEventView.LapTime(leader.FastestLap), "results-session-lap-time"));
                    if (track != null && track.lengthMiles > 0 && leader.FastestLap > 0)
                        driverLine.Add(SettingsFormStyle.Label($"{track.lengthMiles * 3600f / leader.FastestLap:0.00} MPH", "results-session-lap-mph"));
                }
                performance.Add(driverLine);
            }
            if (player != null)
                performance.Add(SettingsFormStyle.Label($"{activeCareer.teamName} - {player.driverName ?? activeCareer.Driver?.FullName} - P{player.position}", "results-session-player"));
            else
                performance.Add(SettingsFormStyle.Label($"{activeCareer.teamName} - " +
                    (activeCareer.Driver is Driver driver ? $"{driver.FullName} - " : string.Empty) +
                    (race.playerSkipped ? "Did not participate" : "No result"), "team-home-race-detail"));
            var weather = new VisualElement(); weather.AddToClassList("results-weather");
            var recorded = session.weather;
            var info = new VisualElement();
            if (recorded?.IsValid == true)
            {
                int sky = recorded.cloudCover < 0.25f ? 0 : recorded.cloudCover < 0.75f ? 1 : 2;
                bool night = recorded.startHour < 6f || recorded.startHour >= 18f;
                weather.EnableInClassList("results-weather-night", night);
                var start = System.TimeSpan.FromHours(recorded.startHour);
                weather.tooltip = $"Recorded session start conditions: air {recorded.ambientFahrenheit:0.#}\u00B0F, " +
                    $"cloud cover {recorded.cloudCover:P0}, wind {recorded.windMph:0.#} mph, start {start.Hours:00}:{start.Minutes:00}.";
                var icon = new VisualElement(); icon.AddToClassList("results-weather-icon");
                icon.generateVisualContent += context => DrawResultsWeather(context.painter2D, sky);
                weather.Add(icon);
                info.AddToClassList("results-weather-line");
                info.Add(SettingsFormStyle.Label(new[] { "Sunny", "Partly Cloudy", "Cloudy" }[sky], "results-weather-description"));
                info.Add(SettingsFormStyle.Label($"{recorded.ambientFahrenheit:0.#}\u00B0F", "results-weather-temperature"));
            }
            else
            {
                info.Add(SettingsFormStyle.Label("Weather not recorded", "team-home-race-detail"));
                weather.tooltip = "This session has no saved weather conditions.";
            }
            weather.Add(info); body.Add(weather); scroll.Add(summary);
        }
    }

    private static void DrawResultsWeather(Painter2D painter, int sky)
    {
        if (sky < 2)
        {
            painter.strokeColor = new Color32(255, 211, 73, 255); painter.lineWidth = 2;
            painter.BeginPath();
            painter.MoveTo(new Vector2(24, 16));
            painter.Arc(new Vector2(16, 16), 8, Angle.Degrees(0), Angle.Degrees(360));
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                painter.MoveTo(new Vector2(16 + Mathf.Cos(angle) * 11, 16 + Mathf.Sin(angle) * 11));
                painter.LineTo(new Vector2(16 + Mathf.Cos(angle) * 15, 16 + Mathf.Sin(angle) * 15));
            }
            painter.Stroke();
        }
        if (sky > 0)
        {
            painter.fillColor = new Color32(187, 203, 218, 255);
            painter.BeginPath();
            painter.MoveTo(new Vector2(7, 32)); painter.LineTo(new Vector2(32, 32));
            painter.QuadraticCurveTo(new Vector2(42, 31), new Vector2(36, 22));
            painter.QuadraticCurveTo(new Vector2(34, 18), new Vector2(29, 20));
            painter.QuadraticCurveTo(new Vector2(21, 6), new Vector2(13, 21));
            painter.QuadraticCurveTo(new Vector2(1, 19), new Vector2(2, 28));
            painter.QuadraticCurveTo(new Vector2(2, 32), new Vector2(7, 32));
            painter.ClosePath(); painter.Fill();
        }
    }

    private static void AddResultsMessage(VisualElement content, string message)
    {
        var label = new Label(message);
        label.AddToClassList("garage-detail");
        content.Add(label);
    }

    private void BuildCareerPicker(VisualElement root)
    {
        careerPickerDialog = new VisualElement { name = "careerPickerDialog" };
        SettingsFormStyle.Apply(careerPickerDialog);
        careerPickerDialog.AddToClassList("settings-confirmation-overlay");
        careerPickerDialog.style.display = DisplayStyle.None;
        var dialog = new VisualElement();
        dialog.AddToClassList("settings-confirmation-dialog");
        dialog.style.width = 800;
        dialog.style.maxHeight = new Length(90, LengthUnit.Percent);
        dialog.Add(SettingsFormStyle.Label("Load Career", "settings-group-heading"));
        savedCareerList.RemoveFromHierarchy();
        savedCareerList.style.display = DisplayStyle.Flex;
        dialog.Add(savedCareerList);
        var actions = new VisualElement();
        actions.AddToClassList("settings-row");
        actions.AddToClassList("settings-confirmation-actions");
        var cancel = SettingsFormStyle.Button("Cancel", CloseSavedCareers);
        cancel.tooltip = "Close the saved career selection.";
        actions.Add(cancel);
        dialog.Add(actions);
        careerPickerDialog.Add(dialog);
        careerPickerDialog.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            CloseSavedCareers();
            evt.StopPropagation();
        });
        root.Add(careerPickerDialog);
    }

    private void RefreshLoadCareerButton()
    {
        SetContinueCareerError(null);
        try
        {
            DisplayLatestCareer(careerSetup.ReadSavedCareers().FirstOrDefault());
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            DisplayLatestCareer(null);
            loadCareerButton.style.display = DisplayStyle.Flex;
            loadCareerButton.SetEnabled(true);
            Debug.LogWarning("Could not list saved careers. " + ex.Message);
        }
    }

    private void DisplayLatestCareer(CareerSetup.SavedCareer latest)
    {
        latestSavedCareer = latest;
        var details = titleScreen.Q<Label>("continueCareerDetails");
        var visibility = latest == null ? DisplayStyle.None : DisplayStyle.Flex;
        titleScreen.Q("continueCareerControls").style.display = visibility;
        details.style.display = visibility;
        loadCareerButton.style.display = visibility;
        loadCareerButton.SetEnabled(latest != null);
        continueCareerButton.SetEnabled(latest != null);
        int seasonYear = latest?.SeasonYear ?? 0;
        string season = seasonYear > 0 ? seasonYear.ToString() : "Season unknown";
        details.text = latest == null ? string.Empty : $"{latest.teamName} - {season} {latest.seriesName}";
        continueCareerButton.tooltip = latest == null ? "No saved career to continue." :
            $"Continue {latest.teamName}, your most recently saved career.";
    }

    private void SetContinueCareerError(string message)
    {
        continueCareerError?.RemoveFromHierarchy();
        continueCareerError = message == null ? null : SettingsFormStyle.ErrorSlot(message);
        if (continueCareerError != null)
        {
            var details = titleScreen.Q<Label>("continueCareerDetails");
            details.parent.Insert(details.parent.IndexOf(details) + 1, continueCareerError);
        }
    }

    private async void ContinueCareer()
    {
        if (continuingCareer)
            return;
        continuingCareer = true;
        SetContinueCareerError(null);

        var lifetime = destroyCancellationToken;
        using var cancellation = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        var token = cancellation.Token;
        var overlay = new VisualElement { name = "continueCareerProgress" };
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement();
        dialog.AddToClassList("settings-confirmation-dialog");
        dialog.AddToClassList("used-car-filter-dialog");
        dialog.style.width = 360;
        dialog.Add(SettingsFormStyle.Label("Loading Career", "settings-group-heading"));
        var wheel = TrackIndicatorIcon(tireWear: true);
        wheel.style.width = wheel.style.height = 40;
        wheel.style.alignSelf = Align.Center;
        dialog.Add(wheel);
        var status = SettingsFormStyle.Label("Reading saved career...", "settings-operation-session");
        status.style.whiteSpace = WhiteSpace.Normal;
        dialog.Add(status);
        var progress = new ProgressBar { lowValue = 0, highValue = 100 };
        progress.AddToClassList("settings-operation-progress");
        dialog.Add(progress);
        var actions = new VisualElement();
        actions.AddToClassList("settings-footer");
        var cancel = SettingsFormStyle.Button("Cancel", null);
        cancel.tooltip = "Stop loading and return to the startup screen.";
        cancel.clicked += Cancel;
        actions.Add(cancel);
        dialog.Add(actions);
        overlay.Add(dialog);
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            Cancel();
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);
        titleScreen.parent.Add(overlay);
        titleScreen.SetEnabled(false);
        cancel.Focus();
        float rotation = 0f;
        var animation = wheel.schedule.Execute(() =>
        {
            rotation = (rotation + 12f) % 360f;
            wheel.style.rotate = new Rotate(new Angle(rotation));
        }).Every(30);

        bool opened = false;
        bool reading = true;
        var previousCareer = activeCareer;
        var preferred = latestSavedCareer;
        try
        {
            await Awaitable.NextFrameAsync(token);
            var readProgress = new System.Progress<float>(fraction =>
            {
                if (reading && !token.IsCancellationRequested)
                    progress.value = Mathf.Max(progress.value, 32f * fraction);
            });
            var prepared = await careerSetup.PrepareLatestCareerAsync(preferred, token, readProgress);
            reading = false;
            token.ThrowIfCancellationRequested();
            if (prepared == null)
            {
                DisplayLatestCareer(null);
                SetContinueCareerError("No saved career is available to continue.");
                return;
            }

            var career = careerSetup.CompletePreparedCareer(prepared);
            bool careerChanged = false;
            var prepareSteps = PrepareTeam(career, changed => careerChanged = changed, text => status.text = text);
            await RunCareerLoadBatches(prepareSteps, progress, 32f, 76f, token);
            token.ThrowIfCancellationRequested();

            var finishToken = token;
            if (careerChanged || prepared.NormalizedJson != null)
            {
                status.text = "Saving career updates...";
                progress.value = 77f;
                try
                {
                    await careerSetup.SavePreparedCareerAsync(prepared, careerChanged, token);
                    // Once the update is saved, finish opening that career.
                    cancel.SetEnabled(false);
                    finishToken = lifetime;
                }
                catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
                {
                    Debug.LogWarning("Could not save the updated career. " + ex.Message);
                }
            }

            status.text = "Building Team Home...";
            await RunCareerLoadBatches(BuildHomeDashboard(career), progress, 78f, 98f, finishToken);
            finishToken.ThrowIfCancellationRequested();
            cancel.SetEnabled(false);
            OpenTeamHome(career, homeReady: true);
            progress.value = 100f;
            opened = true;
        }
        catch (System.OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            if (this != null)
                SetContinueCareerError("Could not continue the career. " + ex.Message);
        }
        finally
        {
            reading = false;
            animation.Pause();
            overlay.RemoveFromHierarchy();
            continuingCareer = false;
            if (this != null)
            {
                titleScreen.SetEnabled(true);
                if (opened)
                    garageTabs[0].Focus();
                else
                {
                    activeCareer = previousCareer;
                    garageScreen.style.display = DisplayStyle.None;
                    titleScreen.style.display = DisplayStyle.Flex;
                    (continueCareerButton.enabledSelf ? continueCareerButton : newCareerButton).Focus();
                }
            }
        }

        void Cancel()
        {
            if (!cancel.enabledSelf)
                return;
            cancel.SetEnabled(false);
            status.text = "Cancelling...";
            cancellation.Cancel();
        }
    }

    private static async Awaitable RunCareerLoadBatches(IEnumerable<float> steps, ProgressBar progress,
        float start, float end, System.Threading.CancellationToken cancellation)
    {
        var budget = System.Diagnostics.Stopwatch.StartNew();
        progress.value = start;
        using var batch = steps.GetEnumerator();
        while (true)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!batch.MoveNext())
            {
                progress.value = end;
                return;
            }
            if (budget.Elapsed.TotalMilliseconds < 5.0)
                continue;
            progress.value = Mathf.Lerp(start, end, batch.Current);
            await Awaitable.NextFrameAsync(cancellation);
            budget.Restart();
        }
    }

    private void ToggleSavedCareers()
    {
        ShowSavedCareers();
        titleScreen.SetEnabled(false);
        careerPickerDialog.style.display = DisplayStyle.Flex;
        careerPickerDialog.BringToFront();
        savedCareerList.Query<Button>(className: "title-career-load").First()?.Focus();
    }

    private void CloseSavedCareers()
    {
        careerPickerDialog.style.display = DisplayStyle.None;
        titleScreen.SetEnabled(true);
        RefreshLoadCareerButton();
        if (loadCareerButton.enabledSelf)
            loadCareerButton.Focus();
        else
            newCareerButton.Focus();
    }

    private void ShowSavedCareers(string error = null)
    {
        savedCareerList.Clear();
        if (error != null)
            savedCareerList.Add(SettingsFormStyle.ErrorSlot(error));

        IReadOnlyList<CareerSetup.SavedCareer> entries;
        try
        {
            entries = careerSetup.ReadSavedCareers();
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            savedCareerList.Add(SettingsFormStyle.ErrorSlot("Could not list saved careers. " + ex.Message));
            return;
        }

        if (entries.Count == 0)
        {
            savedCareerList.Add(SettingsFormStyle.Label("No saved careers. Create a new career to get started.", "settings-note"));
            return;
        }

        foreach (var entry in entries)
        {
            var row = new VisualElement();
            row.AddToClassList("title-career-row");
            var team = SettingsFormStyle.Button(string.Empty, () => LoadSavedCareer(entry));
            team.AddToClassList("title-career-load");
            team.tooltip = $"Load {entry.teamName}. Last saved {entry.LastSaved.ToLocalTime():g}.";
            var car = entry.cars?.FirstOrDefault() ?? new TeamCar { number = 27 };
            car.modelResource = RacingSeries.ForId(entry.seriesId).ModelFor(car.manufacturer);
            string sponsor = entry.primarySponsor?.offer == null ? null :
                Sponsorships.CompanyName(entry.primarySponsor.offer.companyId);
            var thumbnail = new Image
            {
                image = carThumbnails.Get(car, sponsor == null ? System.Array.Empty<string>() : new[] { sponsor },
                    cacheScope: entry.Path, transparentBackground: true),
                scaleMode = ScaleMode.ScaleToFit,
                pickingMode = PickingMode.Ignore
            };
            thumbnail.AddToClassList("title-career-car");
            team.Add(thumbnail);

            var details = new VisualElement { pickingMode = PickingMode.Ignore };
            details.AddToClassList("title-career-details");
            string season = entry.SeasonYear > 0 ? entry.SeasonYear.ToString() : "Season unknown";
            AddCareerLabel(details, entry.teamName, "title-career-name");
            AddCareerLabel(details, $"{season} - {entry.seriesName}", "title-career-detail");
            AddCareerLabel(details, $"Saved {entry.LastSaved.ToLocalTime():g}", "title-career-detail");
            team.Add(details);
            var trash = SettingsFormStyle.Button("", () => ConfirmCareerDeletion(entry));
            trash.AddToClassList("title-career-delete");
            trash.tooltip = $"Delete the saved career for {entry.teamName}.";
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("track-icon-art");
            trash.Add(icon);
            DrawButtonIcon(trash, DrawCareerTrashIcon);
            row.Add(team);
            row.Add(trash);
            savedCareerList.Add(row);
        }
        savedCareerList.scrollOffset = Vector2.zero;
    }

    private static void AddCareerLabel(VisualElement details, string text, string style)
    {
        var label = SettingsFormStyle.Label(text, style);
        label.pickingMode = PickingMode.Ignore;
        details.Add(label);
    }

    private void LoadSavedCareer(CareerSetup.SavedCareer entry)
    {
        Career career;
        try
        {
            career = careerSetup.LoadSavedCareer(entry);
        }
        catch (System.Exception ex) when (ex is System.ArgumentException || ex is IOException || ex is System.UnauthorizedAccessException)
        {
            ShowSavedCareers("Could not load the career. " + ex.Message);
            return;
        }
        CloseSavedCareers();
        ShowTeam(career);
    }

    private void ConfirmCareerDeletion(CareerSetup.SavedCareer entry)
    {
        var overlay = new VisualElement { name = "deleteCareerConfirmation" };
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement();
        dialog.AddToClassList("settings-confirmation-dialog");
        overlay.Add(dialog);

        var heading = SettingsFormStyle.Label("Delete career", "settings-group-heading");
        heading.AddToClassList("google-sans-semibold");
        dialog.Add(heading);
        dialog.Add(SettingsFormStyle.Label(
            $"Permanently delete the saved career for {entry.teamName}? This cannot be undone.",
            "settings-note"));
        var error = SettingsFormStyle.Label("", "settings-validation-summary");
        dialog.Add(error);
        var actions = new VisualElement();
        actions.AddToClassList("settings-row");
        actions.AddToClassList("settings-confirmation-actions");
        dialog.Add(actions);

        var cancel = SettingsFormStyle.Button("Cancel", Close);
        cancel.tooltip = "Close this dialog and keep the saved career.";
        actions.Add(cancel);
        var delete = SettingsFormStyle.Button("Delete Career", () =>
        {
            try
            {
                careerSetup.DeleteSavedCareer(entry);
            }
            catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
            {
                SettingsFormStyle.SetValidationMessage(error, "Could not delete the career. " + ex.Message, true);
                return;
            }

            if (string.Equals(activeCareer?.savePath, entry.Path, System.StringComparison.OrdinalIgnoreCase))
                activeCareer = null;
            ShowSavedCareers();
            Close();
        });
        delete.tooltip = "Permanently remove this career save.";
        actions.Add(delete);
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape)
                return;
            Close();
            evt.StopPropagation();
        });
        careerPickerDialog.SetEnabled(false);
        titleScreen.parent.Add(overlay);
        cancel.Focus();

        void Close()
        {
            overlay.RemoveFromHierarchy();
            careerPickerDialog.SetEnabled(true);
            savedCareerList.Query<Button>(className: "title-career-delete").ToList()
                .FirstOrDefault(button => button.tooltip == $"Delete the saved career for {entry.teamName}.")
                ?.Focus();
            if (savedCareerList.Query<Button>(className: "title-career-load").First() == null)
                CloseSavedCareers();
        }
    }

    internal static void DrawTrashButtonIcon(Button button)
    {
        var icon = new VisualElement { pickingMode = PickingMode.Ignore };
        icon.AddToClassList("track-icon-art");
        icon.style.width = 22;
        icon.style.height = 22;
        button.Add(icon);
        DrawButtonIcon(button, DrawCareerTrashIcon);
    }

    private static void DrawCareerTrashIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(3, 6));
        painter.LineTo(new Vector2(19, 6));
        painter.MoveTo(new Vector2(8, 6));
        painter.LineTo(new Vector2(8, 3));
        painter.LineTo(new Vector2(14, 3));
        painter.LineTo(new Vector2(14, 6));
        painter.MoveTo(new Vector2(5, 6));
        painter.LineTo(new Vector2(6, 19));
        painter.LineTo(new Vector2(16, 19));
        painter.LineTo(new Vector2(17, 6));
        painter.MoveTo(new Vector2(9, 9));
        painter.LineTo(new Vector2(9, 16));
        painter.MoveTo(new Vector2(13, 9));
        painter.LineTo(new Vector2(13, 16));
    }

    private void OpenCareerSetup()
    {
        CloseSavedCareers();
        titleScreen.style.display = DisplayStyle.None;
        careerSetup.View.style.display = DisplayStyle.Flex;
        careerSetup.Open();
    }

    private void CloseCareerSetup()
    {
        if (careerSetup.IsSeriesChangeSetup)
        {
            careerSetup.ClosePreview(); careerSetup.View.style.display = DisplayStyle.None;
            garageScreen.style.display = DisplayStyle.Flex;
            DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "mailPage"));
            return;
        }
        RefreshLoadCareerButton();
        careerSetup.ClosePreview();
        careerSetup.View.style.display = DisplayStyle.None;
        titleScreen.style.display = DisplayStyle.Flex;
        newCareerButton.Focus();
    }

    private static void ApplyCareerCarModels(Career career)
    {
        var rules = career.SeriesRules;
        foreach (var car in career.AllCars)
            car.modelResource = rules.ModelFor(car.manufacturer);
    }

    private void ShowTeam(Career career)
    {
        bool careerChanged = false;
        foreach (var _ in PrepareTeam(career, changed => careerChanged = changed)) { }
        if (careerChanged)
        {
            try
            {
                careerSetup.SaveProgress(career);
            }
            catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not save the updated career. " + ex.Message);
            }
        }
        OpenTeamHome(career);
        garageTabs[0].Focus();
    }

    private IEnumerable<float> PrepareTeam(Career career, System.Action<bool> completed,
        System.Action<string> reportStatus = null)
    {
        reportStatus?.Invoke("Preparing cars and staff...");
        var random = new System.Random();
        bool careerChanged = career.InitializeCars(random);
        yield return .04f;
        careerChanged |= career.InitializeEmployees(random);
        careerChanged |= career.AllCars.Any(car => string.IsNullOrEmpty(car.chassisNumber));
        yield return .08f;
        careerChanged |= ScenarioMail.RefreshSeriesChangeChoices(career);
        careerChanged |= RivalRosterStore.ApplyToCareer(career);
        ApplyCareerCarModels(career);
        careerChanged |= career.MigrateSponsorship();

        reportStatus?.Invoke("Loading track information...");
        foreach (float fraction in catalog.RefreshSteps())
            yield return .14f + .56f * fraction;

        reportStatus?.Invoke("Updating the season schedule...");
        careerChanged |= InitializeFinances(career);
        if (career.schedule == null || career.schedule.season <= 0 ||
            ((career.schedule.races?.Count ?? 0) == 0 && catalog.Entries.Count > 0))
        {
            career.schedule = careerSetup.GenerateSeason(career, career.schedule?.season > 0
                ? career.schedule.season : System.DateTime.Today.Year);
            careerChanged = true;
        }
        var races = career.schedule.races;
        int raceCount = races?.Count ?? 0;
        var rules = career.SeriesRules;
        bool noStages = !rules.usesStages;
        for (int i = 0; i < raceCount; i++)
        {
            yield return .72f + .16f * i / raceCount;
            var race = races[i];
            if (race == null)
                continue;
            var track = catalog.Find(race.trackId);
            var trackName = track?.Definition.name;
            if (trackName != null && race.trackName != trackName)
            {
                race.trackName = trackName;
                careerChanged = true;
            }
            if (!race.completed && race.noStages != noStages)
            {
                race.noStages = noStages;
                race.EnsureStages(rules.stagePercentages);
                careerChanged = true;
            }
            if (track != null && (!race.completed || race.purse <= 0))
            {
                long purse = RaceFinances.PurseForTrack(track.Definition.lengthMiles,
                    track.Definition.SessionFieldSize(TrackPreview.CarCount), race.completed ? null : rules);
                if (race.purse != purse)
                {
                    race.purse = purse;
                    careerChanged = true;
                }
            }
        }

        if (!Career.TryReadDate(career.currentDate, out _))
        {
            var lastRace = career.schedule.races?.LastOrDefault(race => race.completed);
            if (Career.TryReadDate(lastRace?.date, out var lastRaceDate))
                career.SetDate(lastRaceDate);
            else
                career.SetSeasonStartDate();
            careerChanged = true;
        }

        reportStatus?.Invoke("Preparing team messages...");
        yield return .89f;
        if (Career.TryReadDate(career.currentDate, out var offerDate) && offerDate.DayOfYear == 1)
            careerChanged |= Merchandising.SendOffer(career, offerDate);

        if (string.IsNullOrEmpty(career.socialStartDate))
        {
            career.socialStartDate = career.currentDate;
            careerChanged = true;
        }
        careerChanged |= TeamCommunications.AddDriverWelcome(career);
        careerChanged |= CrewChiefMail.SendPreview(career, catalog, RaceCarBlockReason);
        yield return .95f;
        careerChanged |= ScenarioMail.SendTestToExistingCareer(career);
        if (career.schedule?.races != null)
        {
            var (rank, fieldSize) = PreviousSeasonSponsorRanking(career);
            careerChanged |= ScenarioMail.SendSeasonSponsorship(career, rank, fieldSize, test: true);
        }
        completed(careerChanged);
        yield return 1f;
    }

    private void OpenTeamHome(Career career, bool homeReady = false)
    {
        largeCarPreviews.Dispose();
        chassisManufacturers = career.SeriesRules.ManufacturerChoices;
        CancelFireEmployee();
        SetEmployeeStatus(null);
        RefreshDriverLabel(career);
        activeCareer = career;
        RefreshCareerDate(refreshHome: false);
        RefreshTeamBalance();
        RefreshScheduleHeader(selectNext: true);
        DisplayGaragePage(0, homeReady: homeReady);
        careerSetup.View.style.display = DisplayStyle.None;
        titleScreen.style.display = DisplayStyle.None;
        garageScreen.style.display = DisplayStyle.Flex;
    }

    private void DisplayEmployees(Career career)
    {
        var roster = garageScreen.Q<ScrollView>("employeeRoster");
        int liveryNumber = career.cars?.FirstOrDefault()?.number ?? 27;
        Vector2 scroll = roster.scrollOffset;
        roster.Clear();
        foreach (var driver in career.drivers)
        {
            var card = new VisualElement();
            card.AddToClassList("employee-card");
            var portrait = CreateStaffPortrait(driver.FullName, driver.age, driver.gender,
                driver.hometownCity, driver.hometownState, liveryNumber, "employee-portrait", driver.ethnicity);
            if (portrait != null)
                card.Add(portrait);
            AddStaffIdentity(card, driver.FullName, "Driver");
            AddArrestStatus(card, driver.arrest, career.currentDate);
            var traits = AddStaffRatings(card);
            AddDriverRatings(traits, driver, includePublicity: true);
            AddStaffLine(card, $"{RaceFinances.Dollars(driver.annualSalary)} per year");
            AddFireButton(card, "Fire Driver", driver.FullName, career.drivers, driver);
            roster.Add(card);
        }
        foreach (var employee in career.employees)
        {
            var card = new VisualElement();
            card.AddToClassList("employee-card");
            AddEmployeeCardDetails(card, employee, liveryNumber);
            AddArrestStatus(card, employee.arrest, career.currentDate);
            AddFireButton(card, "Fire Employee", $"{employee.FullName}, {employee.RoleName}", career.employees, employee);
            roster.Add(card);
        }
        roster.schedule.Execute(() => roster.scrollOffset = scroll);
        settings?.RestorePalette();
    }

    private void AddFireButton<T>(VisualElement card, string label, string name, List<T> roster, T person)
    {
        var actions = new VisualElement();
        actions.AddToClassList("staff-card-actions");
        var button = new Button(() =>
        {
            SetEmployeeStatus(null);
            pendingDismissal = () => DismissStaff(roster, person, name);
            garageScreen.Q<Label>("fireEmployeeQuestion").text = $"Fire {name}?";
            garageScreen.Q("fireEmployeePrompt").style.display = DisplayStyle.Flex;
            garageScreen.Q<Button>("cancelFireEmployeeButton").Focus();
        }) { text = label };
        button.AddToClassList("settings-button");
        button.tooltip = "Dismiss " + name + " after confirmation.";
        button.AddToClassList("staff-card-fire-button");
        actions.Add(button);
        card.Add(actions);
    }

    private void AddEmployeeCardDetails(VisualElement card, Employee employee, int liveryNumber)
    {
        var portrait = CreateEmployeePortrait(employee, liveryNumber, "employee-portrait");
        if (portrait != null)
            card.Add(portrait);

        AddStaffIdentity(card, employee.FullName, employee.RoleName);
        var skills = AddStaffRatings(card);
        foreach (var component in CarComponentDisplay.Order)
        {
            float value = employee.RepairSkill(component);
            string title = component == CarComponent.Aerodynamics ? "Aero" : component.ToString();
            AddStaffRating(skills, title, value, value.ToString("F2"), ShopComponentPanel.ComponentColor(component));
        }
        AddMoraleRating(skills, employee.EffectiveMorale(activeCareer?.currentDate));
        AddStaffDetails(card, employee.annualSalary, employee.age, employee.yearsExperience);
    }

    private static void AddArrestStatus(VisualElement card, StaffArrest arrest, string careerDate)
    {
        if (arrest?.IsActiveOn(careerDate) == true)
            AddStaffLine(card, "Unavailable until " + arrest.releaseDate);
    }

    private static void AddStaffIdentity(VisualElement card, string name, string role)
    {
        card.AddToClassList("team-home-panel");
        SettingsFormStyle.StylePanel(card);
        var nameLabel = SettingsFormStyle.Label(name, "team-home-heading");
        nameLabel.pickingMode = PickingMode.Ignore;
        card.Add(nameLabel);
        AddStaffLine(card, role).AddToClassList("employee-card-identity");
    }

    private static void AddStaffDetails(VisualElement card, long salary, int age, int yearsExperience)
    {
        AddStaffLine(card, $"{RaceFinances.Dollars(salary)} per year");
        AddStaffLine(card, $"Age {age}");
        AddStaffLine(card, $"Years Experience {yearsExperience}");
    }

    private static Label AddStaffLine(VisualElement card, string text)
    {
        var label = new Label(text) { pickingMode = PickingMode.Ignore };
        label.AddToClassList("garage-detail");
        label.AddToClassList("schedule-status");
        card.Add(label);
        return label;
    }

    private static VisualElement AddStaffRatings(VisualElement card)
    {
        var ratings = new VisualElement();
        ratings.AddToClassList("employee-card-skills");
        card.Add(ratings);
        return ratings;
    }

    private static void AddDriverRatings(VisualElement ratings, Driver driver, bool includePublicity = false)
    {
        var color = new Color32(104, 195, 255, 255);
        AddStaffRating(ratings, "Short Track", driver.shortTrackXp / (float)Driver.MaximumTrackXp, $"{driver.shortTrackXp} XP", color, gradient: true);
        AddStaffRating(ratings, "Intermediate", driver.intermediateXp / (float)Driver.MaximumTrackXp, $"{driver.intermediateXp} XP", color, gradient: true);
        AddStaffRating(ratings, "Superspeedway", driver.superspeedwayXp / (float)Driver.MaximumTrackXp, $"{driver.superspeedwayXp} XP", color, gradient: true);
        AddStaffRating(ratings, "Road Course", driver.roadCourseXp / (float)Driver.MaximumTrackXp, $"{driver.roadCourseXp} XP", color, gradient: true);
        var divider = new VisualElement { pickingMode = PickingMode.Ignore };
        divider.AddToClassList("employee-morale-divider"); ratings.Add(divider);
        float aggression = driver.personalityTraits?.aggression ?? 0.5f;
        AddStaffRating(ratings, "Aggression", aggression, $"{aggression:P0}", new Color32(255, 193, 99, 255));
        AddMoraleRating(ratings, driver.morale, addDivider: false);
        if (includePublicity)
        {
            AddStaffRating(ratings, "Social Media XP", driver.SocialMediaXp, $"{driver.SocialMediaXp:P0}", color);
            AddStaffRating(ratings, "Charisma", driver.Charisma, $"{driver.Charisma:P0}", color);
        }
    }

    private static void AddMoraleRating(VisualElement ratings, float morale, bool addDivider = true)
    {
        if (addDivider)
        {
            var divider = new VisualElement { pickingMode = PickingMode.Ignore };
            divider.AddToClassList("employee-morale-divider"); ratings.Add(divider);
        }
        AddStaffRating(ratings, "Morale", morale, $"{morale:P0}", new Color32(106, 211, 210, 255));
    }

    private static void AddStaffRating(VisualElement ratings, string title, float value, string formattedValue, Color color, CarComponent? componentIcon = null, bool gradient = false)
    {
        var row = new VisualElement();
        row.AddToClassList("employee-skill-row");
        row.tooltip = title + ": " + formattedValue;
        if (componentIcon.HasValue)
        {
            var slot = new VisualElement { tooltip = row.tooltip };
            slot.AddToClassList("home-component-icon-slot");
            var icon = ShopComponentPanel.ComponentIcon(componentIcon.Value);
            icon.pickingMode = PickingMode.Ignore; slot.Add(icon); row.Add(slot);
        }
        else
        {
            var name = new Label(title);
            name.AddToClassList("employee-skill-name"); row.Add(name);
        }

        var track = new VisualElement { tooltip = $"{title} {formattedValue}" };
        track.AddToClassList("employee-skill-track");
        var fill = new VisualElement { pickingMode = PickingMode.Ignore };
        fill.AddToClassList("employee-skill-fill");
        fill.style.width = Length.Percent(Mathf.Clamp01(value) * 100f);
        fill.style.backgroundColor = color;
        if (gradient) ComponentWearGradient.Apply(fill, value, reverse: true);
        track.Add(fill);
        row.Add(track);

        var amount = new Label(formattedValue);
        amount.AddToClassList("employee-skill-value");
        row.Add(amount);
        ratings.Add(row);
    }

    private Image CreateEmployeePortrait(Employee employee, int liveryNumber, string styleClass) =>
        CreateStaffPortrait(employee.FullName, employee.age, employee.gender, employee.hometownCity,
            employee.hometownState, liveryNumber, styleClass);

    private Image CreateStaffPortrait(string fullName, int age, string gender, string city, string state,
        int liveryNumber, string styleClass, DriverEthnicity ethnicity = DriverEthnicity.Unspecified)
    {
        var livery = TrackPreview.TeamLivery(liveryNumber);
        var colors = styleClass == "employee-portrait" && activeCareer != null
            ? activeCareer.TeamColors : (Primary: livery.HoodAndTrunk, Secondary: livery.RoofAndSides);
        var texture = employeePortraits.Get(fullName, age, gender, city, state, colors.Secondary, colors.Primary, ethnicity);
        if (texture == null)
            return null;

        var portrait = new Image { image = texture, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
        portrait.AddToClassList(styleClass);
        return portrait;
    }

    private Texture2D SocialDriverPortrait(DriverContact contact)
    {
        if (contact == null)
            return null;

        int age = contact.driverAge;
        string gender = contact.driverGender;
        var ethnicity = contact.driverEthnicity;
        if (age <= 0 || string.IsNullOrEmpty(gender) || ethnicity == DriverEthnicity.Unspecified)
        {
            var driver = activeCareer.RivalDriver(contact.teamName, contact.driverName);
            if (driver == null && string.IsNullOrEmpty(contact.teamName))
                driver = activeCareer.rivalEmployees?.SelectMany(team => team.drivers ?? Enumerable.Empty<Driver>())
                    .FirstOrDefault(candidate => candidate.FullName == contact.driverName);
            if (driver == null)
                return null;
            age = driver.age;
            gender = driver.gender;
            ethnicity = driver.ethnicity;
        }

        var paint = TrackPreview.TeamLivery(contact.carNumber);
        return employeePortraits.Get(contact.driverName, age, gender, null, null,
            paint.RoofAndSides, paint.HoodAndTrunk, ethnicity);
    }

    private static Employee CreateRecruit(EmployeeRole role, System.Random random, RacingSeries series)
    {
        var candidate = Employee.Create(role, random, series: series);
        candidate.recruitLiveryNumber = random.Next(27, 27 + TrackPreview.CarCount);
        return candidate;
    }

    private bool recruitingDrivers;
    private int recruitmentRoleFilter;
    private int recruitmentSort;
    private static readonly string[] RecruitmentSortLabels =
        { "Salary: Low to High", "Salary: High to Low", "Skill: High to Low", "Skill: Low to High" };

    private void OpenDriverRecruitment()
    {
        if (HasDriver(activeCareer) || !activeCareer.CanHireDriver)
            return;

        recruitingDrivers = true;
        activeCareer.driverCandidates ??= new List<Driver>();
        var candidates = activeCareer.driverCandidates;
        int previousCount = candidates.Count;
        var random = new System.Random();
        var previousExperience = candidates.Select(driver => (Driver: driver, driver.shortTrackXp, driver.intermediateXp,
            driver.superspeedwayXp, driver.roadCourseXp, driver.trackExperienceInitialized)).ToArray();
        bool experienceChanged = false;
        foreach (var driver in candidates) experienceChanged |= driver.EnsureCandidateTrackExperience(random);
        while (candidates.Count < 10)
            candidates.Add(Driver.Create(random, null, series: activeCareer.SeriesRules));

        string message = null;
        if (candidates.Count != previousCount || experienceChanged)
        {
            try
            {
                careerSetup.SaveProgress(activeCareer);
            }
            catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
            {
                candidates.RemoveRange(previousCount, candidates.Count - previousCount);
                foreach (var previous in previousExperience)
                {
                    previous.Driver.shortTrackXp = previous.shortTrackXp; previous.Driver.intermediateXp = previous.intermediateXp;
                    previous.Driver.superspeedwayXp = previous.superspeedwayXp; previous.Driver.roadCourseXp = previous.roadCourseXp;
                    previous.Driver.trackExperienceInitialized = previous.trackExperienceInitialized;
                }
                message = "Could not save driver candidates. " + ex.Message;
            }
        }
        ShowRecruitment(message);
    }

    private void OpenRecruitment()
    {
        recruitingDrivers = false;
        CancelFireEmployee();
        var career = activeCareer;
        career.recruitCandidates ??= new List<Employee>();
        int previousCount = career.recruitCandidates.Count;
        var random = new System.Random();
        const int candidatesPerRole = 10;
        var roles = career.SeriesRules.StaffRoles;
        recruitmentRoleFilter = 0;
        foreach (var role in roles)
        {
            int available = career.recruitCandidates.Count(candidate => candidate.role == role);
            for (int i = available; i < candidatesPerRole; i++)
                career.recruitCandidates.Add(CreateRecruit(role, random, career.SeriesRules));
        }

        string message = null;
        if (career.recruitCandidates.Count != previousCount)
        {
            try
            {
                careerSetup.SaveProgress(career);
            }
            catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
            {
                career.recruitCandidates.RemoveRange(previousCount, career.recruitCandidates.Count - previousCount);
                message = "Could not save recruit candidates. " + ex.Message;
            }
        }

        ShowRecruitment(message);
    }

    private void ShowRecruitment(string message)
    {
        CancelFireEmployee();
        garageScreen.Q("garageBody").style.display = DisplayStyle.None;
        garageScreen.Q("employeesPage").style.display = DisplayStyle.None;
        garageScreen.Q("recruitmentPage").style.display = DisplayStyle.Flex;
        garageScreen.Q("recruitmentPage").EnableInClassList("employee-recruitment-page", !recruitingDrivers);
        garageScreen.Q("recruitmentPage").EnableInClassList("driver-recruitment-page", recruitingDrivers);
        garageScreen.Q("recruitmentFilterContainer").style.display = recruitingDrivers ? DisplayStyle.None : DisplayStyle.Flex;
        garageScreen.Q<Label>("recruitmentHeading").text = recruitingDrivers ? "Hire Driver" : "Hire Employee";
        garageScreen.Q("garageFooter").SetEnabled(false);
        DisplayRecruitment(message, resetScroll: true);
        garageScreen.Q<Button>("recruitmentBackButton").Focus();
    }

    private void OpenRecruitmentRoleSelection()
    {
        var roles = activeCareer.SeriesRules.StaffRoles;
        var choices = new[] { "All positions" }.Concat(roles.Select(Employee.NameOf)).ToArray();
        var overlay = new VisualElement(); SettingsFormStyle.Apply(overlay); overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement(); dialog.AddToClassList("settings-confirmation-dialog"); dialog.AddToClassList("used-car-filter-dialog");
        dialog.Add(SettingsFormStyle.Label("Choose Employee Position", "settings-group-heading"));
        var list = new ScrollView { verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden };
        list.style.maxHeight = 360;
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            var row = SettingsFormStyle.Button(choices[i], () => { recruitmentRoleFilter = index; DisplayRecruitment(resetScroll: true); Close(); });
            row.AddToClassList("recruitment-role-choice"); row.EnableInClassList("settings-tab-current", index == recruitmentRoleFilter);
            row.tooltip = index == 0 ? "Show candidates for every role available in this series." : "Show candidates for " + choices[i] + ".";
            list.Add(row);
        }
        dialog.Add(list);
        var footer = new VisualElement(); footer.AddToClassList("settings-footer");
        var cancel = SettingsFormStyle.Button("Cancel", Close); cancel.tooltip = "Keep the current position filter.";
        footer.Add(cancel); dialog.Add(footer); overlay.Add(dialog); garageScreen.parent.Add(overlay);
        garageScreen.SetEnabled(false); list.Q<Button>()?.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt => { if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); } });
        void Close() { overlay.RemoveFromHierarchy(); garageScreen.SetEnabled(true); garageScreen.Q<Button>("recruitmentPositionSelect").Focus(); }
    }

    private void OpenRecruitmentSortSelection()
    {
        var overlay = new VisualElement(); SettingsFormStyle.Apply(overlay); overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement(); dialog.AddToClassList("settings-confirmation-dialog"); dialog.AddToClassList("used-car-filter-dialog");
        dialog.Add(SettingsFormStyle.Label("Sort Candidates", "settings-group-heading"));
        dialog.Add(SettingsFormStyle.Label(recruitingDrivers ? "Driver skill is the average experience across the four track types." :
            "Overall skill is the average of the five displayed component skills.", "settings-note"));
        for (int i = 0; i < RecruitmentSortLabels.Length; i++)
        {
            int index = i;
            var choice = SettingsFormStyle.Button(RecruitmentSortLabels[i], () => { recruitmentSort = index; DisplayRecruitment(resetScroll: true); Close(); });
            choice.AddToClassList("recruitment-role-choice"); choice.EnableInClassList("settings-tab-current", index == recruitmentSort);
            choice.tooltip = index < 2 ? "Order candidates by annual salary." : "Order candidates by their overall skill.";
            dialog.Add(choice);
        }
        var footer = new VisualElement(); footer.AddToClassList("settings-footer");
        var cancel = SettingsFormStyle.Button("Cancel", Close); cancel.tooltip = "Keep the current candidate order.";
        footer.Add(cancel); dialog.Add(footer); overlay.Add(dialog); garageScreen.parent.Add(overlay); garageScreen.SetEnabled(false);
        dialog.Q<Button>()?.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt => { if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); } });
        void Close() { overlay.RemoveFromHierarchy(); garageScreen.SetEnabled(true); garageScreen.Q<Button>("recruitmentSortSelect").Focus(); }
    }

    private void CloseRecruitment()
    {
        int employeesPage = System.Array.FindIndex(garagePages, page => page.name == "employeesPage");
        DisplayGaragePage(employeesPage);
        garageScreen.Q<Button>(recruitingDrivers && !HasDriver(activeCareer)
            ? "recruitDriverButton" : "recruitEmployeeButton").Focus();
    }

    private void DisplayRecruitment(string message = null, bool resetScroll = false)
    {
        var roster = garageScreen.Q<ScrollView>("recruitmentRoster");
        Vector2 scroll = resetScroll ? Vector2.zero : roster.scrollOffset;
        roster.Clear();
        var roles = activeCareer.SeriesRules.StaffRoles;
        int filterIndex = recruitmentRoleFilter;
        if (filterIndex < 0 || filterIndex > roles.Length) filterIndex = recruitmentRoleFilter = 0;
        garageScreen.Q<Button>("recruitmentPositionSelect").text = filterIndex == 0 ? "All positions" : Employee.NameOf(roles[filterIndex - 1]);
        var candidates = recruitingDrivers ? System.Array.Empty<Employee>() : activeCareer.recruitCandidates
            .Where(candidate => roles.Contains(candidate.role) &&
                (filterIndex <= 0 || filterIndex > roles.Length || candidate.role == roles[filterIndex - 1]))
            .OrderBy(candidate => candidate.role).ThenBy(candidate => candidate.FullName).ToArray();

        var drivers = recruitingDrivers ? activeCareer.driverCandidates.OrderBy(candidate => candidate.FullName).ToArray() : System.Array.Empty<Driver>();
        candidates = RecruitmentSorting.Order(candidates, recruitmentSort, employee => employee.annualSalary,
            employee => TeamCar.Components.Average(component => employee.RepairSkill(component)), employee => employee.FullName);
        drivers = RecruitmentSorting.Order(drivers, recruitmentSort, driver => driver.annualSalary,
            driver => (driver.shortTrackXp + driver.intermediateXp + driver.superspeedwayXp + driver.roadCourseXp) / 4f, driver => driver.FullName);
        garageScreen.Q<Button>("recruitmentSortSelect").text = RecruitmentSortLabels[recruitmentSort];
        var status = garageScreen.Q<Label>("recruitmentStatus");
        bool canHire = recruitingDrivers ? activeCareer.CanHireDriver : activeCareer.CanHireEmployee;
        status.text = message ?? (!canHire ? "Staff limit reached." : candidates.Length + drivers.Length == 0 ? "No candidates available." : string.Empty);
        status.style.display = DisplayStyle.Flex;
        status.style.visibility = string.IsNullOrEmpty(status.text) ? Visibility.Hidden : Visibility.Visible;

        var heading = MakeRow();
        heading.AddToClassList("results-grid-header");
        heading.Add(new VisualElement());
        heading[0].AddToClassList("recruitment-photo-cell");
        AddCell(heading, "Candidate", "recruitment-candidate");
        if (!recruitingDrivers)
            AddCell(heading, "Position", "recruitment-role");
        AddCell(heading, recruitingDrivers ? "Driver attributes" : "Skills", "recruitment-skills");
        AddCell(heading, "Annual salary", "recruitment-salary");
        var actionSpace = new VisualElement();
        actionSpace.AddToClassList("recruitment-action");
        heading.Add(actionSpace);
        var columnHeadings = garageScreen.Q("recruitmentColumnHeadings");
        columnHeadings.Clear(); columnHeadings.Add(heading);

        foreach (var driver in drivers)
        {
            var portrait = CreateStaffPortrait(driver.FullName, driver.age, driver.gender, driver.hometownCity,
                driver.hometownState, activeCareer.cars[0].number, "recruitment-portrait", driver.ethnicity);
            AddCandidate(portrait, driver.FullName, driver.age, driver.hometownCity, driver.hometownState,
                null, skills => AddDriverRatings(skills, driver), driver.annualSalary, () => HireDriver(driver), driver.yearsExperience);
        }

        foreach (var candidate in candidates)
        {
            AddCandidate(CreateEmployeePortrait(candidate, candidate.recruitLiveryNumber, "recruitment-portrait"),
                candidate.FullName, candidate.age, candidate.hometownCity, candidate.hometownState,
                candidate.RoleName, skills =>
                {
                    foreach (var component in CarComponentDisplay.Order)
                    {
                        float value = candidate.RepairSkill(component);
                        string name = component == CarComponent.Aerodynamics ? "Bodywork" : component.ToString();
                        AddStaffRating(skills, name, value, value.ToString("F2"), ShopComponentPanel.ComponentColor(component), component);
                    }
                }, candidate.annualSalary, () => HireEmployee(candidate));
        }

        roster.schedule.Execute(() => roster.scrollOffset = scroll);
        settings?.RestorePalette();

        void AddCandidate(Image portrait, string name, int age, string city, string state,
            string role, System.Action<VisualElement> drawSkills, long salary, System.Action hireCandidate, int? yearsExperience = null)
        {
            var row = MakeRow();
            var photo = new VisualElement();
            photo.AddToClassList("recruitment-photo-cell");
            if (portrait != null)
                photo.Add(portrait);
            row.Add(photo);
            string experience = yearsExperience.HasValue ? "\nExperience: " + yearsExperience.Value + " years" : "";
            AddCell(row, $"{name}\nAge {age}{experience}\n{city}, {state}", "recruitment-candidate");
            if (role != null)
                AddCell(row, role, "recruitment-role");
            var skills = new VisualElement();
            skills.AddToClassList("results-grid-cell"); skills.AddToClassList("recruitment-skills");
            drawSkills(skills); row.Add(skills);
            AddCell(row, RaceFinances.Dollars(salary), "recruitment-salary");
            var action = new VisualElement();
            action.AddToClassList("recruitment-action");
            var hire = SettingsFormStyle.Button("Hire", hireCandidate);
            hire.tooltip = canHire ? "Hire " + name + " for " + RaceFinances.Dollars(salary) + " per year." : "The series staff limit has been reached.";
            hire.SetEnabled(canHire);
            action.Add(hire);
            row.Add(action);
            roster.Add(row);
        }

        VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("results-grid-row");
            row.AddToClassList("recruitment-row");
            return row;
        }

        void AddCell(VisualElement row, string text, string styleClass = null)
        {
            var cell = new Label(text);
            cell.AddToClassList("results-grid-cell");
            cell.AddToClassList("garage-detail");
            if (styleClass != null)
                cell.AddToClassList(styleClass);
            row.Add(cell);
        }
    }

    private void HireDriver(Driver candidate)
    {
        var career = activeCareer;
        if (HasDriver(career) || !career.CanHireDriver)
            return;

        int index = career.driverCandidates.IndexOf(candidate);
        if (index < 0)
            return;

        career.driverCandidates[index] = Driver.Create(new System.Random(), null, series: career.SeriesRules);
        career.drivers.Add(candidate);
        bool welcomeAdded = TeamCommunications.AddDriverWelcome(career);
        try
        {
            careerSetup.SaveProgress(career);
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            career.drivers.Remove(candidate);
            if (welcomeAdded)
                career.inbox.RemoveAt(career.inbox.Count - 1);
            career.driverCandidates[index] = candidate;
            DisplayRecruitment("Could not save the hire. " + ex.Message);
            return;
        }

        DisplayEmployees(career);
        RefreshDriverLabel(career);
        RefreshSchedule();
        CloseRecruitment();
        SetEmployeeStatus($"{candidate.FullName} was hired as a driver.");
    }

    private void HireEmployee(Employee candidate)
    {
        var career = activeCareer;
        int index = career.recruitCandidates.IndexOf(candidate);
        if (index < 0 || !career.CanHireEmployee || !career.SeriesRules.StaffRoles.Contains(candidate.role))
            return;

        var replacement = CreateRecruit(candidate.role, new System.Random(), career.SeriesRules);
        career.recruitCandidates[index] = replacement;
        career.employees.Add(candidate);
        try
        {
            careerSetup.SaveProgress(career);
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            career.employees.Remove(candidate);
            career.recruitCandidates[index] = candidate;
            DisplayRecruitment("Could not save the hire. " + ex.Message);
            return;
        }

        DisplayEmployees(career);
        RefreshDriverLabel(career);
        RefreshSchedule();
        DisplayRecruitment($"{candidate.FullName} was hired as {candidate.RoleName}.");
    }

    private void CancelFireEmployee()
    {
        pendingDismissal = null;
        garageScreen.Q("fireEmployeePrompt").style.display = DisplayStyle.None;
    }

    private void DismissStaff<T>(List<T> roster, T person, string name)
    {
        CancelFireEmployee();
        int index = roster.IndexOf(person);
        if (index < 0)
            return;

        roster.RemoveAt(index);
        try
        {
            careerSetup.SaveProgress(activeCareer);
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            roster.Insert(index, person);
            SetEmployeeStatus("Could not save the dismissal. " + ex.Message);
            return;
        }

        DisplayEmployees(activeCareer);
        RefreshDriverLabel(activeCareer);
        RefreshSchedule();
        SetEmployeeStatus($"{name} was dismissed.");
    }

    private void SetEmployeeStatus(string message)
    {
        var status = garageScreen.Q<Label>("employeeStatus");
        status.text = message ?? string.Empty;
        status.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private const string RaceDriverRequiredMessage = "Hire or assign a driver before entering or simulating a race.";

    private static bool HasDriver(Career career) => career?.Driver != null;

    private static bool DriverInCustody(Career career) =>
        career?.Driver?.arrest?.IsActiveOn(career.currentDate) == true;

    private static bool CanFieldDriver(Career career) => HasDriver(career) && !DriverInCustody(career);

    private static string DriverEntryMessage(Career career) => DriverInCustody(career)
        ? "Your driver is unavailable until " + career.Driver.arrest.releaseDate + "."
        : RaceDriverRequiredMessage;

    private void RefreshDriverLabel(Career career)
    {
        RefreshEmployeeFooterBadge(career);
        garageScreen.Q<Button>("recruitDriverButton").SetEnabled(!HasDriver(career) && career.CanHireDriver);
        garageScreen.Q<Button>("recruitEmployeeButton").SetEnabled(career.CanHireEmployee);
    }

    private static bool InitializeFinances(Career career)
    {
        if (career.financesInitialized)
            return false;
        career.teamBalance = career.SeriesRules.startingTeamBalance;
        career.financesInitialized = true;
        return true;
    }

    private void SetNextWeekVisible(bool show)
    {
        var week = garageScreen.Q<Button>("nextWeekButton");
        var toggle = garageScreen.Q<Button>("toggleNextWeekButton");
        week.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        toggle.text = show ? "\u25BE" : "\u25B4";
        toggle.tooltip = show ? "Hide Next Week." : "Show Next Week.";
        week.parent.parent.EnableInClassList("week-option-open", show);
    }

    private void ConfirmAdvanceCareerDate(int days)
    {
        if (activeCareer == null || !Career.TryReadDate(activeCareer.currentDate, out var date) ||
            date > System.DateTime.MaxValue.Date.AddDays(-days)) return;
        if (PaySeasonPrizesOnNextDay()) return;
        if (ShowRequiredEmailTooltip()) { RefreshHomeDashboard(); return; }
        var target = date.AddDays(days);
        var races = activeCareer.schedule.races.Where(race => !race.completed &&
            Career.TryReadDate(race.date, out var raceDay) && raceDay < target).ToArray();
        bool needsDriver = races.Length > 0 && !HasDriver(activeCareer);
        string action = days == 1 ? "Next Day" : "Next Week";
        string sourceButton = days == 1 ? "nextDayButton" : "toggleNextWeekButton";
        var overlay = new VisualElement();
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement();
        dialog.AddToClassList("settings-confirmation-dialog");
        dialog.style.backgroundColor = (Color)new Color32(16, 21, 30, 255);
        var trim = new StyleColor(new Color32(0, 155, 221, 255));
        dialog.style.borderTopColor = dialog.style.borderBottomColor = dialog.style.borderLeftColor = dialog.style.borderRightColor = trim;
        dialog.Add(SettingsFormStyle.Label(needsDriver ? "Driver Required" : $"Advance to {action}?", "settings-group-heading"));
        if (needsDriver)
            dialog.Add(SettingsFormStyle.Label(RaceDriverRequiredMessage, "settings-note"));
        else if (races.Length > 0)
        {
            string events = string.Join("\n", races.Select(race => $"{race.trackName} ({RaceDate(race)})"));
            string warning = "Your team will skip these events. Employee payroll will still be deducted.";
            if (DriverInCustody(activeCareer)) warning = DriverEntryMessage(activeCareer) + "\n" + warning;
            var note = SettingsFormStyle.Label(warning + "\n\n" + events, "settings-note");
            note.style.whiteSpace = WhiteSpace.Normal;
            dialog.Add(note);
        }
        var actions = new VisualElement();
        actions.AddToClassList("settings-footer");
        actions.style.justifyContent = Justify.FlexEnd;
        var cancel = SettingsFormStyle.Button("Cancel", Close);
        cancel.tooltip = "Stay on the current career day.";
        actions.Add(cancel);
        var confirm = SettingsFormStyle.Button(needsDriver ? "Employees" : action, null, primary: true);
        confirm.tooltip = needsDriver ? "Open Employees to fill the driver vacancy." : $"Confirm advancing the career by {days} {(days == 1 ? "day" : "days")}.";
        confirm.clicked += () =>
        {
            confirm.SetEnabled(false);
            Close();
            if (needsDriver)
            {
                int employees = System.Array.FindIndex(garagePages, page => page.name == "employeesPage");
                DisplayGaragePage(employees);
                garageTabs[employees].Focus();
                return;
            }
            if (days > 1) AdvanceCareerWeek(date, target, races);
            else if (races.Length == 0) AdvanceCareerDay();
            else
            {
                garageScreen.Q("skipRacePrompt").style.display = DisplayStyle.Flex;
                ConfirmSkipRace();
            }
        };
        actions.Add(confirm);
        dialog.Add(actions); overlay.Add(dialog);
        garageScreen.parent.Add(overlay);
        garageScreen.SetEnabled(false);
        cancel.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            Close(); evt.StopPropagation();
        });
        void Close()
        {
            overlay.RemoveFromHierarchy(); garageScreen.SetEnabled(true);
            garageScreen.Q<Button>(sourceButton).Focus();
        }
    }

    private bool SendSeriesChangeOnNextDay(System.DateTime nextDate)
    {
        var draft = activeCareer.CopyForTransaction(); draft.SetDate(nextDate);
        if (!ScenarioMail.SendSeriesChangeIfDue(draft, nextDate)) return false;
        if (Career.TryReadDate(activeCareer.currentDate, out var previousDate))
            ScenarioMail.SendSolicitations(draft, previousDate, nextDate);
        try
        {
            careerSetup.SaveProgress(draft); ShowTeam(draft);
            DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "mailPage"));
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        { Debug.LogWarning("Could not save the series selection email. " + ex.Message); }
        return true;
    }

    private bool PaySeasonPrizesOnNextDay()
    {
        if (!SeasonPrizes.PayPending(activeCareer, out var rollback)) return false;
        try { careerSetup.SaveProgress(activeCareer); }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            rollback(); Debug.LogWarning("Could not save the season prize payment. " + ex.Message);
        }
        RefreshTeamBalance(); RefreshHomeDashboard();
        if (garageScreen.Q("financesPage").style.display == DisplayStyle.Flex) DisplayFinances();
        if (garageScreen.Q("mailPage").style.display == DisplayStyle.Flex)
            teamMail.Show(garageScreen.Q("mailPage"), activeCareer, settings.RestorePalette, DeleteSocialPosts,
                MarkMailRead, DeleteMail, RespondToScenario, SocialDriverPortrait, garageScreen);
        return true;
    }

    private async void AdvanceCareerWeek(System.DateTime start, System.DateTime target, ScheduledRace[] confirmedRaces)
    {
        var confirmed = confirmedRaces.Select(race => (race.trackId, race.date)).ToHashSet();
        var overlay = new VisualElement();
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement();
        dialog.AddToClassList("settings-confirmation-dialog");
        dialog.AddToClassList("used-car-filter-dialog");
        dialog.Add(SettingsFormStyle.Label("Advancing Career Week", "settings-group-heading"));
        var wheel = TrackIndicatorIcon(tireWear: false);
        wheel.style.width = wheel.style.height = 40;
        wheel.style.alignSelf = Align.Center;
        dialog.Add(wheel);
        var status = SettingsFormStyle.Label("Preparing the next day...", "settings-note");
        status.style.whiteSpace = WhiteSpace.Normal;
        dialog.Add(status);
        var progress = new ProgressBar { lowValue = 0, highValue = 7 };
        progress.AddToClassList("settings-operation-progress");
        dialog.Add(progress);
        var actions = new VisualElement();
        actions.AddToClassList("settings-footer");
        actions.style.justifyContent = Justify.FlexEnd;
        bool cancelled = false;
        var cancel = SettingsFormStyle.Button("Cancel", () => cancelled = true);
        cancel.tooltip = "Stop the advance. Days already saved are kept.";
        actions.Add(cancel);
        dialog.Add(actions);
        overlay.Add(dialog);
        garageScreen.parent.Add(overlay);
        garageScreen.SetEnabled(false);
        cancel.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode == KeyCode.Escape) { cancelled = true; evt.StopPropagation(); }
        });

        string notice = null;
        string checkpoint = null;
        float angle = 0f;
        try
        {
            await Awaitable.NextFrameAsync(destroyCancellationToken);
            while (!cancelled && Career.TryReadDate(activeCareer.currentDate, out var date) && date < target)
            {
                if (ScenarioMail.HasPending(activeCareer))
                {
                    notice = RequiredEmailMessage;
                    break;
                }
                if (PaySeasonPrizesOnNextDay())
                {
                    notice = "Season prizes processed. Select Next Week to continue.";
                    break;
                }

                int days = (date - start).Days;
                progress.value = days;
                progress.title = $"Day {days + 1} of 7";
                status.text = date.AddDays(1).ToString("D", CultureInfo.CurrentCulture);
                var race = DueRace(date);
                if (race == null)
                {
                    var season = activeCareer.schedule;
                    if (season.races.Count > 0 && season.races.All(item => item.completed) &&
                        new System.DateTime(season.season + 1, 1, 1) > date.AddDays(1))
                    {
                        notice = "The season has ended. Use Next Day to start the new season.";
                        break;
                    }
                    AdvanceCareerDay(refresh: false);
                    if (Career.TryReadDate(activeCareer.currentDate, out var advanced) && advanced <= date)
                    {
                        notice = "The career date could not advance.";
                        break;
                    }
                }
                else
                {
                    if (!confirmed.Contains((race.trackId, race.date)))
                    {
                        notice = "Another event is due. Select Next Week to review it.";
                        break;
                    }

                    bool success = false;
                    var tomorrow = date.AddDays(1);
                    bool anotherRaceDue = activeCareer.schedule.races.Any(item => item != race && !item.completed &&
                        Career.TryReadDate(item.date, out var raceDate) && raceDate <= date);
                    checkpoint = JsonUtility.ToJson(activeCareer);
                    var steps = SimulateEventSteps(race, anotherRaceDue ? date : tomorrow,
                        (ok, message) => { success = ok; notice = message; }, () => cancelled,
                        message => status.text = race.trackName + " - " + message,
                        reportProgress: fraction => progress.value = days + fraction, calendarLimit: tomorrow);
                    while (steps.MoveNext())
                    {
                        angle = (angle + 12f) % 360f;
                        wheel.style.rotate = new Rotate(new Angle(angle));
                        await Awaitable.NextFrameAsync(destroyCancellationToken);
                    }
                    if (!success) break;
                    checkpoint = null;
                }
                angle = (angle + 12f) % 360f;
                wheel.style.rotate = new Rotate(new Angle(angle));
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            }
        }
        catch (System.OperationCanceledException) { cancelled = true; }
        catch (System.Exception ex)
        {
            notice = "Could not advance the week. " + ex.Message;
            Debug.LogException(ex);
        }
        finally
        {
            if (checkpoint != null)
            {
                JsonUtility.FromJsonOverwrite(checkpoint, activeCareer);
                ApplyCareerCarModels(activeCareer);
                if (selectedEvent != null)
                    selectedEvent = activeCareer.schedule.races.Find(item => item.trackId == selectedEvent.trackId &&
                        item.date == selectedEvent.date);
            }
            overlay.RemoveFromHierarchy();
            garageScreen.SetEnabled(true);
        }
        if (this == null) return;
        RefreshAfterCareerAdvance();
        if (cancelled) notice = "Week advance stopped. Saved days were kept.";
        if (!string.IsNullOrEmpty(notice)) ShowCareerAdvanceNotice(notice);
        garageScreen.Q<Button>("toggleNextWeekButton").Focus();
    }

    private void AdvanceCareerDay(bool refresh = true)
    {
        if (activeCareer == null || !Career.TryReadDate(activeCareer.currentDate, out var date) ||
            date == System.DateTime.MaxValue.Date)
            return;

        if (ShowRequiredEmailTooltip())
        {
            RefreshHomeDashboard();
            return;
        }

        if (SendSeriesChangeOnNextDay(date.AddDays(1))) return;

        if (activeCareer.schedule.races.Count > 0 && activeCareer.schedule.races.All(item => item.completed))
        {
            var previousCareer = activeCareer;
            try
            {
                var ranking = SeasonSponsorRanking(activeCareer, activeCareer.schedule);
                var next = activeCareer.CopyForTransaction();
                next.previousSeasonRankingYear = next.schedule.season;
                next.previousSeasonRank = ranking.Rank; next.previousSeasonFieldSize = ranking.FieldSize;
                next.schedule = careerSetup.GenerateSeason(next, next.schedule.season + 1);
                next.completedSeasons = new List<SeasonSchedule>(); next.SetSeasonStartDate();
                ScenarioMail.SendSeasonStart(next);
                if (Career.TryReadDate(next.currentDate, out var seasonStart))
                    ScenarioMail.SendSolicitations(next, date, seasonStart);
                careerSetup.SaveProgress(next); ShowTeam(next);
                DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "schedulePage"));
            }
            catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
            { activeCareer = previousCareer; Debug.LogWarning("Could not start the next season. " + ex.Message); }
            return;
        }
        var race = DueRace(date);
        if (race != null)
        {
            garageScreen.Q<Label>("skipRaceMessage").text =
                $"Advance the date and miss the race at {race.trackName}? Your car will sit out, and employee payroll will still be deducted.";
            garageScreen.Q("skipRacePrompt").style.display = DisplayStyle.Flex;
            garageScreen.Q<Button>("cancelSkipRaceButton").Focus();
            return;
        }

        string previous = activeCareer.currentDate;
        int inboxCount = activeCareer.inbox?.Count ?? 0;
        var undoMerchandising = activeCareer.SetDate(date.AddDays(1));
        var undoRepairs = UpdateCareerRepairs();
        try
        {
            ScenarioMail.SendNewYear(activeCareer, date, date.AddDays(1));
            ScenarioMail.SendSolicitations(activeCareer, date, date.AddDays(1));
            SendSeasonSponsorshipIfDue(date.AddDays(1));
            CrewChiefMail.SendPreview(activeCareer, catalog, RaceCarBlockReason);
            careerSetup.SaveProgress(activeCareer);
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            undoRepairs?.Invoke();
            undoMerchandising?.Invoke();
            activeCareer.currentDate = previous;
            CrewChiefMail.UndoNewMessages(activeCareer, inboxCount);
            Debug.LogWarning("Could not save the next day. " + ex.Message);
        }
        if (refresh) RefreshAfterCareerAdvance();
    }

    private void RefreshAfterCareerAdvance()
    {
        RefreshCareerDate(refreshHome: false);
        RefreshTeamBalance();
        if (garageScreen.Q("financesPage").style.display == DisplayStyle.Flex)
            DisplayFinances();
        if (garageScreen.Q("shopPage").style.display == DisplayStyle.Flex)
            RefreshShopCarPicker();
        if (garageScreen.Q("employeesPage").style.display == DisplayStyle.Flex)
        {
            if (showingWorkInProgress) DisplayEmployeeWorkInProgress();
            else DisplayEmployees(activeCareer);
        }
        if (garageScreen.Q("schedulePage").style.display == DisplayStyle.Flex)
            RefreshSchedule();
        if (garageScreen.Q("carsPage").style.display == DisplayStyle.Flex)
            RefreshTeamCars();
        var mailPage = garageScreen.Q("mailPage");
        if (mailPage.style.display == DisplayStyle.Flex)
        {
            teamMail.Show(mailPage, activeCareer, settings.RestorePalette, DeleteSocialPosts,
                MarkMailRead, DeleteMail, RespondToScenario, SocialDriverPortrait, garageScreen);
            settings.RestorePalette();
        }
        // Rebuild Home after all daily repair, mail, and visible-page updates are finished.
        RefreshHomeDashboard();
    }

    private IVisualElementScheduledItem hideRequiredEmailTooltip;
    private const string RequiredEmailMessage = "Read required emails and respond to pending scenarios before continuing.";

    private bool ShowRequiredEmailTooltip()
    {
        if (!ScenarioMail.HasPending(activeCareer))
            return false;

        ShowCareerAdvanceNotice(RequiredEmailMessage);
        return true;
    }

    private void ShowCareerAdvanceNotice(string message)
    {
        var tooltip = garageScreen.Q<Label>("requiredEmailTooltip");
        tooltip.text = message;
        tooltip.style.display = DisplayStyle.Flex;
        hideRequiredEmailTooltip?.Pause();
        hideRequiredEmailTooltip = tooltip.schedule.Execute(() => tooltip.style.display = DisplayStyle.None)
            .StartingIn(4000);
    }

    private ScheduledRace DueRace(System.DateTime date)
    {
        var next = activeCareer?.schedule?.races?.FirstOrDefault(race => !race.completed);
        return Career.TryReadDate(next?.date, out var raceDate) && raceDate <= date ? next : null;
    }

    private void SendSeasonSponsorshipIfDue(System.DateTime date)
    {
        if (date.Year < activeCareer.schedule.season || ScenarioMail.HasSeasonSponsorship(activeCareer))
            return;
        var (rank, fieldSize) = PreviousSeasonSponsorRanking(activeCareer);
        ScenarioMail.SendSeasonSponsorship(activeCareer, rank, fieldSize);
    }

    private static (int Rank, int FieldSize) PreviousSeasonSponsorRanking(Career career)
    {
        if (career.previousSeasonRankingYear == career.schedule.season - 1)
            return (career.previousSeasonRank, career.previousSeasonFieldSize);
        var previous = career.completedSeasons?.Where(season => season.season < career.schedule.season)
            .OrderByDescending(season => season.season).FirstOrDefault();
        return SeasonSponsorRanking(career, previous);
    }

    private static (int Rank, int FieldSize) SeasonSponsorRanking(Career career, SeasonSchedule previous)
    {
        if (previous == null || career.cars.Count == 0) return (0, 0);
        var standings = GetStandings(career, previous);
        var best = standings.FirstOrDefault(entry => entry.Key.IsPlayer);
        int rank = best.Value > 0 ? standings.FindIndex(entry => entry.Value == best.Value) + 1 : standings.Count;
        return (rank, standings.Count);
    }

    private void CloseSkipRacePrompt()
    {
        garageScreen.Q("skipRacePrompt").style.display = DisplayStyle.None;
        garageScreen.Q<Button>("nextDayButton").Focus();
    }

    private void ConfirmSkipRace()
    {
        if (garageScreen.Q("skipRacePrompt").style.display != DisplayStyle.Flex ||
            !Career.TryReadDate(activeCareer.currentDate, out var date) || date == System.DateTime.MaxValue.Date)
            return;

        if (ScenarioMail.HasPending(activeCareer))
        {
            CloseSkipRacePrompt();
            ShowRequiredEmailTooltip();
            return;
        }

        var race = DueRace(date);
        if (race == null)
        {
            CloseSkipRacePrompt();
            return;
        }

        if (!TrySimulateEvent(race, date.AddDays(1), out string error))
        {
            garageScreen.Q<Label>("skipRaceMessage").text = error;
            return;
        }

        CloseSkipRacePrompt();
        RefreshCareerDate();
        RefreshTeamBalance();
        RefreshSchedule();
        if (garageScreen.Q("financesPage").style.display == DisplayStyle.Flex)
            DisplayFinances();
        if (garageScreen.Q("carsPage").style.display == DisplayStyle.Flex)
            RefreshTeamCars();
        settings?.RestorePalette();
    }

    private void RefreshCareerDate(bool refreshHome = true)
    {
        bool valid = Career.TryReadDate(activeCareer.currentDate, out var date);
        garageScreen.Q<Label>("teamDayOfWeek").text = valid ? date.ToString("dddd", CultureInfo.CurrentCulture) : string.Empty;
        garageScreen.Q<Label>("teamDate").text = valid ? date.ToString("d", CultureInfo.CurrentCulture) : string.Empty;
        var nextDay = garageScreen.Q<Button>("nextDayButton");
        nextDay.SetEnabled(valid && date < System.DateTime.MaxValue.Date);
        garageScreen.Q<Button>("nextWeekButton").SetEnabled(valid && date <= System.DateTime.MaxValue.Date.AddDays(-7));
        garageScreen.Q<Label>("requiredEmailTooltip").style.display = DisplayStyle.None;
        if (refreshHome) RefreshHomeDashboard();
    }

    private void RefreshEmployeeFooterBadge(Career career)
    {
        var button = garageScreen?.Q<Button>("employeesTab"); if (button == null) return;
        var badge = button.Q<Label>("employeeDriverRequiredBadge");
        if (badge == null)
        {
            badge = new Label("!") { name = "employeeDriverRequiredBadge", pickingMode = PickingMode.Ignore };
            badge.AddToClassList("employee-driver-required-badge"); button.hierarchy.Add(badge);
        }
        bool missing = career != null && !HasDriver(career);
        badge.style.display = missing ? DisplayStyle.Flex : DisplayStyle.None;
        button.tooltip = missing ? RaceDriverRequiredMessage : "Manage, hire, and assign employees and drivers.";
    }

    private void RefreshMailFooterBadge()
    {
        var button = garageScreen?.Q<Button>("mailTab");
        if (button == null) return;
        var badge = button.Q<Label>("mailResponseBadge");
        if (badge == null)
        {
            badge = new Label("!") { name = "mailResponseBadge", pickingMode = PickingMode.Ignore };
            badge.AddToClassList("mail-response-badge");
            button.hierarchy.Add(badge);
        }
        bool pending = activeCareer?.inbox?.Any(mail => mail != null && mail.BlocksAdvancement) == true;
        badge.style.display = pending ? DisplayStyle.Flex : DisplayStyle.None;
        button.tooltip = pending ? "Open Mail. An email requires reading or a response." : "Read team mail and respond to required messages.";
    }

    private void RefreshTeamHeader()
    {
        RefreshEmployeeFooterBadge(activeCareer);
        RefreshMailFooterBadge();
        garageScreen.Q<Label>("teamHeaderName").text = activeCareer.teamName;
        var teamLogo = garageScreen.Q<Image>("teamHeaderLogo");
        teamLogo.scaleMode = ScaleMode.ScaleToFit;
        teamLogo.image = SeriesSettingsStore.LoadArtwork(activeCareer.teamLogo);
        teamLogo.style.display = teamLogo.image == null ? DisplayStyle.None : DisplayStyle.Flex;
        garageScreen.Q("teamHeaderLogoPlaceholder").style.display =
            teamLogo.image == null ? DisplayStyle.Flex : DisplayStyle.None;
        garageScreen.Q<Label>("teamHeaderSeriesTitle").text = careerSetup.SeriesName(activeCareer);
        var logo = garageScreen.Q<Image>("teamHeaderSeriesLogo");
        logo.scaleMode = ScaleMode.ScaleToFit;
        logo.image = activeCareer.SeriesRules.Logo;
        logo.style.display = logo.image == null ? DisplayStyle.None : DisplayStyle.Flex;
        garageScreen.Q("teamHeaderSeriesPlaceholder").style.display =
            logo.image == null ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void RefreshTeamBalance()
    {
        garageScreen.Q<Label>("teamHeaderBalance").text = RaceFinances.Dollars(activeCareer.teamBalance);
    }

    private void ShowTitle()
    {
        largeCarPreviews.Dispose();
        RefreshLoadCareerButton();
        garageScreen.style.display = DisplayStyle.None;
        titleScreen.style.display = DisplayStyle.Flex;
        if (continueCareerButton.enabledSelf)
            continueCareerButton.Focus();
        else
            newCareerButton.Focus();
    }

    private void RefreshTeamCars()
    {
        var rows = garageScreen.Q<ScrollView>("teamCarRows");
        var status = garageScreen.Q<Label>("carsStatus");
        status.style.display = DisplayStyle.None;
        Vector2 scroll = rows.scrollOffset;
        rows.Clear();
        var sponsors = ActiveSponsorNames();
        foreach (var car in activeCareer.cars)
        {
            var thumbnail = largeCarPreviews.Get(car, sponsors, transparentBackground: true, lowerCamera: true);
            var card = TeamCarCard.Create(car, thumbnail, activeCareer.cars.Count > 1,
                () => ShowCarPaint(car), () => ConfirmCarSale(car), () =>
                {
                    shopCarPicker.SelectCar(car);
                    DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "shopPage"));
                    garageScreen.Q("shopCarPicker").Q<Button>()?.Focus();
                });
            card.userData = car; card.focusable = true;
            card.EnableInClassList("car-panel-selected", car == selectedCarsChassis);
            card.RegisterCallback<PointerDownEvent>(_ =>
            {
                selectedCarsChassis = car;
                foreach (var sibling in rows.Children())
                    sibling.EnableInClassList("car-panel-selected", sibling == card);
            });
            rows.Add(card);
        }
        rows.schedule.Execute(() => rows.scrollOffset = scroll);
        bool inventoryFull = activeCareer.cars.Count >= TeamCar.MaximumOwned;
        addTeamCarButton.style.display = DisplayStyle.Flex;
        addTeamCarButton.SetEnabled(!inventoryFull);
        addTeamCarButton.tooltip = inventoryFull
            ? $"Your team owns the maximum of {TeamCar.MaximumOwned} chassis. Sell a chassis before purchasing another."
            : "Browse used chassis or purchase a new chassis for your team.";
        settings?.RestorePalette();
    }

    private void ConfirmCarSale(TeamCar car)
    {
        if (activeCareer.cars.Count <= 1 || !activeCareer.cars.Contains(car)) return;
        long price = UsedCarListing.TradeInPrice(car, activeCareer.SeriesRules);
        string amount = RaceFinances.Dollars(price);
        var overlay = new VisualElement();
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement();
        dialog.AddToClassList("settings-confirmation-dialog");
        dialog.style.backgroundColor = (Color)new Color32(16, 21, 30, 255);
        var trim = new StyleColor(new Color32(0, 155, 221, 255));
        dialog.style.borderTopColor = dialog.style.borderBottomColor = dialog.style.borderLeftColor = dialog.style.borderRightColor = trim;
        dialog.Add(SettingsFormStyle.Label("Sell Chassis", "settings-group-heading"));
        dialog.Add(SettingsFormStyle.Label($"Sell chassis {car.chassisNumber} for {amount}?", "settings-note"));
        if (car.repairs?.Count > 0)
            dialog.Add(SettingsFormStyle.Label("The sale ends any repairs and upgrades in progress on this chassis.", "settings-note"));
        var error = SettingsFormStyle.Label("", "settings-validation-summary");
        error.style.display = DisplayStyle.None;
        dialog.Add(error);
        var actions = new VisualElement();
        actions.AddToClassList("settings-footer"); actions.style.justifyContent = Justify.FlexEnd;
        actions.style.marginTop = 6;
        actions.style.paddingTop = 6;
        var cancel = SettingsFormStyle.Button("Cancel", Close);
        cancel.tooltip = "Keep this chassis and return to Cars.";
        var sell = SettingsFormStyle.Button("Sell for " + amount, null, primary: true);
        sell.tooltip = "Confirm the sale and add the proceeds to your team's balance.";
        sell.clicked += () =>
        {
            sell.SetEnabled(false);
            string failure = SellCar(car, price);
            if (failure == null) Close();
            else
            {
                error.style.display = DisplayStyle.Flex;
                SettingsFormStyle.SetValidationMessage(error, failure, true);
                sell.SetEnabled(true);
            }
        };
        actions.Add(cancel); actions.Add(sell); dialog.Add(actions); overlay.Add(dialog);
        garageScreen.parent.Add(overlay); garageScreen.SetEnabled(false); cancel.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            Close(); evt.StopPropagation();
        });
        void Close()
        {
            overlay.RemoveFromHierarchy(); garageScreen.SetEnabled(true); garageTabs[2].Focus();
        }
    }

    private string SellCar(TeamCar car, long price)
    {
        var career = activeCareer;
        int index = career.cars.IndexOf(car);
        if (index < 0 || career.cars.Count <= 1)
            return "This chassis cannot be sold.";

        var assignedRaces = career.schedule.races
            .Where(race => !race.completed && !string.IsNullOrEmpty(race.carChassisNumber) &&
                race.carChassisNumber == car.chassisNumber)
            .Select(race => (Race: race, Number: race.carNumber)).ToArray();
        career.cars.RemoveAt(index);
        career.teamBalance += price;
        career.schedule.carSales += price;
        foreach (var assignment in assignedRaces)
        {
            assignment.Race.carChassisNumber = string.Empty;
            assignment.Race.carNumber = 0;
        }
        try
        {
            careerSetup.SaveProgress(career);
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            career.cars.Insert(index, car);
            career.teamBalance -= price;
            career.schedule.carSales -= price;
            foreach (var assignment in assignedRaces)
            {
                assignment.Race.carChassisNumber = car.chassisNumber;
                assignment.Race.carNumber = assignment.Number;
            }
            return "Could not save the sale. " + ex.Message;
        }

        RefreshTeamCars();
        RefreshTeamBalance();
        RefreshSchedule();
        var status = garageScreen.Q<Label>("carsStatus");
        status.text = $"Sold chassis {car.chassisNumber} for {RaceFinances.Dollars(price)}.";
        status.style.display = DisplayStyle.Flex;
        return null;
    }


    private void ShowRaceCarPicker()
    {
        if (selectedEvent == null || selectedEvent.completed)
            return;

        var track = catalog.Find(selectedEvent.trackId)?.Definition;
        var weights = TrackRatings.DisplayAttributes(track?.weights ?? new TrackWeights())
            .Where(attribute => attribute.Component.HasValue)
            .Select(attribute => (Component: attribute.Component.Value, Weight: attribute.Value))
            .ToArray();
        bool useTrackWeights = track != null && weights.Any(attribute => attribute.Weight > 0f);
        var assignedCar = AssignedEventCar(selectedEvent);
        var cars = activeCareer.cars
            .OrderByDescending(car => car == assignedCar)
            .ThenByDescending(car => car.chassisType == track?.TrackCategory)
            .ThenByDescending(car => weights.Sum(attribute =>
                (useTrackWeights ? attribute.Weight : 1f) * car.GetComponent(attribute.Component).EffectiveValue))
            .ThenByDescending(ChassisCondition)
            .ThenBy(car => car.Damage);

        string trackName = string.IsNullOrWhiteSpace(track?.name) ? selectedEvent.trackName : track.name;
        garageScreen.Q<Label>("carOptionsTitle").text = string.IsNullOrWhiteSpace(trackName)
            ? "Choose a Race Car" : $"Choose a Race Car for {trackName}";
        var rows = garageScreen.Q<ScrollView>("carOptionsRows");
        rows.Clear();
        rows.scrollOffset = Vector2.zero;
        var sponsors = ActiveSponsorNames();
        foreach (var car in cars)
        {
            var image = carThumbnails.Get(car, sponsors, transparentBackground: true, frontDriverSide: true);
            string reason = RaceCarBlockReason(car, selectedEvent);
            var row = CreateEventCarOption(car, image, reason, () =>
            {
                CloseCarOptions();
                AssignEventCar(car);
            });
            row.EnableInClassList("car-option-selected", car == assignedCar);
            rows.Add(row);
        }

        var overlay = garageScreen.Q("carOptionsOverlay");
        carOptionsUnderlayStates.Clear();
        foreach (var child in garageScreen.Children())
        {
            if (child == overlay) continue;
            carOptionsUnderlayStates[child] = child.enabledSelf;
            child.SetEnabled(false);
        }
        overlay.style.display = DisplayStyle.Flex;
        overlay.BringToFront();
        garageScreen.Q<Button>("carOptionsClose").Focus();
        settings?.RestorePalette();
    }

    private void CloseCarOptions()
    {
        garageScreen.Q("carOptionsOverlay").style.display = DisplayStyle.None;
        foreach (var state in carOptionsUnderlayStates)
            state.Key.SetEnabled(state.Value);
        carOptionsUnderlayStates.Clear();
        garageScreen.Q<Button>("eventCarPicker").Focus();
    }

    private static Button CreateEventCarOption(TeamCar car, Texture thumbnail, string reason, System.Action select)
    {
        string manufacturer = ManufacturerCatalog.Name(car.manufacturer);
        var row = new Button(select)
        {
            tooltip = reason ?? $"Select {manufacturer} {car.ChassisTypeName.ToLowerInvariant()} chassis {car.chassisNumber}."
        };
        PopulateEventCarCard(row, car, thumbnail, reason);
        row.SetEnabled(reason == null);
        return row;
    }

    private static void PopulateEventCarCard(VisualElement row, TeamCar car, Texture thumbnail, string reason)
    {
        string manufacturer = ManufacturerCatalog.Name(car.manufacturer);
        row.AddToClassList("car-option-row");
        var content = new VisualElement();
        content.AddToClassList("car-option-content");
        row.Add(content);

        var identity = new VisualElement();
        identity.AddToClassList("car-option-identity");
        content.Add(identity);
        var manufacturerBadge = new VisualElement { tooltip = manufacturer };
        manufacturerBadge.AddToClassList("car-option-manufacturer");
        identity.Add(manufacturerBadge);
        var logo = ManufacturerCatalog.Logo(car.manufacturer);
        if (logo != null)
        {
            var image = new Image { image = logo, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList("car-option-logo");
            manufacturerBadge.Add(image);
        }
        else
        {
            manufacturerBadge.Add(SettingsFormStyle.Label(manufacturer, "car-option-manufacturer-name"));
        }
        identity.Add(SettingsFormStyle.Label(car.ChassisTypeName, "car-option-type"));
        var preview = new Image { image = thumbnail, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
        preview.AddToClassList("car-option-image");
        identity.Add(preview);
        var chassisNumber = SettingsFormStyle.Label(
            string.IsNullOrWhiteSpace(car.chassisNumber) ? "Unassigned" : car.chassisNumber, "car-option-chassis");
        chassisNumber.tooltip = "Chassis number";
        identity.Add(chassisNumber);

        var attributes = new VisualElement();
        attributes.AddToClassList("car-option-attributes");
        content.Add(attributes);
        foreach (var component in CarComponentDisplay.Order)
        {
            var attribute = new VisualElement();
            attribute.AddToClassList("car-option-component");
            attribute.Add(ShopComponentPanel.ComponentIcon(component));
            attribute.Add(SettingsFormStyle.Label(CarComponentDisplay.Name(component), "car-option-component-name"));
            TeamCarCard.AddComponentLevel(attribute, car, component);
            float wear = car.GetComponent(component).Wear;
            TeamCarCard.AddComponentWear(attribute, wear, $"{wear:P0}");
            attributes.Add(attribute);
        }

        if (reason != null)
            row.Add(SettingsFormStyle.Label(reason, "car-option-unavailable"));
    }

    private void ShowCarPaint(TeamCar car)
    {
        CarPaintEditor.Open(garageScreen.parent, car, ActiveSponsorNames(), _ =>
        {
            try { careerSetup.SaveProgress(activeCareer); return null; }
            catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
            {
                return "Could not save paint scheme. " + ex.Message;
            }
        }, RefreshTeamCars);
    }

    private void OpenCarMaintenance(TeamCar car, CarComponent component)
    {
        maintenanceComponent = component; maintenanceEmployee = null;
        var overlay = garageScreen.Q("carMaintenancePage");
        maintenanceUnderlayStates.Clear();
        foreach (var child in garageScreen.Children())
        {
            if (child == overlay) continue;
            maintenanceUnderlayStates[child] = child.enabledSelf; child.SetEnabled(false);
        }
        DisplayCarMaintenance(car);
        overlay.style.display = DisplayStyle.Flex; overlay.BringToFront();
        garageScreen.Q<Button>("carMaintenanceBackButton").Focus();
    }

    private void CloseCarMaintenance()
    {
        garageScreen.Q("carMaintenancePage").style.display = DisplayStyle.None;
        foreach (var state in maintenanceUnderlayStates) state.Key.SetEnabled(state.Value);
        maintenanceUnderlayStates.Clear(); maintenanceComponent = null; maintenanceEmployee = null;
        RefreshShopCarPicker();
        garageScreen.Q("shopCarPicker").Q<Button>()?.Focus();
    }

    private void DisplayCarMaintenance(TeamCar car, string message = "")
    {
        if (!maintenanceComponent.HasValue) return;
        var component = maintenanceComponent.Value;
        garageScreen.Q<Label>("carMaintenanceTitle").text = $"{CarComponentDisplay.Name(component)} Repair";
        var content = garageScreen.Q("carMaintenanceComponents"); content.Clear();
        var status = garageScreen.Q<Label>("carMaintenanceStatus"); status.text = string.IsNullOrEmpty(message) ? " " : message;
        SettingsFormStyle.SetValidationMessage(status, status.text, message.StartsWith("Could not", System.StringComparison.Ordinal));
        bool validDate = Career.TryReadDate(activeCareer.currentDate, out var date);
        var repair = car.repairs?.Find(item => item.component == component);
        if (repair != null)
        {
            content.Add(SettingsFormStyle.Label("Assigned to " + repair.AssigneeDisplay, "settings-note"));
            content.Add(SettingsFormStyle.Label(validDate ? "Time remaining: " + ComponentRepair.FormatDuration(repair.RemainingMinutes(date)) :
                "Due: " + repair.completionDate, "settings-note"));
            var cancel = SettingsFormStyle.Button("Cancel Repair", () => CancelComponentRepair(car, repair));
            cancel.tooltip = "Cancel the assigned repair and keep the repair progress already completed.";
            cancel.SetEnabled(validDate); content.Add(cancel);
        }
        else if (car.ComponentWear(component) > 0f)
        {
            var employees = activeCareer.employees.Where(CanAssignRepair).OrderByDescending(employee => employee.RepairSkill(component)).ToList();
            if (maintenanceEmployee != null && !employees.Contains(maintenanceEmployee)) maintenanceEmployee = null;
            int cost = ComponentRepair.CostForWear(car.ComponentWear(component), activeCareer.SeriesRules.maximumComponentRepairCost);
            int minutes = maintenanceEmployee == null ? ComponentRepair.HoursForWear(car.ComponentWear(component)) * 60 :
                ComponentRepair.EstimateMinutes(car.ComponentWear(component), maintenanceEmployee, component, activeCareer.currentDate);
            content.Add(SettingsFormStyle.Label("Assign employee", "settings-note"));
            var picker = SettingsFormStyle.Button(maintenanceEmployee?.FullName ?? (employees.Count == 0 ? "No available employees" : "Select employee"),
                () => OpenRepairEmployeeSelection(car, component, employees));
            picker.name = "repairEmployeeSelect";
            picker.tooltip = "Choose an available mechanic or specialist. Skill and morale determine repair time.";
            picker.SetEnabled(employees.Count > 0); content.Add(picker);
            content.Add(SettingsFormStyle.Label("Repair cost: " + RaceFinances.Dollars(cost), "settings-note"));
            content.Add(SettingsFormStyle.Label("Duration: " + ComponentRepair.FormatDuration(minutes), "settings-note"));
            var start = SettingsFormStyle.Button("Start Repair", () =>
            {
                if (maintenanceEmployee != null && Career.TryReadDate(activeCareer.currentDate, out var current))
                    StartComponentRepair(car, component, maintenanceEmployee, current);
            }, primary: true);
            start.tooltip = "Pay for this repair and assign the selected employee.";
            start.SetEnabled(maintenanceEmployee != null && validDate && activeCareer.teamBalance >= cost &&
                date <= System.DateTime.MaxValue.Date.AddDays(-ComponentRepair.CareerDaysForMinutes(minutes)));
            content.Add(start);
            if (!activeCareer.HasAvailableComponentJobSlot)
                content.Add(SettingsFormStyle.ErrorSlot("The team is at its limit for active repairs and upgrades."));
            else if (employees.Count == 0) content.Add(SettingsFormStyle.ErrorSlot("No employees are available for this repair."));
            else if (activeCareer.teamBalance < cost) content.Add(SettingsFormStyle.ErrorSlot("The repair exceeds the team budget."));
        }
        else content.Add(SettingsFormStyle.Label("No repair is needed.", "settings-note"));
        settings?.RestorePalette();
    }

    private void OpenRepairEmployeeSelection(TeamCar car, CarComponent component, List<Employee> employees)
    {
        var maintenance = garageScreen.Q("carMaintenancePage");
        var overlay = new VisualElement(); SettingsFormStyle.Apply(overlay); overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement(); dialog.AddToClassList("settings-confirmation-dialog"); dialog.AddToClassList("used-car-filter-dialog");
        dialog.Add(SettingsFormStyle.Label("Assign Repair Employee", "settings-group-heading"));
        var list = new ScrollView { verticalScrollerVisibility = ScrollerVisibility.Hidden, horizontalScrollerVisibility = ScrollerVisibility.Hidden };
        list.style.maxHeight = 300;
        foreach (var employee in employees)
        {
            int minutes = ComponentRepair.EstimateMinutes(car.ComponentWear(component), employee, component, activeCareer.currentDate);
            var choice = SettingsFormStyle.Button(employee.FullName + " - " + employee.RoleName + "\nSkill " + employee.RepairSkill(component).ToString("F2") +
                " - " + ComponentRepair.FormatDuration(minutes), () => { maintenanceEmployee = employee; DisplayCarMaintenance(car); Close(); });
            choice.AddToClassList("recruitment-role-choice"); choice.style.whiteSpace = WhiteSpace.Normal;
            choice.EnableInClassList("settings-tab-current", maintenanceEmployee == employee);
            choice.tooltip = "Assign " + employee.FullName + " to this repair. Estimated duration: " + ComponentRepair.FormatDuration(minutes) + ".";
            list.Add(choice);
        }
        dialog.Add(list); var footer = new VisualElement(); footer.AddToClassList("settings-footer");
        var cancel = SettingsFormStyle.Button("Cancel", Close); cancel.tooltip = "Keep the current assignment selection.";
        footer.Add(cancel); dialog.Add(footer); overlay.Add(dialog); garageScreen.parent.Add(overlay);
        maintenance.SetEnabled(false); list.Q<Button>()?.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt => { if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); } });
        void Close() { overlay.RemoveFromHierarchy(); maintenance.SetEnabled(true); maintenance.Q<Button>("repairEmployeeSelect")?.Focus(); }
    }

    private void CancelComponentRepair(TeamCar car, ComponentRepair repair)
    {
        if (!Career.TryReadDate(activeCareer.currentDate, out var date))
            return;

        int index = car.repairs.IndexOf(repair);
        if (index < 0)
            return;

        float previousWear = car.ComponentWear(repair.component);
        float remaining = repair.RemainingFraction(date);
        car.ComponentWear(repair.component) = repair.isUpgrade ? previousWear : previousWear * remaining;
        car.repairs.RemoveAt(index);
        SaveMaintenance(car, () =>
        {
            car.ComponentWear(repair.component) = previousWear;
            car.repairs.Insert(index, repair);
        }, $"{repair.component} repair cancelled. Wear is now {car.ComponentWear(repair.component):P0}.");
    }

    private bool CanAssignRepair(Employee employee) =>
        activeCareer.HasAvailableComponentJobSlot && employee.arrest?.IsActiveOn(activeCareer.currentDate) != true &&
        (employee.role == EmployeeRole.GeneralMechanic ||
            employee.RoleName.Contains("Specialist", System.StringComparison.Ordinal)) &&
        !activeCareer.cars.Any(car => car.repairs?.Any(repair => repair.IsAssignedTo(employee)) == true);

    private void StartComponentRepair(TeamCar car, CarComponent component, Employee employee, System.DateTime date)
    {
        car.repairs ??= new List<ComponentRepair>();
        float wear = car.ComponentWear(component);
        int cost = ComponentRepair.CostForWear(wear, activeCareer.SeriesRules.maximumComponentRepairCost);
        if (cost == 0 || activeCareer.teamBalance < cost || car.repairs.Any(item => item.component == component) ||
            !activeCareer.employees.Contains(employee) || !CanAssignRepair(employee))
            return;

        int minutes = ComponentRepair.EstimateMinutes(wear, employee, component, activeCareer.currentDate);
        if (date > System.DateTime.MaxValue.Date.AddDays(-ComponentRepair.CareerDaysForMinutes(minutes)))
            return;
        var completionDay = date.AddDays(ComponentRepair.CareerDaysForMinutes(minutes));
        string previousAssigneeId = employee.repairAssigneeId;
        if (string.IsNullOrEmpty(previousAssigneeId))
            employee.repairAssigneeId = System.Guid.NewGuid().ToString("N");
        var repair = new ComponentRepair
        {
            component = component,
            employeeName = employee.FullName,
            employeeId = employee.repairAssigneeId,
            durationMinutes = minutes,
            cost = cost,
            completionDate = completionDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };
        car.repairs.Add(repair);
        activeCareer.teamBalance -= cost;
        activeCareer.schedule.componentRepairs += cost;
        SaveMaintenance(car, () =>
        {
            car.repairs.Remove(repair);
            employee.repairAssigneeId = previousAssigneeId;
            activeCareer.teamBalance += cost;
            activeCareer.schedule.componentRepairs -= cost;
        },
            $"{component} repair assigned to {employee.FullName} for {RaceFinances.Dollars(cost)}.");
        // SaveMaintenance removes the job again if saving fails; keep the dialog open in that case.
        if (car.repairs.Contains(repair) && garageScreen.Q("carMaintenancePage").style.display == DisplayStyle.Flex)
            CloseCarMaintenance();
    }

    private bool CanUpgradeComponent(TeamCar car, CarComponent component, System.DateTime date) =>
        date < System.DateTime.MaxValue.Date &&
        activeCareer.employees.Any(CanAssignRepair) &&
        car.ComponentLevel(component) < TeamCar.MaximumComponentLevel &&
        activeCareer.teamBalance >= activeCareer.SeriesRules.componentUpgradeCost &&
        car.repairs?.Any(item => item.component == component) != true &&
        (!car.TryGetNextUpgradeDate(component, out var nextUpgrade) || date >= nextUpgrade);

    private Employee UpgradeAssignee(CarComponent component) => activeCareer.employees.Where(CanAssignRepair)
        .OrderByDescending(person => person.RepairSkill(component)).FirstOrDefault();

    private int UpgradeMinutes(Employee employee) =>
        ComponentRepair.ApplyMoraleToMinutes(24, employee.moraleInitialized ? employee.EffectiveMorale(activeCareer.currentDate) : 1f);

    private void ConfirmComponentUpgrade(TeamCar car, CarComponent component)
    {
        if (!Career.TryReadDate(activeCareer.currentDate, out var date) || !CanUpgradeComponent(car, component, date)) return;
        int level = car.ComponentLevel(component);
        var employee = UpgradeAssignee(component);
        int minutes = UpgradeMinutes(employee);
        long cost = activeCareer.SeriesRules.componentUpgradeCost;
        var overlay = new VisualElement(); SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement(); dialog.AddToClassList("settings-confirmation-dialog");
        dialog.AddToClassList("component-upgrade-confirmation");
        dialog.Add(SettingsFormStyle.Label("Confirm Upgrade", "settings-group-heading"));
        dialog.Add(SettingsFormStyle.Label($"Upgrade {component} on chassis {car.chassisNumber} to level {level + 1} for {RaceFinances.Dollars(cost)}?", "settings-note"));
        dialog.Add(SettingsFormStyle.Label($"{employee.FullName} will take {ComponentRepair.FormatDuration(minutes)}.", "settings-note"));
        var error = SettingsFormStyle.ErrorSlot(null); dialog.Add(error);
        var actions = new VisualElement(); actions.AddToClassList("settings-footer"); actions.style.justifyContent = Justify.FlexEnd;
        var cancel = SettingsFormStyle.Button("Cancel", Close); cancel.tooltip = "Return to Shop without starting the upgrade.";
        var confirm = SettingsFormStyle.Button("Upgrade for " + RaceFinances.Dollars(cost), null, primary: true);
        confirm.tooltip = "Pay for this upgrade and assign the best available mechanic. The displayed duration includes morale.";
        confirm.clicked += () =>
        {
            if (!activeCareer.cars.Contains(car) || !Career.TryReadDate(activeCareer.currentDate, out var current) ||
                !CanUpgradeComponent(car, component, current) || car.ComponentLevel(component) != level ||
                activeCareer.SeriesRules.componentUpgradeCost != cost || UpgradeAssignee(component) != employee ||
                UpgradeMinutes(employee) != minutes ||
                current > System.DateTime.MaxValue.Date.AddDays(-ComponentRepair.CareerDaysForMinutes(minutes)))
            {
                int index = dialog.IndexOf(error); error.RemoveFromHierarchy();
                error = SettingsFormStyle.ErrorSlot("This upgrade is no longer available. Close and review the component again.");
                dialog.Insert(index, error); confirm.SetEnabled(false); return;
            }
            confirm.SetEnabled(false); Close(); UpgradeComponent(car, component);
        };
        actions.Add(cancel); actions.Add(confirm); dialog.Add(actions); overlay.Add(dialog);
        garageScreen.parent.Add(overlay); garageScreen.SetEnabled(false); cancel.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt => { if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); } });
        void Close()
        {
            overlay.RemoveFromHierarchy(); garageScreen.SetEnabled(true);
            garageScreen.Q("shopCarPicker").Q<Button>()?.Focus();
        }
    }

    private void UpgradeComponent(TeamCar car, CarComponent component)
    {
        if (!Career.TryReadDate(activeCareer.currentDate, out var date) || !CanUpgradeComponent(car, component, date))
            return;
        var employee = UpgradeAssignee(component);
        int minutes = UpgradeMinutes(employee);
        int days = ComponentRepair.CareerDaysForMinutes(minutes);
        if (date > System.DateTime.MaxValue.Date.AddDays(-days))
            return;
        string previousId = employee.repairAssigneeId;
        if (string.IsNullOrEmpty(previousId)) employee.repairAssigneeId = System.Guid.NewGuid().ToString("N");
        var job = new ComponentRepair
        {
            component = component, isUpgrade = true, targetLevel = car.ComponentLevel(component) + 1,
            employeeName = employee.FullName, employeeId = employee.repairAssigneeId,
            durationMinutes = minutes, completionDate = date.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };
        var previousUpgradeDays = (int[])car.componentUpgradeDays?.Clone();
        car.RecordComponentUpgrade(component, date);
        car.repairs ??= new List<ComponentRepair>();
        car.repairs.Add(job);
        long cost = activeCareer.SeriesRules.componentUpgradeCost;
        activeCareer.teamBalance -= cost;
        activeCareer.schedule.componentUpgrades += cost;
        SaveMaintenance(car, () =>
        {
            car.repairs.Remove(job);
            car.componentUpgradeDays = previousUpgradeDays;
            employee.repairAssigneeId = previousId;
            activeCareer.teamBalance += cost;
            activeCareer.schedule.componentUpgrades -= cost;
        }, $"{component} upgrade to level {job.targetLevel} started. Completes {job.completionDate}.");
    }

    private void SaveMaintenance(TeamCar car, System.Action undo, string message)
    {
        try
        {
            careerSetup.SaveProgress(activeCareer);
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            undo();
            message = "Could not save component maintenance. " + ex.Message;
        }
        RefreshTeamBalance();
        if (garageScreen.Q("carMaintenancePage").style.display == DisplayStyle.Flex)
            DisplayCarMaintenance(car, message);
        else
        {
            RefreshShopCarPicker();
            var status = garageScreen.Q<Label>("shopMaintenanceStatus");
            status.text = message;
            status.style.display = DisplayStyle.Flex;
            settings.RestorePalette();
        }
    }

    private System.Action UpdateCareerRepairs()
    {
        if (!Career.TryReadDate(activeCareer.currentDate, out var date))
            return null;

        var undoCompleted = CompleteDueRepairs(activeCareer.cars.Concat(activeCareer.rivalCars), date);
        var undoScheduled = ScheduleRivalRepairs(date);
        return () =>
        {
            undoScheduled();
            undoCompleted?.Invoke();
        };
    }

    private static System.Action CompleteDueRepairs(IEnumerable<TeamCar> cars, System.DateTime date)
    {
        var completed = new List<(TeamCar Car, ComponentRepair Repair, float Wear, int Level, int Index)>();
        foreach (var car in cars)
        {
            if (car.repairs == null)
                continue;
            for (int index = car.repairs.Count - 1; index >= 0; index--)
            {
                var repair = car.repairs[index];
                if (!Career.TryReadDate(repair.completionDate, out var due) || due > date)
                    continue;
                completed.Add((car, repair, car.ComponentWear(repair.component), car.ComponentLevel(repair.component), index));
                if (repair.isUpgrade)
                    car.ComponentLevel(repair.component) = Mathf.Clamp(repair.targetLevel, 1, TeamCar.MaximumComponentLevel);
                car.ComponentWear(repair.component) = 0;
                car.repairs.RemoveAt(index);
            }
        }

        if (completed.Count == 0)
            return null;

        return () =>
        {
            for (int i = completed.Count - 1; i >= 0; i--)
            {
                var (car, repair, wear, level, index) = completed[i];
                car.ComponentLevel(repair.component) = level;
                car.ComponentWear(repair.component) = wear;
                car.repairs.Insert(index, repair);
            }
        };
    }

    private System.Action ScheduleRivalRepairs(System.DateTime date)
    {
        var added = new List<(TeamCar Car, ComponentRepair Repair, Employee Employee, string PreviousId)>();
        var entries = TrackPreview.CreateTimingEntries(activeCareer.cars[0], activeCareer);
        foreach (var team in entries.Skip(1).Where(entry => entry.car != null)
            .GroupBy(entry => TrackPreview.RivalTeamForSlot(entry.car.number)))
        {
            var staff = activeCareer.rivalEmployees.Find(roster => roster.teamName == team.Key)?.employees;
            if (staff == null)
                continue;

            var cars = team.Select(entry => entry.car).ToArray();
            var currentRepairs = cars.Where(car => car.repairs != null).SelectMany(car => car.repairs).ToArray();
            int openJobs = activeCareer.SeriesRules.maximumConcurrentComponentJobs - currentRepairs.Length;
            var available = staff.Where(employee => !currentRepairs.Any(repair => repair.IsAssignedTo(employee))).ToList();
            var jobs = cars.SelectMany(car => TeamCar.Components.Select(component =>
                    (Car: car, Component: component, Wear: (float)car.ComponentWear(component))))
                .Where(job => job.Wear > 0 && job.Car.repairs?.Any(repair => repair.component == job.Component) != true)
                .OrderByDescending(job => job.Wear);

            foreach (var (car, component, wear) in jobs)
            {
                if (openJobs <= 0)
                    break;
                var specialist = component switch
                {
                    CarComponent.Engine => EmployeeRole.EngineSpecialist,
                    CarComponent.Transmission => EmployeeRole.TransmissionSpecialist,
                    CarComponent.Brakes => EmployeeRole.BrakeSpecialist,
                    CarComponent.Suspension => EmployeeRole.SuspensionSpecialist,
                    _ => EmployeeRole.BodySpecialist
                };
                var employee = available.Where(person => person.role == specialist || person.role == EmployeeRole.GeneralMechanic)
                    .OrderByDescending(person => person.role == specialist)
                    .ThenByDescending(person => person.RepairSkill(component))
                    .FirstOrDefault();
                if (employee == null)
                    continue;

                int minutes = ComponentRepair.EstimateMinutes(wear, employee, component);
                int days = ComponentRepair.CareerDaysForMinutes(minutes);
                if (date > System.DateTime.MaxValue.Date.AddDays(-days))
                    continue;

                string previousId = employee.repairAssigneeId;
                if (string.IsNullOrEmpty(previousId))
                    employee.repairAssigneeId = System.Guid.NewGuid().ToString("N");

                var repair = new ComponentRepair
                {
                    component = component,
                    employeeName = employee.FullName,
                    employeeId = employee.repairAssigneeId,
                    durationMinutes = minutes,
                    completionDate = date.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                };
                car.repairs ??= new List<ComponentRepair>();
                car.repairs.Add(repair);
                added.Add((car, repair, employee, previousId));
                available.Remove(employee);
                openJobs--;
            }
        }

        return () =>
        {
            foreach (var (car, repair, employee, previousId) in added)
            {
                car.repairs.Remove(repair);
                employee.repairAssigneeId = previousId;
            }
        };
    }

    private bool PrepareRivalCarsForEvent(ScheduledRace race, out string error)
    {
        error = null;
        if (!Career.TryReadDate(race.date, out var date))
            return true;

        var undo = CompleteDueRepairs(activeCareer.rivalCars, date);
        if (undo == null)
            return true;

        try
        {
            careerSetup.SaveProgress(activeCareer);
            return true;
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            undo();
            error = "Could not save rival repairs. " + ex.Message;
            return false;
        }
    }

    private void OpenCarMarket()
    {
        var career = activeCareer;
        RestoreUsedCarFilters();
        var teamCar = career.cars[0];
        newChassisDraft = new TeamCar
        {
            number = teamCar.number, manufacturer = chassisManufacturers.FirstOrDefault(),
            chassisType = ChassisType.IntermediateTrack, componentWearInitialized = true,
            primaryPaint = "#848482", secondaryPaint = "#848482",
            trimPaint = "#848482", paintScheme = teamCar.paintScheme,
            numberPaint = teamCar.numberPaint, numberFont = teamCar.numberFont,
            numberBold = teamCar.numberBold, numberItalic = teamCar.numberItalic,
            numberOutline = teamCar.numberOutline, numberDropShadow = teamCar.numberDropShadow,
            numberOutlinePaint = teamCar.numberOutlinePaint, showContingencyStickers = teamCar.showContingencyStickers,
            numberDropShadowPaint = teamCar.numberDropShadowPaint, playerRaceNumberText = teamCar.playerRaceNumberText
        };
        RestoreNewChassisConfiguration();
        newChassisDraft.Initialize(new System.Random());
        const int listingCount = 10;
        const int refreshDays = 7;
        var previousListings = career.usedCars ?? new List<UsedCarListing>();
        string previousDate = career.usedCarInventoryDate;
        bool dateKnown = Career.TryReadDate(career.currentDate, out var date);
        bool refresh = dateKnown &&
            (!Career.TryReadDate(previousDate, out var inventoryDate) || (date - inventoryDate).Days >= refreshDays);

        string message = null;
        career.usedCars = previousListings;
        if (refresh || previousListings.Count < listingCount || previousListings.Any(listing => !listing.componentLevelsAssigned || !listing.liveryAssigned))
        {
            var listings = refresh ? new List<UsedCarListing>() : previousListings.Select(listing => listing.componentLevelsAssigned && listing.liveryAssigned ? listing :
                JsonUtility.FromJson<UsedCarListing>(JsonUtility.ToJson(listing))).ToList();
            var random = new System.Random();
            foreach (var listing in listings)
            {
                listing.AssignComponentLevels(random, career.SeriesRules);
                listing.AssignLivery(random);
            }
            while (listings.Count < listingCount)
                listings.Add(UsedCarListing.Create(career.cars[0].number, random, career.SeriesRules));

            career.usedCars = listings;
            if (refresh)
                career.usedCarInventoryDate = career.currentDate;
            try
            {
                careerSetup.SaveProgress(career);
            }
            catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
            {
                career.usedCars = previousListings;
                career.usedCarInventoryDate = previousDate;
                message = "Could not save used car listings. " + ex.Message;
            }
        }

        var market = garageScreen.Q("carMarketPage");
        foreach (var child in garageScreen.Children())
            if (child != market) child.SetEnabled(false);
        market.style.display = DisplayStyle.Flex;
        market.BringToFront();
        SelectCarPurchaseTab(career.purchaseChassisUsedTab, save: false);
        RefreshCarMarket(message);
        garageScreen.Q<Button>("carMarketBackButton").Focus();
    }

    private void SelectCarPurchaseTab(bool used, bool save = true)
    {
        if (save && activeCareer.purchaseChassisUsedTab != used)
        {
            bool previous = activeCareer.purchaseChassisUsedTab;
            activeCareer.purchaseChassisUsedTab = used;
            try { careerSetup.SaveProgress(activeCareer); }
            catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
            {
                activeCareer.purchaseChassisUsedTab = previous;
                RefreshCarMarket("Could not save the Purchase Chassis tab selection. " + ex.Message);
                return;
            }
        }
        garageScreen.Q("carPurchaseNewPanel").style.display = used ? DisplayStyle.None : DisplayStyle.Flex;
        garageScreen.Q("carPurchaseUsedPanel").style.display = used ? DisplayStyle.Flex : DisplayStyle.None;
        garageScreen.Q<Button>("carPurchaseNewTab").EnableInClassList("settings-tab-current", !used);
        garageScreen.Q<Button>("carPurchaseUsedTab").EnableInClassList("settings-tab-current", used);
    }

    private void RestoreNewChassisConfiguration()
    {
        var configuration = activeCareer.newChassisConfiguration;
        newManufacturerSelected = configuration != null && (!configuration.selectionStateRecorded || configuration.manufacturerSelected);
        newChassisTypeSelected = configuration != null && (!configuration.selectionStateRecorded || configuration.chassisTypeSelected);
        if (configuration == null) return;
        newChassisDraft.manufacturer = chassisManufacturers.Contains(configuration.manufacturer)
            ? configuration.manufacturer : chassisManufacturers.FirstOrDefault();
        newChassisDraft.chassisType = System.Enum.IsDefined(typeof(ChassisType), configuration.chassisType)
            ? configuration.chassisType : ChassisType.IntermediateTrack;
        for (int i = 0; i < TeamCar.Components.Length; i++)
            newChassisDraft.ComponentLevel(TeamCar.Components[i]) = configuration.componentLevels != null && i < configuration.componentLevels.Length
                ? Mathf.Clamp(configuration.componentLevels[i], 1, TeamCar.MaximumComponentLevel) : 1;
    }

    private void SaveNewChassisConfiguration()
    {
        var previous = activeCareer.newChassisConfiguration;
        activeCareer.newChassisConfiguration = new NewChassisConfiguration
        {
            manufacturer = newChassisDraft.manufacturer, chassisType = newChassisDraft.chassisType,
            selectionStateRecorded = true, manufacturerSelected = newManufacturerSelected, chassisTypeSelected = newChassisTypeSelected,
            componentLevels = TeamCar.Components.Select(component => newChassisDraft.ComponentLevel(component)).ToArray()
        };
        try { careerSetup.SaveProgress(activeCareer); }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            activeCareer.newChassisConfiguration = previous;
            if (previous == null)
            {
                newManufacturerSelected = newChassisTypeSelected = false;
                newChassisDraft.manufacturer = chassisManufacturers.FirstOrDefault();
                newChassisDraft.chassisType = ChassisType.IntermediateTrack;
                foreach (var component in TeamCar.Components) newChassisDraft.ComponentLevel(component) = 1;
            }
            else RestoreNewChassisConfiguration();
            RefreshCarMarket("Could not save new chassis selections. " + ex.Message);
        }
    }

    private long NewChassisTotal() => activeCareer.SeriesRules.newChassisCost +
        TeamCar.Components.Sum(component => (long)(newChassisDraft.ComponentLevel(component) - 1) * activeCareer.SeriesRules.componentUpgradeCost);

    private void RefreshNewChassisPanel()
    {
        if (newChassisDraft == null) return;
        var panel = garageScreen.Q("carPurchaseNewPanel"); panel.Clear();
        panel.Add(SettingsFormStyle.Label("New Chassis", "team-home-heading"));
        var body = new VisualElement(); body.AddToClassList("new-chassis-body");
        var preview = new VisualElement(); preview.AddToClassList("new-chassis-preview-column");
        newChassisDraft.modelResource = activeCareer.SeriesRules.ModelFor(newChassisDraft.manufacturer);
        var image = new Image { image = largeCarPreviews.Get(newChassisDraft, System.Array.Empty<string>(),
            cacheScope: "new-chassis-purchase", transparentBackground: true), scaleMode = ScaleMode.ScaleToFit };
        image.AddToClassList("new-chassis-preview"); preview.Add(image);
        var manufacturer = SettingsFormStyle.Button(newManufacturerSelected ? ManufacturerCatalog.Name(newChassisDraft.manufacturer) : "Select manufacturer", () =>
            OpenNewChassisChoice("Choose Manufacturer", chassisManufacturers.Select(ManufacturerCatalog.Name).ToArray(), index =>
            { newChassisDraft.manufacturer = chassisManufacturers[index]; newManufacturerSelected = true; SaveNewChassisConfiguration(); RefreshNewChassisPanel(); }));
        manufacturer.tooltip = "Choose a manufacturer available in your series."; preview.Add(manufacturer);
        var type = SettingsFormStyle.Button(newChassisTypeSelected ? newChassisDraft.ChassisTypeName : "Select Chassis Type", () =>
            OpenNewChassisChoice("Choose Chassis Type", NewChassisTypes.Select(TeamCar.DisplayChassisType).ToArray(), index =>
            { newChassisDraft.chassisType = NewChassisTypes[index]; newChassisTypeSelected = true; SaveNewChassisConfiguration(); RefreshNewChassisPanel(); }));
        type.tooltip = "Choose which track type this chassis is built for."; preview.Add(type);
        body.Add(preview);
        var components = new VisualElement(); components.AddToClassList("new-chassis-components");
        var componentHeading = new VisualElement(); componentHeading.AddToClassList("new-chassis-component-heading");
        componentHeading.Add(SettingsFormStyle.Label("Components", "settings-group-heading"));
        var reset = SettingsFormStyle.Button("Reset", () =>
        {
            foreach (var component in TeamCar.Components) newChassisDraft.ComponentLevel(component) = 1;
            SaveNewChassisConfiguration();
            RefreshNewChassisPanel();
        });
        reset.tooltip = "Reset all component levels to 1 and recalculate the total price.";
        reset.SetEnabled(TeamCar.Components.Any(component => newChassisDraft.ComponentLevel(component) > 1));
        components.Add(componentHeading);
        foreach (var component in CarComponentDisplay.Order)
        {
            string componentName = CarComponentDisplay.Name(component);
            var row = new VisualElement(); row.AddToClassList("new-chassis-component-row");
            var iconSlot = new VisualElement { tooltip = componentName };
            iconSlot.AddToClassList("home-component-icon-slot");
            var icon = ShopComponentPanel.ComponentIcon(component); icon.pickingMode = PickingMode.Ignore;
            iconSlot.Add(icon); row.Add(iconSlot);
            var levelBar = new VisualElement { tooltip = componentName + " level: " + newChassisDraft.ComponentLevel(component) + "/" + TeamCar.MaximumComponentLevel };
            levelBar.AddToClassList("new-chassis-level-bar");
            TeamCarCard.AddComponentLevel(levelBar, newChassisDraft, component); row.Add(levelBar);
            int level = newChassisDraft.ComponentLevel(component);
            var minus = SettingsFormStyle.Button("-", () => { newChassisDraft.ComponentLevel(component)--; SaveNewChassisConfiguration(); RefreshNewChassisPanel(); });
            minus.tooltip = "Decrease " + componentName + " level and purchase price."; minus.SetEnabled(level > 1);
            minus.AddToClassList("new-chassis-level-button"); row.Add(minus);
            row.Add(SettingsFormStyle.Label("Level " + level, "new-chassis-level"));
            var plus = SettingsFormStyle.Button("+", () => { newChassisDraft.ComponentLevel(component)++; SaveNewChassisConfiguration(); RefreshNewChassisPanel(); });
            plus.tooltip = "Increase " + componentName + " level for " + RaceFinances.Dollars(activeCareer.SeriesRules.componentUpgradeCost) + ".";
            plus.SetEnabled(level < TeamCar.MaximumComponentLevel); plus.AddToClassList("new-chassis-level-button"); row.Add(plus);
            long upgrade = (level - 1L) * activeCareer.SeriesRules.componentUpgradeCost;
            var upgradePrice = new TextField
            {
                value = RaceFinances.Dollars(upgrade), isReadOnly = true,
                tooltip = componentName + " upgrade cost above the included level 1 component."
            };
            SettingsFormStyle.StyleField(upgradePrice);
            upgradePrice.AddToClassList("new-chassis-upgrade-price");
            row.Add(upgradePrice);
            components.Add(row);
        }
        var footer = new VisualElement(); footer.AddToClassList("new-chassis-total-row");
        footer.style.alignSelf = Align.Stretch;
        footer.style.alignItems = Align.FlexEnd;
        footer.style.flexGrow = 0;
        footer.style.flexShrink = 0;
        var totalField = new TextField()
        {
            value = RaceFinances.Dollars(NewChassisTotal()), isReadOnly = true,
            tooltip = "Total purchase price, including the chassis and selected component upgrades."
        };
        SettingsFormStyle.StyleField(totalField);
        totalField.AddToClassList("new-chassis-total-field");
        // Keep the total in the same column container as the component price fields.
        var totalPriceRow = new VisualElement();
        totalPriceRow.style.flexDirection = FlexDirection.Row;
        totalPriceRow.style.justifyContent = Justify.FlexEnd;
        totalPriceRow.style.alignSelf = Align.Stretch;
        totalPriceRow.style.flexShrink = 0;
        totalField.style.width = 120;
        totalField.style.minWidth = 120;
        totalField.style.maxWidth = 120;
        totalField.style.marginLeft = totalField.style.marginRight = 0;
        totalField.style.flexGrow = 0;
        totalPriceRow.Add(totalField); footer.Add(totalPriceRow);
        var buy = SettingsFormStyle.Button("Buy", () =>
        {
            var car = JsonUtility.FromJson<TeamCar>(JsonUtility.ToJson(newChassisDraft));
            ConfirmCarPurchase(car, NewChassisTotal());
        }, primary: true);
        buy.AddToClassList("car-purchase-buy-button"); buy.SetEnabled(newManufacturerSelected && newChassisTypeSelected && CanBuyCar(NewChassisTotal()));
        buy.tooltip = "Review and confirm this chassis purchase with the selected component levels.";
        var actions = new VisualElement(); actions.AddToClassList("new-chassis-purchase-actions");
        reset.AddToClassList("car-purchase-buy-button");
        actions.Add(reset); actions.Add(buy); footer.Add(actions);
        long overBudget = NewChassisTotal() - activeCareer.teamBalance;
        var budgetError = SettingsFormStyle.ErrorSlot(overBudget > 0
            ? "The cost exceeds the team budget by " + RaceFinances.Dollars(overBudget) + "." : null);
        budgetError.AddToClassList("new-chassis-budget-error");
        footer.Add(budgetError);
        components.Add(footer); body.Add(components); panel.Add(body);
    }

    private void OpenNewChassisChoice(string title, string[] choices, System.Action<int> selected)
    {
        var market = garageScreen.Q("carMarketPage");
        var overlay = new VisualElement(); SettingsFormStyle.Apply(overlay); overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement(); dialog.AddToClassList("settings-confirmation-dialog"); dialog.AddToClassList("used-car-filter-dialog");
        dialog.Add(SettingsFormStyle.Label(title, "settings-group-heading"));
        for (int i = 0; i < choices.Length; i++)
        {
            int index = i;
            var row = SettingsFormStyle.Button(choices[i], () => { selected(index); Close(); });
            row.tooltip = "Select " + choices[i] + "."; dialog.Add(row);
        }
        var footer = new VisualElement(); footer.AddToClassList("settings-footer");
        var cancel = SettingsFormStyle.Button("Cancel", Close); cancel.tooltip = "Keep the current selection.";
        footer.Add(cancel); dialog.Add(footer); overlay.Add(dialog); garageScreen.parent.Add(overlay);
        market.SetEnabled(false); dialog.Q<Button>()?.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt => { if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); } });
        void Close() { overlay.RemoveFromHierarchy(); market.SetEnabled(true); }
    }

    private void OpenUsedCarSort()
    {
        var market = garageScreen.Q("carMarketPage");
        var overlay = new VisualElement(); SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement(); dialog.AddToClassList("settings-confirmation-dialog");
        dialog.AddToClassList("used-car-filter-dialog");
        dialog.Add(SettingsFormStyle.Label("Sort Used Chassis", "settings-group-heading"));
        for (int i = 0; i < UsedCarSortLabels.Length; i++)
        {
            int selection = i;
            var row = SettingsFormStyle.Button(UsedCarSortLabels[i], () =>
            { usedCarSort = selection; if (SaveUsedCarFilters()) { RefreshCarMarket(); Close(); } });
            row.EnableInClassList("settings-tab-current", i == usedCarSort);
            row.tooltip = i < 2 ? "Order chassis by their purchase price." :
                "Order chassis by average remaining component condition. Higher condition means less wear.";
            dialog.Add(row);
        }
        var footer = new VisualElement(); footer.AddToClassList("settings-footer");
        var cancel = SettingsFormStyle.Button("Cancel", Close); cancel.tooltip = "Keep the current sort order.";
        footer.Add(cancel); dialog.Add(footer); overlay.Add(dialog);
        garageScreen.parent.Add(overlay); market.SetEnabled(false); dialog.Q<Button>()?.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        { if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); } });
        void Close()
        {
            overlay.RemoveFromHierarchy(); market.SetEnabled(true);
            garageScreen.Q<Button>("usedCarSortButton").Focus();
        }
    }

    private static double ChassisCondition(TeamCar car) =>
        TeamCar.Components.Average(component => 1d - Mathf.Clamp01(car.ComponentWear(component)));

    private void RestoreUsedCarFilters()
    {
        usedCarSort = Mathf.Clamp(activeCareer.usedCarSortOrder, 0, UsedCarSortLabels.Length - 1);
        usedManufacturerFilter = ManufacturerCatalog.ParseSavedFilter(activeCareer.usedCarManufacturerFilter);
        usedTypeFilter = System.Enum.TryParse<ChassisType>(activeCareer.usedCarTypeFilter, out var type) &&
            System.Enum.IsDefined(typeof(ChassisType), type) ? type : (ChassisType?)null;
        usedMaxPriceFilter = long.TryParse(activeCareer.usedCarMaxPriceFilter, NumberStyles.Integer, CultureInfo.InvariantCulture, out var price) && price >= 0
            ? price : (long?)null;
    }

    private bool SaveUsedCarFilters()
    {
        var career = activeCareer;
        string previousManufacturer = career.usedCarManufacturerFilter;
        string previousType = career.usedCarTypeFilter;
        string previousPrice = career.usedCarMaxPriceFilter;
        int previousSort = career.usedCarSortOrder;
        career.usedCarSortOrder = usedCarSort;
        career.usedCarManufacturerFilter = usedManufacturerFilter?.ToString();
        career.usedCarTypeFilter = usedTypeFilter?.ToString();
        career.usedCarMaxPriceFilter = usedMaxPriceFilter?.ToString(CultureInfo.InvariantCulture);
        try { careerSetup.SaveProgress(career); return true; }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            career.usedCarManufacturerFilter = previousManufacturer;
            career.usedCarTypeFilter = previousType;
            career.usedCarMaxPriceFilter = previousPrice;
            career.usedCarSortOrder = previousSort;
            RestoreUsedCarFilters();
            RefreshCarMarket("Could not save used chassis preferences. " + ex.Message);
            return false;
        }
    }

    private void ClearUsedCarFilters()
    {
        usedManufacturerFilter = null; usedTypeFilter = null; usedMaxPriceFilter = null;
        if (SaveUsedCarFilters()) RefreshCarMarket();
    }

    private void OpenUsedCarFilters()
    {
        var market = garageScreen.Q("carMarketPage");
        var overlay = new VisualElement(); SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement(); dialog.AddToClassList("settings-confirmation-dialog");
        dialog.AddToClassList("used-car-filter-dialog");
        dialog.Add(SettingsFormStyle.Label("Filter Used Chassis", "settings-group-heading"));
        var manufacturer = usedManufacturerFilter;
        var type = usedTypeFilter;
        var manufacturerButton = SettingsFormStyle.Button("", null);
        var typeButton = SettingsFormStyle.Button("", null);
        manufacturerButton.tooltip = "Limit used chassis to one manufacturer, or show all manufacturers.";
        typeButton.tooltip = "Limit used chassis to one chassis type, or show all types.";
        dialog.Add(SettingsFormStyle.Label("Manufacturer", "settings-note")); dialog.Add(manufacturerButton);
        dialog.Add(SettingsFormStyle.Label("Car type", "settings-note")); dialog.Add(typeButton);
        var price = new TextField("Maximum price") { value = usedMaxPriceFilter?.ToString(CultureInfo.InvariantCulture) ?? "" };
        SettingsFormStyle.StyleField(price); price.tooltip = "Maximum purchase price. Leave blank for no price limit.";
        dialog.Add(price); var error = SettingsFormStyle.InlineError(price);
        bool attempted = false;
        bool Valid()
        {
            bool valid = string.IsNullOrWhiteSpace(price.value) ||
                (long.TryParse(price.value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount) && amount >= 0);
            error(attempted && !valid ? "Enter a non-negative whole price, or leave blank." : null);
            return valid;
        }
        void UpdateLabels()
        {
            manufacturerButton.text = manufacturer.HasValue ? ManufacturerCatalog.Name(manufacturer.Value) : "All manufacturers";
            typeButton.text = type.HasValue ? TeamCar.DisplayChassisType(type.Value) : "All car types";
        }
        manufacturerButton.clicked += () => Choose("Manufacturer", new[] { "All manufacturers" }.Concat(chassisManufacturers.Select(ManufacturerCatalog.Name)).ToArray(), index =>
        { manufacturer = index == 0 ? (int?)null : chassisManufacturers[index - 1]; UpdateLabels(); });
        typeButton.clicked += () => Choose("Car type", new[] { "All car types" }.Concat(NewChassisTypes.Select(TeamCar.DisplayChassisType)).ToArray(), index =>
        { type = index == 0 ? (ChassisType?)null : NewChassisTypes[index - 1]; UpdateLabels(); });
        var actions = new VisualElement(); actions.AddToClassList("settings-footer");
        var clear = SettingsFormStyle.Button("Clear Filters", () =>
        { manufacturer = null; type = null; price.value = ""; UpdateLabels(); ClearUsedCarFilters(); });
        clear.tooltip = "Remove all active manufacturer, car type, and price filters.";
        var cancel = SettingsFormStyle.Button("Cancel", Close); cancel.tooltip = "Close without applying filter edits.";
        var apply = SettingsFormStyle.Button("Apply", () =>
        {
            attempted = true; if (!Valid()) return;
            usedManufacturerFilter = manufacturer; usedTypeFilter = type;
            usedMaxPriceFilter = string.IsNullOrWhiteSpace(price.value) ? (long?)null : long.Parse(price.value, CultureInfo.InvariantCulture);
            if (SaveUsedCarFilters()) { RefreshCarMarket(); Close(); }
        });
        apply.tooltip = "Show used chassis matching these filters.";
        price.RegisterValueChangedCallback(_ => { if (attempted) Valid(); });
        actions.Add(clear); actions.Add(cancel); actions.Add(apply); dialog.Add(actions);
        overlay.Add(dialog); garageScreen.parent.Add(overlay); market.SetEnabled(false);
        UpdateLabels(); manufacturerButton.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt => { if (evt.keyCode == KeyCode.Escape) { Close(); evt.StopPropagation(); } });
        void Close() { overlay.RemoveFromHierarchy(); market.SetEnabled(true); garageScreen.Q<Button>("usedCarFilterButton").Focus(); }
        void Choose(string title, string[] choices, System.Action<int> selected)
        {
            var picker = new VisualElement(); SettingsFormStyle.Apply(picker); picker.AddToClassList("settings-confirmation-overlay");
            var panel = new VisualElement(); panel.AddToClassList("settings-confirmation-dialog"); panel.AddToClassList("used-car-filter-dialog");
            panel.Add(SettingsFormStyle.Label(title, "settings-group-heading"));
            for (int i = 0; i < choices.Length; i++)
            {
                int index = i;
                var row = SettingsFormStyle.Button(choices[i], () => { selected(index); Done(); });
                row.tooltip = "Select " + choices[i] + "."; panel.Add(row);
            }
            var back = SettingsFormStyle.Button("Cancel", Done); back.tooltip = "Keep the current filter selection.";
            var footer = new VisualElement(); footer.AddToClassList("settings-footer"); footer.Add(back); panel.Add(footer);
            picker.Add(panel); garageScreen.parent.Add(picker); dialog.SetEnabled(false); panel.Q<Button>()?.Focus();
            picker.RegisterCallback<KeyDownEvent>(evt => { if (evt.keyCode == KeyCode.Escape) { Done(); evt.StopPropagation(); } });
            void Done() { picker.RemoveFromHierarchy(); dialog.SetEnabled(true); manufacturerButton.Focus(); }
        }
    }

    private void CloseCarMarket()
    {
        garageScreen.Q("carMarketPage").style.display = DisplayStyle.None;
        foreach (var child in garageScreen.Children()) child.SetEnabled(true);
        int carsPage = System.Array.FindIndex(garagePages, page => page.name == "carsPage");
        DisplayGaragePage(carsPage);
        garageTabs[carsPage].Focus();
    }

    private void RefreshCarMarket(string message = null)
    {
        var career = activeCareer;
        var status = garageScreen.Q<Label>("carMarketStatus");
        status.text = message ?? (career.cars.Count >= TeamCar.MaximumOwned ? "Your car inventory is full." : string.Empty);
        status.style.display = string.IsNullOrEmpty(status.text) ? DisplayStyle.None : DisplayStyle.Flex;
        RefreshNewChassisPanel();
        var listings = garageScreen.Q<ScrollView>("usedCarListings");
        listings.Clear();
        if (career.usedCars.Count == 0)
            AddResultsMessage(listings, "No used cars available.");
        var filtered = career.usedCars.Where(listing =>
            (!usedManufacturerFilter.HasValue || listing.car.manufacturer == usedManufacturerFilter.Value) &&
            (!usedTypeFilter.HasValue || listing.car.chassisType == usedTypeFilter.Value) &&
            (!usedMaxPriceFilter.HasValue || listing.price <= usedMaxPriceFilter.Value)).ToList();
        switch (usedCarSort)
        {
            case 1: filtered = filtered.OrderByDescending(listing => listing.price).ToList(); break;
            case 2: filtered = filtered.OrderByDescending(listing => ChassisCondition(listing.car)).ThenBy(listing => listing.price).ToList(); break;
            case 3: filtered = filtered.OrderBy(listing => ChassisCondition(listing.car)).ThenBy(listing => listing.price).ToList(); break;
            default: filtered = filtered.OrderBy(listing => listing.price).ToList(); break;
        }
        garageScreen.Q<Button>("usedCarSortButton").text = UsedCarSortLabels[usedCarSort];
        garageScreen.Q<Label>("carPurchaseBudget").text = "Budget: " + RaceFinances.Dollars(career.teamBalance);
        var descriptions = new List<string>();
        if (usedManufacturerFilter.HasValue) descriptions.Add(ManufacturerCatalog.Name(usedManufacturerFilter.Value));
        if (usedTypeFilter.HasValue) descriptions.Add(TeamCar.DisplayChassisType(usedTypeFilter.Value));
        if (usedMaxPriceFilter.HasValue) descriptions.Add("Up to " + RaceFinances.Dollars(usedMaxPriceFilter.Value));
        garageScreen.Q<Label>("usedCarFilterSummary").text = descriptions.Count == 0 ? "All chassis" : string.Join(" | ", descriptions);
        garageScreen.Q<Button>("usedCarClearFilterButton").SetEnabled(descriptions.Count > 0);
        if (filtered.Count == 0 && career.usedCars.Count > 0) AddResultsMessage(listings, "No chassis match these filters.");
        foreach (var listing in filtered)
        {
            var car = listing.car;
            car.modelResource = career.SeriesRules.ModelFor(car.manufacturer);
            var item = new VisualElement(); item.AddToClassList("used-chassis-item");
            var identity = new VisualElement(); identity.AddToClassList("used-chassis-identity");
            identity.Add(SettingsFormStyle.Label($"Chassis {car.chassisNumber ?? "Unassigned"}", "used-chassis-title"));
            var image = new Image
            {
                image = carThumbnails.Get(car, System.Array.Empty<string>(), transparentBackground: true),
                scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore
            };
            image.AddToClassList("used-chassis-image"); identity.Add(image);
            identity.Add(SettingsFormStyle.Label($"{ManufacturerCatalog.Name(car.manufacturer)} - {car.ChassisTypeName}", "used-chassis-specs"));
            var buy = SettingsFormStyle.Button("Buy " + RaceFinances.Dollars(listing.price),
                () => ConfirmCarPurchase(listing.car, listing.price, listing));
            buy.AddToClassList("car-purchase-buy-button");
            buy.tooltip = "Purchase this chassis with the displayed component levels and wear.";
            buy.SetEnabled(CanBuyCar(listing.price)); identity.Add(buy);
            item.Add(identity);
            var ratings = new VisualElement(); ratings.AddToClassList("used-chassis-ratings");
            TeamCarCard.AddComponentRatings(ratings, car, useIcons: true);
            item.Add(ratings);
            bool affordable = listing.price <= career.teamBalance;
            item.EnableInClassList("used-chassis-unaffordable", !affordable);
            item.SetEnabled(affordable);
            listings.Add(item);
        }
        settings?.RestorePalette();
    }

    private bool CanBuyCar(long price) =>
        activeCareer.cars.Count < TeamCar.MaximumOwned && activeCareer.teamBalance >= price;

    private void ConfirmCarPurchase(TeamCar car, long price, UsedCarListing listing = null)
    {
        if (!CanBuyCar(price) || (listing != null && !activeCareer.usedCars.Contains(listing))) return;
        var market = garageScreen.Q("carMarketPage");
        var overlay = new VisualElement();
        SettingsFormStyle.Apply(overlay); overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement(); dialog.AddToClassList("settings-confirmation-dialog");
        dialog.AddToClassList("chassis-purchase-confirmation");
        dialog.style.backgroundColor = (Color)new Color32(16, 21, 30, 255);
        var trim = new StyleColor(new Color32(0, 155, 221, 255));
        dialog.style.borderTopColor = dialog.style.borderBottomColor = dialog.style.borderLeftColor = dialog.style.borderRightColor = trim;
        dialog.Add(SettingsFormStyle.Label("Confirm Chassis Purchase", "settings-group-heading"));
        var actions = new VisualElement(); actions.AddToClassList("settings-footer"); actions.style.justifyContent = Justify.FlexEnd;
        var cancel = SettingsFormStyle.Button("Cancel", Close);
        cancel.tooltip = "Return to available chassis without buying.";
        var confirm = SettingsFormStyle.Button("Buy " + RaceFinances.Dollars(price), null, primary: true);
        confirm.tooltip = "Confirm the purchase at the displayed price.";
        confirm.clicked += () =>
        {
            confirm.SetEnabled(false);
            Close();
            PurchaseCar(car, price, listing);
        };
        actions.Add(cancel); actions.Add(confirm); dialog.Add(actions); overlay.Add(dialog);
        garageScreen.parent.Add(overlay); market.SetEnabled(false); cancel.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            Close(); evt.StopPropagation();
        });
        void Close()
        {
            overlay.RemoveFromHierarchy(); market.SetEnabled(true);
            garageScreen.Q<Button>("carMarketBackButton").Focus();
        }
    }

    private void PurchaseCar(TeamCar car, long price, UsedCarListing listing = null)
    {
        var career = activeCareer;
        int listingIndex = listing == null ? -1 : career.usedCars.IndexOf(listing);
        if (!CanBuyCar(price) || (listing != null && listingIndex < 0))
            return;

        var previousConfiguration = career.newChassisConfiguration;
        if (listing == null && previousConfiguration != null)
        {
            career.newChassisConfiguration = new NewChassisConfiguration
            {
                manufacturer = previousConfiguration.manufacturer,
                chassisType = previousConfiguration.chassisType,
                selectionStateRecorded = previousConfiguration.selectionStateRecorded,
                manufacturerSelected = previousConfiguration.manufacturerSelected,
                chassisTypeSelected = previousConfiguration.chassisTypeSelected,
                componentLevels = TeamCar.Components.Select(_ => 1).ToArray()
            };
        }
        int previousNumber = car.number;
        string previousNumberText = car.playerRaceNumberText;
        car.number = career.cars[0].number;
        car.playerRaceNumberText = career.cars[0].playerRaceNumberText;
        career.teamBalance -= price;
        career.schedule.carPurchases += price;
        career.cars.Add(car);
        if (listingIndex >= 0)
            career.usedCars.RemoveAt(listingIndex);
        try
        {
            careerSetup.SaveProgress(career);
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            career.newChassisConfiguration = previousConfiguration;
            career.teamBalance += price;
            career.schedule.carPurchases -= price;
            career.cars.Remove(car);
            car.number = previousNumber;
            car.playerRaceNumberText = previousNumberText;
            if (listingIndex >= 0)
                career.usedCars.Insert(listingIndex, listing);
            RefreshCarMarket("Could not save the purchase. " + ex.Message);
            return;
        }

        if (listing == null && newChassisDraft != null)
            foreach (var component in TeamCar.Components) newChassisDraft.ComponentLevel(component) = 1;
        car.modelResource = career.SeriesRules.ModelFor(car.manufacturer);
        RefreshTeamBalance();
        RefreshTeamCars();
        RefreshSchedule();
        selectedCarsChassis = car;
        CloseCarMarket();
        var rows = garageScreen.Q<ScrollView>("teamCarRows");
        var purchasedCard = rows.Children().FirstOrDefault(card => ReferenceEquals(card.userData, car));
        if (purchasedCard != null)
            rows.schedule.Execute(() => { rows.ScrollTo(purchasedCard); purchasedCard.Focus(); });
    }

    private ScheduledRace NextScheduleEvent => activeCareer?.schedule?.races?.FirstOrDefault(race => !race.completed);

    private ScheduledRace RefreshScheduleHeader(bool selectNext)
    {
        var races = activeCareer.schedule.races;
        var next = NextScheduleEvent;
        garageScreen.Q<Label>("teamHeaderTrack").text = next == null ? "No upcoming race" : next.trackName;
        garageScreen.Q<Label>("teamHeaderRaceDate").text = next == null ? string.Empty : RaceDate(next);
        if (selectNext || selectedEvent == null || races == null || !races.Contains(selectedEvent))
            selectedEvent = next ?? races?.LastOrDefault();
        return next;
    }

    private void RefreshSchedule(bool selectNext = false)
    {
        var schedule = activeCareer.schedule;
        var races = schedule.races;
        var next = RefreshScheduleHeader(selectNext);
        var nextTrack = next == null ? null : catalog.Find(next.trackId)?.Definition;
        string trackType = nextTrack switch
        {
            null => string.Empty,
            { majorStyle: "Road" } => " (Road Course)",
            { restrictorPlate: true } => " (Restrictor Plate)",
            { lengthMiles: < 1f } => " (Short Track)",
            _ => " (Intermediate)"
        };
        string trackWithType = next == null ? string.Empty : next.trackName + trackType;
        garageScreen.Q<Label>("seasonLabel").text = $"{schedule.season} season";
        var rows = garageScreen.Q<ScrollView>("scheduleRows");
        Vector2 scroll = rows.scrollOffset;
        VisualElement rowToReveal = null;
        rows.Clear();
        if (races != null)
        {
            foreach (var race in races)
            {
                var row = ScheduleButton($"{RaceDate(race)}  /  {race.trackName}", race == selectedEvent, () =>
                {
                    selectedEvent = race;
                    RefreshSchedule();
                });
                row.EnableInClassList("schedule-race-completed", race.completed);
                rows.Add(row);
                if (selectNext && race == next)
                    rowToReveal = row;
            }
        }
        if (rowToReveal != null)
        {
            RevealScheduleRow(rows, rowToReveal);
        }
        else
        {
            rows.schedule.Execute(() => rows.scrollOffset = scroll);
        }

        DisplayTeamStandings(schedule);
        RefreshHomeDashboard();
        var chosenCar = EventCar(selectedEvent);
        var assignedCar = AssignedEventCar(selectedEvent);
        var carPicker = garageScreen.Q<Button>("eventCarPicker");
        carPicker.style.display = selectedEvent != null && !selectedEvent.completed ? DisplayStyle.Flex : DisplayStyle.None;
        carPicker.text = assignedCar == null ? "Choose Race Car" : "Change Race Car";

        var carPreview = garageScreen.Q("scheduleSelectedCar");
        carPreview.Clear();
        carPreview.style.display = assignedCar == null ? DisplayStyle.None : DisplayStyle.Flex;
        if (assignedCar != null)
        {
            var thumbnail = carThumbnails.Get(assignedCar, ActiveSponsorNames(), transparentBackground: true, frontDriverSide: true);
            var card = new VisualElement();
            string reason = selectedEvent.completed ? null : RaceCarBlockReason(assignedCar, selectedEvent);
            PopulateEventCarCard(card, assignedCar, thumbnail, reason);
            card.AddToClassList("car-option-selected");
            carPreview.Add(card);
        }

        var eventTrack = selectedEvent == null ? null : catalog.Find(selectedEvent.trackId);
        bool available = eventTrack != null;
        scheduleTestSessionButton.SetEnabled(available && !simulatingScheduleEvent && TestSessionCar(selectedEvent) != null);
        DisplayTrackRatings(garageScreen.Q("scheduleTrackRatings"), eventTrack?.Definition.weights, tireWearFirst: true);
        scheduleTrackOutline.SetTrack(eventTrack?.Definition);
        bool eventCompleted = selectedEvent?.completed == true;
        bool isNextEvent = next != null && selectedEvent == next;
        bool canFieldDriver = CanFieldDriver(activeCareer);
        startRaceButton.text = eventCompleted ? "View Results" : "Go To Event";
        bool canStartNextEvent = isNextEvent && available && canFieldDriver && !simulatingScheduleEvent;
        bool canRunEvent = canStartNextEvent && chosenCar != null;
        bool canResume = canStartNextEvent &&
            selectedEvent?.sessions?.Any(session => session.Completed) == true && EventGarageCar(selectedEvent) != null;
        startRaceButton.SetEnabled(eventCompleted || canRunEvent || canResume);
        simulateEventButton.SetEnabled(canRunEvent);
        garageScreen.Q<Button>("simulateSeasonButton").SetEnabled(next != null && canFieldDriver && !simulatingScheduleEvent);
        simulateEventButton.tooltip = !isNextEvent ? "Select the next scheduled event to simulate it."
            : canFieldDriver ? "Simulate the selected race event." : DriverEntryMessage(activeCareer);
        startRaceButton.tooltip = eventCompleted ? "View this event's recorded results."
            : !isNextEvent ? "Select the next scheduled event to open it."
            : canFieldDriver ? "Go to the selected race event." : DriverEntryMessage(activeCareer);
        var trackName = garageScreen.Q<Label>("scheduleTrackName");
        trackName.text = selectedEvent?.trackName ?? string.Empty;
        trackName.style.display = selectedEvent == null ? DisplayStyle.None : DisplayStyle.Flex;
        var details = garageScreen.Q<Label>("scheduleStatus");
        if (selectedEvent == null)
        {
            details.text = "No scheduled races available.";
        }
        else
        {
            string status = selectedEvent.completed ? "Completed" : !available ? "Track definition unavailable"
                : !HasDriver(activeCareer) ? "No driver assigned" : DriverInCustody(activeCareer) ? "Driver unavailable"
                : isNextEvent ? null : "Upcoming";
            details.text = $"{RaceDate(selectedEvent)}\n{selectedEvent.EffectiveRaceLaps} laps";
            if (status != null)
                details.text += $"  /  {status}";
            if (selectedEvent.completed)
                details.text += "\n" + (selectedEvent.playerSkipped ? "Team skipped this race" : chosenCar?.ChassisDisplayName ?? "Car not recorded");
            if (!eventCompleted && !canFieldDriver)
                details.text += "\n" + DriverEntryMessage(activeCareer);
            if (!eventCompleted && chosenCar == null)
                details.text += "\nChoose a race-ready chassis from the race car list.";
        }
        settings?.RestorePalette();
    }

    private void RevealScheduleRow(ScrollView rows, VisualElement row)
    {
        var page = garageScreen.Q("schedulePage");
        IVisualElementScheduledItem reveal = null;
        reveal = rows.schedule.Execute(() =>
        {
            if (row.parent != rows || page.style.display == DisplayStyle.None)
            {
                reveal.Pause();
                return;
            }

            // Use the row's position in the unscrolled content. Its panel bounds
            // can still reflect the previous scroll offset while the tab opens.
            float viewportHeight = rows.contentViewport.layout.height;
            float contentHeight = rows.contentContainer.layout.height;
            Rect rowLayout = row.layout;
            if (!(viewportHeight > 0f && rowLayout.height > 0f && contentHeight >= rowLayout.yMax))
                return;

            float offset = rows.scrollOffset.y;
            if (rowLayout.yMin < offset || rowLayout.yMax > offset + viewportHeight)
            {
                float target = Mathf.Max(0f, rowLayout.center.y - viewportHeight * 0.5f);
                float maximum = Mathf.Max(0f, contentHeight - viewportHeight);
                target = Mathf.Min(target, maximum);
                if (!(rows.verticalScroller.highValue >= target - 0.5f))
                    return;

                rows.scrollOffset = new Vector2(rows.scrollOffset.x, target);
                if (Mathf.Abs(rows.scrollOffset.y - target) > 0.5f)
                    return;
            }
            reveal.Pause();
        }).Every(16).ForDuration(2000);
    }

    private void DisplayTeamStandings(SeasonSchedule schedule)
    {
        garageScreen.Q<Label>("teamStandingsHeading").text = "Driver Points";
        garageScreen.Q<Label>("standingsSeasonHeading").text = $"{schedule.season} {activeCareer.seriesName} Standings";
        var roster = TrackPreview.CreateTimingEntries(activeCareer.cars[0], activeCareer);
        var tables = ChampionshipStandings.Calculate(schedule, roster, activeCareer.SeriesRules.ManufacturerChoices);
        Show("teamStandingsRows", "driverStandingsColumns", tables.drivers, "Driver", true);
        Show("manufacturerStandingsRows", "manufacturerStandingsColumns", tables.manufacturers, "Manufacturer", false);
        Show("ownerStandingsRows", "ownerStandingsColumns", tables.owners, "Team", true);
        void Show(string listName, string headerName, List<ChampionshipStandings.Row> entries, string nameHeading, bool number)
        {
            var rows = garageScreen.Q<ScrollView>(listName); var scroll = rows.scrollOffset; rows.Clear();
            var header = garageScreen.Q(headerName); header.Clear();
            bool driverStats = listName == "teamStandingsRows";
            AddStandingsRow(header, "Pos", number ? "Car #" : "", nameHeading, "Points", false, "Wins",
                driverStats ? "Top 5" : null, driverStats ? "Top 10" : null);
            if (!number) header.Q(className: "standings-car-number").style.display = DisplayStyle.None;
            int rank = 1;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (i > 0 && entry.points != entries[i - 1].points) rank = i + 1;
                var row = AddStandingsRow(rows, rank.ToString(), number ? entry.numberText : "", entry.name,
                    entry.points == 0 ? "-" : entry.points.ToString(), entry.player, entry.wins.ToString(),
                    driverStats ? entry.top5.ToString() : null, driverStats ? entry.top10.ToString() : null);
                var carNumber = row.Q<Label>(className: "standings-car-number");
                if (!number) carNumber.style.display = DisplayStyle.None;
                else if (roster.FirstOrDefault(result => result.carNumber == entry.number && result.playerEntry == entry.player)?.car is TeamCar car)
                    CarNumberFonts.Apply(carNumber, car.PaintStyle);
                row.tooltip = entry.name + (number ? " - Car #" + entry.numberText : "") + ": " + entry.points + " points, " + entry.wins + " wins";
            }
            rows.schedule.Execute(() => rows.scrollOffset = scroll);
        }
    }

    private static List<KeyValuePair<(int Number, string Team, bool IsPlayer), long>> GetStandings(Career career,
        SeasonSchedule schedule)
    {
        string playerTeam = career.teamName;
        var roster = TrackPreview.CreateTimingEntries(career.cars[0], career);
        var rivalNumbers = roster.Skip(1).ToDictionary(car => car.ownerEntryId, car => car.carNumber);
        var totals = roster.Skip(1).ToDictionary(car => (Number: car.carNumber, Team: car.teamName, IsPlayer: false), _ => 0L);
        foreach (var car in career.cars)
            totals[(car.number, playerTeam, true)] = 0;

        if (schedule.races != null)
        {
            foreach (var race in schedule.races.Where(race => race.completed))
            {
                var results = race.sessions?.Find(session => session.kind == RaceSessionKind.Race)?.results;
                if (results == null)
                    continue;

                foreach (var result in results)
                {
                    bool isPlayer = race.IsPlayerResult(result);
                    int number = result.carNumber;
                    if (!isPlayer)
                    {
                        if (!string.IsNullOrEmpty(result.ownerEntryId) && rivalNumbers.TryGetValue(result.ownerEntryId, out int rivalNumber))
                            number = rivalNumber;
                        else if (roster.Skip(1).FirstOrDefault(entry => entry.teamName == result.teamName &&
                            (entry.driverName == result.driverName || entry.driver?.OriginalName == result.driverName)) is SessionCarResult rival)
                            number = rival.carNumber;
                    }

                    var car = (Number: number, Team: isPlayer ? playerTeam : result.teamName, IsPlayer: isPlayer);
                    if (car.Number > 0 && !string.IsNullOrWhiteSpace(car.Team))
                        totals[car] = (totals.TryGetValue(car, out long points) ? points : 0) + result.pointsEarned;
                }
            }
        }

        return totals.OrderByDescending(car => car.Value)
            .ThenBy(car => car.Key.Number).ThenBy(car => car.Key.Team, System.StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static VisualElement AddStandingsRow(VisualElement rows, string position, string carNumber, string team, string points,
        bool player, string wins = null, string top5 = null, string top10 = null)
    {
        var row = new VisualElement();
        row.AddToClassList("results-grid-row");
        row.AddToClassList("standings-row");
        row.EnableInClassList("standings-player", player);
        AddCell(position, "standings-position");
        AddCell(carNumber, "standings-car-number");
        AddCell(team, "results-grid-name");
        if (wins != null) AddCell(wins, "standings-wins");
        if (top5 != null) AddCell(top5, "standings-top-five");
        if (top10 != null) AddCell(top10, "standings-top-ten");
        AddCell(points, "standings-points");
        rows.Add(row);
        return row;

        void AddCell(string text, string column)
        {
            var cell = new Label(text);
            cell.AddToClassList("garage-detail");
            cell.AddToClassList("results-grid-cell");
            cell.AddToClassList(column);
            row.Add(cell);
        }
    }

    internal static void DisplayTrackRatings(VisualElement chart, TrackWeights weights, bool tireWearFirst = false)
    {
        chart.Clear();
        chart.style.display = weights == null ? DisplayStyle.None : DisplayStyle.Flex;
        if (weights == null)
            return;

        var attributes = TrackRatings.DisplayAttributes(weights);
        if (tireWearFirst)
            attributes = attributes.OrderBy(attribute => attribute.Component.HasValue);
        foreach (var (title, value, component) in attributes)
            AddRatingBar(chart, title, value, component);
    }

    private static void AddRatingBar(VisualElement chart, string title, float value, CarComponent? component)
    {
        string help = component.HasValue
            ? $"{title}: {value:F2} out of 1.00. Higher values mean this attribute matters more at this track."
            : $"{title}: {value:F2} out of 1.00. Higher values mean higher tire wear at this track.";
        var column = new VisualElement { tooltip = help };
        column.AddToClassList("rating-column");
        var number = new Label(value.ToString("F2"));
        number.AddToClassList("garage-detail");
        number.AddToClassList("rating-label");
        column.Add(number);
        var well = new VisualElement { tooltip = help };
        well.AddToClassList("rating-well");
        var bar = new VisualElement { tooltip = help };
        bar.AddToClassList("rating-fill");
        bar.style.height = Length.Percent(value * 100f);
        ComponentWearGradient.Apply(bar, value, vertical: true);
        well.Add(bar);
        column.Add(well);
        var icon = TrackAttributeIcon(component);
        icon.tooltip = help;
        icon.AddToClassList("track-attribute-icon");
        column.Add(icon);
        chart.Add(column);
    }

    internal static VisualElement TrackAttributeIcon(CarComponent? component) =>
        component.HasValue ? ShopComponentPanel.ComponentIcon(component.Value) : TrackIndicatorIcon(tireWear: true);

    private static VisualElement TrackIndicatorIcon(bool tireWear, float size = 40f)
    {
        var icon = new VisualElement();
        Color32 color = tireWear ? new Color32(228, 235, 242, 255) : new Color32(85, 196, 239, 255);
        icon.style.color = new StyleColor(color);
        icon.generateVisualContent += context =>
        {
            var painter = context.painter2D;
            painter.strokeColor = icon.resolvedStyle.color;
            float scale = size / 40f;
            painter.lineWidth = 2 * scale;
            painter.BeginPath();
            if (tireWear)
            {
                Circle(20, 20, 17); Circle(20, 20, 12); Circle(20, 20, 4);
                for (int i = 0; i < 5; i++)
                {
                    float angle = i * Mathf.PI * 2 / 5;
                    Line(20 + Mathf.Cos(angle) * 5, 20 + Mathf.Sin(angle) * 5,
                        20 + Mathf.Cos(angle) * 12, 20 + Mathf.Sin(angle) * 12);
                }
            }
            else
            {
                Line(3, 28, 9, 20); Line(9, 20, 16, 26); Line(16, 26, 23, 13);
                Line(23, 13, 31, 22); Line(31, 22, 37, 17);
            }
            painter.Stroke();
            void Circle(float x, float y, float radius)
            {
                painter.MoveTo(new Vector2(x + radius, y) * scale);
                painter.Arc(new Vector2(x, y) * scale, radius * scale, Angle.Degrees(0), Angle.Degrees(360));
            }
            void Line(float x1, float y1, float x2, float y2)
            {
                painter.MoveTo(new Vector2(x1, y1) * scale); painter.LineTo(new Vector2(x2, y2) * scale);
            }
        };
        return icon;
    }

    private static bool CanEnterRace(TeamCar car, ScheduledRace race)
    {
        if (race == null || race.completed)
            return true;
        return RaceCarBlockReason(car, race) == null;
    }

    private static string RaceCarBlockReason(TeamCar car, ScheduledRace race)
    {
        if (car.HasRaceBlockingWear)
            return "Component wear at 95% or higher";

        bool repairing = car.repairs?.Any(repair =>
            !Career.TryReadDate(race.date, out var raceDate) ||
            !Career.TryReadDate(repair.completionDate, out var due) || due > raceDate) == true;
        return repairing ? "Repair due after race day" : null;
    }

    private TeamCar EventCar(ScheduledRace race)
    {
        var car = EventGarageCar(race);
        return car != null && CanEnterRace(car, race) ? car : null;
    }

    private TeamCar AssignedEventCar(ScheduledRace race)
    {
        if (race == null)
            return null;
        if (!string.IsNullOrEmpty(race.carChassisNumber))
            return activeCareer.cars.Find(item => item.chassisNumber == race.carChassisNumber);
        return race.carNumber > 0 ? activeCareer.cars.Find(item => item.number == race.carNumber) : null;
    }

    private TeamCar EventGarageCar(ScheduledRace race)
    {
        var car = AssignedEventCar(race);
        return race == null || race.completed ? car : car ?? activeCareer.cars.FirstOrDefault();
    }

    private void AssignEventCar(TeamCar car)
    {
        if (selectedEvent == null || selectedEvent.completed || !CanEnterRace(car, selectedEvent) ||
            AssignedEventCar(selectedEvent) == car)
            return;
        int previous = selectedEvent.carNumber;
        string previousChassis = selectedEvent.carChassisNumber;
        selectedEvent.carNumber = car.number;
        selectedEvent.carChassisNumber = car.chassisNumber;
        try
        {
            careerSetup.SaveProgress(activeCareer);
            RefreshSchedule();
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            selectedEvent.carNumber = previous;
            selectedEvent.carChassisNumber = previousChassis;
            RefreshSchedule();
            garageScreen.Q<Label>("scheduleStatus").text = "Could not save the car selection. " + ex.Message;
        }
    }

    private TeamCar TestSessionCar(ScheduledRace race) =>
        race == null ? null : EventGarageCar(race) ?? activeCareer.cars.FirstOrDefault();

    private void StartSelectedTestSession()
    {
        var race = selectedEvent;
        if (race == null || activeCareer == null || simulatingScheduleEvent)
            return;

        var track = catalog.Find(race.trackId);
        var enteredCar = TestSessionCar(race);
        if (track == null || enteredCar == null)
            return;

        string unavailable = TestRaceUnavailableReason(track.Definition);

        var overlay = new VisualElement { name = "scheduleTestSessionDialog" };
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = CareerSetup.CreateDialog(overlay, "Test Session");
        dialog.style.width = 420;
        dialog.Add(SettingsFormStyle.Label(track.Definition.name, "settings-note"));
        if (unavailable != null)
            dialog.Add(SettingsFormStyle.Label(unavailable, "settings-note"));

        var actions = new VisualElement();
        actions.AddToClassList("settings-footer");
        actions.style.flexWrap = Wrap.Wrap;
        actions.style.borderTopColor = (Color)new Color32(0, 155, 221, 255);
        var practice = SettingsFormStyle.Button("Start Practice", () => Start(RaceSessionKind.Practice), primary: true);
        practice.tooltip = "Drive the selected track in a solo practice with your assigned car.";
        var testRace = SettingsFormStyle.Button("Start Test Race", () => Start(RaceSessionKind.Race));
        testRace.tooltip = unavailable ?? $"Race your assigned car at {track.Definition.name} with a randomized starting grid.";
        testRace.SetEnabled(unavailable == null);
        var cancel = SettingsFormStyle.Button("Cancel", Close);
        cancel.tooltip = "Return to the schedule without starting a session.";
        actions.Add(practice);
        actions.Add(testRace);
        actions.Add(cancel);
        dialog.Add(actions);
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape)
                return;
            Close();
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);
        garageScreen.SetEnabled(false);
        garageScreen.parent.Add(overlay);
        practice.Focus();

        void Close()
        {
            overlay.RemoveFromHierarchy();
            garageScreen.SetEnabled(true);
            scheduleTestSessionButton.Focus();
        }

        void Start(RaceSessionKind kind)
        {
            Close();
            StartScheduleTestSession(track, enteredCar, kind);
        }
    }

    private void StartScheduleTestSession(TrackCatalog.Entry track, TeamCar enteredCar, RaceSessionKind kind)
    {
        // Session wear, setup changes, and results belong to the test copy.
        var car = JsonUtility.FromJson<TeamCar>(JsonUtility.ToJson(enteredCar));
        var testCareer = new Career
        {
            teamName = activeCareer.teamName,
            seriesId = activeCareer.seriesId,
            engineSupplier = activeCareer.engineSupplier,
            primaryTeamColor = activeCareer.primaryTeamColor,
            secondaryTeamColor = activeCareer.secondaryTeamColor,
            teamBalance = activeCareer.teamBalance,
            cars = new List<TeamCar> { car },
            drivers = new List<Driver> { CreateTestDriver(track.Definition.id) }
        };
        if (kind == RaceSessionKind.Race)
        {
            testCareer.rivalCars = activeCareer.rivalCars?.Select(rival =>
                JsonUtility.FromJson<TeamCar>(JsonUtility.ToJson(rival))).ToList()
                ?? new List<TeamCar>();
            testCareer.rivalEmployees = activeCareer.rivalEmployees?.Select(team =>
                JsonUtility.FromJson<TeamEmployees>(JsonUtility.ToJson(team))).ToList();
            if (testCareer.rivalCars.Count < TrackPreview.CarCount - 1)
                testCareer.InitializeCars(new System.Random(track.Definition.id));
        }
        BeginTestSession(track, testCareer, car, kind, fromSchedule: true);
    }

    private static string RaceDate(ScheduledRace race) =>
        System.DateTime.TryParseExact(race.date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed.ToString("ddd, MMM d, yyyy") : race.date;

    private static Button ScheduleButton(string title, bool selected, System.Action action)
    {
        var button = new Button(action) { text = title };
        button.AddToClassList("nav-button");
        button.AddToClassList("schedule-choice");
        button.AddToClassList("settings-button");
        button.tooltip = "Select " + title + ".";
        button.EnableInClassList("nav-button-selected", selected);
        return button;
    }

    private void OpenSelectedEvent()
    {
        var race = selectedEvent;
        if (race == null)
            return;
        if (race.completed)
        {
            int resultsPage = System.Array.FindIndex(garagePages, page => page.name == "resultsPage");
            DisplayGaragePage(resultsPage, race);
            return;
        }

        if (race != NextScheduleEvent || simulatingScheduleEvent || ShowRequiredEmailTooltip())
            return;

        var track = catalog.Find(race.trackId);
        var car = EventGarageCar(race);
        bool started = race.sessions?.Any(session => session.Completed) == true;
        if (!CanFieldDriver(activeCareer) || car == null || (!started && !CanEnterRace(car, race)) || track == null)
            return;

        PrepareEventSessions(race, track.Definition);
        activeRace = race;
        garageScreen.style.display = DisplayStyle.None;
        raceEventView.Screen.style.display = DisplayStyle.Flex;
        OpenEventGarageView(race, track.Definition, car, ActiveSponsorNames());
    }

    private Career EventServiceCareer => developmentPractice ? developmentPracticeCareer : activeCareer;

    private void OpenEventGarageView(ScheduledRace race, TrackDefinition track, TeamCar car, string[] sponsors)
    {
        raceEventView.SimulateGarageLaps = SimulateGarageRun;
        raceEventView.CanSimulateGarageLaps = CanSimulateGarageRun;
        raceEventView.Open(race, track, car, largeCarPreviews.Get(car, sponsors, track: track),
            () => EventServiceCareer.teamBalance,
            () => ServiceEventCondition(race, car, changeTires: true),
            () => ServiceEventCondition(race, car, changeTires: false),
            (name, setup) => SaveTrackSetup(car, track.id, name, setup),
            () => largeCarPreviews.Get(car, sponsors, overhead: true, track: track),
            () => ReadEventCondition(race, car), CanServiceInGarage, developmentPractice, EventServiceCareer);
    }

    private string SaveTrackSetup(TeamCar car, int trackId, string name, Setup setup)
    {
        if (activeRace?.SetupLocked == true) return "Setup locked: qualifying has started.";
        if (TrackSetup.IsDefaultName(name))
            return "Default is read-only. Enter a new setup name.";

        trackId = TrackCatalog.CurrentTrackId(trackId);
        var previous = car.trackSetups;
        car.trackSetups = (previous ?? Enumerable.Empty<TrackSetup>())
            .Where(item => item != null && !(TrackCatalog.CurrentTrackId(item.trackId) == trackId && item.Matches(name)))
            .Append(new TrackSetup { trackId = trackId, name = name, setup = setup }).ToList();
        if (developmentPractice)
            return null;

        try
        {
            careerSetup.SaveProgress(activeCareer);
            return null;
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            car.trackSetups = previous;
            return "Could not save the setup. " + ex.Message;
        }
    }

    private void ServiceEventCondition(ScheduledRace race, TeamCar car, bool changeTires)
    {
        if (!CanServiceInGarage())
            return;
        var old = ReadEventCondition(race, car);
        int cost = changeTires ? 0 : ComponentRepair.CostForWear(old.damage / 100f, EventServiceCareer.SeriesRules.maximumComponentRepairCost);
        if (EventServiceCareer.teamBalance < cost && cost > 0)
            return;
        var previous = race.playerCondition;
        race.playerCondition = new EventCarCondition
        {
            chassis = car.chassisNumber,
            damage = changeTires ? old.damage : 0f,
            wear = changeTires ? null : old.wear,
            coldPressures = changeTires ? null : old.coldPressures,
            temperature = changeTires ? null : old.temperature
        };
        bool applyToLiveCar = sessionInGarage && trackPreview.SessionRun.Vehicle(0) == car;
        if (applyToLiveCar)
            race.playerCondition.Apply(car);
        SaveEventService(cost, () =>
        {
            race.playerCondition = previous;
            if (applyToLiveCar)
                old.Apply(car);
        }, changeTires ? "Four new tires fitted." : "Body repaired.");
    }

    private EventCarCondition ReadEventCondition(ScheduledRace race, TeamCar car) =>
        sessionInGarage && trackPreview.SessionRun.Vehicle(0) == car
            ? EventCarCondition.Capture(car, car.Damage) : race.ConditionFor(car);

    private bool CanServiceInGarage() => !sessionInGarage || trackPreview.PlayerParkedForGarage;

    private void SaveEventService(int cost, System.Action rollback, string message)
    {
        EventServiceCareer.teamBalance -= cost;
        if (developmentPractice)
        {
            raceEventView.RefreshGarage(message);
            return;
        }

        activeCareer.schedule.componentRepairs += cost;
        try
        {
            careerSetup.SaveProgress(activeCareer);
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            rollback();
            activeCareer.teamBalance += cost;
            activeCareer.schedule.componentRepairs -= cost;
            message = "Could not save the work. " + ex.Message;
        }
        RefreshTeamBalance();
        raceEventView.RefreshGarage(message);
    }

    private static void PrepareEventSessions(ScheduledRace race, TrackDefinition track)
    {
        if (race.sessions == null || race.sessions.Count == 0)
            race.sessions = RaceSession.Create(1, track.NumberOfQualifyingLaps);

        // Migrate the temporary development duration without overwriting configured sessions.
        foreach (var practice in race.sessions.Where(session => session.kind == RaceSessionKind.Practice && !session.Completed && session.minutes == 999))
            practice.minutes = RaceSession.PracticeMinutes;

        var qualifying = race.sessions.Find(session => session.kind == RaceSessionKind.Qualifying);
        if (qualifying != null && !qualifying.Completed)
            qualifying.laps = track.NumberOfQualifyingLaps;

        var raceSession = race.sessions.Find(session => session.kind == RaceSessionKind.Race);
        if (raceSession != null && !raceSession.Completed)
            raceSession.laps = race.EffectiveRaceLaps;
    }

    private bool simulatingScheduleEvent;

    // TEMPORARY testing shortcut: remove with the Simulate Season button when no longer needed.
    private async void SimulateSeasonTemporary()
    {
        if (simulatingScheduleEvent || !CanFieldDriver(activeCareer)) return;
        simulatingScheduleEvent = true;
        bool cancelled = false, success = false;
        string error = null;
        Career draft = null;
        var overlay = new VisualElement(); SettingsFormStyle.Apply(overlay); overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement(); dialog.AddToClassList("settings-confirmation-dialog"); dialog.AddToClassList("used-car-filter-dialog");
        dialog.Add(SettingsFormStyle.Label("Generating Season Results", "settings-group-heading"));
        var wheel = TrackIndicatorIcon(tireWear: false); wheel.style.width = wheel.style.height = 40; wheel.style.alignSelf = Align.Center;
        dialog.Add(wheel);
        var status = SettingsFormStyle.Label("Preparing random results...", "settings-note"); dialog.Add(status);
        var progress = new ProgressBar { lowValue = 0, highValue = 100, value = 0, title = "0%" };
        progress.AddToClassList("settings-operation-progress"); dialog.Add(progress);
        var footer = new VisualElement(); footer.AddToClassList("settings-footer"); footer.style.justifyContent = Justify.FlexEnd;
        var cancel = SettingsFormStyle.Button("Cancel", () => cancelled = true); cancel.tooltip = "Cancel without changing this career.";
        footer.Add(cancel); dialog.Add(footer); overlay.Add(dialog); garageScreen.parent.Add(overlay); garageScreen.SetEnabled(false); cancel.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt => { if (evt.keyCode == KeyCode.Escape) { cancelled = true; evt.StopPropagation(); } });
        try
        {
            await Awaitable.NextFrameAsync(destroyCancellationToken);
            draft = activeCareer.CopyForTransaction();
            var remaining = draft.schedule.races.Where(race => !race.completed).ToArray();
            var random = new System.Random(); int done = 0;
            int total = remaining.Sum(race => race.sessions?.Count ?? 3);
            foreach (var race in remaining)
            {
                var track = catalog.Find(race.trackId)?.Definition;
                var car = draft.cars.FirstOrDefault(candidate => candidate.chassisNumber == race.carChassisNumber) ?? draft.cars[0];
                race.carNumber = car.number; race.carChassisNumber = car.chassisNumber; race.playerSkipped = false;
                race.sessions ??= RaceSession.Create(1, track?.NumberOfQualifyingLaps ?? 2);
                foreach (var session in race.sessions)
                {
                    if (cancelled) break;
                    if (!session.Completed)
                    {
                        if (track != null) SessionWeatherForecast.Ensure(session, track, race);
                        var entries = CarSimulationContext.LimitField(track, TrackPreview.CreateTimingEntries(car, draft));
                        TemporarySeasonResults.GenerateSession(session, race, entries, track?.lengthMiles ?? 1f, random);
                    }
                    done++; status.text = race.trackName + " - " + session.name;
                    progress.value = 100f * done / System.Math.Max(1, total); progress.title = $"{progress.value:0}%";
                    wheel.style.rotate = new Rotate(new Angle(done * 23f));
                    await Awaitable.NextFrameAsync(destroyCancellationToken);
                }
                if (cancelled) break;
                race.completed = true;
            }
            if (!cancelled)
            {
                var dates = draft.schedule.races.Select(race => Career.TryReadDate(race.date, out var date) ? date : System.DateTime.MinValue).ToArray();
                if (dates.Length > 0 && dates.Max() < System.DateTime.MaxValue.Date) draft.SetDate(dates.Max().AddDays(1));
                SeasonPrizes.Queue(draft, draft.schedule, TrackPreview.CreateTimingEntries(draft.cars[0], draft));
                careerSetup.SaveProgress(draft); success = true;
            }
        }
        catch (System.OperationCanceledException) { cancelled = true; }
        catch (System.Exception ex) { error = "Could not generate season results. " + ex.Message; Debug.LogException(ex); }
        finally { overlay.RemoveFromHierarchy(); garageScreen.SetEnabled(true); simulatingScheduleEvent = false; }
        if (this == null) return;
        if (success)
        {
            ShowTeam(draft);
            DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "standingsPage"));
        }
        else garageScreen.Q<Label>("scheduleStatus").text = cancelled ? "Season generation cancelled. No changes were saved." : error;
    }

    private static VisualElement CreateSimulationActivityIcon()
    {
        var wheel = TrackIndicatorIcon(tireWear: true);
        wheel.style.width = wheel.style.height = 40;
        wheel.style.alignSelf = Align.Center;
        wheel.style.marginTop = wheel.style.marginBottom = 14;
        return wheel;
    }

    private async void SimulateEvent()
    {
        var race = selectedEvent;
        if (simulatingScheduleEvent || race == null || race != NextScheduleEvent || !CanFieldDriver(activeCareer)) return;
        simulatingScheduleEvent = true;
        bool cancelled = false, success = false;
        string error = null, checkpoint = null;
        var overlay = new VisualElement();
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement();
        dialog.AddToClassList("settings-confirmation-dialog");
        dialog.style.backgroundColor = (Color)new Color32(16, 21, 30, 255);
        var trim = new StyleColor(new Color32(0, 155, 221, 255));
        dialog.style.borderTopColor = dialog.style.borderBottomColor = dialog.style.borderLeftColor = dialog.style.borderRightColor = trim;
        dialog.Add(SettingsFormStyle.Label("Simulating Event", "settings-group-heading"));
        var wheel = CreateSimulationActivityIcon();
        dialog.Add(wheel);
        dialog.Add(SettingsFormStyle.Label(race.trackName, "settings-note"));
        var progress = SettingsFormStyle.Label("Current session: Preparing...", "settings-operation-session");
        progress.style.whiteSpace = WhiteSpace.Normal;
        dialog.Add(progress);
        var progressBar = new ProgressBar { lowValue = 0, highValue = 100, value = 0, title = "0%" };
        progressBar.style.marginTop = progressBar.style.marginBottom = 10;
        progressBar.style.height = 22;
        progressBar.AddToClassList("settings-operation-progress");
        var progressFill = progressBar.Q(className: "unity-progress-bar__progress");
        if (progressFill != null) progressFill.style.backgroundColor = (Color)new Color32(0, 155, 221, 255);
        dialog.Add(progressBar);
        var actions = new VisualElement();
        actions.AddToClassList("settings-footer");
        actions.style.justifyContent = Justify.FlexEnd;
        var cancel = SettingsFormStyle.Button("Cancel", null);
        cancel.tooltip = "Cancel this simulation without applying unfinished results.";
        cancel.clicked += () => { cancelled = true; cancel.SetEnabled(false); progress.text = "Cancelling..."; };
        actions.Add(cancel); dialog.Add(actions); overlay.Add(dialog);
        garageScreen.parent.Add(overlay);
        garageScreen.SetEnabled(false);
        cancel.Focus();
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            cancelled = true; cancel.SetEnabled(false); progress.text = "Cancelling..."; evt.StopPropagation();
        });
        try
        {
            // Let Unity paint the modal before preparing or simulating any sessions.
            await Awaitable.NextFrameAsync(destroyCancellationToken);
            var steps = SimulateEventSteps(race, null, (ok, message) => { success = ok; error = message; },
                () => cancelled, message => progress.text = message,
                () => checkpoint = JsonUtility.ToJson(activeCareer), fraction =>
                {
                    progressBar.value = fraction * 100;
                    progressBar.title = $"{fraction * 100:0}%";
                });
            float rotation = 0;
            while (!cancelled && steps.MoveNext())
            {
                rotation = (rotation + 12f) % 360f;
                wheel.style.rotate = new Rotate(new Angle(rotation));
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            }
        }
        catch (System.OperationCanceledException) { cancelled = true; }
        catch (System.Exception ex)
        {
            error = "Could not simulate the event. " + ex.Message;
            Debug.LogException(ex);
        }
        finally
        {
            if (!success && checkpoint != null)
            {
                JsonUtility.FromJsonOverwrite(checkpoint, activeCareer);
                ApplyCareerCarModels(activeCareer);
                selectedEvent = activeCareer.schedule.races.Find(item => item.trackId == race.trackId && item.date == race.date);
            }
            overlay.RemoveFromHierarchy();
            garageScreen.SetEnabled(true);
            simulatingScheduleEvent = false;
        }
        if (this == null) return;
        RefreshCareerDate(); RefreshTeamBalance(); RefreshSchedule();
        if (success)
            DisplayGaragePage(System.Array.FindIndex(garagePages, page => page.name == "resultsPage"), race);
        else
        {
            garageScreen.Q<Label>("scheduleStatus").text = cancelled ? "Event simulation cancelled." : error;
            simulateEventButton.Focus();
        }
    }

    private bool TrySimulateEvent(ScheduledRace race, System.DateTime? skipToDate, out string error)
    {
        bool success = false;
        string message = null;
        var steps = SimulateEventSteps(race, skipToDate, (ok, text) => { success = ok; message = text; });
        while (steps.MoveNext()) { }
        error = message;
        return success;
    }

    private System.Collections.IEnumerator SimulateEventSteps(ScheduledRace race, System.DateTime? skipToDate,
        System.Action<bool, string> completed, System.Func<bool> cancelled = null,
        System.Action<string> progress = null, System.Action checkpoint = null, System.Action<float> reportProgress = null, System.DateTime? calendarLimit = null)
    {
        string error;
        if (!HasDriver(activeCareer) || (!skipToDate.HasValue && DriverInCustody(activeCareer)))
        {
            completed(false, DriverEntryMessage(activeCareer)); yield break;
        }
        if (ScenarioMail.HasPending(activeCareer))
        {
            error = RequiredEmailMessage;
            completed(false, error); yield break;
        }

        var track = catalog.Find(race.trackId);
        if (track == null)
        {
            error = "The track definition is unavailable.";
            completed(false, error); yield break;
        }

        PrepareEventSessions(race, track.Definition);
        var random = new System.Random();
        bool skipped = skipToDate.HasValue;
        var car = skipped ? activeCareer.cars[0] : EventCar(race);
        if (car == null)
        {
            error = "Choose a car that is available on race day.";
            completed(false, error); yield break;
        }

        if (!PrepareRivalCarsForEvent(race, out error))
        {
            completed(false, error); yield break;
        }

        checkpoint?.Invoke();
        var results = new List<(RaceSession Session, List<SessionCarResult> Results)>();
        var qualifyingOrder = QualifyingOrder(race);
        var condition = skipped ? null : race.ConditionFor(car);
        var pendingSessions = race.sessions.Where(session => !session.Completed).ToArray();
        float SessionWork(RaceSession session) => session.minutes > 0 ? session.minutes * 60f :
            Mathf.Max(1, session.laps) * track.Definition.lengthMiles * 3600f / Mathf.Max(30f, track.Definition.qualifyingReferenceMph);
        float totalWork = Mathf.Max(1, pendingSessions.Sum(SessionWork));
        float finishedWork = 0;
        foreach (var session in pendingSessions)
        {
            if (cancelled?.Invoke() == true) { completed(false, null); yield break; }
            string sessionName = string.IsNullOrWhiteSpace(session.name) ? session.kind.ToString() : session.name;
            progress?.Invoke($"Current session: {sessionName}");
            yield return null;
            var entries = TrackPreview.CreateTimingEntries(car, activeCareer);
            if (skipped) entries = entries.Skip(1).ToArray();
            else (condition ?? race.ConditionFor(car)).Apply(car);
            var simulation = new CarSimulationContext(track.Definition, race, session, entries, isInstant: true,
                preservePlayerCondition: !skipped);
            if (!skipped && activeRace == race) simulation.PlayerSetup = raceEventView.CurrentSetup;
            List<SessionCarResult> sessionResults = null;
            var sessionSteps = RaceSessionRun.SimulateIncremental(simulation, settings.SpeedModel, random,
                qualifyingOrder, !skipped, value => sessionResults = value, cancelled,
                fraction =>
                {
                    progress?.Invoke($"Current session: {sessionName} - {fraction * 100:0}%");
                    reportProgress?.Invoke(0.95f * (finishedWork + SessionWork(session) * fraction) / totalWork);
                });
            while (sessionSteps.MoveNext()) yield return null;
            if (cancelled?.Invoke() == true || sessionResults == null) { completed(false, null); yield break; }
            if (!skipped && sessionResults.Find(result => result.car == car) is SessionCarResult player)
                player.trackCondition = EventCarCondition.Capture(car, player.damageAtFinish);
            if (!skipped)
                condition = sessionResults.Find(result => result.car == car)?.trackCondition ?? condition;
            results.Add((session, sessionResults));
            finishedWork += SessionWork(session);
            reportProgress?.Invoke(0.95f * finishedWork / totalWork);
            if (session.kind == RaceSessionKind.Qualifying)
                qualifyingOrder = sessionResults.Select(result => result.carNumber).ToArray();
        }
        if (!results.Any(item => item.Session.kind == RaceSessionKind.Race))
        {
            error = "This event has no unfinished race session.";
            completed(false, error); yield break;
        }

        if (cancelled?.Invoke() == true) { completed(false, null); yield break; }
        int previousCar = race.carNumber;
        string previousChassis = race.carChassisNumber;
        bool previouslySkipped = race.playerSkipped;
        race.playerSkipped = skipped;
        race.carNumber = skipped ? 0 : car.number;
        race.carChassisNumber = skipped ? string.Empty : car.chassisNumber;
        progress?.Invoke("Saving results...");
        reportProgress?.Invoke(0.95f);
        yield return null;
        if (cancelled?.Invoke() == true)
        {
            race.playerSkipped = previouslySkipped; race.carNumber = previousCar; race.carChassisNumber = previousChassis;
            completed(false, null); yield break;
        }
        try
        {
            SaveSessionResults(race, results, skipToDate, calendarLimit);
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            race.playerSkipped = previouslySkipped;
            race.carNumber = previousCar;
            race.carChassisNumber = previousChassis;
            error = "Could not save the simulated event. " + ex.Message;
            completed(false, error); yield break;
        }

        reportProgress?.Invoke(1f);
        completed(true, null);
    }

    private bool simulatingGarageSession;

    private async void SimulateGarageSession(ScheduledRace race, RaceSession session, TrackCatalog.Entry track, TeamCar car)
    {
        var screen = raceEventView.Screen;
        var overlay = new VisualElement();
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement();
        dialog.AddToClassList("settings-confirmation-dialog");
        var trim = new StyleColor(new Color32(0, 155, 221, 255));
        dialog.style.borderTopColor = dialog.style.borderBottomColor = dialog.style.borderLeftColor = dialog.style.borderRightColor = trim;
        dialog.style.backgroundColor = (Color)new Color32(16, 21, 30, 255);
        dialog.Add(SettingsFormStyle.Label($"Simulating {session.name}", "settings-group-heading"));
        var wheel = CreateSimulationActivityIcon();
        dialog.Add(wheel);
        var status = SettingsFormStyle.Label("Preparing session...", "settings-note");
        dialog.Add(status);
        var progress = new ProgressBar { lowValue = 0, highValue = 100, title = "0%" };
        progress.AddToClassList("settings-operation-progress");
        dialog.Add(progress);
        var footer = new VisualElement();
        footer.AddToClassList("settings-footer");
        footer.style.justifyContent = Justify.FlexEnd;
        bool cancelled = false;
        var cancel = SettingsFormStyle.Button("Cancel", null);
        cancel.tooltip = "Cancel this simulation without saving a result.";
        void Cancel()
        {
            cancelled = true;
            cancel.SetEnabled(false);
            status.text = "Cancelling...";
        }
        cancel.clicked += Cancel;
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            Cancel();
            evt.StopPropagation();
        });
        footer.Add(cancel);
        dialog.Add(footer);
        overlay.Add(dialog);
        screen.parent.Add(overlay);
        screen.SetEnabled(false);
        cancel.Focus();

        simulatingGarageSession = true;
        bool saved = false;
        string error = null;
        string sessionCheckpoint = null;
        ScheduledRace raceCheckpoint = null;
        (TeamCar Car, string Json)[] carCheckpoints = null;
        float rotation = 0f;
        void Report(float fraction)
        {
            progress.value = 100f * Mathf.Clamp01(fraction);
            progress.title = $"{progress.value:0}%";
        }
        void Animate()
        {
            rotation = (rotation + 12f) % 360f;
            wheel.style.rotate = new Rotate(new Angle(rotation));
        }

        try
        {
            await Awaitable.NextFrameAsync(destroyCancellationToken);
            if (cancelled) return;

            sessionCheckpoint = JsonUtility.ToJson(session);
            raceCheckpoint = JsonUtility.FromJson<ScheduledRace>(JsonUtility.ToJson(race));
            var entries = TrackPreview.CreateTimingEntries(car, activeCareer);
            carCheckpoints = entries.Where(entry => entry.car != null).Select(entry => entry.car).Distinct()
                .Select(vehicle => (vehicle, JsonUtility.ToJson(vehicle))).ToArray();

            race.carNumber = car.number;
            race.carChassisNumber = car.chassisNumber;
            race.ConditionFor(car).Apply(car);
            var simulation = new CarSimulationContext(track.Definition, race, session, entries, isInstant: true,
                preservePlayerCondition: true)
            {
                PlayerSetup = raceEventView.CurrentSetup
            };
            List<SessionCarResult> results = null;
            status.text = "Running session...";
            var steps = RaceSessionRun.SimulateIncremental(simulation, settings.SpeedModel, new System.Random(),
                QualifyingOrder(race), true, value => results = value, () => cancelled,
                fraction => Report(0.95f * fraction));
            while (!cancelled && steps.MoveNext())
            {
                Animate();
                await Awaitable.NextFrameAsync(destroyCancellationToken);
            }
            if (cancelled) return;
            if (results.Find(result => result.car == car) is SessionCarResult player)
                player.trackCondition = EventCarCondition.Capture(car, player.damageAtFinish);

            status.text = "Saving results...";
            Report(0.95f);
            await Awaitable.NextFrameAsync(destroyCancellationToken);
            if (!cancelled)
            {
                SaveSessionResults(race, new[] { (Session: session, Results: results) });
                saved = true;
                ShowCompletedSessionResults(session);
            }
        }
        catch (System.OperationCanceledException) { cancelled = true; }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            error = "Could not simulate the session. " + ex.Message;
        }
        finally
        {
            if (!saved && raceCheckpoint != null)
            {
                race.carNumber = raceCheckpoint.carNumber;
                race.carChassisNumber = raceCheckpoint.carChassisNumber;
                race.setupLocked = raceCheckpoint.setupLocked;
                race.eventSetups = raceCheckpoint.eventSetups;
                JsonUtility.FromJsonOverwrite(sessionCheckpoint, session);
                if (carCheckpoints != null)
                    foreach (var checkpoint in carCheckpoints)
                        JsonUtility.FromJsonOverwrite(checkpoint.Json, checkpoint.Car);
            }
            overlay.RemoveFromHierarchy();
            screen.SetEnabled(true);
            simulatingGarageSession = false;
            if (this != null && (cancelled || error != null))
                raceEventView.RefreshGarage(cancelled ? "Session simulation cancelled." : error);
        }
    }

    private static int[] QualifyingOrder(ScheduledRace race) =>
        race.sessions?.Find(session => session.kind == RaceSessionKind.Qualifying)?.qualifyingOrder;

    private bool CanSimulateGarageRun() =>
        (developmentPractice || CanFieldDriver(activeCareer)) && activeRace != null && !activeRace.completed &&
        (activeSession == null
            ? activeRace.sessions.Any(session => !session.Completed)
            : sessionInGarage && trackPreview.PlayerParkedForGarage && !trackPreview.SimulatingGarageLaps &&
                !trackPreview.SessionComplete && !trackPreview.SessionRun.Retired(0));

    private void SimulateGarageRun(int laps)
    {
        if (!CanSimulateGarageRun())
            return;
        if (activeSession == null)
        {
            StartNextSession(false);
            if (activeSession == null || trackPreview == null)
                return;
            VisitGarageDuringSession();
            if (!sessionInGarage)
                return;
        }
        trackPreview.SetPlayerSetup(raceEventView.CurrentSetup);
        trackPreview.SessionRun.TopUpFuel(0, raceEventView.StartingFuelGallons);
        trackPreview.BeginGarageLaps(laps);
        garageCarParked = false;
        raceEventView.RefreshGarageParking();
    }

    private void StartNextSession(bool simulate)
    {
        if (simulatingGarageSession)
            return;
        if (!developmentPractice && !CanFieldDriver(activeCareer))
        { raceEventView.ShowEvent(DriverEntryMessage(activeCareer)); return; }
        if (sessionInGarage)
        {
            if (!simulate)
                ResumeSession();
            return;
        }

        var session = activeRace?.sessions.FirstOrDefault(item => !item.Completed);
        if (session == null || activeRace.completed)
            return;
        if (ScenarioMail.HasPending(activeCareer))
        {
            raceEventView.ShowEvent(RequiredEmailMessage);
            return;
        }
        var track = catalog.Find(activeRace.trackId);
        if (track == null)
        {
            raceEventView.ShowEvent("The track definition is unavailable.");
            return;
        }

        var car = EventCar(activeRace);
        if (car == null)
        {
            raceEventView.ShowEvent("Choose a car that is available on race day.");
            return;
        }

        if (!PrepareRivalCarsForEvent(activeRace, out string error))
        {
            raceEventView.ShowEvent(error);
            return;
        }

        if (simulate)
        {
            SimulateGarageSession(activeRace, session, track, car);
            return;
        }

        activeRace.carNumber = car.number;
        activeRace.carChassisNumber = car.chassisNumber;
        raceEventView.Screen.style.display = DisplayStyle.None;
        var forecast = SessionWeatherForecast.Ensure(session, track.Definition, activeRace);
        bool night = SessionWeatherForecast.IsNightAt(forecast.startHour);
        OpenTrack(track, session, true, activeRace.carNumber, night);
        if (trackPreview.Image == null)
        {
            ReturnToGarage();
            raceEventView.ShowEvent("Could not start the session.");
            return;
        }
        if (settings.SimulationModel is TrackState001 && !trackPreview.HasSessionPitRoad)
        {
            ReturnToGarage();
            raceEventView.ShowEvent("TrackState001 requires a pit road with an entry and exit for this session.");
            return;
        }

        activeSession = session;
        raceEventView.SetRunningSession(session);
        activeRace.ConditionFor(car).Apply(car);
        var simulation = new CarSimulationContext(track.Definition, activeRace, session,
            TrackPreview.CreateTimingEntries(car, activeCareer), preservePlayerCondition: true)
        {
            PlayerSetup = raceEventView.CurrentSetup,
            EqualConditionTesting = settings.EqualConditionPractice && session.kind == RaceSessionKind.Practice
        };
        trackPreview.BeginSession(simulation, settings.SimulationModel, settings.SpeedModel, settings.BehaviorModel,
            QualifyingOrder(activeRace), settings.UsePaceTruck, seriesId: activeCareer.seriesId);
        if (session.kind != RaceSessionKind.Practice)
            careerSetup.SaveProgress(activeCareer); // Persist the qualifying lock before the session runs.
        raceEventView.EqualConditionTesting = trackPreview.EqualConditionTesting;
        trackPreview.SessionRun.SetFuel(0, raceEventView.StartingFuelGallons);
        RefreshTrackTiming();
        sessionPlaybackSpeed = 1;
        sessionPaused = false;
        ApplySessionPlayback();
        garageVisitPending = false;
        UpdateSessionLabel();
    }

    private void Update()
    {
        UpdateDriverRadioAudio();
        if (trackSnapshotDialog != null || testingNotesDialog != null || PitSettingsOpen || trackAudioDialog != null)
            return;

        if (!sessionInGarage && trackPreview != null && trackPreview.gameObject.activeSelf)
        {
            if (showTrackFps)
                UpdateTrackFps();
            SampleDriverHandling(trackPreview.SessionRun);
            RefreshTrackTiming();
        }
        if (activeSession == null || trackPreview?.SessionRun == null)
            return;

        if (!sessionInGarage && trackScreen.style.display == DisplayStyle.Flex && trackScreen.enabledInHierarchy &&
            !PitSettingsOpen && !trackPreview.SessionComplete && Keyboard.current?.spaceKey.wasPressedThisFrame == true)
        {
            if (sessionPaused)
                PlaySession();
            else
                PauseSession();
        }

        if (garageVisitPending && trackPreview.PlayerParkedForGarage && !trackPreview.SessionComplete)
            OpenGarageAfterParking();

        UpdateDrivingReadouts();
        if (sessionInGarage)
        {
            raceEventView.UpdateSessionClock(trackPreview.SessionRun.Elapsed);
            if (trackPreview.ConsumeGarageRunReport())
            {
                raceEventView.RefreshGarageParking();
                raceEventView.ShowPracticeRunResults();
            }
            bool parked = trackPreview.PlayerParkedForGarage;
            if (parked != garageCarParked)
            {
                garageCarParked = parked;
                raceEventView.RefreshGarageParking();
                if (parked)
                    raceEventView.ShowPracticeRunResults();
            }
        }
        else
            UpdateSessionLabel();
        if (trackPreview.SessionComplete)
        {
            var session = activeSession;
            if (developmentPractice)
            {
                session.results = trackPreview.SessionRun.Results();
                session.completed = true;
                var car = trackPreview.SessionRun.Vehicle(0);
                activeRace.playerCondition = EventCarCondition.Capture(car, car.Damage);
                CloseTrackSession(showTestPracticeGarage: true);
                if (session.kind == RaceSessionKind.Race)
                    raceEventView.ShowResults(session);
                return;
            }
            var results = trackPreview.SessionRun.Results();
            ReturnToGarage();
            CompleteSession(session, results);
        }
    }

    private void LateUpdate()
    {
        if (trackSnapshotDialog != null || testingNotesDialog != null || trackScreen?.style.display != DisplayStyle.Flex)
            return;

        UpdateFireworksCamera();
        if (!usingFireworksSpotter && trackCameraSelection == TrackPreview.CameraAngle.Cycle &&
            Time.unscaledTimeAsDouble >= nextTrackCameraCut)
        {
            ReleaseTrackPointer();
            trackPreview.SetCameraAngle(NextAvailableCamera(trackPreview.ViewAngle));
            nextTrackCameraCut = Time.unscaledTimeAsDouble + CameraCycleIntervalSeconds;
            UpdateTrackCameraLabel();
        }
        trackSessionMap.UpdateCars();
    }

    private void UpdateFireworksCamera()
    {
        bool active = trackPreview.RaceStartFireworksActive;
        if (active == raceStartFireworksWereActive)
            return;

        raceStartFireworksWereActive = active;
        if (active && trackPreview.ViewAngle == TrackPreview.CameraAngle.TV)
        {
            usingFireworksSpotter = true;
            ReleaseTrackPointer();
            trackPreview.SetCameraAngle(TrackPreview.CameraAngle.Spotter);
            UpdateTrackCameraLabel();
        }
        else if (!active && usingFireworksSpotter)
        {
            usingFireworksSpotter = false;
            ReleaseTrackPointer();
            trackPreview.SetCameraAngle(TrackPreview.CameraAngle.TV);
            nextTrackCameraCut = Time.unscaledTimeAsDouble + CameraCycleIntervalSeconds;
            UpdateTrackCameraLabel();
        }
    }

    private void UpdateDrivingReadouts()
    {
        var run = trackPreview.SessionRun;
        int selected = trackPreview.SelectedCarIndex;
        float throttle = Mathf.Clamp01(run.ThrottleInput(selected));
        float brake = Mathf.Clamp01(run.BrakeInput(selected));
        throttleFill.style.height = Length.Percent(throttle * 100f);
        brakeFill.style.height = Length.Percent(brake * 100f);
        throttleDisplay.tooltip = $"Throttle {throttle:P0}";
        brakeDisplay.tooltip = $"Brake {brake:P0}";
        double fuel = run.Fuel(selected);
        float fuelPercent = Mathf.Clamp01((float)(fuel / SessionFuel.TankCapacity)) * 100f;
        fuelFill.style.height = Length.Percent(fuelPercent);
        fuelDisplay.tooltip = $"Fuel {fuel:0.0} / {SessionFuel.TankCapacity:0.0} gal";
        var vehicle = run.Vehicle(selected);
        for (int corner = 0; corner < footerTires.Length; corner++)
        {
            var tire = vehicle?.GetTire(corner);
            float wear = Mathf.Clamp01(tire?.wear ?? 0f);
            if (footerTireWear[corner] != wear)
            {
                footerTireWear[corner] = wear;
                footerTireFills[corner].style.height = Length.Percent(wear * 100f);
                footerTireFills[corner].MarkDirtyRepaint();
            }
            footerTires[corner].tooltip = tire == null ? $"{FooterTireLabels[corner]} tire wear unavailable" :
                $"{FooterTireLabels[corner]} tire wear {wear:P0}";
        }
        float mph = run.CurrentSpeed(selected) * 3600f / TrackDefinition.MetersPerMile;
        mph = float.IsNaN(mph) || float.IsInfinity(mph) ? 0f : Mathf.Max(0f, mph);
        double rpm = run.EngineRpm(selected);
        drivingInputMph.text = $"{mph:0.0} MPH";
        drivingInputRpm.text = $"RPM {rpm:0}";
        drivingInputGear.text = $"Gear {run.TransmissionGear(selected)}";
        if (!sessionInGarage && trackPreview.ViewAngle == TrackPreview.CameraAngle.InCar)
            UpdateTrackCockpit(trackPreview.SelectedCarType);
    }

    private void SetTrackFpsVisible(bool visible)
    {
        showTrackFps = visible;
        trackFpsLabel ??= trackScreen?.Q<Label>("trackFpsLabel");
        if (trackFpsLabel != null)
        {
            trackFpsLabel.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            trackFpsLabel.text = "FPS --";
        }
        fpsSampleStart = Time.unscaledTimeAsDouble;
        fpsSampleFrames = 0;
    }

    private void UpdateTrackFps()
    {
        if (trackFpsLabel == null)
            return;

        const double sampleSeconds = 0.5;
        if (Time.unscaledTimeAsDouble < trackFpsWarmupUntil)
        {
            trackFpsLabel.text = "FPS settling";
            fpsSampleStart = Time.unscaledTimeAsDouble;
            fpsSampleFrames = 0;
            return;
        }
        fpsSampleFrames++;
        double now = Time.unscaledTimeAsDouble;
        double elapsed = now - fpsSampleStart;
        if (elapsed < sampleSeconds)
            return;

        trackFpsLabel.text = $"FPS {fpsSampleFrames / elapsed:F0}";
        fpsSampleStart = now;
        fpsSampleFrames = 0;
    }

    private void ToggleTrackStandings()
    {
        trackStandingsExpanded = !trackStandingsExpanded;
        trackStandings.EnableInClassList("standings-collapsed", !trackStandingsExpanded);
        trackStandings.style.minWidth = trackStandingsExpanded && scoringStandingsWidth > 0f
            ? new StyleLength(scoringStandingsWidth) : new StyleLength(StyleKeyword.Null);
        toggleTrackStandingsButton.text = trackStandingsExpanded ? "<" : ">";
        toggleTrackStandingsButton.tooltip = trackStandingsExpanded ? "Collapse Scoring Bug" : "Expand Scoring Bug";
        scoringPositions.Clear();
        if (trackStandingsExpanded)
        {
            displayedTimingRevision = -1;
            nextStandingsRefresh = 0f;
            RefreshTrackTiming();
        }
    }

    private ScoringColumn NextScoringColumn => scoringColumn switch
    {
        ScoringColumn.Interval => ScoringColumn.Mph,
        ScoringColumn.Mph => ScoringColumn.LastLap,
        ScoringColumn.LastLap when activeSession?.kind == RaceSessionKind.Practice => ScoringColumn.BestLap,
        _ => ScoringColumn.Interval
    };

    private static string ScoringColumnName(ScoringColumn column) => column switch
    {
        ScoringColumn.Mph => "MPH",
        ScoringColumn.LastLap => "Last Lap",
        ScoringColumn.BestLap => "Best Lap",
        _ => "Interval"
    };

    private void CycleScoringColumn()
    {
        HideTrackIconTooltip();
        scoringColumn = NextScoringColumn;
        UpdateScoringColumnButton();
        displayedTimingRevision = -1;
        nextStandingsRefresh = 0f;
        RefreshTrackTiming();
    }

    private void UpdateScoringColumnButton()
    {
        scoringColumnButton.tooltip = $"Showing {ScoringColumnName(scoringColumn)}. Click to show {ScoringColumnName(NextScoringColumn)}.";
        scoringColumnIcon.MarkDirtyRepaint();
    }

    private void RefreshTrackTiming()
    {
        var timing = trackPreview?.TimingRun;
        if (timing == null)
            return;

        int focusedCarIndex = trackPreview.FocusedCarIndex;
        if (Time.unscaledTime < nextStandingsRefresh && timing.TimingRevision == displayedTimingRevision &&
            focusedCarIndex == displayedFocusedCarIndex)
            return;

        nextStandingsRefresh = Time.unscaledTime + 0.15f;
        bool changed = timing.TimingRevision != displayedTimingRevision;
        displayedTimingRevision = timing.TimingRevision;
        displayedFocusedCarIndex = focusedCarIndex;
        UpdateScoringHeader(timing);
        if (!trackStandingsExpanded)
            return;
        if (!timing.IsRace && !changed && timingCells.Count > 0)
        {
            for (int positionIndex = 0; positionIndex < timingCells.Count; positionIndex++)
            {
                var cell = timingCells[positionIndex];
                var result = (SessionCarResult)cell.Row.userData;
                cell.Driver.EnableInClassList("timing-driver-focused",
                    focusedCarIndex >= 0 && timing.IndexOfCar(result) == focusedCarIndex);
                if (scoringColumn == ScoringColumn.Mph)
                    cell.Value.text = FormatScoringSpeed(result.InstantSpeed);
                UpdateScoringPosition(cell.Position, result, positionIndex);
            }
            return;
        }

        bool showLapMinutes = (scoringColumn is ScoringColumn.LastLap or ScoringColumn.BestLap) &&
            timing.HasLapOfAtLeastOneMinute;
        int position = 0;
        if (timing.IsRace)
        {
            foreach (var standing in timing.RunningOrder(compareToLeader: true))
            {
                string gap = standing.LapsBehind > 0 ? $"-{standing.LapsBehind}L" : FormatScoringGap(standing.SecondsBehind);
                SetTimingRow(position++, timing.IndexOfCar(standing.Car), standing.Car, gap, showLapMinutes);
            }
            return;
        }

        float leadingLap = float.PositiveInfinity;
        foreach (var result in timing.FastestLaps())
        {
            if (position == 0)
                leadingLap = result.FastestLap;
            float gap = position == 0 ? float.NaN : result.FastestLap - leadingLap;
            SetTimingRow(position++, timing.IndexOfCar(result), result, FormatScoringGap(gap), showLapMinutes);
        }
    }

    private static string FormatScoringGap(float seconds) =>
        float.IsNaN(seconds) || float.IsInfinity(seconds) ? "—" : $"+{seconds:0.00}";

    private static string FormatScoringSpeed(double metersPerSecond) =>
        double.IsNaN(metersPerSecond) || double.IsInfinity(metersPerSecond) || metersPerSecond < 0d
            ? "\u2014" : $"{metersPerSecond * 3600d / TrackDefinition.MetersPerMile:0} MPH";

    private static string FormatScoringLap(float seconds, bool showMinutes)
    {
        if (!(seconds > 0f) || float.IsInfinity(seconds))
            return "\u2014";

        string lapTime = RaceEventView.LapTime(seconds);
        return showMinutes ? lapTime : lapTime[(lapTime.IndexOf(':') + 1)..];
    }

    private void UpdateScoringHeader(RaceSessionRun timing)
    {
        var state = trackPreview.TrackState;
        bool beforeGreen = timing.IsRace && state is SessionTrackState.TrackClosed or SessionTrackState.Pacing;
        var flagState = (state, beforeGreen);
        if (scoringFlagState != flagState)
        {
            scoringFlagState = flagState;
            scoringFlag.style.backgroundColor = beforeGreen ? Color.clear : state switch
            {
                SessionTrackState.TrackOpen => ScoringGreen,
                SessionTrackState.Pacing or SessionTrackState.Caution or SessionTrackState.StageEndingUnderCaution
                    or SessionTrackState.FinishUnderCaution => ScoringYellow,
                SessionTrackState.RedFlag => ScoringRed,
                SessionTrackState.WhiteFlag or SessionTrackState.Checkered => Color.white,
                SessionTrackState.StageComplete => ScoringGreen,
                SessionTrackState.TrackClosed => (Color)new Color32(65, 143, 255, 255),
                _ => (Color)new Color32(100, 118, 139, 255)
            };
            scoringFlag.tooltip = state switch
            {
                SessionTrackState.TrackOpen => "Green flag",
                SessionTrackState.Pacing => "Pace laps",
                SessionTrackState.Caution or SessionTrackState.StageEndingUnderCaution
                    or SessionTrackState.FinishUnderCaution => "Yellow flag",
                SessionTrackState.RedFlag => "Red flag",
                SessionTrackState.WhiteFlag => "White flag",
                SessionTrackState.Checkered => "Checkered flag",
                SessionTrackState.StageComplete => "Stage complete",
                SessionTrackState.TrackClosed => "Track closed",
                _ => string.Empty
            };
        }

        var raceDisplay = timing.IsRace ? DisplayStyle.Flex : DisplayStyle.None;
        scoringRaceLine.style.display = raceDisplay;
        scoringRaceProgress.style.display = raceDisplay;
        if (!timing.IsRace)
        {
            scoringSession.text = activeSession?.name ?? "Practice";
            scoringSession.tooltip = scoringSession.text;
            scoringSessionRemaining.text = activeSession?.kind == RaceSessionKind.Practice && activeSession.minutes > 0
                ? FormatScoringClock(Mathf.CeilToInt(timing.Remaining))
                : string.Empty;
            return;
        }

        int laps = timing.RaceLapCautions.Count;
        int target = timing.TargetLaps;
        bool staged = timing.BonusStageCount > 0;
        scoringSession.text = staged ? $"Stage {timing.CurrentStage}" : activeSession?.name ?? "Race";
        scoringSession.tooltip = scoringSession.text;
        scoringSessionRemaining.text = staged ? $"{Mathf.Max(0, timing.StageEnd - laps)} to go" : string.Empty;
        scoringRaceLap.text = $"Lap {Mathf.Clamp(laps + 1, 1, Mathf.Max(target, laps))} / {target}";
        scoringRaceRemaining.text = timing.FinishSuspended ? "Overtime pending" : $"{Mathf.Max(0, target - laps)} to go";
        if (scoringProgressRun != timing || scoringProgressLaps != laps || scoringProgressTarget != target)
        {
            scoringProgressRun = timing;
            scoringProgressLaps = laps;
            scoringProgressTarget = target;
            scoringRaceProgress.MarkDirtyRepaint();
        }
    }

    private static string FormatScoringClock(int seconds) =>
        $"{seconds / 60}:{seconds % 60:00} left";

    private void DrawScoringProgress(MeshGenerationContext context)
    {
        if (scoringProgressRun == null || scoringProgressTarget <= 0)
            return;

        var bounds = context.visualElement.contentRect;
        float tickWidth = bounds.width / Mathf.Max(scoringProgressTarget, scoringProgressLaps);
        float gap = tickWidth >= 2f ? 0.6f : 0f;
        var painter = context.painter2D;
        var cautions = scoringProgressRun.RaceLapCautions;
        for (int flag = 0; flag < 2; flag++)
        {
            bool caution = flag == 1;
            painter.fillColor = caution ? ScoringYellow : ScoringGreen;
            painter.BeginPath();
            bool drawn = false;
            for (int lap = 0; lap < cautions.Count; lap++)
            {
                if (cautions[lap] != caution)
                    continue;

                float left = bounds.xMin + lap * tickWidth;
                float right = left + tickWidth - gap;
                painter.MoveTo(new Vector2(left, bounds.yMin));
                painter.LineTo(new Vector2(right, bounds.yMin));
                painter.LineTo(new Vector2(right, bounds.yMax));
                painter.LineTo(new Vector2(left, bounds.yMax));
                painter.ClosePath();
                drawn = true;
            }
            if (drawn)
                painter.Fill();
        }
    }

    private void SetTimingRow(int position, int carIndex, SessionCarResult result, string interval, bool showLapMinutes)
    {
        if (position >= timingCells.Count)
        {
            var row = new VisualElement();
            row.AddToClassList("timing-row");
            row.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.button == 0 && evt.clickCount == 2 && row.userData is SessionCarResult car)
                    trackPreview?.SelectTimingCar(car);
            });
            var cells = (Row: row, Position: TimingCell(string.Empty, "timing-position"),
                Car: TimingCell(string.Empty, "timing-car"), Driver: TimingCell(string.Empty, "timing-driver-name"),
                Value: TimingCell(string.Empty, "timing-gap"));
            cells.Position.generateVisualContent += DrawScoringPositionTriangle;
            if (position == 0)
                cells.Driver.RegisterCallback<GeometryChangedEvent>(_ => FitScoringDriverNames(cells.Driver));
            timingCells.Add(cells);
            row.Add(cells.Position);
            row.Add(cells.Car);
            row.Add(cells.Driver);
            row.Add(cells.Value);
            trackTimingRows.Add(row);
        }

        var cell = timingCells[position];
        if (!ReferenceEquals(cell.Row.userData, result))
        {
            cell.Row.userData = result;
            cell.Row.EnableInClassList("timing-player", carIndex == 0);
            cell.Car.text = result.DisplayCarNumber;
            trackPreview.StyleScoringNumber(cell.Car, carIndex);
            cell.Driver.tooltip = result.driverName?.Trim() ?? string.Empty;
            cell.Driver.text = scoringDriverNames.TryGetValue(result, out string displayName)
                ? displayName : cell.Driver.tooltip;
        }
        cell.Driver.EnableInClassList("timing-driver-focused",
            carIndex >= 0 && carIndex == displayedFocusedCarIndex);
        var timing = trackPreview.TimingRun;
        bool didNotFinish = timing.IsRace && carIndex >= 0 && timing.Retired(carIndex);
        cell.Row.EnableInClassList("timing-retired", didNotFinish);
        cell.Value.text = didNotFinish ? "DNF" : scoringColumn switch
        {
            ScoringColumn.Mph => FormatScoringSpeed(result.InstantSpeed),
            ScoringColumn.LastLap => FormatScoringLap(result.lapTimes is { Count: > 0 } laps ? laps[^1] : 0f, showLapMinutes),
            ScoringColumn.BestLap => FormatScoringLap(result.FastestLap, showLapMinutes),
            _ => interval
        };
        cell.Value.tooltip = didNotFinish ? "Did not finish" : scoringColumn switch
        {
            ScoringColumn.Mph => "Current speed in miles per hour",
            ScoringColumn.LastLap => "Last completed lap time",
            ScoringColumn.BestLap => "Fastest completed lap in this session",
            _ => timing.IsRace ? "Gap to the race leader" : "Gap to the fastest lap"
        };
        UpdateScoringPosition(cell.Position, result, position);
    }

    private void FitScoringDriverNames(Label sample)
    {
        if (!trackStandingsExpanded || scoringStandingsWidth > 0f || sample.contentRect.width <= 0f)
            return;

        float available = sample.contentRect.width;
        float nameWidth = available;
        foreach (var cell in timingCells)
        {
            var car = (SessionCarResult)cell.Row.userData;
            string fullName = cell.Driver.tooltip;
            string shortName = AbbreviateScoringDriverName(car, fullName);
            scoringDriverNames[car] = shortName;
            nameWidth = Mathf.Max(nameWidth, Mathf.Ceil(MeasureScoringName(sample, shortName)) + 2f);
        }

        scoringStandingsWidth = trackStandings.layout.width + nameWidth - available;
        trackStandings.style.minWidth = scoringStandingsWidth;
        foreach (var cell in timingCells)
        {
            var car = (SessionCarResult)cell.Row.userData;
            string fullName = cell.Driver.tooltip;
            if (MeasureScoringName(sample, fullName) <= nameWidth)
                scoringDriverNames[car] = fullName;
            cell.Driver.text = scoringDriverNames[car];
        }
    }

    private static float MeasureScoringName(Label sample, string name) =>
        sample.MeasureTextSize(name, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;

    private static string AbbreviateScoringDriverName(SessionCarResult car, string fullName)
    {
        string[] parts = fullName.Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
            return fullName;

        string surname = car.driver?.lastName?.Trim();
        if (string.IsNullOrEmpty(surname))
            surname = parts[parts.Length - 1];
        return $"{StringInfo.GetNextTextElement(parts[0])}. {surname}";
    }

    private void UpdateScoringPosition(Label label, SessionCarResult car, int position)
    {
        float now = Time.unscaledTime;
        if (!scoringPositions.TryGetValue(car, out var previous))
            scoringPositions[car] = previous = (position, 0, 0f);
        else if (previous.Position != position)
            scoringPositions[car] = previous = (position, previous.Position > position ? 1 : -1,
                now + ScoringPositionArrowDuration);

        int direction = now < previous.Until ? previous.Direction : 0;
        bool directionChanged = label.ClassListContains("scoring-position-up") != (direction > 0) ||
            label.ClassListContains("scoring-position-down") != (direction < 0);
        label.text = direction == 0 ? (position + 1).ToString() : string.Empty;
        label.tooltip = direction == 0 ? string.Empty : $"Position {position + 1}";
        label.EnableInClassList("scoring-position-up", direction > 0);
        label.EnableInClassList("scoring-position-down", direction < 0);
        if (directionChanged)
            label.MarkDirtyRepaint();
    }

    private static void DrawScoringPositionTriangle(MeshGenerationContext context)
    {
        var position = context.visualElement;
        bool up = position.ClassListContains("scoring-position-up");
        if (!up && !position.ClassListContains("scoring-position-down"))
            return;

        Rect bounds = position.contentRect;
        if (bounds.width <= 2f || bounds.height <= 4f)
            return;

        float top = bounds.yMin + 2f;
        float bottom = bounds.yMax - 2f;
        float baseY = up ? bottom : top;
        var painter = context.painter2D;
        painter.fillColor = position.resolvedStyle.color;
        painter.BeginPath();
        painter.MoveTo(new Vector2(bounds.center.x, up ? top : bottom));
        painter.LineTo(new Vector2(bounds.xMin + 1f, baseY));
        painter.LineTo(new Vector2(bounds.xMax - 1f, baseY));
        painter.ClosePath();
        painter.Fill();
    }

    private static Label TimingCell(string text, string className)
    {
        var label = new Label(text);
        label.AddToClassList(className);
        return label;
    }

    private void ToggleTrackSky()
    {
        if (trackPreview?.SessionRun == null)
            return;

        trackPreview.SetPracticeSkyNight(!trackPreview.TrackSkyIsNight);
        if (trackPreview.SupportsRaceNightLighting || trackPreview.SupportsIowaVenueLighting)
            trackFpsWarmupUntil = Time.unscaledTimeAsDouble + 1;
        HideTrackIconTooltip();
    }

    private void TogglePracticeGrandstands()
    {
        if (!developmentPractice || trackPreview == null || !trackPreview.SupportsGrandstands)
            return;

        trackPreview.SetGrandstandsVisible(!trackPreview.GrandstandsVisible);
        trackFpsWarmupUntil = Time.unscaledTimeAsDouble + 1;
        HideTrackIconTooltip();
    }

    private void OpenCarDetailSelection()
    {
        if (trackPreview == null || !trackPreview.SupportsCarDetail)
            return;
        var overlay = new VisualElement { name = "practiceCarDetailDialog" };
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = new VisualElement();
        dialog.AddToClassList("settings-confirmation-dialog");
        dialog.style.backgroundColor = new Color(16f / 255f, 21f / 255f, 30f / 255f);
        var trim = new StyleColor(new Color(0, 155f / 255f, 221f / 255f));
        dialog.style.borderTopColor = dialog.style.borderBottomColor =
            dialog.style.borderLeftColor = dialog.style.borderRightColor = trim;
        dialog.Add(SettingsFormStyle.Label("Car Detail", "settings-group-heading"));
        dialog.Add(SettingsFormStyle.Label("Set the saved maximum detail for cars in Track View.", "settings-note"));
        var error = SettingsFormStyle.Label("", "settings-validation-summary");
        dialog.Add(error);
        for (int i = 0; i < TrackPreview.CarDetailLabels.Length; i++)
        {
            int index = i;
            string label = (i + 1) + " - " + TrackPreview.CarDetailLabels[i] + (i == trackPreview.CarDetailIndex ? " - Selected" : "");
            var button = SettingsFormStyle.Button(label, () =>
            {
                if (!trackPreview.SetCarDetail(index))
                {
                    SettingsFormStyle.SetValidationMessage(error, "Could not load this detail level.", true);
                    return;
                }
                settings.SaveCarLod(index + 1);
                trackFpsWarmupUntil = Time.unscaledTimeAsDouble + 1;
                Close();
            });
            button.tooltip = "Allow up to level " + (i + 1) + " in Track View.";
            dialog.Add(button);
        }
        var cancelFooter = new VisualElement();
        cancelFooter.AddToClassList("settings-footer");
        cancelFooter.Add(SettingsFormStyle.Button("Cancel", Close));
        dialog.Add(cancelFooter);
        overlay.Add(dialog);
        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            Close();
            evt.StopPropagation();
        });
        trackScreen.SetEnabled(false);
        trackScreen.parent.Add(overlay);
        dialog.Query<Button>().First()?.Focus();

        void Close()
        {
            overlay.RemoveFromHierarchy();
            trackScreen.SetEnabled(true);
            trackSettingsButton.Focus();
        }
    }

    private void OpenTrackSettings()
    {
        var menu = new GenericDropdownMenu();
        menu.AddItem("Show FPS", showTrackFps, () =>
        {
            SetTrackFpsVisible(!showTrackFps);
            PlayerPrefs.SetInt(TrackFpsPreference, showTrackFps ? 1 : 0);
            PlayerPrefs.Save();
        });
        menu.AddItem("Speak driver messages", settings.DriverRadio.Enabled,
            () => settings.SetDriverRadioEnabled(!settings.DriverRadio.Enabled));
        var preview = trackPreview;
        if (preview?.HasPreferredLineOverlay == true)
        {
            menu.AddItem("Preferred Line", preview.PreferredLineVisible, () =>
            {
                bool visible = !preview.PreferredLineVisible;
                preview.SetPreferredLineVisible(visible);
                PlayerPrefs.SetInt(PreferredLinePreference, visible ? 1 : 0);
                PlayerPrefs.Save();
            });
        }
        else
            menu.AddDisabledItem("Preferred Line", false);
        if (preview?.SupportsMarbles == true)
        {
            menu.AddItem("Marbles", preview.MarblesEnabled, () =>
            {
                bool enabled = !preview.MarblesEnabled;
                preview.SetMarblesEnabled(enabled);
                PlayerPrefs.SetInt(MarblesPreference, enabled ? 1 : 0);
                PlayerPrefs.Save();
            });
        }
        else
            menu.AddDisabledItem("Marbles", false);
        if (preview != null)
        {
            menu.AddItem("Loose Car Skid Marks", preview.LooseCarSkidMarksEnabled, () =>
            {
                bool enabled = !preview.LooseCarSkidMarksEnabled;
                preview.SetLooseCarSkidMarksEnabled(enabled);
                PlayerPrefs.SetInt(LooseCarSkidMarksPreference, enabled ? 1 : 0);
                PlayerPrefs.Save();
            });
            menu.AddItem("Rubber Buildup", preview.RubberBuildupEnabled, () =>
            {
                bool enabled = !preview.RubberBuildupEnabled;
                preview.SetRubberBuildupEnabled(enabled);
                PlayerPrefs.SetInt(RubberBuildupPreference, enabled ? 1 : 0);
                PlayerPrefs.Save();
            });
        }
        if (preview?.SessionRun != null)
            menu.AddItem("Night Sky", preview.TrackSkyIsNight, ToggleTrackSky);
        if (developmentPractice && preview?.SupportsGrandstands == true)
            menu.AddItem("Grandstands", preview.GrandstandsVisible, TogglePracticeGrandstands);
        if (preview?.SupportsCarDetail == true)
            menu.AddItem("Car LOD - " + (preview.CarDetailIndex + 1), false, OpenCarDetailSelection);
        if (preview != null)
            menu.AddItem("Track Anti-Aliasing - " + GameSettings.TrackMsaaLabel(settings.TrackMsaaSamples),
                false, OpenTrackMsaaPicker);
        if (preview?.SessionRun != null)
        {
            menu.AddItem($"Tire Wear Rate - {preview.TireWearRate}x", false, OpenTrackTireWearPicker);
            if (CanCallCaution)
                menu.AddItem("Call Caution", false, CallCaution);
            else
                menu.AddDisabledItem("Call Caution", false);
            if (preview.CanTriggerPlayerMechanicalFailure && !sessionInGarage && !PitSettingsOpen)
                menu.AddItem("Trigger Player Mechanical Failure", false, preview.TriggerPlayerMechanicalFailure);
            else
                menu.AddDisabledItem("Trigger Player Mechanical Failure", false);
            if (developmentPractice && !sessionInGarage && !PitSettingsOpen && preview.CanPreviewContactDamage)
            {
                menu.AddItem("Preview Wall Scrape", false, preview.PreviewWallScrape);
                menu.AddItem("Preview Car-to-Car Side Impact", false, preview.PreviewSideImpact);
                menu.AddItem("Preview Tire Doughnut", false, preview.PreviewTireDoughnut);
            }
        }
        menu.DropDown(trackSettingsButton.worldBound, trackSettingsButton, DropdownMenuSizeMode.Content);
    }

    private void OpenTrackTireWearPicker()
    {
        var preview = trackPreview;
        if (preview?.SessionRun == null || trackScreen.parent == null || closeTrackOptionPicker != null)
            return;

        bool wasPaused = sessionPaused;
        sessionPaused = true;
        ApplySessionPlayback();
        closeTrackOptionPicker = GameSettings.OpenTrackOptionPicker(trackScreen.parent, trackScreen, trackSettingsButton,
            "trackTireWear", "Tire Wear Rate", TrackTireWearRates, preview.TireWearRate, rate => $"{rate}x",
            rate => $"Wear all tires at {rate}x the normal rate in this session.",
            "Keep the current tire wear rate.", preview.SetTireWearRate, () =>
            {
                closeTrackOptionPicker = null;
                sessionPaused = wasPaused;
                ApplySessionPlayback();
            });
    }

    private void OpenTrackMsaaPicker()
    {
        if (trackPreview == null || trackPreview.Image == null || trackScreen.parent == null || closeTrackOptionPicker != null)
            return;

        bool wasPaused = sessionPaused;
        sessionPaused = true;
        ApplySessionPlayback();
        closeTrackOptionPicker = GameSettings.OpenTrackMsaaPicker(trackScreen.parent, trackScreen, trackSettingsButton,
            settings.TrackMsaaSamples, settings.SaveTrackMsaaSamples, () =>
            {
                closeTrackOptionPicker = null;
                sessionPaused = wasPaused;
                ApplySessionPlayback();
            });
    }

    private void ApplySessionPlayback()
    {
        if (sessionPlaybackSpeed > 1)
            StopDriverSpeech();
        trackPreview?.SetSessionSpeed(sessionPaused || PitSettingsOpen ? 0 : sessionPlaybackSpeed);
        UpdatePlaybackControls();
    }

    private void UpdatePlaybackControls()
    {
        bool available = activeSession != null && !sessionInGarage && !PitSettingsOpen;
        playSessionButton.SetEnabled(available && sessionPaused);
        pauseSessionButton.SetEnabled(available && !sessionPaused);
        playbackSpeedButton.SetEnabled(available);
        playSessionButton.tooltip = $"Play at {sessionPlaybackSpeed}x (Spacebar)";
        pauseSessionButton.tooltip = "Pause (Spacebar)";
        playbackSpeedButton.text = $"{sessionPlaybackSpeed}x \u25BE";
        playbackSpeedButton.tooltip = $"Playback speed \u00B7 {sessionPlaybackSpeed}x";
    }

    private bool CanCallCaution => activeSession != null && !sessionInGarage && !PitSettingsOpen &&
        trackPreview?.CanRequestCaution == true;

    private void CallCaution()
    {
        if (!CanCallCaution)
            return;

        trackPreview.RequestCaution();
        UpdateSessionLabel();
    }

    private void PlaySession()
    {
        sessionPaused = false;
        ApplySessionPlayback();
    }

    private void PauseSession()
    {
        sessionPaused = true;
        ApplySessionPlayback();
    }

    private void OpenPlaybackSpeedMenu()
    {
        var menu = new GenericDropdownMenu();
        foreach (int speed in SessionPlaybackSpeeds)
        {
            menu.AddItem($"{speed}x", sessionPlaybackSpeed == speed, () =>
            {
                sessionPlaybackSpeed = speed;
                ApplySessionPlayback();
            });
        }
        menu.DropDown(playbackSpeedButton.worldBound, playbackSpeedButton, DropdownMenuSizeMode.Content);
    }

    private void UpdateTrackFlags(SessionTrackState? state, bool oneToGo = false)
    {
        if (state == displayedTrackState && oneToGo == displayedOneToGo)
            return;

        displayedTrackState = state;
        displayedOneToGo = oneToGo;
        practiceFlags.style.display = state.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
        bool returning = state == SessionTrackState.ReturnToPits || state == SessionTrackState.Complete;
        blackPracticeFlag.style.display = returning ? DisplayStyle.Flex : DisplayStyle.None;
        bool stageCheckered = state == SessionTrackState.StageComplete;
        bool checkered = state == SessionTrackState.Checkered || stageCheckered;
        for (int row = 0; row < checkeredFlag.childCount; row++)
        {
            var stripe = checkeredFlag[row];
            for (int column = 0; column < stripe.childCount; column++)
                stripe[column].style.backgroundColor = (row + column) % 2 == 0 ? Color.white :
                    stageCheckered ? (Color)new Color32(66, 199, 100, 255) : Color.black;
        }
        checkeredFlag.style.display = checkered ? DisplayStyle.Flex : DisplayStyle.None;
        primaryPracticeFlag.style.display = checkered || state == SessionTrackState.Pacing ? DisplayStyle.None : DisplayStyle.Flex;
        if (state == SessionTrackState.TrackClosed)
        {
            primaryPracticeFlag.style.backgroundColor = (Color)new Color32(65, 143, 255, 255);
            practiceStateLabel.text = "Track Closed";
        }
        else if (state == SessionTrackState.Pacing)
        {
            practiceStateLabel.text = oneToGo ? "One To Go" : "Pace Laps";
        }
        else if (state == SessionTrackState.TrackOpen)
        {
            primaryPracticeFlag.style.backgroundColor = (Color)new Color32(66, 199, 100, 255);
            practiceStateLabel.text = "Green Flag";
        }
        else if (state == SessionTrackState.WhiteFlag)
        {
            primaryPracticeFlag.style.backgroundColor = Color.white;
            practiceStateLabel.text = "One Lap to Go";
        }
        else if (checkered)
        {
            practiceStateLabel.text = stageCheckered ? "Stage Complete" :
                activeSession?.kind == RaceSessionKind.Race ? "Race Over" : "Checkered Flag - Return to Pits";
        }
        else if (state == SessionTrackState.Caution || state == SessionTrackState.StageEndingUnderCaution ||
            state == SessionTrackState.FinishUnderCaution)
        {
            primaryPracticeFlag.style.backgroundColor = Color.yellow;
            practiceStateLabel.text = state == SessionTrackState.FinishUnderCaution ? "Race Over Under Caution" : oneToGo ? "One To Go" : "Caution";
        }
        else if (state == SessionTrackState.RedFlag)
        {
            primaryPracticeFlag.style.backgroundColor = ScoringRed;
            practiceStateLabel.text = "Red Flag";
        }
        else if (returning)
        {
            primaryPracticeFlag.style.backgroundColor = ScoringRed;
            practiceStateLabel.text = "Return to Pits";
        }
        practiceFlags.tooltip = state.HasValue ? practiceStateLabel.text : string.Empty;
    }

    private void OpenTrackSnapshotDialog()
    {
        var preview = trackPreview;
        if (preview?.CanSaveSnapshot != true || trackSnapshotDialog != null || snapshotSaveCancellation != null ||
            trackScreen.parent == null || !trackScreen.enabledInHierarchy)
            return;

        var overlay = new VisualElement { name = "trackSnapshotDialog" };
        SettingsFormStyle.Apply(overlay);
        overlay.AddToClassList("settings-confirmation-overlay");
        var dialog = CareerSetup.CreateDialog(overlay, "Save Track Snapshot");
        dialog.style.width = 420;

        var comment = SettingsFormStyle.StyleField(new TextField("Comment (optional)")
        {
            name = "trackSnapshotComment",
            multiline = true
        });
        comment.style.whiteSpace = WhiteSpace.Normal;
        var commentInput = comment.Q(className: "unity-base-text-field__input");
        commentInput.style.whiteSpace = WhiteSpace.Normal;
        commentInput.Query<TextElement>().ForEach(text =>
        {
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.minWidth = 0;
        });
        comment.style.height = 110;
        comment.style.flexGrow = 0;
        comment.style.flexShrink = 0;
        dialog.Add(comment);

        var statusRow = new VisualElement();
        statusRow.style.flexDirection = FlexDirection.Row;
        statusRow.style.alignItems = Align.Center;
        statusRow.style.height = 32;
        statusRow.style.flexShrink = 0;
        const float activitySize = 18;
        var activity = TrackIndicatorIcon(tireWear: true, size: activitySize);
        activity.style.width = activity.style.height = activitySize;
        activity.style.flexShrink = 0;
        activity.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50));
        activity.style.marginRight = 7;
        activity.style.display = DisplayStyle.None;
        statusRow.Add(activity);
        var status = SettingsFormStyle.Label(string.Empty, "settings-validation-summary");
        status.style.flexGrow = 1;
        statusRow.Add(status);
        dialog.Add(statusRow);

        var actions = new VisualElement();
        actions.AddToClassList("settings-footer");
        var save = SettingsFormStyle.Button("Save Snapshot", null, primary: true);
        MarkDevelopmentButton(save);
        save.tooltip = "Save the last 15 seconds with your comment.";
        var cancel = SettingsFormStyle.Button("Cancel", null);
        cancel.tooltip = "Close the dialog without saving a snapshot.";
        save.clicked += Save;
        cancel.clicked += Cancel;
        actions.Add(save);
        actions.Add(cancel);
        dialog.Add(actions);

        overlay.RegisterCallback<KeyDownEvent>(evt =>
        {
            if (evt.keyCode != KeyCode.Escape) return;
            Cancel();
            evt.StopPropagation();
        }, TrickleDown.TrickleDown);

        trackSnapshotDialog = overlay;
        ReleaseTrackPointer();
        HideTrackIconTooltip();
        PauseSession();
        trackScreen.SetEnabled(false);
        trackScreen.parent.Add(overlay);
        comment.Focus();

        void Cancel()
        {
            if (snapshotSaveCancellation == null)
            {
                CloseTrackSnapshotDialog();
                return;
            }

            snapshotSaveCancellation.Cancel();
            cancel.SetEnabled(false);
            SettingsFormStyle.SetValidationMessage(status, "Cancelling...", false);
        }

        async void Save()
        {
            if (snapshotSaveCancellation != null)
                return;

            using var cancellation = new System.Threading.CancellationTokenSource();
            snapshotSaveCancellation = cancellation;
            string note = comment.value;
            comment.SetEnabled(false);
            save.SetEnabled(false);
            cancel.Focus();
            SettingsFormStyle.SetValidationMessage(status, "Saving snapshot...", false);
            activity.style.display = DisplayStyle.Flex;
            float rotation = 0f;
            var animation = activity.schedule.Execute(() =>
            {
                rotation = (rotation + 12f) % 360f;
                activity.style.rotate = new Rotate(new Angle(rotation));
            }).Every(30);
            try
            {
                await Awaitable.NextFrameAsync(cancellation.Token);
                string path = await preview.SaveSnapshotAsync(note, cancellation.Token);
                if (trackSnapshotDialog != overlay)
                    return;

                snapshotStatus.text = "Snapshot saved";
                snapshotStatus.tooltip = path;
                snapshotStatus.style.display = DisplayStyle.Flex;
                Debug.Log($"Track snapshot saved to {path}");
                CloseTrackSnapshotDialog();
            }
            catch (System.OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                if (trackSnapshotDialog == overlay)
                    CloseTrackSnapshotDialog();
            }
            catch (System.Exception error)
            {
                if (trackSnapshotDialog != overlay)
                    return;
                if (cancellation.IsCancellationRequested)
                {
                    CloseTrackSnapshotDialog();
                    return;
                }

                Debug.LogWarning($"Track snapshot save failed: {error.Message}");
                SettingsFormStyle.SetValidationMessage(status, "Could not save the snapshot. Try again or cancel.", true);
                comment.SetEnabled(true);
                save.SetEnabled(true);
                comment.Focus();
            }
            finally
            {
                animation.Pause();
                activity.style.display = DisplayStyle.None;
                snapshotSaveCancellation = null;
            }
        }
    }

    private void CloseTrackSnapshotDialog(bool resume = true)
    {
        if (trackSnapshotDialog == null)
            return;

        if (!resume)
            snapshotSaveCancellation?.Cancel();
        trackSnapshotDialog.RemoveFromHierarchy();
        trackSnapshotDialog = null;
        trackScreen.SetEnabled(true);

        if (resume && activeSession != null && trackPreview?.SessionComplete == false)
        {
            PlaySession();
            nextTrackCameraCut = Time.unscaledTimeAsDouble + CameraCycleIntervalSeconds;
        }
        if (resume)
            snapshotButton.Focus();
    }

    private void UpdateCautionReason(string reason)
    {
        string text = reason ?? string.Empty;
        if (cautionReasonLabel.text == text)
            return;

        cautionReasonLabel.text = text;
        cautionReasonLabel.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private void UpdateSessionLabel()
    {
        snapshotButton.SetEnabled(trackPreview.CanSaveSnapshot);
        var run = trackPreview.SessionRun;
        playerPitStatus.text = trackPreview.PlayerPitStatus;
        var state = trackPreview.TrackState;
        UpdateTrackFlags(state, trackPreview.OneToGoBeforeGreen);
        string cautionReason = trackPreview.CautionReason;
        UpdateCautionReason(cautionReason);
        bool underCaution = trackPreview.IsUnderCaution;
        ReportDriverIncidents(run);
        ReportSpotter(run);
        trackPreview.UpdateRaceStatusAnnouncement();
        ReportInitialRolloutRadioCheck(run);
        ReportInitialGreenDriverCall();
        ReportRoutineDriverHandling(run);
        if (settings.DriverFrequency != GameSettings.DriverCallFrequency.Low &&
            underCaution && !driverWasUnderCaution && run.PlayerCompletedGreenFlagLap &&
            run.PreciseElapsed - lastDriverIncidentTime > 5d)
            ShowDriverMessage(DriverHandlingReply(run));
        driverWasUnderCaution = underCaution;
        ReportDriverPace(run);
        string luckyDog = trackPreview.LuckyDogMessage;
        luckyDogLabel.text = luckyDog;
        luckyDogLabel.style.display = luckyDog.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private void ReportSpotter(RaceSessionRun run)
    {
        var call = playerSpotter.Observe(trackPreview, run, settings.SpotterFrequency);
        if (call == SpotterCall.None)
            return;

        AppendRadioMessage(RadioSpeaker.Spotter, PlayerSpotter.Text(call));
        var spotter = settings.SpotterRadio;
        if (!spotter.Enabled || spotter.Volume <= 0 || sessionPlaybackSpeed > 1)
            return;

        bool caution = call == SpotterCall.Yellow || PlayerSpotter.IsWreckCautionCall(call);
        PlayOrQueueRadio(run, () =>
        {
            if (caution && !trackPreview.IsUnderCaution)
                return;

            driverRadioAudio ??= new TrackDriverRadioAudio(transform);
            driverRadioAudio.TryPlaySpotter(run, call, spotter.Voice, spotter.Volume / 100f);
        }, waitSeconds: caution ? 8d : 0d);
    }

    private void ReportDriverPace(RaceSessionRun run)
    {
        if (driverPaceRun != run)
        {
            driverPaceRun = run;
            driverPositionSamples.Clear();
            nextDriverPositionSample = nextDriverPerformanceCall = nextRealTimeDriverPerformanceCall = 0d;
            driverOpponentsAhead = 0;
            driverLeadingSince = null;
            driverAnnouncedLead = false;
            fastDriverLaps = 0;
            observedDriverGreenLaps = observedDriverPitStops = slowDriverLaps = driverPostStopLaps = 0;
            latestDriverGreenLap = driverPreStopLap = driverPostStopLapTotal = 0f;
        }

        int stops = trackPreview.PlayerCompletedPitStops;
        if (stops != observedDriverPitStops)
        {
            observedDriverPitStops = stops;
            driverPreStopLap = latestDriverGreenLap;
            latestDriverGreenLap = driverPostStopLapTotal = 0f;
            driverPostStopLaps = slowDriverLaps = fastDriverLaps = 0;
        }

        double now = run.PreciseElapsed;
        bool racing = trackPreview.IsUnderGreen && trackPreview.PlayerOnRacingSurface &&
            !run.Finished(0) && !run.Retired(0) && !run.HasTerminalFailure(0) && run.FlatTireMask(0) == 0;
        bool positiveConditions = racing && run.IsRace && run.DriverPaceActive;
        if (!positiveConditions)
        {
            driverOpponentsAhead = 0;
            driverLeadingSince = null;
            fastDriverLaps = 0;
        }
        if (!racing)
        {
            driverPositionSamples.Clear();
            slowDriverLaps = 0;
        }

        bool losingPositions = false;
        bool gainingPositions = false;
        if (racing && run.IsRace && now >= nextDriverPositionSample)
        {
            nextDriverPositionSample = now + 1d;
            while (driverPositionSamples.Count > 0 && now - driverPositionSamples.Peek().Time > DriverPositionWindow)
                driverPositionSamples.Dequeue();
            int position = run.PlayerRacePosition();
            losingPositions = driverPositionSamples.Any(sample => position - sample.Position >= 4);
            gainingPositions = driverPositionSamples.Any(sample => sample.Position - position >= 4);
            ulong passedCars = positiveConditions ? ObservePositiveDriverPosition(position, now) : 0;
            driverPositionSamples.Enqueue((now, position, passedCars));
        }

        bool worseAfterStop = false;
        if (run.PlayerGreenFlagLaps != observedDriverGreenLaps)
        {
            observedDriverGreenLaps = run.PlayerGreenFlagLaps;
            latestDriverGreenLap = run.PlayerLastGreenLap;
            if (racing)
            {
                float fieldLap = run.RecentFieldGreenLap();
                slowDriverLaps = fieldLap > 0f && latestDriverGreenLap >= fieldLap * 1.05f ? slowDriverLaps + 1 : 0;
                fastDriverLaps = positiveConditions && fieldLap > 0f && latestDriverGreenLap <= fieldLap * .98f
                    ? fastDriverLaps + 1 : 0;

                if (driverPreStopLap > 0f)
                {
                    driverPostStopLapTotal += latestDriverGreenLap;
                    if (++driverPostStopLaps == 2)
                    {
                        worseAfterStop = driverPostStopLapTotal / 2f >= driverPreStopLap * 1.03f;
                        driverPreStopLap = 0f;
                    }
                }
            }
        }

        if (settings.DriverFrequency != GameSettings.DriverCallFrequency.High || !racing ||
            now < nextDriverPerformanceCall || Time.unscaledTimeAsDouble < nextRealTimeDriverPerformanceCall ||
            now - lastDriverIncidentTime <= 5d)
            return;

        var lines = worseAfterStop ? WorseAfterStopRadioLines :
            losingPositions ? LosingPositionsRadioLines : slowDriverLaps >= 2 ? SlowPaceRadioLines : null;
        if (lines == null && positiveConditions && !sessionPaused && TrackRadioReady)
        {
            lines = PositiveDriverLines(run, now, gainingPositions);
            if (lines != null)
                nextRoutineDriverComment = now + driverRadioRandom.Next(45, 91);
        }
        if (lines == null)
            return;

        ShowDriverMessage("Driver: " + lines[driverRadioRandom.Next(lines.Length)]);
        nextDriverPerformanceCall = now + DriverPerformanceCallCooldown;
        nextRealTimeDriverPerformanceCall = Time.unscaledTimeAsDouble + 8d;
        driverPositionSamples.Clear();
        slowDriverLaps = fastDriverLaps = 0;
    }

    private void ReportDriverIncidents(RaceSessionRun run)
    {
        if (driverIncidentRun != run)
        {
            driverIncidentRun = run;
            reportedDriverFlats = 0;
            reportedDriverWrecks = 0;
            reportedDriverFailure = null;
            lastDriverIncidentTime = double.NegativeInfinity;
        }

        const int player = 0;
        int flats = run.FlatTireMask(player);
        int newFlats = flats & ~reportedDriverFlats;
        bool wrecked = run.PlayerWreckCount > reportedDriverWrecks;
        string failure = run.HasTerminalFailure(player) ? run.MechanicalFailure(player) : null;
        bool newFailure = failure != null && failure != reportedDriverFailure;
        reportedDriverFlats = flats;
        reportedDriverWrecks = run.PlayerWreckCount;
        reportedDriverFailure = failure;

        if (newFlats == 0 && !wrecked && !newFailure)
            return;

        var messages = new List<string>(3);
        if (newFlats != 0)
        {
            string[] corners = FooterTireLabels.Where((_, corner) => (newFlats & (1 << corner)) != 0).ToArray();
            messages.Add(corners.Length == 1 ? $"I've got a flat {corners[0].ToLowerInvariant()}."
                : "I've got more than one tire down.");
        }
        if (wrecked)
            messages.Add("I wrecked it. The car took a hit.");
        if (newFailure)
        {
            messages.Add(failure switch
            {
                "Blown Engine" => "The motor just let go.",
                "Overheating Engine" => "It's overheating. I'm losing power.",
                "Transmission Failure" => "I've lost the gearbox.",
                "Rear Gear Failure" => "Something let go in the rear gear.",
                _ => "Something broke. I'm losing power."
            });
        }

        if (settings.DriverFrequency == GameSettings.DriverCallFrequency.High)
            ShowDriverMessage("Driver: " + string.Join(" ", messages), urgent: true, spokenLines: messages);
        lastDriverIncidentTime = run.PreciseElapsed;
    }

    private void CompleteSession(RaceSession session, List<SessionCarResult> results)
    {
        try
        {
            SaveSessionResults(activeRace, new[] { (Session: session, Results: results) });
        }
        catch (System.Exception ex) when (ex is IOException || ex is System.UnauthorizedAccessException)
        {
            raceEventView.ShowEvent("Could not save the session result. " + ex.Message);
            return;
        }

        ShowCompletedSessionResults(session);
    }

    private void ShowCompletedSessionResults(RaceSession session)
    {
        RefreshTeamBalance();
        raceEventView.ShowResults(session);
    }

    private void SaveSessionResults(ScheduledRace race,
        IReadOnlyList<(RaceSession Session, List<SessionCarResult> Results)> results, System.DateTime? skipToDate = null,
        System.DateTime? calendarLimit = null)
    {
        var season = activeCareer.schedule;
        var previousCondition = race.playerCondition;
        var previousSessions = results.Select(item => (item.Session, item.Session.results,
            item.Session.temporaryResults, item.Session.completed, item.Session.practiceWear, item.Session.qualifyingOrder,
            item.Session.playerContacts, item.Session.playerReport)).ToArray();
        int inboxCount = activeCareer.inbox?.Count ?? 0;
        var wearBefore = new Dictionary<(TeamCar Car, CarComponent Component), float>();
        var track = catalog.Find(race.trackId)?.Definition;
        var wearRandom = new System.Random();
        long previousBalance = activeCareer.teamBalance;
        long previousRacePurse = race.purse;
        long previousPayroll = season.payrollPaid;
        long previousSponsorIncome = season.sponsorIncome;
        long previousRaceSponsorIncome = race.sponsorIncome;
        var previousSponsorPayments = race.sponsorPayments;
        var previousRaceExpenses = race.expenses;
        var previousSponsor = activeCareer.PrimarySponsor;
        string previousDate = activeCareer.currentDate;
        bool previouslyCompleted = race.completed;
        var previousArchives = activeCareer.completedSeasons;
        var previousRanking = (activeCareer.previousSeasonRankingYear, activeCareer.previousSeasonRank, activeCareer.previousSeasonFieldSize);
        var previousPrizeAwards = activeCareer.seasonPrizeAwards;
        double previousPointsFundMultiplier = activeCareer.pointsFundMultiplier;
        System.Action undoRepairs = null;
        System.Action undoMorale = null;
        System.Action undoResignations = null;
        System.Action undoMerchandising = null, undoRolloverMerchandising = null;
        System.Action undoDriverProgress = null;
        System.Action undoEmployeeProgress = null;
        try
        {
            foreach (var item in results)
            {
                var session = item.Session;
                var player = race.playerSkipped ? null : item.Results.Find(result => result.carNumber == race.carNumber && result.car != null);
                var playerWear = player == null ? null : TeamCar.Components.Select(component => (float)player.car.ComponentWear(component)).ToArray();
                if (!session.Completed && track != null && session.kind != RaceSessionKind.Qualifying)
                {
                    if (session.kind == RaceSessionKind.Practice)
                        session.practiceWear = new List<PracticeWear>();
                    foreach (var car in item.Results.Select(result => result.car).Where(car => car != null).Distinct())
                    {
                        float practiceAmount = 0f;
                        if (session.kind == RaceSessionKind.Practice)
                        {
                            practiceAmount = (float)wearRandom.NextDouble() * 0.05f;
                            session.practiceWear.Add(new PracticeWear { chassis = car.chassisNumber, amount = practiceAmount });
                        }
                        else
                        {
                            practiceAmount = race.sessions.Where(previous => previous.kind == RaceSessionKind.Practice)
                                .Sum(previous => previous.practiceWear?.Find(wear => wear.chassis == car.chassisNumber)?.amount ?? 0f);
                        }

                        foreach (var component in TeamCar.Components)
                        {
                            if (component == CarComponent.Aerodynamics)
                                continue;
                            bool minimalBrakes = component == CarComponent.Brakes && track.majorStyle != "Road" &&
                                track.lengthMiles >= 1.5f;
                            float amount = session.kind == RaceSessionKind.Practice
                                ? practiceAmount * (minimalBrakes ? 0.2f : 1f)
                                : Mathf.Min(SessionWear.RaceAmount(component, track, wearRandom), 0.55f - practiceAmount);
                            ref float wear = ref car.ComponentWear(component);
                            wearBefore.TryAdd((car, component), wear);
                            wear = Mathf.Clamp01(wear + amount);
                        }
                    }
                }
                session.completed = true;
                if (player != null)
                {
                    session.playerReport = new PlayerSessionReport(player, item.Results.Count, playerWear);
                    race.playerCondition = player.trackCondition ?? EventCarCondition.Capture(player.car, player.damageAtFinish);
                }
                session.playerContacts = item.Results.FirstOrDefault(result => result.contacts?.Count > 0)?.contacts;
                session.results = item.Results;
                session.temporaryResults = null;
                if (session.kind != RaceSessionKind.Race)
                {
                    if (session.kind == RaceSessionKind.Qualifying)
                        session.qualifyingOrder = item.Results.Select(result => result.carNumber).ToArray();

                    continue;
                }

                session.results = item.Results;
                var payouts = RaceFinances.Payouts(race.purse, session.results.Count, activeCareer.SeriesRules);
                if (activeCareer.SeriesRules.racePayoutsByPosition?.Length > 0)
                    race.purse = payouts.Sum();
                for (int i = 0; i < session.results.Count; i++)
                    session.results[i].winnings = payouts[i];
                if (!race.playerSkipped)
                    activeCareer.teamBalance += session.results.Find(result => result.carNumber == race.carNumber)?.winnings ?? 0;
                race.completed = true;
            }

            if (!previouslyCompleted && race.completed)
            {
                undoMorale = RaceMorale.Apply(activeCareer, race);
                undoDriverProgress = DriverRaceProgress.Apply(activeCareer, race, track);
                undoEmployeeProgress = EmployeeRaceProgress.Apply(activeCareer, race, track);
                CrewChiefMail.SendRecap(activeCareer, race);
                BroadcastCoverage.SendRecaps(activeCareer, race);
                ScenarioMail.MaybeSendPostRace(activeCareer, race);
                long annualPayroll = activeCareer.AnnualPayroll;
                int completedRaces = season.races.Count(item => item.completed);
                long installment = RaceFinances.PayrollInstallment(annualPayroll, season.races.Count, completedRaces);
                activeCareer.teamBalance -= installment;
                season.payrollPaid += installment;
                if (!race.playerSkipped)
                {
                    var enteredCar = EventCar(race);
                    race.expenses = RaceExpenses.Generate(activeCareer.SeriesRules, activeCareer.EngineSupplierFor(enteredCar));
                    activeCareer.teamBalance -= race.expenses.Total;
                }
                int finish = race.playerSkipped ? 0 : race.sessions.Find(session => session.kind == RaceSessionKind.Race)
                    .results.Find(result => result.carNumber == race.carNumber)?.position ?? 0;
                activeCareer.primarySponsor = Sponsorships.Settle(previousSponsor,
                    finish, season.season, out long income, out var payments);
                race.sponsorPayments = payments;
                race.sponsorIncome = income;
                season.sponsorIncome += income;
                activeCareer.teamBalance += income;
            }

            var postRaceDate = skipToDate;
            if (!previouslyCompleted && race.completed && !postRaceDate.HasValue &&
                Career.TryReadDate(race.date, out var raceDate) && raceDate < System.DateTime.MaxValue.Date)
                postRaceDate = raceDate.AddDays(1);

            if (Career.TryReadDate(activeCareer.currentDate, out var currentDate) && postRaceDate.HasValue)
            {
                var seasonStart = new System.DateTime(season.season, 1, 1);
                if (postRaceDate.Value < currentDate)
                    postRaceDate = currentDate;
                else if (currentDate < seasonStart && postRaceDate.Value > seasonStart &&
                    !ScenarioMail.HasSeasonSponsorship(activeCareer))
                    postRaceDate = seasonStart;
            }

            if (postRaceDate.HasValue && !ScenarioMail.HasPending(activeCareer))
                undoMerchandising = activeCareer.SetDate(postRaceDate.Value);

            if (!previouslyCompleted && race.completed && season.races.All(item => item.completed))
            {
                SeasonPrizes.Queue(activeCareer, season, TrackPreview.CreateTimingEntries(activeCareer.cars[0], activeCareer));
                catalog.Refresh();
                activeCareer.schedule = careerSetup.GenerateSeason(activeCareer, season.season + 1);
                var nextSeasonStart = new System.DateTime(activeCareer.schedule.season, 1, 1);
                if ((!calendarLimit.HasValue || nextSeasonStart <= calendarLimit.Value) &&
                    !ScenarioMail.HasPending(activeCareer) &&
                    (!Career.TryReadDate(activeCareer.currentDate, out var rolloverDate) || rolloverDate < nextSeasonStart))
                    undoRolloverMerchandising = activeCareer.SetSeasonStartDate();
                ScenarioMail.SendSeasonStart(activeCareer);
                var ranking = SeasonSponsorRanking(activeCareer, season);
                activeCareer.previousSeasonRankingYear = season.season;
                activeCareer.previousSeasonRank = ranking.Rank;
                activeCareer.previousSeasonFieldSize = ranking.FieldSize;
                // Persist only the new season's detailed results. Keep the small sponsorship summary.
                activeCareer.completedSeasons = new List<SeasonSchedule>();
            }

            if (!previouslyCompleted && race.completed)
            {
                undoRepairs = UpdateCareerRepairs();
                undoResignations = RaceMorale.ApplyResignations(activeCareer, race, new System.Random());
            }

            if (Career.TryReadDate(activeCareer.currentDate, out var newDate))
            {
                if (Career.TryReadDate(previousDate, out var oldDate))
                {
                    ScenarioMail.SendNewYear(activeCareer, oldDate, newDate);
                    ScenarioMail.SendSolicitations(activeCareer, oldDate, newDate);
                }
                SendSeasonSponsorshipIfDue(newDate);
            }
            CrewChiefMail.SendPreview(activeCareer, catalog, RaceCarBlockReason);
            careerSetup.SaveProgress(activeCareer);
        }
        catch
        {
            foreach (var previous in previousSessions)
            {
                previous.Session.results = previous.results;
                previous.Session.temporaryResults = previous.temporaryResults;
                previous.Session.completed = previous.completed;
                previous.Session.practiceWear = previous.practiceWear;
                previous.Session.qualifyingOrder = previous.qualifyingOrder;
                previous.Session.playerContacts = previous.playerContacts;
                previous.Session.playerReport = previous.playerReport;
            }
            undoResignations?.Invoke();
            undoRepairs?.Invoke();
            undoRolloverMerchandising?.Invoke();
            undoMerchandising?.Invoke();
            activeCareer.teamBalance = previousBalance;
            race.purse = previousRacePurse;
            season.payrollPaid = previousPayroll;
            season.sponsorIncome = previousSponsorIncome;
            race.sponsorIncome = previousRaceSponsorIncome;
            race.sponsorPayments = previousSponsorPayments;
            race.expenses = previousRaceExpenses;
            activeCareer.primarySponsor = previousSponsor;
            undoMorale?.Invoke();
            undoDriverProgress?.Invoke();
            undoEmployeeProgress?.Invoke();
            foreach (var entry in wearBefore)
                entry.Key.Car.ComponentWear(entry.Key.Component) = entry.Value;
            activeCareer.currentDate = previousDate;
            CrewChiefMail.UndoNewMessages(activeCareer, inboxCount);
            race.completed = previouslyCompleted;
            race.playerCondition = previousCondition;
            activeCareer.schedule = season;
            activeCareer.completedSeasons = previousArchives;
            activeCareer.seasonPrizeAwards = previousPrizeAwards;
            activeCareer.pointsFundMultiplier = previousPointsFundMultiplier;
            (activeCareer.previousSeasonRankingYear, activeCareer.previousSeasonRank, activeCareer.previousSeasonFieldSize) = previousRanking;
            throw;
        }
        if (undoResignations != null)
            RefreshDriverLabel(activeCareer);
        if (activeCareer.schedule != season && garageScreen.Q("resultsPage").style.display == DisplayStyle.Flex)
            BuildTeamResults(null);
    }

    private void LeaveRaceEvent()
    {
        if (developmentPractice)
        {
            ReturnToGarage();
            return;
        }

        if (sessionInGarage)
            ReturnToGarage();
        activeRace = null;
        raceEventView.Screen.style.display = DisplayStyle.None;
        garageScreen.style.display = DisplayStyle.Flex;
        RefreshCareerDate();
        RefreshSchedule();
        int shop = System.Array.FindIndex(garagePages, page => page.name == "shopPage");
        DisplayGaragePage(shop);
        garageTabs[shop].Focus();
    }

    private string[] ActiveSponsorNames() => SponsorNames(activeCareer);

    private static string[] SponsorNames(Career career)
    {
        string sponsor = SponsorName(career);
        return sponsor == null ? System.Array.Empty<string>() : new[] { sponsor };
    }

    private string ActiveSponsorName() => SponsorName(activeCareer);

    private static string SponsorName(Career career) => career?.PrimarySponsor is SponsorContract contract
        ? Sponsorships.CompanyName(contract.offer.companyId) : null;

    private void OpenTrack(TrackCatalog.Entry track, RaceSession session, bool restart, int carNumber, bool night = false, TeamCar playerCar = null)
    {
        if (track == null)
            return;

        if (restart || trackPreview == null || trackPreview.SessionRun != null || previewTrack != track || previewCarNumber != carNumber)
        {
            if (trackPreview != null)
            {
                trackPreview.FinishPracticeSetups();
        trackPreview.FinishGarageRun("Session ended");
                trackPreview.gameObject.SetActive(false);
                Destroy(trackPreview.gameObject);
            }
            raceViewport.style.backgroundImage = StyleKeyword.None;
            var preview = new GameObject(track.Definition.name + " Preview");
            preview.transform.SetParent(transform, false);
            displayedTimingRevision = -1;
            nextStandingsRefresh = 0f;
            timingCells.Clear();
            scoringPositions.Clear();
            scoringDriverNames.Clear();
            scoringStandingsWidth = 0f;
            trackStandings.style.minWidth = StyleKeyword.Null;
            trackTimingRows.Clear();
            raceStartFireworksWereActive = false;
            trackPreview = preview.AddComponent<TrackPreview>();
            trackPreview.CanPlayAnnouncerSpeech = () => TrackRadioReady;
            trackPreview.PlayerRacePitDeparting += ReportPlayerRacePitDeparture;
            trackPreview.SetCollisionsEnabled(true);
            trackPreview.TrafficLaneChangesEnabled = true;
            trackPreview.SetPreferredLineVisible(PlayerPrefs.GetInt(PreferredLinePreference, 1) != 0);
            trackPreview.SetMarblesEnabled(PlayerPrefs.GetInt(MarblesPreference, 1) != 0);
            trackPreview.SetLooseCarSkidMarksEnabled(PlayerPrefs.GetInt(LooseCarSkidMarksPreference, 1) != 0);
            trackPreview.SetRubberBuildupEnabled(PlayerPrefs.GetInt(RubberBuildupPreference, 1) != 0);
            if (developmentPracticeFromSchedule && session.kind == RaceSessionKind.Practice)
                trackPreview.InitializeSolo(track.Definition, ActiveSponsorNames(), playerCar, night);
            else
                trackPreview.Initialize(track.Definition, carNumber, ActiveSponsorNames(), playerCar ?? EventCar(activeRace), night,
                    rivalCars: EventServiceCareer?.rivalCars, rivalSeriesId: EventServiceCareer?.SeriesRules.id);
            previewTrack = track;
            previewCarNumber = carNumber;
            trackSessionMap.SetPreview(trackPreview.Image != null ? trackPreview : null);
            if (trackPreview.Image != null)
            {
                var savedAngle = (TrackPreview.CameraAngle)PlayerPrefs.GetInt(TrackCameraAnglePreference);
                ApplyTrackCameraSelection(savedAngle);
                raceViewport.style.backgroundImage = Background.FromRenderTexture(trackPreview.Image);
            }
        }

        if (session.kind == RaceSessionKind.Practice)
            scoringColumn = ScoringColumn.BestLap;
        else if (scoringColumn == ScoringColumn.BestLap)
            scoringColumn = ScoringColumn.Interval;
        UpdateScoringColumnButton();

        cycleTrackCameraButton.SetEnabled(trackPreview.Image != null);
        driverRadioButton.SetEnabled(trackPreview.Image != null);
        StopDriverSpeech();
        if (session.kind == RaceSessionKind.Race)
            PreparePitReleaseRadio();
        nextRoutineDriverComment = 0d;
        trackRadioLog.contentContainer.Clear();
        trackRadioLog.scrollOffset = Vector2.zero;
        UpdateDriverPaceIndicator(DriverPaceMode.Normal);
        driverWasUnderCaution = false;
        System.Array.Clear(driverHandlingByPhase, 0, driverHandlingByPhase.Length);
        UpdateCautionReason(trackPreview.CautionReason);
        var trackName = trackScreen.Q<Label>("selectedTrackName");
        trackName.text = $"{track.Definition.name} - {session.name}";
        trackName.tooltip = trackName.text;
        var seriesName = trackScreen.Q<Label>("trackSeriesName");
        RacingSeries series;
        if (developmentPractice && !developmentPracticeFromSchedule)
        {
            string model = playerCar?.modelResource;
            series = RacingSeries.Catalog.FirstOrDefault(item =>
                item.carModel == model || item.ManufacturerChoices.Any(make => item.ModelFor(make) == model))
                ?? RacingSeries.ForId("nascar-cup");
            seriesName.text = series.name;
        }
        else
        {
            var career = developmentPracticeFromSchedule ? developmentPracticeCareer : activeCareer;
            series = career.SeriesRules;
            seriesName.text = careerSetup.SeriesName(career);
        }
        seriesName.tooltip = seriesName.text;
        SetTrackHeaderLogo("trackVenueLogo", SeriesSettingsStore.LoadArtwork(track.Definition.logo));
        SetTrackHeaderLogo("trackSeriesLogo", series.Logo);
        trackPreview.gameObject.SetActive(true);
        garageScreen.style.display = DisplayStyle.None;
        SetTrackFpsVisible(showTrackFps);
        HideTrackIconTooltip();
        scoringFlagState = null;
        scoringFlag.style.backgroundColor = session.kind == RaceSessionKind.Race ? Color.clear : StyleKeyword.Null;
        trackScreen.style.display = DisplayStyle.Flex;
        returnToGarageButton.Focus();
    }

    private void SetTrackHeaderLogo(string elementName, Texture2D artwork)
    {
        var logo = trackScreen.Q<Image>(elementName);
        logo.image = artwork;
        logo.scaleMode = ScaleMode.ScaleToFit;
        logo.style.display = artwork == null ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private Rect RaceImageRect()
    {
        if (trackPreview == null || trackPreview.Image == null)
            return Rect.zero;

        var viewport = raceViewport.contentRect;
        float aspect = (float)trackPreview.Image.width / trackPreview.Image.height;
        // Match the centered cover scaling used by the viewport background.
        float width = Mathf.Max(viewport.width, viewport.height * aspect);
        return new Rect(0f, 0f, width, width / aspect) { center = viewport.center };
    }

    private void TrackViewportGeometryChanged(GeometryChangedEvent evt) => UpdateOverheadViewportAspect();

    private void UpdateOverheadViewportAspect()
    {
        if (trackPreview?.ViewAngle != TrackPreview.CameraAngle.Overhead)
            return;

        var viewport = raceViewport.contentRect;
        if (viewport.width > 0f && viewport.height > 0f)
            trackPreview.SetOverheadViewportAspect(viewport.width / viewport.height);
    }

    private void ZoomTrack(WheelEvent evt)
    {
        var imageRect = RaceImageRect();
        if (!evt.ctrlKey || !imageRect.Contains(evt.localMousePosition) || Mathf.Approximately(evt.delta.y, 0f) ||
            trackPreview?.CanZoom != true)
            return;

        var viewportPoint = ToRaceViewport(imageRect, evt.localMousePosition);
        trackPreview.Zoom(evt.delta.y, viewportPoint * 2f - Vector2.one);
        evt.StopPropagation();
    }

    private void BeginTrackPointer(PointerDownEvent evt)
    {
        if (!RaceImageRect().Contains(evt.localPosition))
            return;

        if (evt.button == 2)
        {
            ResetTrackCamera();
            evt.StopPropagation();
            return;
        }

        bool overhead = trackPreview.ViewAngle == TrackPreview.CameraAngle.Overhead;
        bool playerDrag = trackPreview.ViewAngle == TrackPreview.CameraAngle.Player &&
            (evt.button == 0 || (evt.button == 1 && evt.shiftKey));
        if (dragPointerId != -1 || !(playerDrag || (overhead && evt.button == 0)))
            return;

        dragPointerId = evt.pointerId;
        trackDragButton = evt.button;
        rotateTrackDrag = !overhead && evt.button == 0 && evt.shiftKey;
        dragStart = evt.localPosition;
        previousPointerPosition = dragStart;
        isDragging = false;
        raceViewport.CapturePointer(dragPointerId);
        evt.StopPropagation();
    }

    private void MoveTrackPointer(PointerMoveEvent evt)
    {
        if (evt.pointerId != dragPointerId)
            return;

        Vector2 position = evt.localPosition;
        if (!isDragging && (position - dragStart).sqrMagnitude < 16f)
            return;

        isDragging = true;
        var imageRect = RaceImageRect();
        if (imageRect.height > 0f)
        {
            Vector2 delta = (position - previousPointerPosition) / imageRect.height;
            if (rotateTrackDrag)
                trackPreview.Rotate(delta.x);
            else if (trackDragButton == 0)
                trackPreview.Pan(delta);
            else if (evt.shiftKey)
                trackPreview.Tilt(delta.y);
        }
        previousPointerPosition = position;
        evt.StopPropagation();
    }

    private void EndTrackPointer(PointerUpEvent evt)
    {
        if (evt.pointerId != dragPointerId || evt.button != trackDragButton)
            return;

        var imageRect = RaceImageRect();
        Vector2 position = evt.localPosition;
        if (trackPreview?.ViewAngle == TrackPreview.CameraAngle.Player && trackDragButton == 0 &&
            !rotateTrackDrag && !isDragging && (position - dragStart).sqrMagnitude < 16f && imageRect.Contains(position))
            trackPreview.SelectCar(ToRaceViewport(imageRect, position));

        ReleaseTrackPointer();
        evt.StopPropagation();
    }

    private void LoseTrackPointer(PointerCaptureOutEvent evt)
    {
        if (evt.pointerId == dragPointerId)
            dragPointerId = -1;
    }

    private void ReleaseTrackPointer()
    {
        if (dragPointerId == -1)
            return;

        int pointerId = dragPointerId;
        dragPointerId = -1;
        raceViewport.ReleasePointer(pointerId);
    }

    private static Vector2 ToRaceViewport(Rect imageRect, Vector2 position)
    {
        return new Vector2((position.x - imageRect.xMin) / imageRect.width,
            (imageRect.yMax - position.y) / imageRect.height);
    }

    private bool IsTrackCameraAvailable(TrackPreview.CameraAngle angle) =>
        System.Enum.IsDefined(typeof(TrackPreview.CameraAngle), angle) &&
        (angle != TrackPreview.CameraAngle.PitBox || trackPreview.CanUsePitBoxCamera);

    private TrackPreview.CameraAngle NextAvailableCamera(TrackPreview.CameraAngle angle)
    {
        int index = System.Array.IndexOf(TrackCameraChoices, angle);
        do
        {
            index = (index + 1) % TrackCameraChoices.Length;
            angle = TrackCameraChoices[index];
        }
        while (angle is TrackPreview.CameraAngle.Cycle or TrackPreview.CameraAngle.Overhead ||
            !IsTrackCameraAvailable(angle));
        return angle;
    }

    private void SelectTrackCamera(TrackPreview.CameraAngle angle)
    {
        if (trackPreview?.Image == null || !IsTrackCameraAvailable(angle))
            return;

        ReleaseTrackPointer();
        ApplyTrackCameraSelection(angle);
        PlayerPrefs.SetInt(TrackCameraAnglePreference, (int)trackCameraSelection);
        PlayerPrefs.Save();
    }

    private void ApplyTrackCameraSelection(TrackPreview.CameraAngle angle)
    {
        usingFireworksSpotter = false;
        trackCameraSelection = IsTrackCameraAvailable(angle) ? angle : TrackPreview.CameraAngle.Player;
        if (trackCameraSelection == TrackPreview.CameraAngle.Cycle)
        {
            if (trackPreview.ViewAngle == TrackPreview.CameraAngle.Overhead)
                trackPreview.SetCameraAngle(NextAvailableCamera(trackPreview.ViewAngle));
            nextTrackCameraCut = Time.unscaledTimeAsDouble + CameraCycleIntervalSeconds;
        }
        else
            trackPreview.SetCameraAngle(trackCameraSelection);
        UpdateOverheadViewportAspect();
        UpdateTrackCameraLabel();
    }

    private void UpdateTrackCameraLabel()
    {
        cycleTrackCameraButton.tooltip = trackPreview.ViewAngle switch
        {
            TrackPreview.CameraAngle.Overhead =>
                "Choose a track camera. Drag the overhead view to pan, Ctrl + mouse wheel to zoom, and middle-click to reset.",
            TrackPreview.CameraAngle.TV =>
                "Choose a track camera. In the race view, Ctrl + mouse wheel zooms and middle-click resets.",
            _ => "Choose a track camera"
        };
        string activeAngle = TrackPreview.CameraAngleName(trackPreview.ViewAngle);
        trackCameraAngle.text = trackCameraSelection == TrackPreview.CameraAngle.Cycle ? $"Cycle / {activeAngle}" : activeAngle;
        var mirror = trackPreview.ViewAngle == TrackPreview.CameraAngle.InCar ? trackPreview.RearViewImage : null;
        trackCockpit.style.display = mirror != null ? DisplayStyle.Flex : DisplayStyle.None;
        trackScreen.EnableInClassList("in-car-view", mirror != null);
        if (mirror != null)
            UpdateTrackCockpit(trackPreview.SelectedCarType);
        cockpitMirrorImage.style.backgroundImage = mirror != null
            ? new StyleBackground(Background.FromRenderTexture(mirror))
            : new StyleBackground(StyleKeyword.None);
    }

    private void UpdateTrackCockpit(CarTypeDefinition carType)
    {
        if (cockpitCarType == carType)
            return;

        if (!string.IsNullOrEmpty(cockpitCarType?.cockpitStyle))
            trackScreen.RemoveFromClassList(cockpitCarType.cockpitStyle);
        cockpitCarType = carType;
        if (!string.IsNullOrEmpty(carType.cockpitStyle))
            trackScreen.AddToClassList(carType.cockpitStyle);

        Vector2 mirrorOffset = carType.rearviewMirrorOffset;
        cockpitMirrorImage.parent.style.translate = new Translate(mirrorOffset.x, mirrorOffset.y, 0f);
    }

    private void OpenTrackCameraMenu()
    {
        if (trackScreen.style.display != DisplayStyle.Flex || trackPreview?.Image == null)
            return;

        var menu = CreateTrackChoiceMenu();
        foreach (var angle in TrackCameraChoices)
        {
            string label = TrackPreview.CameraAngleName(angle);
            if (IsTrackCameraAvailable(angle))
                menu.AddItem(label, angle == trackCameraSelection, () => SelectTrackCamera(angle));
            else
                menu.AddDisabledItem(label, false);
        }
        ShowTrackChoiceMenu(menu, cycleTrackCameraButton);
    }

    private void OpenDriverRadioMenu()
    {
        var run = trackPreview?.SessionRun;
        if (trackScreen.style.display != DisplayStyle.Flex || run == null)
            return;

        var menu = CreateTrackChoiceMenu();
        foreach (var choice in DriverPaceChoices)
        {
            menu.AddItem(choice.Label, run.DriverPace == choice.Mode, () =>
            {
                if (trackScreen.style.display == DisplayStyle.Flex && trackPreview?.SessionRun == run)
                    SendDriverPaceCommand(run, choice.Mode, choice.Label);
            });
            var icon = TrackIndicatorIcon(tireWear: true, size: RadioMenuIconSize);
            icon.style.color = new StyleColor(choice.Color);
            InsertRadioMenuIcon(menu, icon);
        }
        AddRadioMenuDivider(menu);
        AddQuestion("How\u2019s the car?", new Color32(0, 155, 221, 255),
            currentRun => "Driver: " + DriverCarConditionReply(currentRun));
        AddQuestion("How\u2019s the handling?", new Color32(255, 207, 85, 255), DriverHandlingReply);
        AddQuestion("How are the tires?", new Color32(87, 213, 104, 255), DriverTireConditionReply);
        AddRadioMenuDivider(menu);

        const string pitCommand = "Pit next time by";
        if (trackPreview.CanRequestPlayerPit)
        {
            menu.AddItem(pitCommand, false, () =>
            {
                if (trackScreen.style.display != DisplayStyle.Flex || trackPreview?.SessionRun != run ||
                    !trackPreview.CanRequestPlayerPit)
                    return;

                UpdatePlayerPitRequest(queue: true);
                ShowDriverMessage("Driver: " +
                    PitRadioAcknowledgments[driverRadioRandom.Next(PitRadioAcknowledgments.Length)],
                    crewMessage: pitCommand);
            });
        }
        else
            menu.AddDisabledItem(pitCommand, false);
        AddRadioMenuIcon(menu, new Color32(245, 245, 245, 255), DrawRadioWrenchIcon);

        const string stayOut = "Stay out";
        if (trackPreview.CanCancelQueuedPlayerPit)
        {
            menu.AddItem(stayOut, false, () =>
            {
                if (trackScreen.style.display == DisplayStyle.Flex && trackPreview?.SessionRun == run)
                {
                    ShowDriverMessage(trackPreview.TryCancelQueuedPlayerPit()
                        ? "Driver: Copy, staying out."
                        : "Driver: I can't call off the stop now.", crewMessage: stayOut);
                }
            });
        }
        else
            menu.AddDisabledItem(stayOut, false);
        AddRadioMenuIcon(menu, new Color32(245, 245, 245, 255), DrawRadioStayOutIcon);

        const string garageCommand = "Bring it to the garage";
        if (CanRequestGarageVisit)
        {
            menu.AddItem(garageCommand, false, () =>
            {
                if (trackScreen.style.display != DisplayStyle.Flex || trackPreview?.SessionRun != run ||
                    !CanRequestGarageVisit)
                    return;

                VisitGarageDuringSession();
                AppendRadioMessage(RadioSpeaker.Crew, garageCommand);
                PlayDriverMessageAudio(string.Empty, urgent: false, crewMessage: garageCommand);
            });
        }
        else
            menu.AddDisabledItem(garageCommand, false);
        AddRadioMenuIcon(menu, new Color32(245, 245, 245, 255), DrawGarageIcon, RadioMenuIconSlotSize);
        ShowTrackChoiceMenu(menu, driverRadioButton);

        void AddQuestion(string question, Color color, System.Func<RaceSessionRun, string> reply)
        {
            menu.AddItem(question, false, () =>
            {
                if (trackScreen.style.display == DisplayStyle.Flex && trackPreview?.SessionRun == run)
                    ShowDriverMessage(trackPreview.AwaitingInitialRaceGreen
                        ? "Driver: I'm still under caution, dummy!"
                        : trackPreview.PlayerLeavingPitRoad
                            ? "Driver: I'm not even on the track yet, you knucklehead!"
                            : reply(run), crewMessage: question);
            });
            AddRadioMenuIcon(menu, color, DrawRadioQuestionIcon);
        }
    }

    private void ShowDriverMessage(string message, bool urgent = false,
        IReadOnlyList<string> spokenLines = null, string crewMessage = null)
    {
        const string prefix = "Driver: ";
        string text = message.StartsWith(prefix, System.StringComparison.Ordinal) ? message[prefix.Length..] : message;
        if (crewMessage != null)
            AppendRadioMessage(RadioSpeaker.Crew, crewMessage);
        AppendRadioMessage(RadioSpeaker.Driver, text);
        PlayDriverMessageAudio(text, urgent, spokenLines, crewMessage);
    }

    private void AppendRadioMessage(RadioSpeaker speaker, string message)
    {
        var channel = speaker switch
        {
            RadioSpeaker.Driver => GameSettings.RadioChannel.Driver,
            RadioSpeaker.Crew => GameSettings.RadioChannel.CrewChief,
            _ => GameSettings.RadioChannel.Spotter
        };
        if (!settings.RadioMessagesEnabled(channel))
            return;

        const int historyLimit = 60;
        bool followNewMessages = trackRadioLog.verticalScroller.value >= trackRadioLog.verticalScroller.highValue - 2f;
        var row = new VisualElement
        {
            tooltip = speaker == RadioSpeaker.Crew ? "Crew chief" : speaker.ToString(),
            userData = channel
        };
        row.AddToClassList("track-radio-log-row");
        row.AddToClassList("track-icon-tooltip-target");
        var icon = new VisualElement { pickingMode = PickingMode.Ignore };
        icon.AddToClassList("track-radio-log-icon");
        switch (speaker)
        {
            case RadioSpeaker.Crew:
                icon.style.color = new StyleColor(new Color32(0, 155, 221, 255));
                DrawTrackIcon(icon, DrawDriverRadioIcon);
                break;
            case RadioSpeaker.Driver:
                icon.style.color = new StyleColor(new Color32(87, 213, 104, 255));
                DrawTrackIcon(icon, DrawRadioSteeringWheel);
                break;
            case RadioSpeaker.Spotter:
                icon.style.color = new StyleColor(new Color32(255, 207, 85, 255));
                DrawTrackIcon(icon, DrawRadioBinoculars);
                break;
        }
        row.Add(icon);
        var text = new Label(message) { pickingMode = PickingMode.Ignore };
        text.AddToClassList("track-driver-message");
        row.Add(text);
        var rows = trackRadioLog.contentContainer;
        rows.Add(row);
        if (rows.childCount > historyLimit)
            rows.RemoveAt(0);
        if (followNewMessages)
            row.RegisterCallback<GeometryChangedEvent>(RevealMessage);

        void RevealMessage(GeometryChangedEvent change)
        {
            row.UnregisterCallback<GeometryChangedEvent>(RevealMessage);
            row.schedule.Execute(() => trackRadioLog.ScrollTo(row));
        }
    }

    private bool TrackSpeechPlaying => driverRadioAudio?.IsBusy == true ||
        trackPreview?.AnnouncerSpeechPlaying == true
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        || driverRadioSpeech?.IsSpeaking == true
#endif
        ;

    private bool TrackRadioReady => !TrackSpeechPlaying && pendingRadioMessages.Count == 0;

    private void PlayOrQueueRadio(RaceSessionRun run, System.Action play, double waitSeconds)
    {
        if (sessionPaused || PitSettingsOpen || sessionPlaybackSpeed > 1)
            return;

        if (TrackRadioReady)
            play();
        else if (waitSeconds > 0d && pendingRadioMessages.Count < 8)
            pendingRadioMessages.Enqueue((run, Time.unscaledTimeAsDouble + waitSeconds, play));
    }

    private void PlayDriverMessageAudio(string message, bool urgent, IReadOnlyList<string> spokenLines = null,
        string crewMessage = null)
    {
        if (trackPreview?.SessionRun is not RaceSessionRun run)
            return;

        var driver = settings.DriverRadio;
        var crew = settings.CrewChiefRadio;
        bool playDriver = !string.IsNullOrEmpty(message) && driver.Enabled && driver.Volume > 0;
        bool playCrew = crewMessage != null && crew.Enabled && crew.Volume > 0;
        if (!playDriver && !playCrew)
            return;

        PlayOrQueueRadio(run, Play, waitSeconds: urgent ? 6d : 10d);

        void Play()
        {
            driverRadioAudio ??= new TrackDriverRadioAudio(transform);
            IReadOnlyList<string> driverLines = playDriver
                ? spokenLines ?? message.Split('\n') : System.Array.Empty<string>();
            if (driverRadioAudio.TryPlay(run, driverLines, driver.Volume / 100f,
                playCrew ? crewMessage : null, crew.Voice, crew.Volume / 100f))
                return;

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            // Windows speech plays outside Unity's listener mix.
            int speechVolume = Mathf.RoundToInt(driver.Volume * AudioListener.volume * TrackDriverRadioAudio.VoiceGain);
            if (playDriver && speechVolume > 0)
            {
                driverRadioSpeech ??= new DriverRadioSpeech();
                driverRadioSpeech.Speak(message.Replace("\n", " "), speechVolume);
            }
#endif
        }
    }

    private void UpdateDriverRadioAudio()
    {
        var run = trackPreview?.SessionRun;
        driverRadioAudio?.Update(run);
        if (sessionPaused || PitSettingsOpen || sessionPlaybackSpeed > 1)
            return;

        while (!TrackSpeechPlaying && pendingRadioMessages.TryDequeue(out var pending))
            if (pending.Run == run && Time.unscaledTimeAsDouble <= pending.Deadline)
                pending.Play();
    }

    private void StopDriverSpeech()
    {
        driverRadioAudio?.Stop();
        pendingRadioMessages.Clear();
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        driverRadioSpeech?.Stop();
#endif
    }

    private void SendDriverPaceCommand(RaceSessionRun run, DriverPaceMode mode, string crewMessage)
    {
        bool alreadyFullSpeed = mode == DriverPaceMode.FullSpeed && run.DriverPace == mode;
        run.SetDriverPace(mode);
        UpdateDriverPaceIndicator(mode);
        string reply = mode switch
        {
            DriverPaceMode.FullSpeed when alreadyFullSpeed =>
                AlreadyFullSpeedReplies[driverRadioRandom.Next(AlreadyFullSpeedReplies.Length)],
            DriverPaceMode.FullSpeed => "10-4. I'll give it everything it's got.",
            DriverPaceMode.SaveTires => "Copy. I'll take it easy through the corners.",
            DriverPaceMode.SaveFuel => "10-4. I'll lift early and let it roll.",
            _ => "Copy. Back to race pace."
        };
        ShowDriverMessage("Driver: " + reply, crewMessage: crewMessage);
    }

    private void UpdateDriverPaceIndicator(DriverPaceMode mode)
    {
        var choice = DriverPaceChoices.First(item => item.Mode == mode);
        driverPaceIndicator.style.color = new StyleColor(choice.Color);
        driverPaceIndicator.tooltip = $"Pace mode: {choice.Label}";
        driverPaceIndicator.MarkDirtyRepaint();
    }

    private static void AddRadioMenuDivider(GenericDropdownMenu menu)
    {
        menu.AddSeparator(string.Empty);
        menu.contentContainer[menu.contentContainer.childCount - 1].AddToClassList("track-radio-menu-divider");
    }

    private const float RadioMenuIconSize = 16f;
    private const float RadioMenuIconSlotSize = 22f;

    private static void AddRadioMenuIcon(GenericDropdownMenu menu, Color color, System.Action<Painter2D> draw,
        float size = RadioMenuIconSize)
    {
        var icon = new VisualElement();
        icon.style.color = color;
        DrawTrackIcon(icon, draw);
        InsertRadioMenuIcon(menu, icon, size);
    }

    private static void InsertRadioMenuIcon(GenericDropdownMenu menu, VisualElement icon, float size = RadioMenuIconSize)
    {
        var row = menu.contentContainer[menu.contentContainer.childCount - 1];
        row.AddToClassList("track-radio-menu-item");
        var label = row.Q<Label>(className: GenericDropdownMenu.labelUssClassName);
        var content = label?.parent;
        if (content == null)
            return;

        // Set the layout on the native item content used to measure the dropdown.
        const float checkmarkSize = 14f;
        content.style.position = Position.Relative;
        content.style.flexDirection = FlexDirection.Row;
        content.style.alignItems = Align.Center;
        content.style.justifyContent = Justify.FlexStart;
        content.style.flexGrow = 1f;
        content.style.paddingLeft = 0f;
        content.style.paddingRight = checkmarkSize + 4f;

        var iconSlot = new VisualElement { pickingMode = PickingMode.Ignore };
        iconSlot.style.width = iconSlot.style.height = RadioMenuIconSlotSize;
        iconSlot.style.flexShrink = 0f;
        iconSlot.style.alignItems = Align.Center;
        iconSlot.style.justifyContent = Justify.Center;
        iconSlot.style.marginRight = 6f;
        icon.pickingMode = PickingMode.Ignore;
        icon.style.width = icon.style.height = size;
        icon.style.flexShrink = 0f;
        iconSlot.Add(icon);
        content.Insert(content.IndexOf(label), iconSlot);

        label.style.position = Position.Relative;
        label.style.left = label.style.right = StyleKeyword.Auto;
        label.style.flexGrow = 1f;
        label.style.flexShrink = 0f;
        label.style.marginLeft = label.style.marginRight = 0f;
        label.style.paddingLeft = label.style.paddingRight = 0f;
        label.style.unityTextAlign = TextAnchor.MiddleLeft;

        var checkmark = content.Q(className: GenericDropdownMenu.checkmarkUssClassName);
        if (checkmark != null)
        {
            checkmark.style.position = Position.Absolute;
            checkmark.style.width = checkmark.style.height = checkmarkSize;
            checkmark.style.left = checkmark.style.bottom = StyleKeyword.Auto;
            checkmark.style.right = 0f;
            checkmark.style.top = (RadioMenuIconSlotSize - checkmarkSize) * .5f;
            checkmark.style.marginLeft = checkmark.style.marginRight = 0f;
            checkmark.style.marginTop = checkmark.style.marginBottom = 0f;
        }
    }

    private static string DriverTireConditionReply(RaceSessionRun run)
    {
        var car = run.Vehicle(0);
        var reports = new List<string>(FooterTireLabels.Length);
        int okay = 0;
        for (int corner = 0; corner < FooterTireLabels.Length; corner++)
        {
            float? wear = car?.GetTire(corner)?.wear;
            if (wear is >= 0f and < 0.75f)
            {
                okay++;
                continue;
            }

            string name = FooterTireLabels[corner];
            reports.Add(wear switch
            {
                >= 0.95f => $"{name} feels shot.",
                >= 0.75f => $"{name}'s starting to go away.",
                _ => $"Can't get a read on the {name.ToLowerInvariant()}."
            });
        }

        if (okay == FooterTireLabels.Length)
            return "All four feel fine. I've still got grip.";
        if (okay > 0)
            reports.Add(okay == 1 ? "The other one feels fine." : "The others feel fine.");
        return string.Join("\n", reports);
    }

    private void SampleDriverHandling(RaceSessionRun run)
    {
        if (!trackPreview.IsUnderCaution &&
            run?.TryHandlingFeedback(0, out int phase, out float balance, out _, out _) == true &&
            (uint)phase < (uint)driverHandlingByPhase.Length && !float.IsNaN(balance) && !float.IsInfinity(balance))
            driverHandlingByPhase[phase] = balance;
    }

    private string DriverHandlingReply(RaceSessionRun run)
    {
        SampleDriverHandling(run);
        string entry = DescribeHandling(driverHandlingByPhase[0]);
        string middle = DescribeHandling(driverHandlingByPhase[1]);
        string exit = DescribeHandling(driverHandlingByPhase[2]);

        if (entry == middle && middle == exit)
        {
            return entry switch
            {
                "tight" => "It's tight all the way through. Front end just won't turn.",
                "loose" => "It's loose all the way through. Rear wants to come around.",
                "balanced" => "Feels balanced all the way through the corner.",
                _ => "Give me a corner at speed and I'll let you know."
            };
        }

        return (entry == null ? "Still getting a feel for entry." : $"Feels {entry} going in.") + "\n" +
               (middle == null ? "Need more time in the middle." : $"It's {middle} in the middle.") + "\n" +
               (exit == null ? "Haven't got a read on exit yet." : $"Feels {exit} coming off.");
    }

    private static string DescribeHandling(float? balance) => balance switch
    {
        > 2f => "tight",
        < -2f => "loose",
        null => null,
        _ => "balanced"
    };

    private static string DriverCarConditionReply(RaceSessionRun run)
    {
        const int player = 0;
        if (run.HasTerminalFailure(player))
            return $"We've got a mechanical problem ({run.MechanicalFailure(player)}).";
        if (run.FlatTireMask(player) != 0)
            return "I've got a flat tire.";
        if (run.Retired(player))
            return "We're out of the session.";

        float damage = run.DisplayDamage(player);
        if (damage >= 25f)
            return "That hit hurt it. We ought to look it over next stop.";
        double fuel = run.Fuel(player);
        if (fuel <= SessionFuel.TankCapacity * 0.15)
            return "We're getting low on fuel. When are we coming in?";
        if (damage >= 1f)
            return "We've got a little damage, but the car still feels okay.";
        return "Feels good from in here. Nothing to worry about.";
    }

    private GenericDropdownMenu CreateTrackChoiceMenu()
    {
        HideTrackIconTooltip();
        var menu = new GenericDropdownMenu();
        var contents = menu.contentContainer;
        var surface = contents.GetFirstAncestorOfType<ScrollView>()?.parent ?? contents;
        // Native dropdown theme styles can paint the popup frame and its scrolling contents separately.
        var background = (Color)new Color32(16, 21, 30, 255);
        surface.style.backgroundColor = background;
        surface.style.backgroundImage = StyleKeyword.None;
        contents.style.backgroundColor = background;
        surface.AddToClassList("track-choice-menu");
        surface.AddToClassList("ui-default-font");
        surface.styleSheets.Add(Resources.Load<StyleSheet>("Startup/Startup"));
        surface.styleSheets.Add(Resources.Load<StyleSheet>("Fonts/GoogleSans/SettingsTypography"));
        return menu;
    }

    private static void ShowTrackChoiceMenu(GenericDropdownMenu menu, Button anchor)
    {
        menu.contentContainer.Query<Label>().ForEach(label =>
        {
            label.style.color = (Color)new Color32(245, 245, 245, 255);
            label.style.fontSize = 12f;
        });
        menu.DropDown(anchor.worldBound, anchor, DropdownMenuSizeMode.Content);
    }

    private void ResetTrackCamera()
    {
        ReleaseTrackPointer();
        trackPreview?.ResetView();
    }

    private VisualElement TrackIconAt(Vector2 position)
    {
        var element = trackScreen.panel?.Pick(position);
        while (element != null && element != trackScreen &&
               !element.ClassListContains("track-header-icon") &&
               !element.ClassListContains("track-icon-tooltip-target"))
        {
            element = element.parent;
        }

        return element != trackScreen && !string.IsNullOrEmpty(element?.tooltip) ? element : null;
    }

    private void UpdateTrackIconTooltip(PointerMoveEvent evt)
    {
        trackIconHoverPosition = evt.position;
        var icon = TrackIconAt(trackIconHoverPosition);
        if (icon != hoveredTrackIcon)
        {
            HideTrackIconTooltip();
            if (icon != null)
            {
                hoveredTrackIcon = icon;
                pendingTrackIconTooltip = trackScreen.schedule.Execute(ShowTrackIconTooltip)
                    .StartingIn(TrackIconTooltipDelayMs);
            }
        }
        else if (icon != null && trackIconTooltip.style.display == DisplayStyle.Flex)
        {
            ShowTrackIconTooltip();
        }
    }

    private void ShowTrackIconTooltip()
    {
        pendingTrackIconTooltip = null;
        var icon = TrackIconAt(trackIconHoverPosition);
        if (icon == null || icon != hoveredTrackIcon)
        {
            HideTrackIconTooltip();
            return;
        }

        trackIconTooltip.text = icon.tooltip;
        trackIconTooltip.style.display = DisplayStyle.Flex;
        var bounds = trackScreen.contentRect;
        var size = trackIconTooltip.MeasureTextSize(icon.tooltip, Mathf.Min(280f, bounds.width - 16f),
            VisualElement.MeasureMode.AtMost, 0f, VisualElement.MeasureMode.Undefined);
        float width = Mathf.Ceil(size.x) + 17f;
        float height = Mathf.Ceil(size.y) + 10f;
        Vector2 local = trackScreen.WorldToLocal(trackIconHoverPosition);
        trackIconTooltip.style.width = width;
        trackIconTooltip.style.left = Mathf.Clamp(local.x + 12f, 0f, Mathf.Max(0f, bounds.width - width));
        float top = local.y + 16f;
        trackIconTooltip.style.top = top + height <= bounds.height ? top : Mathf.Max(0f, local.y - height - 8f);
    }

    private void HideTrackIconTooltip(EventBase evt = null)
    {
        pendingTrackIconTooltip?.Pause();
        pendingTrackIconTooltip = null;
        hoveredTrackIcon = null;
        if (trackIconTooltip != null)
            trackIconTooltip.style.display = DisplayStyle.None;
    }

    private static void DrawButtonIcon(Button button, System.Action<Painter2D> draw) =>
        DrawTrackIcon(button.Q(className: "track-icon-art"), draw);

    private static void DrawTrackIcon(VisualElement icon, System.Action<Painter2D> draw)
    {
        icon.generateVisualContent += context =>
        {
            var painter = context.painter2D;
            painter.strokeColor = context.visualElement.resolvedStyle.color;
            painter.lineWidth = 1.6f;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();
            draw(painter);
            painter.Stroke();
        };
    }

    private void DrawScoringColumnIcon(Painter2D painter)
    {
        switch (scoringColumn)
        {
            case ScoringColumn.Mph:
                painter.MoveTo(new Vector2(2, 11));
                painter.Arc(new Vector2(8, 11), 6, Angle.Degrees(180), Angle.Degrees(360));
                painter.MoveTo(new Vector2(7, 11));
                painter.LineTo(new Vector2(11, 7));
                break;
            case ScoringColumn.LastLap:
            case ScoringColumn.BestLap:
                painter.MoveTo(new Vector2(12.5f, 8.5f));
                painter.Arc(new Vector2(8, 8.5f), 4.5f, Angle.Degrees(0), Angle.Degrees(360));
                painter.ClosePath();
                painter.MoveTo(new Vector2(6, 1.5f));
                painter.LineTo(new Vector2(10, 1.5f));
                painter.MoveTo(new Vector2(8, 1.5f));
                painter.LineTo(new Vector2(8, 4));
                painter.MoveTo(new Vector2(8, 6));
                painter.LineTo(new Vector2(8, 8.5f));
                painter.LineTo(new Vector2(10, 8.5f));
                break;
            default:
                painter.MoveTo(new Vector2(2.5f, 3));
                painter.LineTo(new Vector2(2.5f, 11));
                painter.MoveTo(new Vector2(13.5f, 3));
                painter.LineTo(new Vector2(13.5f, 11));
                painter.MoveTo(new Vector2(5.5f, 7));
                painter.LineTo(new Vector2(10.5f, 7));
                break;
        }
    }

    private static void DrawLeaveSessionIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(12, 7));
        painter.LineTo(new Vector2(12, 3));
        painter.LineTo(new Vector2(3, 3));
        painter.LineTo(new Vector2(3, 19));
        painter.LineTo(new Vector2(12, 19));
        painter.LineTo(new Vector2(12, 15));
        painter.MoveTo(new Vector2(8, 11));
        painter.LineTo(new Vector2(20, 11));
        painter.MoveTo(new Vector2(16, 7));
        painter.LineTo(new Vector2(20, 11));
        painter.LineTo(new Vector2(16, 15));
    }

    internal static void DrawSnapshotButtonIcon(Button button)
    {
        MarkDevelopmentButton(button);
        DrawButtonIcon(button, DrawSnapshotIcon);
    }

    private static void DrawRadioQuestionIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(4, 5));
        painter.QuadraticCurveTo(new Vector2(4, 2), new Vector2(8, 2));
        painter.QuadraticCurveTo(new Vector2(12, 2), new Vector2(12, 5));
        painter.QuadraticCurveTo(new Vector2(12, 7), new Vector2(9, 8.5f));
        painter.QuadraticCurveTo(new Vector2(8, 9), new Vector2(8, 11));
        painter.MoveTo(new Vector2(7.6f, 14));
        painter.LineTo(new Vector2(8.4f, 14));
    }

    private static void DrawRadioStayOutIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(8, 14));
        painter.LineTo(new Vector2(8, 2));
        painter.MoveTo(new Vector2(4, 6));
        painter.LineTo(new Vector2(8, 2));
        painter.LineTo(new Vector2(12, 6));
    }

    private static void DrawRadioWrenchIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(9, 2));
        painter.QuadraticCurveTo(new Vector2(5, 3), new Vector2(6, 7));
        painter.LineTo(new Vector2(2, 11));
        painter.QuadraticCurveTo(new Vector2(0, 13), new Vector2(2, 14.5f));
        painter.QuadraticCurveTo(new Vector2(3.5f, 16), new Vector2(5, 14));
        painter.LineTo(new Vector2(9, 10));
        painter.QuadraticCurveTo(new Vector2(14, 11), new Vector2(14, 5));
        painter.LineTo(new Vector2(11, 7));
        painter.LineTo(new Vector2(9, 5));
        painter.ClosePath();
    }

    private static void DrawRadioSteeringWheel(Painter2D painter)
    {
        painter.MoveTo(new Vector2(20, 11));
        painter.Arc(new Vector2(11, 11), 9f, Angle.Degrees(0), Angle.Degrees(360));
        painter.ClosePath();
        painter.MoveTo(new Vector2(14, 11));
        painter.Arc(new Vector2(11, 11), 3f, Angle.Degrees(0), Angle.Degrees(360));
        painter.ClosePath();
        painter.MoveTo(new Vector2(3, 8));
        painter.LineTo(new Vector2(8, 10));
        painter.MoveTo(new Vector2(19, 8));
        painter.LineTo(new Vector2(14, 10));
        painter.MoveTo(new Vector2(11, 14));
        painter.LineTo(new Vector2(11, 20));
    }

    private static void DrawRadioBinoculars(Painter2D painter)
    {
        painter.MoveTo(new Vector2(2, 13));
        painter.LineTo(new Vector2(5, 5));
        painter.LineTo(new Vector2(9, 5));
        painter.LineTo(new Vector2(10, 13));
        painter.MoveTo(new Vector2(12, 13));
        painter.LineTo(new Vector2(13, 5));
        painter.LineTo(new Vector2(17, 5));
        painter.LineTo(new Vector2(20, 13));
        painter.MoveTo(new Vector2(10, 9));
        painter.LineTo(new Vector2(12, 9));
        painter.MoveTo(new Vector2(10, 14));
        painter.Arc(new Vector2(6, 14), 4f, Angle.Degrees(0), Angle.Degrees(360));
        painter.ClosePath();
        painter.MoveTo(new Vector2(20, 14));
        painter.Arc(new Vector2(16, 14), 4f, Angle.Degrees(0), Angle.Degrees(360));
        painter.ClosePath();
    }

    private static void DrawDriverRadioIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(4, 11));
        painter.LineTo(new Vector2(4, 10));
        painter.Arc(new Vector2(11, 10), 7, Angle.Degrees(180), Angle.Degrees(360));
        painter.LineTo(new Vector2(18, 11));

        painter.MoveTo(new Vector2(6, 11));
        painter.LineTo(new Vector2(3, 11));
        painter.LineTo(new Vector2(3, 17));
        painter.LineTo(new Vector2(6, 17));
        painter.ClosePath();

        painter.MoveTo(new Vector2(16, 11));
        painter.LineTo(new Vector2(19, 11));
        painter.LineTo(new Vector2(19, 17));
        painter.LineTo(new Vector2(16, 17));
        painter.ClosePath();

        painter.MoveTo(new Vector2(18, 17));
        painter.LineTo(new Vector2(16, 20));
        painter.LineTo(new Vector2(11, 20));
    }

    private static void DrawSnapshotIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(2, 18));
        painter.LineTo(new Vector2(2, 7));
        painter.LineTo(new Vector2(6, 7));
        painter.LineTo(new Vector2(8, 4));
        painter.LineTo(new Vector2(14, 4));
        painter.LineTo(new Vector2(16, 7));
        painter.LineTo(new Vector2(20, 7));
        painter.LineTo(new Vector2(20, 18));
        painter.ClosePath();
        painter.MoveTo(new Vector2(14, 12));
        painter.Arc(new Vector2(11, 12), 3, Angle.Degrees(0), Angle.Degrees(360));
        painter.ClosePath();
    }

    private static void DrawPitSettingsIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(13, 3));
        painter.LineTo(new Vector2(17, 2));
        painter.LineTo(new Vector2(15, 6));
        painter.LineTo(new Vector2(17, 8));
        painter.LineTo(new Vector2(21, 6));
        painter.LineTo(new Vector2(20, 10));
        painter.LineTo(new Vector2(17, 12));
        painter.LineTo(new Vector2(13, 12));
        painter.LineTo(new Vector2(6, 20));
        painter.LineTo(new Vector2(3, 20));
        painter.LineTo(new Vector2(2, 17));
        painter.LineTo(new Vector2(10, 9));
        painter.LineTo(new Vector2(10, 6));
        painter.ClosePath();
    }

    private static void DrawGarageIcon(Painter2D painter)
    {
        painter.MoveTo(new Vector2(2, 20));
        painter.LineTo(new Vector2(2, 8));
        painter.LineTo(new Vector2(11, 2));
        painter.LineTo(new Vector2(20, 8));
        painter.LineTo(new Vector2(20, 20));
        painter.ClosePath();
        painter.MoveTo(new Vector2(6, 20));
        painter.LineTo(new Vector2(6, 10));
        painter.LineTo(new Vector2(16, 10));
        painter.LineTo(new Vector2(16, 20));
        painter.MoveTo(new Vector2(6, 14));
        painter.LineTo(new Vector2(16, 14));
        painter.MoveTo(new Vector2(6, 17));
        painter.LineTo(new Vector2(16, 17));
    }

    private bool CanRequestGarageVisit => activeRace != null && activeSession != null &&
        trackPreview != null && trackPreview.CanVisitGarage && !trackPreview.SessionComplete &&
        !sessionInGarage && (!garageVisitPending || trackPreview.PlayerStoppedOnTrack);

    private void VisitGarageDuringSession()
    {
        if (!CanRequestGarageVisit)
            return;
        bool stoppedOnTrack = trackPreview.PlayerStoppedOnTrack;
        ClosePitSettings();
        if (!stoppedOnTrack && !trackPreview.PlayerParkedForGarage && sessionPaused)
            PlaySession();
        trackPreview.SetPlayerGarageVisit(true);
        garageVisitPending = true;
        if (trackPreview.PlayerParkedForGarage || stoppedOnTrack)
            OpenGarageAfterParking(stoppedOnTrack);
    }

    private void OpenGarageAfterParking(bool allowStoppedOnTrack = false)
    {
        if (!garageVisitPending ||
            !(trackPreview.PlayerParkedForGarage || allowStoppedOnTrack && trackPreview.PlayerStoppedOnTrack) ||
            trackPreview.SessionComplete)
            return;
        closeTrackOptionPicker?.Invoke();
        garageVisitPending = false;
        ReleaseTrackPointer();
        sessionInGarage = true;
        StopDriverSpeech();
        ClosePitSettings(restorePlayback: false);
        trackPreview.SetSessionSpeed(1);
        garageCarParked = trackPreview.PlayerParkedForGarage;
        trackPreview.SetTrackRendering(false);
        HideTrackIconTooltip();
        trackScreen.style.display = DisplayStyle.None;
        raceEventView.Screen.style.display = DisplayStyle.Flex;
        raceEventView.ShowGarage();
        raceEventView.UpdateSessionClock(trackPreview.SessionRun.Elapsed);
    }

    private void ResumeSession()
    {
        System.Array.Clear(driverHandlingByPhase, 0, driverHandlingByPhase.Length);
        trackPreview.CancelGarageLapSimulation();
        if (trackPreview.PlayerParkedForGarage)
            trackPreview.SessionRun.TopUpFuel(0, raceEventView.StartingFuelGallons);
        trackPreview.SetPlayerSetup(raceEventView.CurrentSetup);
        trackPreview.SetPlayerGarageVisit(false);
        sessionInGarage = false;
        ApplySessionPlayback();
        garageVisitPending = false;
        raceEventView.Screen.style.display = DisplayStyle.None;
        HideTrackIconTooltip();
        trackScreen.style.display = DisplayStyle.Flex;
        trackPreview.SetTrackRendering(true);
        nextTrackCameraCut = Time.unscaledTimeAsDouble + CameraCycleIntervalSeconds;
        SetTrackFpsVisible(showTrackFps);
        driverRadioButton.Focus();
    }

    private void ReturnToGarage() => CloseTrackSession();

    private void CloseTrackSession(bool showTestPracticeGarage = false, string testPracticeMessage = null)
    {
        CloseTrackAudio(restorePlayback: false);
        CloseTestingNotesDialog(restorePlayback: false);
        CloseTrackSnapshotDialog(resume: false);
        StopDriverSpeech();
        closeTrackOptionPicker?.Invoke();
        ReleaseTrackPointer();
        ClosePitSettings(restorePlayback: false);
        playerPitSetupSession = null;
        trackPreview.FinishPracticeSetups();
        trackPreview.FinishGarageRun("Session ended");
        trackPreview.gameObject.SetActive(false);
        if (activeSession?.kind == RaceSessionKind.Practice && activeCareer != null && !developmentPractice)
            careerSetup.SaveProgress(activeCareer);
        activeSession = null;
        sessionInGarage = false;
        garageVisitPending = false;
        UpdateTrackFlags(null);
        UpdateCautionReason(null);
        driverIncidentRun = driverPaceRun = null;
        snapshotStatus.text = string.Empty;
        snapshotStatus.tooltip = null;
        snapshotStatus.style.display = DisplayStyle.None;
        playerPitStatus.text = string.Empty;
        HideTrackIconTooltip();
        trackScreen.style.display = DisplayStyle.None;
        if (developmentPractice)
        {
            raceEventView.SetRunningSession(null);
            if (showTestPracticeGarage)
            {
                raceEventView.Screen.style.display = DisplayStyle.Flex;
                raceEventView.ShowGarage();
                return;
            }

            raceEventView.Screen.style.display = DisplayStyle.None;
            activeRace = null;
            developmentPracticeCareer = null;
            developmentPractice = false;
            bool returnToSchedule = developmentPracticeFromSchedule;
            developmentPracticeFromSchedule = false;
            if (returnToSchedule)
            {
                garageScreen.style.display = DisplayStyle.Flex;
                if (!string.IsNullOrEmpty(testPracticeMessage))
                    garageScreen.Q<Label>("scheduleStatus").text = testPracticeMessage;
                scheduleTestSessionButton.Focus();
            }
            else
                ShowDevelopmentTrackPicker(testPracticeMessage);
            return;
        }
        if (activeRace != null)
        {
            raceEventView.Screen.style.display = DisplayStyle.Flex;
            raceEventView.SetRunningSession(null);
            raceEventView.ShowEvent();
        }
        else
        {
            garageScreen.style.display = DisplayStyle.Flex;
        }
    }

    private static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
