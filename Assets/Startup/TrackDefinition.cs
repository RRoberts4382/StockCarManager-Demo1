using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

internal enum TrackValidationSection { Details, Layout, Race, Pit, Ratings }
public enum TrackFuelFillSide { Automatic, Left, Right }
public enum TrackLaneMarkingCoverage
{
    None = 0,
    StraightsOnly = 1,
    FullLap = 2,
    StraightsAndOuterRow = 3,
    BottomRow = 4,
    OuterRowInZone = 5
}

[Serializable]
public sealed class RoadSpeedTarget
{
    public float lapFraction;
    public float mph;
}

[Serializable]
public sealed class TrackDefinition
{
    public int id;
    public string name;
    public string logo;
    public TrackLocation location = new TrackLocation();
    public const float DefaultAspectRatio = 34f / 19f;
    public const float MetersPerMile = 1609.344f;
    public const float MetersPerFoot = 0.3048f;

    public float qualifyingReferenceMph;
    // Zero uses the venue category for legacy and custom tracks.
    public float cautionSpeedMph;
    internal float CautionSpeed => (cautionSpeedMph > 0f ? cautionSpeedMph : DefaultCautionSpeedMph) * MetersPerMile / 3600f;
    private float DefaultCautionSpeedMph => majorStyle == "Road" ? 45f
        : restrictorPlate || lengthMiles >= 2.5f ? 70f
        : lengthMiles >= 2f ? 65f
        : lengthMiles <= .6f ? 35f
        : lengthMiles < 1f ? 45f
        : lengthMiles <= 1.4f ? 50f : 55f;
    // Venue-specific VehicleSpeed003 corner calibration, applied before car
    // setup/condition penalties. One preserves existing tracks and A/B models.
    public float cornerSpeedCalibration = 1f;
    public float lengthMiles = 0.5f;
    public float aspectRatio = DefaultAspectRatio;
    public string majorStyle = "Oval";
    public string minorStyle = "Oval";
    public string surface = "Asphalt";
    public TrackLaneMarkingCoverage dashedLaneMarkings = TrackLaneMarkingCoverage.StraightsOnly;
    // Lap fractions measured from layout station zero. The zone can cross station zero.
    public float dashedLaneZoneStart;
    public float dashedLaneZoneEnd;
    public bool restrictorPlate;
    public bool practicePrototype;
    public bool omitPitWorkProps;
    public bool allowPrototypeTestRace;
    internal bool IsPracticeOnly => practicePrototype && !allowPrototypeTestRace;
    // An empty list leaves the track available to every automatic schedule.
    public string[] automaticScheduleSeriesIds;
    internal bool AllowsAutomaticSchedule(string seriesId) =>
        automaticScheduleSeriesIds?.Length is not > 0 ||
        automaticScheduleSeriesIds.Contains(seriesId, StringComparer.OrdinalIgnoreCase);
    internal ChassisType TrackCategory => majorStyle == "Road" ? ChassisType.RoadCourse
        : restrictorPlate ? ChassisType.SuperSpeedway
        : lengthMiles < 1f ? ChassisType.ShortTrack : ChassisType.IntermediateTrack;
    public TrackBanking banking = new TrackBanking();
    public float widthMeters = 9f;
    public int pitStalls;

    internal int SessionFieldSize(int requested)
    {
        int marked = (pitRoad?.stalls?.Length ?? 0) + (pitRoad?.Frontstretch?.stalls?.Length ?? 0);
        // Legacy layouts can specify capacity without providing stall markers.
        int capacity = pitStalls > 0 ? pitStalls : marked;
        if (capacity == 0) return requested;
        if (marked > 0) capacity = Math.Min(capacity, marked);
        return Math.Min(requested, capacity);
    }
    public int NumberOfQualifyingLaps = 1;
    public int raceLaps = 20;
    public int[] raceStageLaps;
    public TrackWeights weights = new TrackWeights();
    public TrackLayoutPoint[] layoutPoints = Array.Empty<TrackLayoutPoint>();
    // Open strip rendered alongside the circuit. Never used for race or pit paths.
    public TrackLayoutPoint[] visualCoursePoints = Array.Empty<TrackLayoutPoint>();
    public TrackLayoutPoint[] visualBypassPoints = Array.Empty<TrackLayoutPoint>();
    public TrackRunoffPoint[] runoffPoints = Array.Empty<TrackRunoffPoint>();
    // Signed offsets in metres along the banked surface, sampled at uniform
    // lap intervals from layout station zero. The last sample wraps to the first.
    public float[] preferredLineLaneMetres = Array.Empty<float>();
    // Neutral benchmark targets by layout fraction. Normal vehicle and grip
    // modifiers still scale the resulting road-course speed profile.
    public RoadSpeedTarget[] roadSpeedTargets = Array.Empty<RoadSpeedTarget>();
    public TrackBankingTransition[] bankingTransitions;
    // Opt in to continuous interpolation between authored bank values in layoutPoints.
    public bool smoothLayoutBanking;
    public TrackRaceMarkers raceMarkers;
    public TrackPitRoad pitRoad;

    public static readonly string[] MinorStyles =
        { "Oval", "Tri-Oval", "Quad Oval", "Triangle", "Rectangle", "D-Oval", "Road Course", "Street Course", "Roval" };
    public static readonly string[] Surfaces = { "Asphalt", "Concrete", "Dirt" };

    public float OvalTurnRadius => lengthMiles * MetersPerMile / (4f * (aspectRatio - 1f) + 2f * Mathf.PI);
    public float OvalStraightLength => 2f * OvalTurnRadius * (aspectRatio - 1f);
    public float StartFinishFraction => raceMarkers?.hasStartFinish == true ? raceMarkers.startFinish
        : (layoutPoints?.Length ?? 0) > 0 ? 0f : OvalStraightLength * 0.5f / (lengthMiles * MetersPerMile);

    internal string CarModelForTrack(string modelResource, int lod = 5)
    {
        var car = CarTypeDefinition.ForModel(modelResource);
        string variant = TrackCategory switch
        {
            ChassisType.SuperSpeedway => car.superspeedwayModel,
            ChassisType.ShortTrack => car.shortTrackModel,
            ChassisType.RoadCourse when !string.IsNullOrWhiteSpace(car.roadCourseLeftModel) ||
                !string.IsNullOrWhiteSpace(car.roadCourseRightModel) =>
                RoadCourseFuelFillSide() == TrackFuelFillSide.Right ? car.roadCourseRightModel : car.roadCourseLeftModel,
            _ => null
        };
        return string.IsNullOrWhiteSpace(variant) ? car.ModelForLod(modelResource, lod) :
            car.ModelForTrackLod(variant, lod);
    }

    internal TrackFuelFillSide RoadCourseFuelFillSide()
    {
        if (pitRoad?.fuelFillSide is TrackFuelFillSide.Left or TrackFuelFillSide.Right)
            return pitRoad.fuelFillSide;
        if (pitRoad?.enabled != true || pitRoad.points?.Length < 2 || pitRoad.points == null)
            return TrackFuelFillSide.Left;

        var route = new TrackPitSpline(pitRoad.points);
        float side = 0f;
        foreach (var marker in pitRoad.stalls ?? Array.Empty<TrackPitPoint>())
        {
            if (marker == null)
                continue;
            Vector3 stall = TrackPitSpline.Position(marker);
            float fraction = route.ClosestFraction(stall);
            side += Vector3.Dot(stall - route.Sample(fraction), RightOfPitLane(fraction));
        }

        if (Mathf.Abs(side) <= 0.1f && layoutPoints?.Length >= 3)
        {
            // Unmarked stalls are generated on the outside edge of pit road, away from the track.
            float lap = lengthMiles * MetersPerMile;
            var layout = new TrackLayout(layoutPoints, lap, widthMeters);
            Vector3 pitCenter = layout.ToTrackSpace(route.Sample(0.5f));
            float attachment = TrackUtilityGeometry.ClosestMainDistance(layout, lap, pitCenter);
            side = Vector3.Dot(pitCenter - layout.Sample(attachment, out _, out _), RightOfPitLane(0.5f));
        }

        return side > 0.1f ? TrackFuelFillSide.Right : TrackFuelFillSide.Left;

        Vector3 RightOfPitLane(float fraction)
        {
            Vector3 forward = route.Sample(fraction + 0.001f) - route.Sample(fraction - 0.001f);
            return Vector3.Cross(Vector3.up, forward).normalized;
        }
    }

    public string Validate() => ValidationErrors().FirstOrDefault().Error;

    internal IEnumerable<(TrackValidationSection Section, string Error)> ValidationErrors()
    {
        if (id <= 0 || string.IsNullOrWhiteSpace(name))
            yield return (TrackValidationSection.Details, "Enter a positive ID and a track name.");
        if (location == null || string.IsNullOrWhiteSpace(location.city) || string.IsNullOrWhiteSpace(location.state))
            yield return (TrackValidationSection.Details, "Enter a city and state.");
        int styleIndex = Array.IndexOf(MinorStyles, minorStyle);
        int firstRoadStyle = Array.IndexOf(MinorStyles, "Road Course");
        if (styleIndex < 0 || Array.IndexOf(Surfaces, surface) < 0 ||
            majorStyle != (styleIndex < firstRoadStyle ? "Oval" : "Road"))
            yield return (TrackValidationSection.Details, "Choose a valid surface and matching major and minor styles.");

        if (!InRange(lengthMiles, .01f, 100f) || !InRange(widthMeters, 3f, 100f))
            yield return (TrackValidationSection.Layout, "Use 0.01–100 miles for length and 9.84–328.08 feet for width.");
        if (banking == null || !new[] { banking.turns12, banking.turns34, banking.frontStraight, banking.backStraight }
            .All(value => InRange(value, 0f, 60f)))
            yield return (TrackValidationSection.Layout, "Enter banking angles from 0 to 60 degrees.");
        string geometry = ValidateLayout();
        if (geometry != null)
            yield return (TrackValidationSection.Layout, geometry);
        string bankProfile = ValidateBankingTransitions();
        if (bankProfile != null)
            yield return (TrackValidationSection.Layout, bankProfile);

        if (raceLaps <= 0)
            yield return (TrackValidationSection.Race, "Enter at least one race lap.");
        if (!InRange(cautionSpeedMph, 0f, 100f))
            yield return (TrackValidationSection.Race, "Use a caution speed from 0 to 100 mph. Zero uses the track category.");
        if (!InRange(qualifyingReferenceMph, 0f, 300f))
            yield return (TrackValidationSection.Race, "Enter a qualifying reference from 0 to 300 mph.");
        if (!InRange(cornerSpeedCalibration, 0.5f, 1.5f))
            yield return (TrackValidationSection.Race, "Use a corner-speed calibration between 0.5 and 1.5.");
        if (NumberOfQualifyingLaps <= 0)
            yield return (TrackValidationSection.Race, "Enter at least one qualifying lap.");
        if (raceStageLaps?.Length > 0 &&
            (raceStageLaps.Length > ScheduledRace.MaximumStages || raceStageLaps.Any(count => count <= 0) ||
                raceStageLaps.Sum(count => (long)count) != raceLaps))
            yield return (TrackValidationSection.Race, "Use at most four stages with positive laps that add up to the race length.");
        string markers = TrackUtilityGeometry.ValidateMarkers(this);
        if (markers != null)
            yield return (TrackValidationSection.Race, markers);

        if (pitStalls < 0)
            yield return (TrackValidationSection.Pit, "Enter a nonnegative pit stall count.");
        if (pitRoad != null && !Enum.IsDefined(typeof(TrackFuelFillSide), pitRoad.fuelFillSide))
            yield return (TrackValidationSection.Pit, "Choose automatic, left, or right for the pit fuel-fill side.");
        string pits = TrackUtilityGeometry.ValidatePitRoad(this);
        if (pits != null)
            yield return (TrackValidationSection.Pit, pits);
        if (pitRoad?.perpendicularStalls?.enabled == true &&
            pitRoad.perpendicularStalls.Validate(pitRoad) is { } perpendicular)
            yield return (TrackValidationSection.Pit, perpendicular);

        if (!ValidWeights(weights))
            yield return (TrackValidationSection.Ratings, "Enter weights from 0 to 1.");
    }

    internal static bool ValidWeights(TrackWeights values) => values != null &&
        TrackRatings.DisplayAttributes(values).All(attribute => InRange(attribute.Value, 0f, 1f));

    private string ValidateLayout()
    {
        int count = layoutPoints?.Length ?? 0;
        if (count == 0)
        {
            if (smoothLayoutBanking)
                return "Continuous layout banking needs a custom track layout.";
            if (minorStyle != "Oval")
                return "Add layout points for this track style.";
            if (float.IsNaN(aspectRatio) || float.IsInfinity(aspectRatio) || aspectRatio < 1f)
                return "Enter an oval aspect ratio of at least 1.";
            return OvalTurnRadius > widthMeters * 0.5f + 3f
                ? null : "The turn radius is too small for this track width and aspect ratio.";
        }
        if (count < 3 || count > 256)
            return "Supply between 3 and 256 layout points.";
        for (int i = 0; i < count; i++)
        {
            var point = layoutPoints[i];
            var next = layoutPoints[(i + 1) % count];
            if (point == null || next == null || !InRange(point.x, -100000f, 100000f) ||
                !InRange(point.z, -100000f, 100000f) || !InRange(point.banking, -60f, 60f) || !InRange(point.elevationMeters, -10000f, 10000f) ||
                !(point.widthMeters == 0f || InRange(point.widthMeters, 3f, 100f)) ||
                !InRange(point.apronWidthMeters, 0f, 100f))
                return "Layout points need valid coordinates and elevations, banking from -60 to 60 degrees, road width of 3–100 m (or 0 to inherit), and apron width of 0–100 m.";
            if (point.x == next.x && point.z == next.z)
                return "Adjacent layout points must differ. The game closes the loop automatically.";
        }
        return null;
    }

    private string ValidateBankingTransitions()
    {
        if (bankingTransitions == null || bankingTransitions.Length == 0)
            return null;
        if ((layoutPoints?.Length ?? 0) < 3)
            return "Banking transitions need a custom track layout.";

        TrackBankingTransition previous = null;
        foreach (var transition in bankingTransitions)
        {
            if (transition == null || !InRange(transition.start, 0f, 1f) ||
                !InRange(transition.end, 0f, 1f) || transition.start >= transition.end ||
                !InRange(transition.fromDegrees, -60f, 60f) || !InRange(transition.toDegrees, -60f, 60f))
                return "Banking transitions need increasing lap fractions within 0 to 1 and angles from -60 to 60 degrees.";
            if (previous != null && (previous.end > transition.start || previous.toDegrees != transition.fromDegrees))
                return "Sort banking transitions by lap distance and match the angles between transitions without overlapping.";
            previous = transition;
        }
        return previous.toDegrees == bankingTransitions[0].fromDegrees
            ? null : "Match the banking angles on both sides of the lap seam.";
    }

    private static bool InRange(float value, float min, float max) => value >= min && value <= max;
}

[Serializable]
public sealed class TrackLocation { public string city; public string state; }

[Serializable]
public sealed class TrackBanking
{
    public float turns12 = 20f;
    public float turns34 = 20f;
    public float frontStraight = 5f;
    public float backStraight = 5f;
}

[Serializable]
public sealed class TrackWeights
{
    public float transmission;
    public float surfaceRoughness = 0.5f;
    public float aerodynamics = 0.5f;
    public float horsepower = 0.5f;
    public float brakes = 0.5f;
    public float suspension = 0.5f;
}

[Serializable]
public sealed class TrackLayoutPoint
{
    public float x;
    public float z;
    public float banking;
    public float bankingSpread;
    public float elevationMeters = 0f;
    public float widthMeters;
    public float apronWidthMeters;
}

[Serializable]
public sealed class TrackBankingTransition
{
    // Fractions of the horizontal lap distance measured along the authored spline.
    public float start;
    public float end;
    public float fromDegrees;
    public float toDegrees;
}

[Serializable]
public sealed class TrackRaceMarkers
{
    public bool hasStartFinish;
    public float startFinish;
    public bool hasRestartZone;
    public float restartZoneStart = 0.90f;
    public float restartZoneEnd = 0.98f;
}

[Serializable]
public sealed class TrackRunoffPoint
{
    public float lapFraction;
    public float widthMeters;
    public bool inside;
}

[Serializable]
public sealed class TrackPitPoint
{
    public float x;
    public float z;
}

[Serializable]
public sealed class TrackPitRoad
{
    public bool enabled;
    public TrackFuelFillSide fuelFillSide;
    public float widthMeters = 8f;
    public float speedLimitMph = 45f;
    public float speedLimitStart = 0.10f;
    public float speedLimitEnd = 0.90f;
    // Through-lane surface elevations above the same datum as layoutPoints.
    public bool hasAuthoredElevation;
    public float startElevationMeters;
    public float endElevationMeters;
    // Continue the curve at the ends of the single-road entry and exit.
    public bool smoothConnectorEnds;
    // Use the surveyed plan inside Charlotte's shared apron connectors.
    public bool useAuthoredConnectorPlan;
    // Plan the approach from the measured bend speeds and pit speed limit.
    public bool useLateEntryBraking;
    public TrackPitPoint[] points = Array.Empty<TrackPitPoint>();
    public TrackPitPoint[] entrance = Array.Empty<TrackPitPoint>();
    public TrackPitPoint[] exit = Array.Empty<TrackPitPoint>();
    public TrackPitPoint[] stalls = Array.Empty<TrackPitPoint>();
    public TrackPitPoint[] stallSetupPath = Array.Empty<TrackPitPoint>();
    public PerpendicularPitStalls perpendicularStalls;
    public TrackPitRoadSection frontstretch;

    // Unity creates an empty inline section when the JSON omits frontstretch.
    // Keep authored partial sections visible to validation.
    internal TrackPitRoadSection Frontstretch => frontstretch is { } section &&
        (section.points is { Length: > 0 } || section.entrance is { Length: > 0 } ||
         section.exit is { Length: > 0 } || section.stalls is { Length: > 0 } ||
         section.stallSetupPath is { Length: > 0 }) ? section : null;
}

[Serializable]
public sealed class PerpendicularPitStalls
{
    public bool enabled;
    public float turnRadiusMeters = 4.25f;
    public PerpendicularPitStallOverride[] overrides = Array.Empty<PerpendicularPitStallOverride>();

    internal PerpendicularPitStallOverride OverrideFor(int stall) =>
        Array.Find(overrides ?? Array.Empty<PerpendicularPitStallOverride>(), item => item?.stallNumber == stall + 1);

    internal string Validate(TrackPitRoad road)
    {
        if (!road.enabled || road.stalls is not { Length: > 0 } || road.Frontstretch != null)
            return "Perpendicular stalls need marked stall centers on a single pit road.";
        if (!(turnRadiusMeters > 0f) || !float.IsFinite(turnRadiusMeters))
            return "Enter a positive turn radius for perpendicular stalls.";
        var seen = new System.Collections.Generic.HashSet<int>();
        foreach (var item in overrides ?? Array.Empty<PerpendicularPitStallOverride>())
        {
            if (item == null || item.stallNumber < 1 || item.stallNumber > road.stalls.Length || !seen.Add(item.stallNumber))
                return "Each perpendicular stall override must refer to a different marked stall.";
            if (!float.IsFinite(item.arrivalRadiusMeters) || item.arrivalRadiusMeters < 0f ||
                !float.IsFinite(item.reverseRadiusMeters) || item.reverseRadiusMeters < 0f)
                return "Enter nonnegative turn radius overrides for perpendicular stalls.";
        }
        return null;
    }
}

[Serializable]
public sealed class PerpendicularPitStallOverride
{
    public int stallNumber;
    public bool parallel;
    // Zero uses the road-wide turn radius. Each direction can be tuned independently.
    public float arrivalRadiusMeters;
    public float reverseRadiusMeters;
}

[Serializable]
public sealed class TrackPitRoadSection
{
    public TrackPitPoint[] points = Array.Empty<TrackPitPoint>();
    public TrackPitPoint[] entrance = Array.Empty<TrackPitPoint>();
    public TrackPitPoint[] exit = Array.Empty<TrackPitPoint>();
    public TrackPitPoint[] stalls = Array.Empty<TrackPitPoint>();
    public TrackPitPoint[] stallSetupPath = Array.Empty<TrackPitPoint>();
}

[Serializable]
internal sealed class TrackSettingsValues
{
    public string name;
    public string logo;
    public TrackWeights weights;
    public bool hasWeightOverride;
}

public sealed class TrackCatalog
{
    private const int RetiredRichmondTrackId = 5;
    private const int RetiredCharlotteTrackId = 6;
    private const int RetiredMichiganTrackId = 11;
    private const int LegacyKansasTrackId = 25;
    private const int RetiredKansasTrackId = 32;
    private const int LegacyMartinsvilleTrackId = 2;
    private const int RetiredMartinsvilleTrackId = 33;

    public sealed class Entry
    {
        public string Path { get; }
        public TrackDefinition Definition { get; }
        public string OriginalJson { get; }
        public Entry(string path, TrackDefinition definition, string originalJson)
        {
            Path = path;
            Definition = definition;
            OriginalJson = originalJson;
        }
        public override string ToString() => $"{Definition.name} (#{Definition.id})";
    }

    public List<Entry> Entries { get; } = new List<Entry>();
    public string Folder { get; } = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Tracks");
    public string Status { get; private set; }

    internal static int CurrentTrackId(int id) => id switch
    {
        3 or 45 => 30, // Daytona
        RetiredRichmondTrackId => 49, // Richmond
        RetiredCharlotteTrackId => 46, // Charlotte
        8 => 31,  // Texas
        RetiredMichiganTrackId => TrackPreview.MichiganGisPrototypeTrackId,
        20 => 40, // Talladega
        LegacyKansasTrackId or RetiredKansasTrackId => 47, // Kansas
        LegacyMartinsvilleTrackId or RetiredMartinsvilleTrackId => 48, // Martinsville
        41 => 42, // Indianapolis Raceway Park
        43 => 44, // Ace Speedway
        _ => id
    };

    public Entry Find(int id)
    {
        // Keep saved event IDs intact. Only redirect the definition lookup.
        int currentId = CurrentTrackId(id);
        return Entries.Find(entry => entry.Definition.id == id) ??
            (currentId == id ? null : Entries.Find(entry => entry.Definition.id == currentId));
    }

    public void Refresh()
    {
        foreach (float _ in RefreshSteps()) { }
    }

    internal IEnumerable<float> RefreshSteps()
    {
        // Keep the current catalog available until a complete refresh is ready to publish.
        var tracks = new List<Entry>();
        var errors = new List<string>();
        string[] files;
        try
        {
            bool firstRun = !Directory.Exists(Folder);
            Directory.CreateDirectory(Folder);
            if (firstRun)
            {
                var sample = Resources.Load<TextAsset>("Startup/RiversideOval");
                if (sample != null)
                    File.WriteAllText(Path.Combine(Folder, "1.json"), sample.text);
            }

            files = Directory.EnumerateFiles(Folder, "*.json")
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            errors.Add(ex.Message);
            files = Array.Empty<string>();
        }

        yield return .05f;

        var ids = new HashSet<int>();
        for (int i = 0; i < files.Length; i++)
        {
            string file = files[i];
            try
            {
                string json = File.ReadAllText(file);
                var definition = new TrackDefinition();
                JsonUtility.FromJsonOverwrite(json, definition);
                string error = definition.Validate();
                if (error == null && !ids.Add(definition.id))
                    error = $"Duplicate ID {definition.id}.";
                if (error == null)
                    tracks.Add(new Entry(file, definition, json));
                else
                    errors.Add($"{Path.GetFileName(file)}: {error}");
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
            {
                errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }

            yield return .05f + .45f * (i + 1) / files.Length;
        }

        // Upgrades can retain the old definition on disk along with the imported replacement.
        if (ids.Contains(CurrentTrackId(RetiredRichmondTrackId)))
            tracks.RemoveAll(entry => entry.Definition.id == RetiredRichmondTrackId);
        if (ids.Contains(CurrentTrackId(RetiredCharlotteTrackId)))
            tracks.RemoveAll(entry => entry.Definition.id == RetiredCharlotteTrackId);
        if (ids.Contains(CurrentTrackId(RetiredMichiganTrackId)))
            tracks.RemoveAll(entry => entry.Definition.id == RetiredMichiganTrackId);
        if (ids.Contains(CurrentTrackId(RetiredKansasTrackId)))
            tracks.RemoveAll(entry => entry.Definition.id is LegacyKansasTrackId or RetiredKansasTrackId);
        if (ids.Contains(CurrentTrackId(RetiredMartinsvilleTrackId)))
            tracks.RemoveAll(entry => entry.Definition.id is LegacyMartinsvilleTrackId or RetiredMartinsvilleTrackId);

        bool settingsLoaded = true;
        if (tracks.Count > 0)
        {
            float shortest = tracks.Where(entry => !entry.Definition.practicePrototype)
                .Select(entry => entry.Definition.lengthMiles)
                .DefaultIfEmpty(tracks.Min(entry => entry.Definition.lengthMiles)).Min();
            for (int i = 0; i < tracks.Count; i++)
            {
                try
                {
                    var track = tracks[i].Definition;
                    TrackRatings.Apply(track, shortest);
                    var saved = ReadTrackSettings(track.id);
                    track.name = saved?.name ?? ReadDisplayName(track.id) ?? track.name;
                    if (saved != null)
                        track.logo = saved.logo;
                    var weights = saved?.hasWeightOverride == true ? saved.weights : ReadAttributeOverride(track.id);
                    if (weights != null)
                        track.weights = weights;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    errors.Add(ex.Message);
                    settingsLoaded = false;
                    break;
                }

                yield return .50f + .47f * (i + 1) / tracks.Count;
            }
        }

        if (settingsLoaded)
            tracks.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Definition.name, b.Definition.name));
        Entries.Clear();
        Entries.AddRange(tracks);
        Status = string.Join("\n", errors);
        yield return 1f;
    }

    private static string AttributeOverridePath(int id) =>
        Path.Combine(Application.persistentDataPath, "TrackAttributes",
            id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json");

    private static TrackWeights ReadAttributeOverride(int id)
    {
        try
        {
            string path = AttributeOverridePath(id);
            if (!File.Exists(path)) return null;
            var weights = JsonUtility.FromJson<TrackWeights>(File.ReadAllText(path, System.Text.Encoding.UTF8));
            return TrackDefinition.ValidWeights(weights) ? weights : null;
        }
        catch (Exception ex) when (SeriesSettingsStore.IsSettingsError(ex))
        {
            Debug.LogWarning($"Could not read attributes for track #{id}. {ex.Message}");
            return null;
        }
    }

    private static string TrackSettingsPath(int id) =>
        Path.Combine(Application.persistentDataPath, "TrackSettings",
            id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json");

    private static TrackSettingsValues ReadTrackSettings(int id)
    {
        try
        {
            string path = TrackSettingsPath(id);
            if (!File.Exists(path)) return null;
            var saved = JsonUtility.FromJson<TrackSettingsValues>(File.ReadAllText(path, System.Text.Encoding.UTF8));
            return saved != null && DisplayNameError(saved.name) == null &&
                (!saved.hasWeightOverride || TrackDefinition.ValidWeights(saved.weights)) ? saved : null;
        }
        catch (Exception ex) when (SeriesSettingsStore.IsSettingsError(ex))
        {
            Debug.LogWarning($"Could not read settings for track #{id}. {ex.Message}");
            return null;
        }
    }

    internal void SaveSettings(int id, TrackSettingsValues draft)
    {
        var track = Entries.Find(entry => entry.Definition.id == id)?.Definition;
        if (track == null)
            throw new ArgumentException("The track is no longer available.");
        string name = draft.name?.Trim();
        if (DisplayNameError(name) is string error)
            throw new ArgumentException(error);
        if (!TrackDefinition.ValidWeights(draft.weights))
            throw new ArgumentException("Enter attribute values from 0.00 to 1.00.");

        bool weightsChanged = !TrackRatings.DisplayAttributes(track.weights)
            .SequenceEqual(TrackRatings.DisplayAttributes(draft.weights));
        var saved = new TrackSettingsValues
        {
            name = name,
            logo = SeriesSettingsStore.SaveArtwork(draft.logo),
            weights = draft.weights,
            hasWeightOverride = weightsChanged || ReadTrackSettings(id)?.hasWeightOverride == true ||
                ReadAttributeOverride(id) != null
        };
        SeriesSettingsStore.AtomicWrite(TrackSettingsPath(id), temporary =>
            File.WriteAllText(temporary, JsonUtility.ToJson(saved, true), new System.Text.UTF8Encoding(false)));
    }

    private static string DisplayNamePath(int id) =>
        Path.Combine(Application.persistentDataPath, "TrackNames", id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".txt");

    private static string ReadDisplayName(int id)
    {
        try
        {
            string path = DisplayNamePath(id);
            if (File.Exists(path))
            {
                string name = File.ReadAllText(path, System.Text.Encoding.UTF8).Trim();
                if (DisplayNameError(name) == null)
                    return name;
            }
        }
        catch (Exception ex) when (SeriesSettingsStore.IsSettingsError(ex))
        {
            Debug.LogWarning($"Could not read the display name for track #{id}. {ex.Message}");
        }
        return null;
    }

    internal static string DisplayNameError(string name) =>
        string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(char.IsControl)
            ? "Enter a track name from 1 to 80 characters." : null;

    public void Save(TrackDefinition definition, Entry existing)
    {
        int highestId = 0;
        definition.id = existing?.Definition.id ?? 0;
        // Read current files in case a track was added after the form opened.
        foreach (string file in Directory.EnumerateFiles(Folder, "*.json"))
        {
            if (string.Equals(file, existing?.Path, StringComparison.OrdinalIgnoreCase))
                continue;
            TrackDefinition other;
            try { other = JsonUtility.FromJson<TrackDefinition>(File.ReadAllText(file)); }
            catch (ArgumentException) { continue; }
            if (other == null)
                continue;

            highestId = Math.Max(highestId, other.id);
            if (existing != null && other.id == definition.id)
                throw new ArgumentException($"Track ID {definition.id} is already in use.");
        }

        if (existing == null)
        {
            if (highestId == int.MaxValue)
                throw new ArgumentException("No track ID is available above the current highest ID.");
            definition.id = highestId + 1;
        }

        string error = definition.Validate();
        if (error != null)
            throw new ArgumentException(error);

        var otherLengths = Entries.Where(entry => entry != existing && !entry.Definition.practicePrototype)
            .Select(entry => entry.Definition.lengthMiles);
        var lengths = otherLengths.Append(definition.lengthMiles).ToArray();
        TrackRatings.Apply(definition, lengths.Min());

        string path = existing?.Path ?? Path.Combine(Folder, $"{definition.id}.json");
        string temporaryPath = Path.Combine(Folder, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporaryPath, JsonUtility.ToJson(definition, true));
            if (existing == null)
                File.Move(temporaryPath, path);
            else
            {
                VerifyUnchanged(existing);
                File.Replace(temporaryPath, path, null);
            }
        }
        finally
        {
            File.Delete(temporaryPath);
        }
        Refresh();
    }

    public void Delete(Entry entry)
    {
        VerifyUnchanged(entry);
        new TrackReferenceFiles(Folder).Delete(entry.Definition.id);
        File.Delete(entry.Path);
        Refresh();
    }

    private static void VerifyUnchanged(Entry entry)
    {
        if (!File.Exists(entry.Path) || File.ReadAllText(entry.Path) != entry.OriginalJson)
            throw new IOException("The track file changed outside the game. Reopen Tracks to reload it.");
    }
}
