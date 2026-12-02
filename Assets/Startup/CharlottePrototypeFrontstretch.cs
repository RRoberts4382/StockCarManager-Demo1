using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class CharlotteFrontstretchLayout
    {
        public TrackPitPoint[] frontage;
        public CharlotteSpectatorBuilding[] buildings;
    }

    private void AddCharlottePrototypeFrontstretch(IndianapolisTerrainGrid terrain)
    {
        var asset = Resources.Load<TextAsset>("Startup/CharlottePrototypeFrontstretch");
        var layout = asset == null ? null : JsonUtility.FromJson<CharlotteFrontstretchLayout>(asset.text);
        if (layout?.frontage is not { Length: >= 2 } || layout.buildings is not { Length: 4 })
            throw new InvalidOperationException("Charlotte GIS prototype is missing its frontstretch scenery layout.");

        var seating = AddCharlottePrototypeGrandstands(terrain, layout.frontage);
        AddCharlottePrototypeSpectatorBuildings(layout.buildings, seating, terrain);
    }
}
