using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class TalladegaInfieldLayout
    {
        public float pitLength;
        public Vector2[] vertices;
        public int[] triangles;
        public int[] gradeCutTriangles;
        public TalladegaInfieldBuilding[] buildings;
    }

    [Serializable]
    private sealed class TalladegaInfieldBuilding
    {
        public string name;
        public string kind;
        public Vector2[] outline;
        public Vector2[] openEnds;
    }

    private void AddTalladegaInfield(Material asphalt, float ground, TalladegaMergeCutout turfCutout)
    {
        if (pitRoute is not { Length: 3 } || pitHeights is not { Length: 4 })
            return;

        var source = Resources.Load<TextAsset>("Startup/TalladegaInfieldLayout");
        var layout = source == null ? null : JsonUtility.FromJson<TalladegaInfieldLayout>(source.text);
        if (layout == null || layout.pitLength <= 0f || layout.vertices is not { Length: >= 3 } ||
            layout.triangles is not { Length: >= 3 } || layout.gradeCutTriangles == null || layout.buildings == null)
        {
            Debug.LogError("Talladega GIS infield layout is missing or incomplete.", this);
            return;
        }

        var pit = pitRoute[1];
        var origin = PitPosition(pit, 0f, pitHeights[1], pitHeights[2]);
        var end = PitPosition(pit, 1f, pitHeights[1], pitHeights[2]);
        var straight = Vector3.ProjectOnPlane(end - origin, Vector3.up);
        var forward = straight.normalized;
        var infield = Vector3.Cross(Vector3.up, forward) * pitWallSide;
        float lengthScale = straight.magnitude / layout.pitLength;
        float wallBack = definition.pitRoad.widthMeters / 2f + PitWallThickness;
        float yardHeight = ground + .010f;

        if (turfCutout != null)
        {
            var vertices = Array.ConvertAll(layout.vertices, Place);
            var triangles = layout.triangles;
            if (Vector3.Cross(forward, infield).y < 0f)
                for (int i = 0; i < triangles.Length; i += 3)
                    (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
            AddRoadMesh(TalladegaInfieldAsphalt + " - garage hardstand and service roads",
                asphalt, vertices, triangles, castShadows: false);
            var cuts = layout.gradeCutTriangles;
            for (int i = 0; i < cuts.Length; i += 3)
                turfCutout.AddTriangle(vertices[cuts[i]], vertices[cuts[i + 1]], vertices[cuts[i + 2]]);
        }

        var buildings = CreateObject("Talladega infield buildings", transform).transform;
        AddTalladegaInfieldBuildings(buildings, layout.buildings, Place, SampleGround);

        Vector3 Place(Vector2 point)
        {
            var position = origin + forward * (point.x * lengthScale) + infield * point.y;
            position.y = Height(point.x, point.y);
            return position;
        }

        float SampleGround(Vector3 point)
        {
            var offset = point - origin;
            return Height(Vector3.Dot(offset, forward) / lengthScale, Vector3.Dot(offset, infield));
        }

        float Height(float along, float offset)
        {
            float fraction = Mathf.Clamp01(along / layout.pitLength);
            float pitEdge = PitHeight(pitHeights[1], pitHeights[2], fraction) - .008f;
            float pastEnds = Mathf.Max(-along, along - layout.pitLength);
            float yardBlend = Mathf.Max((offset - wallBack) / 15f, pastEnds / 35f);
            return Mathf.SmoothStep(pitEdge, yardHeight, yardBlend);
        }
    }
}
