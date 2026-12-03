using System;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class AceDetailLayout
    {
        public IndianapolisLighting lighting;
        public AceResponsePlacement[] response;
        public AcePitDetailSlot[] pitWork;
        public AceDetailSite[] camp, supportHaulers;
        public AceDetailSite pylon;
    }

    [Serializable]
    private sealed class AceDetailSite
    {
        public Vector3 position, facing;
        public int role;
    }

    [Serializable]
    private sealed class AceResponsePlacement
    {
        public Vector3 position, facing;
        public bool ambulance;
    }

    [Serializable]
    private sealed class AcePitDetailSlot
    {
        public int stall;
        public AceDetailSite[] crew, equipment;
        public Vector3 number, numberFacing, post;
    }

    private AceDetailLayout aceDetailLayout;
    private TextMesh[] aceStallNumbers;

    private void AddAceVenueDetails()
    {
        var asset = Resources.Load<TextAsset>("Startup/AceSpeedwayDetails");
        aceDetailLayout = asset == null ? null : JsonUtility.FromJson<AceDetailLayout>(asset.text);
        if (aceDetailLayout?.lighting == null)
            return;

        Vector3 Position(Vector3 point) => customLayout.ToTrackSpace(point);
        if (aceDetailLayout.response != null)
            foreach (var unit in aceDetailLayout.response)
                CreateResponseVehicle(unit.ambulance ? "Ace staging ambulance" : "Ace staging tow truck",
                    Position(unit.position), Quaternion.LookRotation(unit.facing), unit.ambulance,
                    parkedAmbulance: unit.ambulance);
        if (aceDetailLayout.camp != null)
            foreach (var rv in aceDetailLayout.camp)
            {
                var space = new IowaParkingSpace(Position(rv.position), Quaternion.LookRotation(rv.facing), 1.23f, 4.14f);
                AddTrackFacingRvBanner("Ace", space, new Bounds(new Vector3(0f, 1.57f, -4.149f),
                    new Vector3(2.34f, 2.33f, .02f)), rv.role);
            }
        if (aceDetailLayout.supportHaulers is { Length: > 0 } &&
            Resources.Load<GameObject>("Startup/RaceHauler") is { } haulerPrefab)
        {
            var paint = new MaterialPropertyBlock();
            foreach (var site in aceDetailLayout.supportHaulers)
            {
                var hauler = Instantiate(haulerPrefab, transform, false).transform;
                hauler.name = "Ace CARS Tour support hauler";
                hauler.SetLocalPositionAndRotation(Position(site.position), Quaternion.LookRotation(site.facing));
                foreach (var part in hauler.GetComponentsInChildren<Transform>(true))
                    part.gameObject.layer = PreviewLayer;
                PaintHauler(hauler, (new Color32(23, 30, 39, 255), new Color32(241, 242, 239, 255)),
                    new Color32(41, 48, 60, 255), paint);
            }
        }

        var layout = aceDetailLayout.lighting;
        var floodlights = Array.ConvertAll(layout.floodlights, lamp => (Position(lamp.foot), Position(lamp.head), Position(lamp.aim)));
        var streetlights = Array.ConvertAll(layout.streetlights, lamp => (Position(lamp.foot), Position(lamp.aim)));
        AddIowaNightLightFixtures(RegisterIowaVenueLight, floodlights, streetlights, floodlightRange: 54f,
            floodlightAngle: 108f);
        var pitLightRoot = CreateObject("Ace pit stall lighting", transform).transform;
        foreach (var lamp in layout.pitLights)
        {
            Vector3 foot = Position(lamp.foot);
            Vector3 aim = Position(lamp.aim);
            Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(aim - foot, Vector3.up));
            PlaceIowaPitStallLight(pitLightRoot, lamp.stall, foot, facing, aim);
        }

        var stand = layout.flagstand;
        BuildIowaFlagArmRig(AddIowaFlagStandScenery(authoredPlacement: (Position(stand.position), stand.outward),
            authoredFootings: (stand.leftPost, stand.rightPost, stand.ladder)));
        var sites = new (string Name, float Station)[layout.panels.Length - 1];
        for (int i = 0; i < sites.Length; i++)
        {
            var panel = layout.panels[i + 1];
            sites[i] = (panel.name, panel.fraction);
        }
        AddIowaSafetyLightFixtures(sites, PanelMount, wallHeight: 0f);
        if (aceDetailLayout.pylon is { } pylon)
            BuildScoringPylon(Position(pylon.position), pylon.facing, scale: .56f);
        ApplyIowaNightLighting(TrackSkyIsNight);

        (Vector3 Position, Vector3 Outward) PanelMount(float station)
        {
            var nearest = layout.panels[0];
            float fraction = station / lapLength;
            foreach (var panel in layout.panels)
                if (Mathf.Abs(Mathf.DeltaAngle(panel.fraction * 360f, fraction * 360f)) <
                    Mathf.Abs(Mathf.DeltaAngle(nearest.fraction * 360f, fraction * 360f)))
                    nearest = panel;
            return (Position(nearest.cap), nearest.outward);
        }
    }

    private void AddAcePitDetailWork()
    {
        if (aceDetailLayout?.pitWork == null || teamPitBoxes == null || cars.Length == 0)
            return;

        var palette = IowaPitWorkMaterial(cars.Length);
        var postPaint = MakeMaterial(new Color32(80, 90, 96, 255));
        var boardPaint = MakeMaterial(new Color32(30, 35, 40, 255));
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var textMaterial = font != null ? GetCarDecalMaterial(font) : null;
        aceStallNumbers = new TextMesh[aceDetailLayout.pitWork.Length * 2];
        foreach (var stall in aceDetailLayout.pitWork)
        {
            if ((uint)stall.stall >= (uint)cars.Length)
                continue;
            var root = CreateObject($"Ace pit crew and tools {stall.stall + 1:00}", teamPitBoxes.transform);
            var mesh = new IowaPitWorkMesh();
            foreach (var fixture in stall.equipment)
            {
                var at = customLayout.ToTrackSpace(fixture.position);
                var facing = Quaternion.LookRotation(fixture.facing);
                switch (fixture.role)
                {
                    case 0: mesh.TireStack(at, facing, 2, true); break;
                    case 1: mesh.FuelCan(at, facing); break;
                    case 2: mesh.FloorJack(at, facing); break;
                    case 3: mesh.ToolChest(at, facing, false); break;
                    case 4: mesh.TireStack(at, facing, 3, false); break;
                }
            }
            if (!soloTestSession)
                foreach (var crew in stall.crew)
                {
                    float yaw = Mathf.Atan2(crew.facing.x, crew.facing.z) * Mathf.Rad2Deg;
                    AddIowaPitCrewFigure(mesh, customLayout.ToTrackSpace(crew.position), yaw,
                        crew.role, 1f + .012f * ((stall.stall + crew.role) % 5 - 2), (stall.stall + crew.role) % 3);
                }
            if (stall.equipment.Length + (soloTestSession ? 0 : stall.crew.Length) > 0)
            {
                var crewMesh = mesh.Build(root.name, stall.stall, cars.Length);
                roadMeshes.Add(crewMesh);
                root.AddComponent<MeshFilter>().sharedMesh = crewMesh;
                var renderer = root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = palette;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.renderingLayerMask = BristolLightingLayer | IowaPitLightingLayer;
            }
            if (font == null)
                continue;

            Vector3 number = customLayout.ToTrackSpace(stall.number);
            number.y += ((stall.stall * 19) % 17) * .025f;
            Vector3 start = customLayout.ToTrackSpace(stall.post);
            start.y = number.y;
            AddArm(start, number);
            var board = Box("Ace stall number board", root.transform, number,
                new Vector3(.69f, .43f, .045f), boardPaint);
            board.transform.localRotation = Quaternion.LookRotation(stall.numberFacing);
            for (int side = 0; side < 2; side++)
            {
                var label = CreateObject("Assigned car number", board.transform);
                label.transform.localPosition = new Vector3(0f, 0f, side == 0 ? -.031f : .031f);
                label.transform.localRotation = Quaternion.Euler(0f, side * 180f, 0f);
                label.transform.localScale = new Vector3(1f / .69f, 1f / .43f, 1f / .045f);
                var text = label.AddComponent<TextMesh>();
                text.font = font;
                text.anchor = TextAnchor.MiddleCenter;
                text.fontStyle = FontStyle.Bold;
                text.fontSize = 48;
                text.characterSize = .10f;
                label.GetComponent<MeshRenderer>().sharedMaterial = textMaterial;
                aceStallNumbers[stall.stall * 2 + side] = text;
            }

            void AddArm(Vector3 a, Vector3 b)
            {
                Vector3 delta = b - a;
                if (delta.sqrMagnitude < .01f)
                    return;
                var arm = Box("Ace stall number arm", root.transform, (a + b) * .5f,
                    new Vector3(.042f, .042f, delta.magnitude), postPaint);
                arm.transform.localRotation = Quaternion.LookRotation(delta);
            }
        }
    }

    private void UpdateAceStallNumbers()
    {
        if (aceStallNumbers == null)
            return;
        int count = Mathf.Min(simulation.Cars.Count, aceStallNumbers.Length / 2);
        for (int i = 0; i < count; i++)
            for (int side = 0; side < 2; side++)
            {
                var label = aceStallNumbers[i * 2 + side];
                if (label == null)
                    continue;
                label.text = simulation.Cars[i].DisplayCarNumber;
                var paint = simulation.Cars[i].car?.PaintStyle;
                CarNumberFonts.Apply(label, paint);
                Color32 fill = paint?.NumberColor ?? (Color32)CarNumberFonts.ContrastColor(renderedCarPaint[i].RoofAndSides);
                var carNumber = cars[i].GetComponentInChildren<CarNumberEffects>(true);
                Color32 outline = carNumber != null ? carNumber.ResolvedOutlineColor :
                    paint?.NumberOutlineColor ?? (Color32)CarNumberFonts.ContrastColor(fill);
                label.color = fill.Equals(outline) ? CarNumberFonts.ContrastColor(outline) : (Color)fill;
                var effects = label.GetComponent<CarNumberEffects>() ?? label.gameObject.AddComponent<CarNumberEffects>();
                effects.Bind(label, label.GetComponent<MeshRenderer>(), drawOutline: true, drawShadow: false, outlineTint: outline);
            }
    }

    private uint AceLightingZone(Renderer renderer)
    {
        if (teamPitBoxes != null && renderer.transform.IsChildOf(teamPitBoxes.transform))
            return IowaPitLightingLayer;
        string name = renderer.name;
        if (name.StartsWith("Pit ", StringComparison.Ordinal) ||
            name.StartsWith("Ace paint pit timing", StringComparison.Ordinal) ||
            name is "White rectangular pit stall outlines" or "Ace perpendicular pit work and hauler pads")
            return IowaPitLightingLayer;
        if (name is "Racing surface" or "Apron asphalt" or "Ace perimeter spectator fence" ||
            name.StartsWith("Start finish checker", StringComparison.Ordinal) ||
            name.StartsWith("Outside track wall", StringComparison.Ordinal) ||
            name.StartsWith("Restart zone ", StringComparison.Ordinal) ||
            name.StartsWith("Ace paint ", StringComparison.Ordinal))
            return IowaRaceLightingLayer;
        if (name is "Ace infield asphalt" or "Ace emergency access asphalt" ||
            name.StartsWith("Ace parked ", StringComparison.Ordinal))
            return IowaRoadLightingLayer;
        return 0u;
    }
}
