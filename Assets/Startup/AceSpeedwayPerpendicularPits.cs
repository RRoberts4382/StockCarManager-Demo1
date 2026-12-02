using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float AceToolboxDepth = 10.10f;
    private const float AceToolboxWidthScale = .85f;
    private const float AceHaulerLength = 20.13f;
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
        var haulerModel = Resources.Load<GameObject>("Startup/RaceHauler");
        if (boxModel == null || haulerModel == null) return;
        var placements = AcePitWork().haulers;
        var slotsParent = CreateObject("Ace perpendicular pit equipment", transform).transform;
        teamPitBoxes = slotsParent.gameObject;
        venueHaulers = new Transform[placements.Length];
        venueGuestHaulerPaint = new (Color32, Color32)[placements.Length];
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

            var hauler = Instantiate(haulerModel, slotsParent, false).transform;
            var tractor = hauler.Find("Tractor")?.GetComponent<Renderer>();
            var trailer = hauler.Find("Trailer")?.GetComponent<Renderer>();
            bool noseForward = tractor == null || trailer == null ||
                hauler.InverseTransformDirection(tractor.bounds.center - trailer.bounds.center).z > 0f;
            AceHaulerPlacement placement = placements[i];
            float scale = placement.lengthMeters / AceHaulerLength;
            hauler.localScale = Vector3.Scale(hauler.localScale, new Vector3(1f, 1f, scale));
            hauler.SetLocalPositionAndRotation(center, Quaternion.LookRotation(noseForward ? nose : -nose));
            var worldNose = transform.TransformDirection(nose);
            var worldCenter = transform.TransformPoint(center);
            float nearEdge = float.PositiveInfinity;
            foreach (var renderer in hauler.GetComponentsInChildren<Renderer>())
            {
                float offset = Vector3.Dot(renderer.transform.TransformPoint(renderer.localBounds.center) - worldCenter, worldNose);
                nearEdge = Mathf.Min(nearEdge, offset - ProjectPitRendererExtent(renderer, worldNose));
            }
            if (float.IsFinite(nearEdge))
                hauler.localPosition += nose * (placement.nearEdgeMeters - nearEdge);
            CoverPreviewLayer(hauler);
            venueHaulers[i] = hauler;
            venueGuestHaulerPaint[i] = TeamLivery(27 + i);
        }

        void CoverPreviewLayer(Transform prop)
        {
            foreach (var child in prop.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = PreviewLayer;
        }
    }
}
