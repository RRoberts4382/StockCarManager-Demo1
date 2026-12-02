using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private bool UsesTalladegaBakedVenue => definition.id == TalladegaPracticeTrackId && importedTrackGeometry;

    private static bool IsTalladegaBakedAsphalt(string name) =>
        name is "Road surface" or "Flat apron" or "Pit road" or "Pit entrance" or "Pit exit" ||
        name?.StartsWith(TalladegaInfieldAsphalt, StringComparison.Ordinal) == true;

    private bool AddTalladegaBakedVenue(Material grass, Material asphalt)
    {
        return AddBakedOvalVenue("Startup/TalladegaGisBaked", "Talladega GIS baked core",
            "Talladega GIS import orientation", grass, configureRenderer: ConfigureRenderer);

        void ConfigureRenderer(MeshRenderer renderer, BakedOvalMesh mesh)
        {
            Material finish = null;
            string name = mesh.unitySourceName;
            if (IsTalladegaBakedAsphalt(name))
                finish = asphalt;
            else if (name is "Talladega outside wall catch fence" or "Talladega inside wall catch fence")
                finish = watkinsFenceMaterial ??= MakeTrackFenceMaterial("Track chain-link opacity");
            if (finish == null)
                return;

            var slots = renderer.sharedMaterials;
            Array.Fill(slots, finish);
            renderer.sharedMaterials = slots;
        }
    }
}
