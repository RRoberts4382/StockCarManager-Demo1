using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class FrontstretchGrandstandLayout
    {
        public float startStation;
        public float endStation;
        public float centerStation;
        public float pressBoxFrontageMetres;
        public float setbackMetres;
        public float depthMetres;
        public float pressBoxDepthMetres;
        public float pressBoxCenterOffsetMetres;
    }

    private void AddDaytonaGrandstands(IndianapolisTerrainGrid terrain)
    {
        var asset = Resources.Load<TextAsset>("Startup/DaytonaGrandstandLayout");
        var layout = asset != null ? JsonUtility.FromJson<FrontstretchGrandstandLayout>(asset.text) : null;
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

        BuildFrontstretchGrandstands(layout, (station, offset, point) =>
        {
            Vector3 source = customLayout.ToSourceSpace(point);
            return terrain.FinishedSurfaceHeightAt(source.x, source.z);
        });
    }

    private void AddTalladegaGrandstands(Func<float, float, float> groundHeight, float wallSetback)
    {
        var asset = Resources.Load<TextAsset>("Startup/TalladegaGrandstandLayout");
        var layout = asset == null ? null : JsonUtility.FromJson<FrontstretchGrandstandLayout>(asset.text);
        if (layout == null)
        {
            Debug.LogError("Talladega GIS is missing its grandstand layout.", this);
            return;
        }

        layout.centerStation = definition.StartFinishFraction * lapLength;
        BuildFrontstretchGrandstands(layout, (station, offset, point) => groundHeight(station, offset),
            talladega: true, walkInnerEdge: wallSetback + .10f);
    }
}
