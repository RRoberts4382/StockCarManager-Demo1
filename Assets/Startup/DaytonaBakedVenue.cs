using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private List<(Vector3[] Vertices, int[] Triangles, string SourceName)> daytonaBakedGradePavement;

    private static bool IsDaytonaGradePavement(string name) =>
        name is "Road surface" or "Flat apron" or "Pit road" or "Pit entrance" or "Pit exit";

    private static bool IsDaytonaBakedAsphalt(string name) =>
        IsDaytonaGradePavement(name) || name is DaytonaInfieldAsphalt or DaytonaInfieldAsphaltPads;

    private bool AddDaytonaBakedVenue(Material grass, Material apronAsphalt)
    {
        if (!AddBakedOvalVenue("Startup/DaytonaGisBaked", "Daytona GIS baked core",
            "Daytona GIS import orientation", grass, configureRenderer: ConfigureRenderer))
            return false;

        daytonaBakedGradePavement = new List<(Vector3[] Vertices, int[] Triangles, string SourceName)>(5);
        return true;

        void ConfigureRenderer(MeshRenderer renderer, BakedOvalMesh mesh)
        {
            string name = mesh.unitySourceName;
            Material surface = null;
            if (IsDaytonaBakedAsphalt(name))
                surface = apronAsphalt;
            else if (name.EndsWith(" mesh", StringComparison.Ordinal) &&
                (name.StartsWith("Daytona catch fence ", StringComparison.Ordinal) ||
                 name.StartsWith("Daytona infield catch fence ", StringComparison.Ordinal)))
                surface = daytonaCatchFenceFabric ??= MakeTrackFenceMaterial("Daytona catch fence chain-link opacity");

            if (surface == null)
                return;
            var slots = renderer.sharedMaterials;
            Array.Fill(slots, surface);
            renderer.sharedMaterials = slots;
        }
    }

    private void AddDaytonaTerrainAndScenery(Material grass, Material apronAsphalt)
    {
        // Keep the original evaluated grade for the props that are placed at load time.
        // The baked core supplies the visible terrain, roads and permanent walls.
        var gradePavement = daytonaBakedGradePavement;
        daytonaBakedGradePavement = null;
        bool renderCore = !importedTrackGeometry;
        AddGradedOvalTerrain(grass, "Startup/DaytonaGisTerrain", "Daytona GIS terrain", (terrain, _) =>
        {
            AddDaytonaInfield(terrain, apronAsphalt, renderPavement: renderCore);
            if (renderCore)
                AddDaytonaInfieldWalls(terrain);
            AddDaytonaRoadCourseBarriers(terrain);
            AddDaytonaGarages(terrain);
            AddDaytonaInfieldBuildings(terrain);
            AddDaytonaGrandstands(terrain);
            if (importedTrackGeometry)
                daytonaDetailsTerrain = terrain;
        }, renderTerrain: renderCore, gradePavement: gradePavement);
    }
}
