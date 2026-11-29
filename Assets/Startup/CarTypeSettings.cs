using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

internal sealed class CarTypeSettings : DefinitionSettings<CarTypeDefinition>
{
    public CarTypeSettings(Action back)
        : base("Car Type Settings", "Car Type", back, selectorInTabRow: true, "General", "Cameras & mirror", "Number placement") {}

    protected override IEnumerable<Entry> LoadEntries() => CarTypeDefinition.AvailableModels()
        .Select(item => new Entry(item.Model, item.Name, CarTypeDefinition.ForModel(item.Model),
            value => CarTypeSettingsStore.Save(item.Model, value)));

    protected override IEnumerable<(int Tab, string Error)> ValidationErrors(CarTypeDefinition draft)
    {
        foreach (var error in CarTypeSettingsStore.ValidationErrors(draft))
            yield return ((int)error.Section, error.Error);
    }

    protected override void Draw(CarTypeDefinition car, int tab)
    {
        switch ((CarTypeValidationSection)tab)
        {
            case CarTypeValidationSection.General: DrawGeneral(car); break;
            case CarTypeValidationSection.Cameras: DrawCameras(car); break;
            case CarTypeValidationSection.Numbers: DrawNumbers(car); break;
        }
    }

    private void DrawGeneral(CarTypeDefinition car)
    {
        var general = Group("Car type");
        Text(general, "Display name", car.displayName, value => car.displayName = value);
        Number(general, "Steering-wheel ratio", car.steeringWheelRatio, .01f, float.MaxValue, value => car.steeringWheelRatio = value);
    }

    private void DrawCameras(CarTypeDefinition car)
    {
        var cockpit = Group("Cameras and mirror");
        DrawAnchor(cockpit, "In-car camera", car.inCarCamera);
        DrawPosition(cockpit, "Rearview camera", car.rearviewCamera, value => car.rearviewCamera = value);
        Text(cockpit, "Cockpit style class", car.cockpitStyle, value => car.cockpitStyle = value, optional: true);
        var mirror = Row(cockpit);
        Number(mirror, "Mirror horizontal offset (px)", car.rearviewMirrorOffset.x, -10000, 10000, value => car.rearviewMirrorOffset.x = value);
        Number(mirror, "Mirror vertical offset (px)", car.rearviewMirrorOffset.y, -10000, 10000, value => car.rearviewMirrorOffset.y = value);
        Note(cockpit, "Positions are in the car’s local coordinates. A named model anchor takes precedence over the entered position.");
    }

    private void DrawNumbers(CarTypeDefinition car)
    {
        var numbers = Group("Number placement");
        DrawAnchor(numbers, "Roof number", car.roofNumber);
        DrawAnchor(numbers, "Left number", car.leftNumber);
        DrawAnchor(numbers, "Right number", car.rightNumber);
    }

    private void DrawAnchor(VisualElement parent, string label, CarModelPosition anchor)
    {
        Text(parent, label + " anchor", anchor.anchor, value => anchor.anchor = value, optional: true);
        DrawPosition(parent, label, anchor.position, value => anchor.position = value);
    }

    private void DrawPosition(VisualElement parent, string label, Vector3 position, Action<Vector3> set)
    {
        var row = Row(parent);
        Number(row, label + " X", position.x, -100, 100, value => { position.x = value; set(position); });
        Number(row, label + " Y", position.y, -100, 100, value => { position.y = value; set(position); });
        Number(row, label + " Z", position.z, -100, 100, value => { position.z = value; set(position); });
    }
}

