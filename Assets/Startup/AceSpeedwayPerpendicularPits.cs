using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float AceToolboxDepth = 10.10f;
    private const float AceToolboxWidthScale = .85f;
    private const float AceFoldedRearReach = 10.76f;
    // Meet the next pad at the midpoint of the 3.35 m stall pitch.
    private const float AcePitPadHalfWidth = 1.675f;
    private AcePerpendicularWork acePerpendicularWork;
    private bool UsesAcePerpendicularStalls => UsesAceSpeedwayLayout &&
        definition.pitRoad?.perpendicularStalls?.enabled == true;

    [Serializable]
    private sealed class AcePerpendicularWork { public AceHaulerPlacement[] haulers; }

    [Serializable]
    private sealed class AceHaulerPlacement
    {
        public float nearEdgeMeters;
        public float lengthMeters;
        public float foldedHaulerRearEdgeMeters;
    }

    private AcePerpendicularWork AcePitWork()
    {
        if (acePerpendicularWork != null) return acePerpendicularWork;
        var asset = Resources.Load<TextAsset>("Startup/AcePerpendicularPitWork");
        var work = asset == null ? null : JsonUtility.FromJson<AcePerpendicularWork>(asset.text);
        if (work?.haulers?.Length != definition.pitRoad.stalls.Length)
            throw new InvalidOperationException("Ace Speedway needs one work area and hauler placement per perpendicular stall.");
        return acePerpendicularWork = work;
    }

    private (Vector3 Center, Vector3 Nose) AcePitWorkFrame(TrackPitSpline road, int stall, float start, float end)
    {
        float fraction = road.ClosestFraction(TrackPitSpline.Position(definition.pitRoad.stalls[stall]));
        Vector3 center = PitPosition(road, fraction, start, end);
        Vector3 tangent = PitTangent(road, fraction, start, end);
        return (center, Vector3.Cross(Vector3.up, tangent).normalized * pitWallSide);
    }

    private void AddAcePerpendicularPitPads(TrackPitSpline road, Material asphalt, float start, float end, float deckEdge)
    {
        var placements = AcePitWork().haulers;
        var vertices = new System.Collections.Generic.List<Vector3>(placements.Length * 8);
        var triangles = new System.Collections.Generic.List<int>(placements.Length * 12);
        for (int i = 0; i < placements.Length; i++)
        {
            var (center, nose) = AcePitWorkFrame(road, i, start, end);
            var hauler = placements[i];
            float farEdge = hauler.nearEdgeMeters + hauler.lengthMeters + .18f;
            if (hauler.nearEdgeMeters < AceToolboxDepth + 2f)
                Pad(deckEdge, farEdge);
            else
            {
                // Leave the service crossing clear between the box and the deeper parking pad.
                Pad(deckEdge, AceToolboxDepth + .83f);
                Pad(hauler.nearEdgeMeters - .12f, farEdge);
            }

            void Pad(float near, float far)
            {
                var across = Vector3.Cross(Vector3.up, nose) * AcePitPadHalfWidth;
                int index = vertices.Count;
                vertices.Add(center + nose * near - across);
                vertices.Add(center + nose * far - across);
                vertices.Add(center + nose * far + across);
                vertices.Add(center + nose * near + across);
                AddIndianapolisPavingFace(vertices, triangles, index, index + 1, index + 2);
                AddIndianapolisPavingFace(vertices, triangles, index, index + 2, index + 3);
            }
        }
        AddRoadMesh("Ace perpendicular pit work and hauler pads", asphalt, vertices.ToArray(), triangles.ToArray());
    }

    private void AddAcePerpendicularPitProps()
    {
        var boxModel = Resources.Load<GameObject>("Startup/TeamPitBox");
        if (boxModel == null) return;
        var placements = AcePitWork().haulers;
        var slotsParent = CreateObject("Ace perpendicular pit equipment", transform).transform;
        teamPitBoxes = slotsParent.gameObject;
        var haulers = new List<Transform>();
        var guestPaint = new List<(Color32, Color32)>();
        var paint = new MaterialPropertyBlock();
        for (int i = 0; i < placements.Length; i++)
        {
            var (center, nose) = AcePitWorkFrame(pitRoute[1], i, pitHeights[1], pitHeights[2]);
            var box = Instantiate(boxModel, slotsParent, false).transform;
            box.name = $"Pit box {i + 1}";
            box.localScale = Vector3.Scale(box.localScale, new Vector3(AceToolboxWidthScale, 1f, 1f));
            // The imported box front points opposite the placement forward axis.
            box.SetLocalPositionAndRotation(center + nose * AceToolboxDepth,
                Quaternion.LookRotation(nose) * boxModel.transform.localRotation);
            CoverPreviewLayer(box);
            if (i < renderedCarPaint.Length)
            {
                var livery = renderedCarPaint[i];
                foreach (var renderer in box.GetComponentsInChildren<Renderer>())
                {
                    var materials = renderer.sharedMaterials;
                    for (int material = 0; material < materials.Length; material++)
                    {
                        string name = materials[material]?.name;
                        if (name != "Pit Box Primary" && name != "Pit Box Accent") continue;
                        var color = name == "Pit Box Primary" ? livery.RoofAndSides : livery.HoodAndTrunk;
                        paint.Clear();
                        paint.SetColor("_BaseColor", color);
                        paint.SetColor("_Color", color);
                        renderer.SetPropertyBlock(paint, material);
                    }
                }
            }

            // Keep each pit box and maneuver. Only the full-size folded rigs that fit the
            // existing pavement and service clearances occupy the truck side of the row.
            float rearEdge = placements[i].foldedHaulerRearEdgeMeters;
            if (rearEdge <= 0f)
                continue;
            Vector3 bayCenter = center + nose * (rearEdge + AceFoldedRearReach);
            var hauler = PlaceTeamHauler(slotsParent, haulers.Count, bayCenter, Quaternion.LookRotation(nose),
                liftRaised: false);
            if (hauler == null)
                continue;
            hauler.name = $"Ace pit stall {i + 1:00} folded hauler";
            haulers.Add(hauler);
            guestPaint.Add(TeamLivery(27 + i));
        }
        venueHaulers = haulers.ToArray();
        venueGuestHaulerPaint = guestPaint.ToArray();

        void CoverPreviewLayer(Transform prop)
        {
            foreach (var child in prop.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = PreviewLayer;
        }
    }
}
