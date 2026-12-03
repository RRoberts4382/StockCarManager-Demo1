using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class DaytonaGarageLayout
    {
        public DaytonaGarageSite[] garages;
        public DaytonaGarageHauler[] haulers;
    }

    [Serializable]
    private sealed class DaytonaGarageSite
    {
        public string name;
        public Vector2 center;
        public float headingDegrees;
        public float lengthMetres;
        public float depthMetres;
        public int doorCount;
        public Vector2 doorFacing;
        public int stairEnd;
    }

    [Serializable]
    private sealed class DaytonaGarageHauler
    {
        public int garageIndex;
        public int doorIndex;
        public Vector2 center;
        public float headingDegrees;
        public bool liftRaised;
    }

    private void AddDaytonaGarages(IndianapolisTerrainGrid terrain)
    {
        var text = Resources.Load<TextAsset>("Startup/DaytonaGarageLayout");
        if (text == null)
            throw new InvalidOperationException("Daytona GIS is missing its garage and hauler layout.");

        var layout = JsonUtility.FromJson<DaytonaGarageLayout>(text.text);
        if (layout?.garages == null || layout.garages.Length != 2 || layout.haulers == null ||
            Array.Exists(layout.garages, garage => garage == null || garage.doorCount is < 1 or > 40))
            throw new InvalidOperationException("Daytona GIS has an invalid garage layout.");

        var bays = new HashSet<(int Garage, int Door)>();
        foreach (DaytonaGarageHauler hauler in layout.haulers)
        {
            if (hauler == null || (uint)hauler.garageIndex >= (uint)layout.garages.Length ||
                (uint)hauler.doorIndex >= (uint)layout.garages[hauler.garageIndex].doorCount ||
                !bays.Add((hauler.garageIndex, hauler.doorIndex)))
                throw new InvalidOperationException("Daytona GIS has an invalid or repeated garage hauler bay.");
        }
        if (bays.Count != layout.garages[0].doorCount + layout.garages[1].doorCount)
            throw new InvalidOperationException("Daytona GIS is missing a garage hauler bay.");

        AddDaytonaGarageBuildings(terrain, layout.garages);
        AddDaytonaGarageHaulers(terrain, layout.haulers);
    }
}
