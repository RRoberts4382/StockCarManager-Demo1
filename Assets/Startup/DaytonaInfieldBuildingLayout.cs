using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class DaytonaInfieldBuildingLayout
    {
        public DaytonaInfieldBuildingSite[] buildings;
    }

    [Serializable]
    private sealed class DaytonaInfieldBuildingSite
    {
        public string name;
        public string kind;
        public Vector2 center;
        public float headingDegrees;
        public float lengthMetres;
        public float depthMetres;
        public float heightMetres;
    }

    private void AddDaytonaInfieldBuildings(IndianapolisTerrainGrid terrain)
    {
        var asset = Resources.Load<TextAsset>("Startup/DaytonaInfieldBuildings");
        if (asset == null)
        {
            Debug.LogError("Daytona GIS is missing its infield building layout.", this);
            return;
        }

        DaytonaInfieldBuildingLayout layout;
        try
        {
            layout = JsonUtility.FromJson<DaytonaInfieldBuildingLayout>(asset.text);
        }
        catch (ArgumentException error)
        {
            Debug.LogError($"Daytona GIS could not read its infield building layout. {error.Message}", this);
            return;
        }

        if (layout?.buildings == null || layout.buildings.Length == 0 || Array.Exists(layout.buildings, InvalidSite))
        {
            Debug.LogError("Daytona GIS has an invalid infield building site.", this);
            return;
        }

        AddDaytonaInfieldPrefabs(terrain, layout.buildings);
        AddDaytonaInfieldArchitecture(terrain, layout.buildings);

        static bool InvalidSite(DaytonaInfieldBuildingSite site) =>
            site == null || string.IsNullOrWhiteSpace(site.name) ||
            site.kind is not ("garage" or "shed" or "tech" or "club" or "office") ||
            !float.IsFinite(site.center.x) || !float.IsFinite(site.center.y) ||
            !float.IsFinite(site.headingDegrees) ||
            !(site.lengthMetres > 0f && site.lengthMetres <= 200f &&
              site.depthMetres > 0f && site.depthMetres <= 90f &&
              site.heightMetres > 0f && site.heightMetres <= 30f);
    }
}
