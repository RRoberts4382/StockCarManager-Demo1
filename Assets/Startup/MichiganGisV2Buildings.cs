using System;
using UnityEngine;
using Part = IowaPitWorkMesh.Part;

public sealed partial class TrackPreview
{
    private void AddMichiganInfieldBuildings(Transform parent)
    {
        var resource = Resources.Load<TextAsset>("Startup/MichiganGisInfield");
        var infield = resource == null ? null : JsonUtility.FromJson<MichiganFootprints>(resource.text);
        if (infield?.pavements == null)
            return;

        var buildings = CreateObject("Michigan infield garage and service buildings", parent).transform;
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        foreach (var footprint in infield.pavements)
        {
            if (!footprint.building || footprint.points.Length != 4)
                continue;
            string name = footprint.name.Replace(" footprint", "");
            bool garage = name.Contains("garage", StringComparison.OrdinalIgnoreCase);
            bool pitBuilding = name == "Pit building";
            bool northService = name == "North service building";
            var corners = Array.ConvertAll(footprint.points, point =>
                customLayout.ToTrackSpace(new Vector3(point.x, .012f, point.z)));
            Vector3 middle = (corners[0] + corners[1] + corners[2] + corners[3]) * .25f;
            Array.Sort(corners, (left, right) =>
                Mathf.Atan2(left.z - middle.z, left.x - middle.x).CompareTo(Mathf.Atan2(right.z - middle.z, right.x - middle.x)));
            int longEdge = (corners[1] - corners[0]).sqrMagnitude >= (corners[2] - corners[1]).sqrMagnitude ? 0 : 1;
            if (longEdge > 0)
                corners = new[] { corners[1], corners[2], corners[3], corners[0] };

            var root = CreateObject(name, buildings).transform;
            var mesh = new IowaPitWorkMesh();
            float eave = pitBuilding ? 7.2f : garage ? 4.8f : northService ? 5.1f : 4.2f;
            float ridge = eave + (pitBuilding ? .4f : garage ? 1.30f : .86f);
            Vector3 gableA = (corners[0] + corners[3]) * .5f;
            Vector3 gableB = (corners[1] + corners[2]) * .5f;
            Vector3 peakA = Lift(gableA, ridge), peakB = Lift(gableB, ridge);
            Roof(Lift(corners[0], eave), Lift(corners[1], eave), peakB, peakA);
            Roof(peakA, peakB, Lift(corners[2], eave), Lift(corners[3], eave));

            for (int side = 0; side < 4; side++)
            {
                Vector3 a = corners[side], b = corners[(side + 1) % corners.Length];
                Vector3 facing = Vector3.ProjectOnPlane((a + b) * .5f - middle, Vector3.up).normalized;
                Vector3 along = (b - a).normalized;
                facing = Vector3.Cross(Vector3.up, along) * Mathf.Sign(Vector3.Dot(Vector3.Cross(Vector3.up, along), facing));
                Vector3 center = (a + b) * .5f;
                float length = Vector3.Distance(a, b);
                Quaternion orientation = Quaternion.LookRotation(facing, Vector3.up);
                Quad(a, b, Lift(b, eave), Lift(a, eave), facing, Part.Primary);
                Quad(Lift(a, .12f), Lift(b, .12f), Lift(b, .94f), Lift(a, .94f), facing, Part.Secondary, .022f);
                Strip(0f, 1.03f, length, .095f, Part.Accent);
                Strip(0f, eave - .14f, length + .08f, .20f, Part.DarkMetal, .24f);
                if (side % 2 == 1)
                {
                    Vector3 cap = side == 1 ? peakB : peakA;
                    Quad(Lift(a, eave), Lift(b, eave), cap, Vector3.Lerp(cap, Lift(a, eave), .0004f), facing, Part.Primary);
                }

                if (garage && side % 2 == 0)
                {
                    int bays = Mathf.RoundToInt(length / 6.5f);
                    for (int bay = 0; bay < bays; bay++)
                    {
                        float x = length * ((bay + .5f) / bays - .5f);
                        float width = length / bays - 1.08f;
                        Panel(x, 1.78f, width + .28f, 3.52f, Part.DarkMetal, .032f);
                        Panel(x, 1.74f, width, 3.30f, bay % 4 == 1 ? Part.Secondary : Part.Metal, .059f);
                        for (float slat = .35f; slat < 3.30f; slat += .27f)
                            Panel(x, slat, width - .07f, .026f, Part.DarkMetal, .074f);
                        Panel(x, 2.49f, width * .71f, .30f, Part.Visor, .081f);
                        Panel(x, 4.06f, .54f, .27f, Part.Light, .095f);
                        Panel(x - width * .48f - .18f, .54f, .08f, .94f, Part.Accent, .24f);
                    }
                }
                else
                {
                    int bays = Mathf.Clamp(Mathf.FloorToInt(length / (pitBuilding ? 3.10f : 3.9f)), 4, 28);
                    float width = length / bays * .71f;
                    for (int bay = 0; bay < bays; bay++)
                    {
                        float x = length * ((bay + .5f) / bays - .5f);
                        if (bay == bays / 2)
                        {
                            Panel(x, 1.32f, pitBuilding ? 2.4f : 1.4f, 2.55f, Part.DarkMetal, .054f);
                            Panel(x, 1.62f, pitBuilding ? 2.06f : 1.02f, 1.68f, Part.Visor, .082f);
                            Strip(x, 2.79f, pitBuilding ? 3.55f : 2.2f, .15f, Part.Accent, .32f);
                        }
                        else
                            Window(x, pitBuilding ? 2.15f : 2.25f, width, pitBuilding ? 1.38f : 1.0f);

                        if (pitBuilding)
                            Window(x, 5.65f, width * 1.25f, 1.50f);
                        else if (!garage && bay % 2 == 0)
                            Panel(x, eave - .87f, .8f, .33f, Part.DarkMetal, .048f);
                    }
                    if (pitBuilding)
                        Strip(0f, 4.18f, length, .34f, Part.Accent, .24f);
                }

                if (side == (garage ? 0 : 2) && font != null)
                {
                    var plaque = CreateObject(name + " sign", root).transform;
                    plaque.SetLocalPositionAndRotation(center + Vector3.up * (garage ? 3.90f : eave - .63f) + facing * .075f,
                        Quaternion.LookRotation(-facing));
                    float signWidth = Mathf.Clamp(name.Length * .24f, 3.1f, 6.8f);
                    Box("Building identification plaque", plaque, Vector3.zero, new Vector3(signWidth, .56f, .09f),
                        MakeMaterial(new Color32(23, 49, 71, 255)));
                    AddBillboardText(plaque, "Building lettering", name.ToUpperInvariant(), Vector3.back * .053f,
                        .32f, Color.white, font);
                }

                void Panel(float x, float y, float w, float h, Part part, float gap)
                {
                    mesh.Box(center + along * x + Vector3.up * y + facing * gap,
                        new Vector3(w, h, .035f), orientation, part);
                }

                void Strip(float x, float y, float w, float h, Part part, float depth = .10f)
                {
                    mesh.Box(center + along * x + Vector3.up * y + facing * depth * .5f,
                        new Vector3(w, h, depth), orientation, part);
                }

                void Window(float x, float y, float w, float h)
                {
                    Panel(x, y, w + .16f, h + .14f, Part.DarkMetal, .032f);
                    Panel(x, y, w, h, Part.Visor, .060f);
                    Panel(x, y, .055f, h, Part.Metal, .090f);
                    Panel(x, y, w, .055f, Part.Metal, .090f);
                    Strip(x, y - h * .5f - .06f, w + .21f, .07f, Part.Light, .14f);
                }
            }

            Vector3 ridgeDirection = (peakB - peakA).normalized;
            Quaternion roofHeading = Quaternion.LookRotation(ridgeDirection);
            float ridgeLength = Vector3.Distance(peakA, peakB);
            mesh.Box((peakA + peakB) * .5f + Vector3.up * .034f,
                new Vector3(.13f, .10f, ridgeLength), roofHeading, Part.DarkMetal);
            int units = pitBuilding ? 6 : garage ? 3 : 2;
            for (int i = 0; i < units; i++)
            {
                Vector3 center = Vector3.Lerp(peakA, peakB, (i + 1f) / (units + 1f));
                mesh.Box(center + Vector3.up * .32f, new Vector3(1.28f, .69f, 1.43f), roofHeading, Part.Metal);
                mesh.Box(center + Vector3.up * .68f, new Vector3(.98f, .085f, 1.08f), roofHeading, Part.DarkMetal);
                for (int louver = 0; louver < 3; louver++)
                    mesh.Box(center + roofHeading * new Vector3(.65f, .22f + .12f * louver, 0f),
                        new Vector3(.023f, .034f, .98f), roofHeading, Part.DarkMetal);
            }

            var finish = IowaFlagStandPalette(name + " material palette", .015f,
                pitBuilding ? new Color32(197, 174, 144, 255) : garage ? new Color32(189, 189, 177, 255) :
                    northService ? new Color32(142, 153, 163, 255) : new Color32(164, 107, 80, 255),
                new Color32(131, 126, 111, 255),
                pitBuilding ? new Color32(0, 105, 166, 255) : new Color32(43, 88, 126, 255),
                new Color32(47, 51, 59, 255), new Color32(165, 175, 180, 255), new Color32(63, 75, 85, 255),
                new Color32(219, 219, 200, 255), new Color32(122, 129, 137, 255),
                new Color32(125, 130, 135, 255), new Color32(125, 130, 135, 255), new Color32(69, 108, 128, 255));
            IowaFlagStandMesh(name + " editable detail", root, mesh, finish);

            void Roof(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Quad(a, b, c, d, Vector3.up, Part.SkinLight);
                int seams = Mathf.CeilToInt(Vector3.Distance(a, b) / 2.3f);
                for (int i = 1; i < seams; i++)
                {
                    Vector3 from = Vector3.Lerp(a, b, i / (float)seams) + Vector3.up * .022f;
                    Vector3 to = Vector3.Lerp(d, c, i / (float)seams) + Vector3.up * .022f;
                    mesh.Cylinder(from, to, .027f, .027f, Part.Metal, 4);
                }
            }

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 expected, Part part, float offset = 0f)
            {
                Vector3 push = expected * offset;
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), expected) >= 0)
                    mesh.Face(a + push, b + push, c + push, d + push, part);
                else
                    mesh.Face(d + push, c + push, b + push, a + push, part);
            }
        }
        static Vector3 Lift(Vector3 point, float height) => point + Vector3.up * height;
    }
}
