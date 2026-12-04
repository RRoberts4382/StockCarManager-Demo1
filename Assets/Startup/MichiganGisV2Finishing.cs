using System;
using UnityEngine;
using Part = IowaPitWorkMesh.Part;

public sealed partial class TrackPreview
{
    private sealed class MichiganPitTeam
    {
        internal GameObject Box;
        internal Mesh Crew;
        internal MeshRenderer Work;
        internal TextMesh Number;
    }

    private readonly MichiganPitTeam[] michiganPitTeams = new MichiganPitTeam[40];
    private GameObject michiganPracticeSpectators;
    private Material michiganPitCrewPaint;

    private void AddMichiganPitWork(int stall, GameObject pitBox, Vector3 position, Quaternion heading)
    {
        var renderers = pitBox.GetComponentsInChildren<MeshRenderer>();
        if (renderers.Length == 0)
            return;
        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
            bounds.Encapsulate(renderer.bounds);
        const float padHeight = .009f;
        Vector3 lower = transform.InverseTransformPoint(bounds.min);
        pitBox.transform.localPosition += Vector3.up * (padHeight - lower.y);

        var work = CreateObject($"Michigan pit crew and equipment {stall}", pitBox.transform.parent);
        work.transform.SetLocalPositionAndRotation(position + Vector3.up * padHeight, heading);
        var geometry = new IowaPitWorkMesh();
        float rear = 0f;
        Vector3 forward = transform.TransformDirection(heading * Vector3.forward);
        foreach (var renderer in renderers)
            rear = Mathf.Min(rear, Vector3.Dot(renderer.bounds.center - pitBox.transform.position, forward) -
                ProjectPitRendererExtent(renderer, forward));

        var lead = new Vector3(-1.83f, 0f, rear - .18f);
        var carrier = new Vector3(1.34f, 0f, rear - 1.35f);
        var fueler = new Vector3(-1.48f, 0f, rear - 2.25f);
        AddIowaPitCrewFigure(geometry, lead, 0f, 0, 1f, stall % 3);
        AddIowaPitCrewFigure(geometry, carrier, -20f, 1, .98f, (stall + 1) % 3);
        AddIowaPitCrewFigure(geometry, fueler, 23f, 3, 1.02f, (stall + 2) % 3);
        geometry.TireStack(new Vector3(1.24f, 0f, rear - 2.15f), Quaternion.Euler(0f, 13f, 0f), 3, true);
        geometry.ToolChest(new Vector3(.15f, 0f, rear - 1.45f), Quaternion.identity, false);
        geometry.FuelCan(fueler + new Vector3(.42f, 0f, .42f), Quaternion.identity);
        geometry.FloorJack(new Vector3(-.55f, 0f, rear - 3.1f), Quaternion.Euler(0f, 22f, 0f));

        Mesh crew = geometry.Build(work.name, 0, 1);
        roadMeshes.Add(crew);
        work.AddComponent<MeshFilter>().sharedMesh = crew;
        var workRenderer = work.AddComponent<MeshRenderer>();
        var label = CreateObject($"Michigan pit stall number {stall}", work.transform).transform;
        float roof = transform.InverseTransformPoint(bounds.max).y + padHeight - lower.y;
        label.localPosition = new Vector3(0f, roof + .23f, -.05f);
        Box("Pit box number board", label, Vector3.zero, new Vector3(.73f, .36f, .07f),
            MakeMaterial(new Color32(22, 25, 31, 255)));
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var text = CreateObject("Car number", label).AddComponent<TextMesh>();
        text.transform.SetLocalPositionAndRotation(Vector3.forward * .045f, Quaternion.Euler(0f, 180f, 0f));
        text.font = font;
        text.fontSize = 64;
        text.characterSize = .065f;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.color = Color.white;
        text.text = stall.ToString();
        text.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        michiganPitTeams[stall - 1] = new MichiganPitTeam { Box = pitBox, Crew = crew, Work = workRenderer, Number = text };
    }

    private void BindMichiganPitWork(CarSimulationContext context)
    {
        int count = Mathf.Min(context.Cars.Count, practiceStallPositions.Length);
        if (count == 0)
            return;
        if (michiganPitCrewPaint != null)
        {
            Texture texture = michiganPitCrewPaint.GetTexture("_BaseMap");
            if (texture is Texture2D palette)
                carPaintTextures.Remove(palette);
            materials.Remove(michiganPitCrewPaint);
            Destroy(texture);
            Destroy(michiganPitCrewPaint);
        }
        michiganPitCrewPaint = IowaPitWorkMaterial(count);
        var assigned = new bool[michiganPitTeams.Length];
        var block = new MaterialPropertyBlock();
        for (int team = 0; team < count; team++)
        {
            int closest = -1;
            float distance = float.PositiveInfinity;
            for (int stall = 0; stall < michiganPitTeams.Length; stall++)
            {
                var fitted = michiganPitTeams[stall];
                if (assigned[stall] || fitted == null)
                    continue;
                float gap = (fitted.Box.transform.localPosition - practiceStallPositions[team]).sqrMagnitude;
                if (gap < distance)
                {
                    closest = stall;
                    distance = gap;
                }
            }
            if (closest < 0)
                continue;
            assigned[closest] = true;
            var work = michiganPitTeams[closest];
            work.Work.gameObject.SetActive(true);
            work.Work.sharedMaterial = michiganPitCrewPaint;
            Vector2[] uv = work.Crew.uv;
            for (int i = 0; i < uv.Length; i++)
                uv[i].y = (team + .5f) / count;
            work.Crew.uv = uv;
            var paint = renderedCarPaint[team];
            work.Number.text = context.Cars[team].DisplayCarNumber;
            foreach (var renderer in work.Box.GetComponentsInChildren<MeshRenderer>())
            {
                var finishes = renderer.sharedMaterials;
                for (int slot = 0; slot < finishes.Length; slot++)
                {
                    string finish = finishes[slot]?.name;
                    if (finish is not ("Pit Box Primary" or "Pit Box Accent"))
                        continue;
                    Color color = finish == "Pit Box Primary" ? paint.RoofAndSides : paint.HoodAndTrunk;
                    block.Clear();
                    block.SetColor("_BaseColor", color);
                    block.SetColor("_Color", color);
                    renderer.SetPropertyBlock(block, slot);
                }
            }
            if (team == 0)
                playerPitBoxCameraPosition = work.Number.transform.parent.localPosition + work.Work.transform.localPosition +
                    Vector3.up * .65f;
        }
        for (int stall = 0; stall < michiganPitTeams.Length; stall++)
        {
            var work = michiganPitTeams[stall];
            if (work != null && !assigned[stall])
                work.Work.gameObject.SetActive(false);
        }
    }

    private void AddMichiganPitWorkPavement()
    {
        var finish = MakeMaterial(new Color32(151, 147, 139, 255));
        var road = pitRoute[1];
        foreach (var range in michiganBakedPits.wallRanges)
        {
            var front = new Vector3[49];
            var back = new Vector3[49];
            for (int i = 0; i < front.Length; i++)
            {
                float fraction = Mathf.Lerp(range.start, range.end, i / (float)(front.Length - 1));
                Vector3 tangent = PitTangent(road, fraction, pitHeights[1], pitHeights[2]);
                Vector3 protectedSide = Vector3.Cross(Vector3.up, tangent).normalized * pitWallSide;
                front[i] = SamplePitRibbon(michiganBakedPits.road, fraction, pitWallSide * definition.pitRoad.widthMeters * .5f);
                front[i].y = .009f;
                back[i] = front[i] + protectedSide * 10f;
                back[i].y = 0f;
            }
            AddIndianapolisStrip("Michigan paved pit work pad", finish, front, back, false);
        }
    }

    private void AddMichiganVenueStaff(Transform root, string name, Vector3 position, Quaternion heading)
    {
        QueueIowaStandingFan(position, heading * Vector3.forward, name.EndsWith("2", StringComparison.Ordinal) ? 502 : 505);
        var staff = CreateObject(name, root).transform;
        staff.SetLocalPositionAndRotation(position + Vector3.up * .025f, heading);
        BuildIowaFans(staff, "Michigan venue staff", uniform: (new Color32(233, 215, 44, 255),
            new Color32(33, 42, 52, 255), 1.72f));
    }
}
