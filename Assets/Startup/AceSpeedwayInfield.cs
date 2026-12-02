using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string AceInfieldPavement = "Ace infield asphalt";
    private AceInfieldLayout aceInfieldLayout;

    [Serializable]
    private sealed class AceInfieldLayout
    {
        public AceInfieldPavementMesh[] pavementMeshes;
        public AceInfieldBuilding[] buildings;
        public IndianapolisBuildingFinish[] modelFinishes;
    }

    [Serializable]
    private sealed class AceInfieldPavementMesh
    {
        public Vector3[] points;
        public int[] triangles;
    }

    [Serializable]
    private sealed class AceInfieldBuilding
    {
        public string name, resource;
        public float x, z, facingX, facingZ, scaleX, scaleZ, footingLift;
    }

    private AceInfieldLayout GetAceInfieldLayout()
    {
        if (aceInfieldLayout != null)
            return aceInfieldLayout;
        var source = Resources.Load<TextAsset>("Startup/AceSpeedwayInfield");
        if (source == null)
            throw new InvalidOperationException("Ace Speedway is missing its infield placement and pavement data.");
        return aceInfieldLayout = JsonUtility.FromJson<AceInfieldLayout>(source.text);
    }

    private void AddAceSpeedwayInfieldPavement(Material asphalt)
    {
        float grade = definition.layoutPoints[0].elevationMeters;
        var meshes = UsesAceApprovedLayout ? GetAceApprovedLayout().pavementMeshes : GetAceInfieldLayout().pavementMeshes;
        foreach (var mesh in meshes)
        {
            var points = new Vector3[mesh.points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 plan = mesh.points[i];
                points[i] = customLayout.ToTrackSpace(new Vector3(plan.x, grade, plan.z));
            }
            AddRoadMesh(AceInfieldPavement, asphalt, points, mesh.triangles, castShadows: false);
        }
    }

    private void AddAceSpeedwayInfieldBuildings(IndianapolisTerrainGrid terrain)
    {
        var layout = GetAceInfieldLayout();
        var root = CreateObject("Ace Speedway infield buildings", transform).transform;
        var finishes = new Dictionary<string, IndianapolisBuildingFinish>(StringComparer.Ordinal);
        foreach (var finish in layout.modelFinishes)
            finishes.Add(finish.name, finish);
        var palette = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (var building in layout.buildings)
        {
            float grade = terrain.FinishedSurfaceHeightAt(building.x, building.z);
            var position = new Vector3(building.x, grade + building.footingLift, building.z);
            var facing = new Vector2(building.facingX, building.facingZ);
            var scale = new Vector2(building.scaleX, building.scaleZ);
            AddTrackBuildingModel(building.resource, building.name, root, position, facing, scale, finishes, palette);
        }
    }
}
