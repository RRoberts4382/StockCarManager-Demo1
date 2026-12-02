using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class DaytonaGrandstandLayout
    {
        public float startStation;
        public float endStation;
        public float centerStation;
        public float pressBoxFrontageMetres;
        public float setbackMetres;
        public float depthMetres;
    }

    private void AddDaytonaGrandstands(IndianapolisTerrainGrid terrain)
    {
        var asset = Resources.Load<TextAsset>("Startup/DaytonaGrandstandLayout");
        var layout = asset != null ? JsonUtility.FromJson<DaytonaGrandstandLayout>(asset.text) : null;
        if (layout == null)
        {
            Debug.LogError("Daytona GIS is missing its grandstand layout.", this);
            return;
        }

        layout.centerStation = definition.StartFinishFraction * lapLength;
        float endAllowance = layout.pressBoxFrontageMetres * .5f + 15.24f;
        if (!(layout.startStation >= 0f && layout.endStation < lapLength &&
            layout.centerStation - layout.startStation > endAllowance &&
            layout.endStation - layout.centerStation > endAllowance &&
            layout.pressBoxFrontageMetres >= 25f && layout.setbackMetres >= 8f &&
            layout.depthMetres >= 35f))
        {
            Debug.LogError("Daytona GIS has invalid grandstand or press box dimensions.", this);
            return;
        }

        AddDaytonaGrandstands(terrain, layout);
    }
}
