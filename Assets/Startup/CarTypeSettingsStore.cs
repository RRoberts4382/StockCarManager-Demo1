using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

internal enum CarTypeValidationSection { General, Cameras, Numbers }

internal static class CarTypeSettingsStore
{
    public static CarTypeDefinition ApplySaved(string model, CarTypeDefinition defaults)
    {
        try
        {
            string path = SettingsPath(model);
            if (!File.Exists(path) && model == "TourModified")
            {
                string legacy = Path.Combine(Application.persistentDataPath, "CarTypeSettings", "TourModifiedDetailed.json");
                if (File.Exists(legacy))
                    path = legacy;
            }
            if (!File.Exists(path)) return defaults;
            var definition = JsonUtility.FromJson<CarTypeDefinition>(JsonUtility.ToJson(defaults));
            JsonUtility.FromJsonOverwrite(File.ReadAllText(path, System.Text.Encoding.UTF8), definition);
            // Older files saved the entire car type, including any copied camera defaults.
            if (IsPreviousStockCamera(model, definition.inCarCamera))
                definition.inCarCamera = defaults.inCarCamera;
            definition.steeringWheelPosition = defaults.steeringWheelPosition;
            // LODs are bundled assets, not editable car type settings.
            definition.lodModels = defaults.lodModels;
            definition.trackModelLods = defaults.trackModelLods;
            definition.fullDetailInteriorModel = defaults.fullDetailInteriorModel;
            if (model == "TourModified" && definition.displayName == "Tour Modified Detailed")
                definition.displayName = "Tour Modified";
            string error = Validate(definition);
            if (error != null) throw new ArgumentException(error);
            return definition;
        }
        catch (Exception ex) when (SeriesSettingsStore.IsSettingsError(ex))
        {
            Debug.LogWarning($"Could not read car type settings for {model}: {ex.Message}");
            return defaults;
        }
    }

    private static bool IsPreviousStockCamera(string model, CarModelPosition camera)
    {
        if (camera == null)
            return false;

        if ((model is "ChevroletCupCamaro" or "ToyotaCupCamry") && camera.anchor == "DriverEye" &&
            camera.position.Equals(new Vector3(-.295f, .656f, .141f)))
            return true;

        string anchor = model is "LateModelStockCar" or "RaceTruck" ? "DriverEye" : "";
        if ((camera.anchor ?? "") != anchor)
            return false;

        Vector3? previous = model switch
        {
            "ChevroletCupCamaro" => new Vector3(-.273f, .666f, .214f),
            "FordCupMustang" => new Vector3(-.295f, .656f, .141f),
            "ToyotaCupCamry" => new Vector3(-.305f, .663f, .207f),
            "Impala" => new Vector3(-.218799f, .607245f, -.020394f),
            "LateModelStockCar" => new Vector3(-.241457f, .558849f, .082954f),
            "RaceTruck" => new Vector3(-.225f, .75f, .23f),
            "TourModified" => new Vector3(-.179976f, .5758f, -.070016f),
            _ => null
        };
        return previous.HasValue && camera.position.Equals(previous.Value);
    }

    public static void Save(string model, CarTypeDefinition draft)
    {
        string error = Validate(draft);
        if (error != null) throw new ArgumentException(error);
        string json = JsonUtility.ToJson(draft, true);
        SeriesSettingsStore.AtomicWrite(SettingsPath(model), temporary => File.WriteAllText(temporary, json));
        CarTypeDefinition.Invalidate(model);
    }

    public static string Validate(CarTypeDefinition car) => ValidationErrors(car).FirstOrDefault().Error;

    internal static IEnumerable<(CarTypeValidationSection Section, string Error)> ValidationErrors(CarTypeDefinition car)
    {
        string nameError = SettingsFormStyle.TextError(car.displayName);
        if (nameError != null)
            yield return (CarTypeValidationSection.General, $"Display name: {nameError}");
        if (!(car.steeringWheelRatio >= .01f && car.steeringWheelRatio <= float.MaxValue))
            yield return (CarTypeValidationSection.General, "Set a positive steering-wheel ratio.");

        if (!ValidAnchor(car.inCarCamera) || !ValidPosition(car.rearviewCamera) ||
            !(Mathf.Abs(car.rearviewMirrorOffset.x) <= 10000f && Mathf.Abs(car.rearviewMirrorOffset.y) <= 10000f))
            yield return (CarTypeValidationSection.Cameras, "Enter valid camera and mirror positions and anchors.");
        if (!string.IsNullOrEmpty(car.cockpitStyle) && car.cockpitStyle.Length > 50)
            yield return (CarTypeValidationSection.Cameras, "Use 50 characters or fewer in the cockpit style class.");
        if (!ValidAnchor(car.roofNumber) || !ValidAnchor(car.leftNumber) || !ValidAnchor(car.rightNumber))
            yield return (CarTypeValidationSection.Numbers, "Enter valid number positions and anchors.");
    }

    private static bool ValidAnchor(CarModelPosition position) =>
        position != null && ValidPosition(position.position) && (position.anchor?.Length ?? 0) <= 50;
    private static bool ValidPosition(Vector3 point) =>
        Mathf.Abs(point.x) <= 100f && Mathf.Abs(point.y) <= 100f && Mathf.Abs(point.z) <= 100f;

    private static string SettingsPath(string model)
    {
        model = CarTypeDefinition.CanonicalModel(model);
        if (string.IsNullOrEmpty(model) || Path.GetFileName(model) != model || model == "." || model == "..")
            throw new ArgumentException("Invalid car type ID.");
        return Path.Combine(Application.persistentDataPath, "CarTypeSettings", model + ".json");
    }
}

