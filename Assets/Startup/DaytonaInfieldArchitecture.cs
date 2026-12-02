using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private enum DaytonaFacade { Front, Right, Rear, Left }

    private void AddDaytonaInfieldArchitecture(IndianapolisTerrainGrid terrain, DaytonaInfieldBuildingSite[] sites)
    {
        var concrete = BristolPavementTexture(true);
        var finishes = new[]
        {
            Finish("Cream wall panels", new Color32(240, 235, 220, 255), .22f, concrete),
            Finish("Pale architectural concrete", new Color32(225, 221, 207, 255), .20f, concrete),
            Finish("Charcoal foundation", new Color32(113, 118, 115, 255), .19f, concrete),
            Finish("Silver door steel", new Color32(193, 197, 192, 255), .32f),
            Finish("Pressed steel seams", new Color32(151, 156, 152, 255), .31f),
            Finish("Charcoal window and door surrounds", new Color32(54, 65, 68, 255), .27f),
            Finish("Satin aluminum trim", new Color32(195, 199, 194, 255), .36f),
            Finish("Smoke-blue architectural glass", new Color32(61, 85, 96, 255), .65f),
            Finish("Light gray roof", new Color32(170, 173, 166, 255), .14f, concrete),
            Finish("Champagne-colored metal", new Color32(158, 128, 75, 255), .40f)
        };
        var serviceFinishes = (Material[])finishes.Clone();
        serviceFinishes[(int)GarageSurface.Bollard] =
            Finish("Inspection bay safety yellow", new Color32(233, 183, 43, 255), .26f);
        var font = Resources.Load<Font>("Fonts/OpenSans/OpenSans-Bold");
        if (font == null)
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        float planScale = customLayout.ToTrackSpace(Vector3.right).x - customLayout.ToTrackSpace(Vector3.zero).x;

        foreach (DaytonaInfieldBuildingSite site in sites)
        {
            if (site.kind is "tech" or "club" or "office")
                AddBuilding(site);
        }

        Material Finish(string name, Color color, float smoothness, Texture texture = null)
        {
            Material material = MakeMaterial(color);
            material.name = "Daytona infield " + name;
            material.SetFloat("_Smoothness", smoothness);
            if (texture != null)
                material.SetTexture("_BaseMap", texture);
            return material;
        }

        void AddBuilding(DaytonaInfieldBuildingSite site)
        {
            Vector3 position = customLayout.ToTrackSpace(new Vector3(site.center.x, 0f, site.center.y));
            position.y = terrain.FinishedSurfaceHeightAt(site.center.x, site.center.y);
            Quaternion heading = Quaternion.Euler(0f, site.headingDegrees, 0f);
            Transform root = CreateObject(site.name, transform).transform;
            root.SetLocalPositionAndRotation(position, heading);

            float w = site.lengthMetres * planScale * .5f;
            float d = site.depthMetres * planScale * .5f;
            float height = site.heightMetres;
            float low = 0f;
            float high = 0f;
            int lengthSamples = Mathf.CeilToInt(2f * w / 5f);
            int depthSamples = Mathf.CeilToInt(2f * d / 5f);
            for (int x = 0; x <= lengthSamples; x++)
            for (int z = 0; z <= depthSamples; z++)
            {
                float grade = Grade(Mathf.Lerp(-w, w, x / (float)lengthSamples), Mathf.Lerp(-d, d, z / (float)depthSamples));
                low = Mathf.Min(low, grade);
                high = Mathf.Max(high, grade);
            }

            float floor = high + .09f;
            var model = new GarageBuildingMesh();
            float plinth = site.kind == "tech" ? .01f : .36f;
            Part(-w + .04f, low - .25f, -d + .04f, w - .04f, floor + plinth, d - .04f, GarageSurface.Foundation);
            if (site.kind == "tech")
                BuildInspection();
            else if (site.kind == "club")
                BuildClub();
            else
                BuildOffice();

            Mesh mesh = model.Finish(site.name + " architecture");
            roadMeshes.Add(mesh);
            root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            root.gameObject.AddComponent<MeshRenderer>().sharedMaterials = site.kind == "tech" ? serviceFinishes : finishes;

            void BuildInspection()
            {
                float wallTop = floor + Mathf.Max(5.35f, height);
                float doorHalf = Mathf.Min(4.65f, w * .57f);
                float sill = Mathf.Max(Grade(0f, d - .10f), floor - .08f) + .04f;
                float header = Mathf.Min(sill + 4.27f, wallTop - .94f);
                float jamb = doorHalf + .16f;
                const float wall = .28f;
                Part(-w + .09f, floor, -d + .09f, w - .09f, wallTop, -d + wall, GarageSurface.Concrete);
                Part(-w + .09f, floor, -d + wall, -w + wall, wallTop, d - .37f, GarageSurface.AlternateConcrete);
                Part(w - wall, floor, -d + wall, w - .09f, wallTop, d - .37f, GarageSurface.Concrete);
                Panel(DaytonaFacade.Front, -w + .09f, -jamb, floor, wallTop, .27f, .60f, GarageSurface.Concrete);
                Panel(DaytonaFacade.Front, jamb, w - .09f, floor, wallTop, .27f, .60f, GarageSurface.Concrete);
                Panel(DaytonaFacade.Front, -jamb, jamb, header, wallTop, .27f, .60f, GarageSurface.AlternateConcrete);
                Panel(DaytonaFacade.Front, -doorHalf, doorHalf, sill, header, .49f, .55f, GarageSurface.Door);
                Panel(DaytonaFacade.Front, -jamb, -doorHalf, sill, header + .08f, .35f, .50f, GarageSurface.DarkMetal);
                Panel(DaytonaFacade.Front, doorHalf, jamb, sill, header + .08f, .35f, .50f, GarageSurface.DarkMetal);
                Panel(DaytonaFacade.Front, -doorHalf, doorHalf, header - .07f, header + .03f, .36f, .50f, GarageSurface.Trim);
                for (float rib = sill + .14f; rib < header - .12f; rib += .18f)
                    Panel(DaytonaFacade.Front, -doorHalf + .035f, doorHalf - .035f, rib, rib + .020f,
                        .468f, .493f, GarageSurface.DoorRib);
                foreach (int side in new[] { -1, 1 })
                {
                    float x = side * (jamb + .42f);
                    Panel(DaytonaFacade.Front, x - .11f, x + .11f, floor + .12f, floor + .95f,
                        .065f, .29f, GarageSurface.Bollard);
                    if (w - jamb > 2.6f)
                    {
                        float doorX = side * (w + jamb) * .5f;
                        Entry(DaytonaFacade.Front, doorX, floor + .34f, floor + 2.62f, .69f, .205f);
                    }
                }
                Ribbon(DaytonaFacade.Right, -d + .48f, d - .48f, floor + 2.33f, floor + 3.43f, .065f, true);
                Cap(wallTop);
                float signY = (header + wallTop) * .5f - .04f;
                Plaque(signY, Mathf.Min(doorHalf * 1.85f, 8.4f), .56f, .223f);
            }

            void BuildClub()
            {
                bool mainClub = w > 25f;
                float wallTop = floor + Mathf.Max(mainClub ? 8.0f : 6.45f, height);
                float canopyY = floor + (wallTop - floor) * (mainClub ? .445f : .53f);
                float inset = Mathf.Clamp(d * .16f, .90f, 2.35f);
                float portal = Mathf.Clamp(w * .048f, .68f, 1.52f);
                float frontY = floor + .42f;
                float ceiling = wallTop - .48f;
                Part(-w + .17f, frontY, -d + .16f, w - .17f, ceiling, d - inset - .12f, GarageSurface.Concrete);
                Panel(DaytonaFacade.Front, -w + .12f, -w + portal, frontY - .04f, wallTop, .20f, inset + .16f,
                    GarageSurface.AlternateConcrete);
                Panel(DaytonaFacade.Front, w - portal, w - .12f, frontY - .04f, wallTop, .20f, inset + .16f,
                    GarageSurface.AlternateConcrete);
                float left = -w + portal + .06f, right = w - portal - .06f;
                Ribbon(DaytonaFacade.Front, left, right, frontY + .13f, canopyY - .16f, inset + .045f, false);
                Ribbon(DaytonaFacade.Front, left, right, canopyY + .44f, ceiling - .32f, inset + .045f, false);
                Ribbon(DaytonaFacade.Left, -d + .56f, d - 1.05f, canopyY + .44f, ceiling - .32f, .105f, false);
                Ribbon(DaytonaFacade.Right, -d + .56f, d - 1.05f, canopyY + .44f, ceiling - .32f, .105f, false);
                Ribbon(DaytonaFacade.Rear, -w + 1.3f, w - 1.3f, canopyY + .51f, ceiling - .54f, .105f, mainClub);
                Panel(DaytonaFacade.Front, left, right, ceiling - .27f, wallTop, .13f, inset + .25f, GarageSurface.Concrete);
                Cap(wallTop);
                if (mainClub)
                {
                    float lobby = w * .295f;
                    Canopy(left, -lobby);
                    Canopy(lobby, right);
                    float top = wallTop + .96f;
                    Panel(DaytonaFacade.Front, -lobby - .28f, -lobby + .30f, frontY - .13f, top, .21f, inset + .18f,
                        GarageSurface.AlternateConcrete);
                    Panel(DaytonaFacade.Front, lobby - .30f, lobby + .28f, frontY - .13f, top, .21f, inset + .18f,
                        GarageSurface.AlternateConcrete);
                    Ribbon(DaytonaFacade.Front, -lobby + .27f, lobby - .27f, frontY + .04f, top - 1.42f, .405f, false);
                    Panel(DaytonaFacade.Front, -lobby, lobby, canopyY + .08f, canopyY + .18f, .37f, .445f, GarageSurface.Trim);
                    Entry(DaytonaFacade.Front, 0f, floor + .19f, canopyY + .09f, 3.24f, .31f);
                    Part(-lobby - .34f, top - 1.49f, d - inset - 3.6f, lobby + .34f, top - .14f,
                        d - .23f, GarageSurface.AlternateConcrete);
                    Part(-lobby - .39f, top - .14f, d - inset - 3.7f, lobby + .39f, top + .03f,
                        d - .15f, GarageSurface.Trim);
                    Plaque(top - .74f, Mathf.Min(1.65f * lobby, 15f), .69f, .178f);
                }
                else
                {
                    Canopy(left, right);
                    Entry(DaytonaFacade.Front, w * .18f, floor + .19f, canopyY - .02f, 2.30f, inset - .12f);
                    Ribbon(DaytonaFacade.Left, -d + .56f, d - 1.05f, frontY + .13f, canopyY - .16f, .105f, false);
                    Ribbon(DaytonaFacade.Right, -d + .56f, d - 1.05f, frontY + .13f, canopyY - .16f, .105f, false);
                    Ribbon(DaytonaFacade.Rear, -w + 1.3f, w - 1.3f, frontY + .13f, canopyY - .16f, .105f, false);
                    CapSides(DaytonaFacade.Left);
                    CapSides(DaytonaFacade.Right);
                    Panel(DaytonaFacade.Rear, -w + .16f, w - .16f, canopyY - .09f, canopyY + .13f, .035f, .15f, GarageSurface.Trim);
                    Plaque(ceiling + .19f, Mathf.Min(w * .86f, 14f), .51f, .09f);
                }
                RoofPlant(wallTop, -w * .27f, d * -.25f, Mathf.Min(w * .44f, 8.1f), Mathf.Min(d * .41f, 4.1f));

                void Canopy(float a, float b)
                {
                    Panel(DaytonaFacade.Front, a, b, canopyY - .12f, canopyY + .27f, .11f, inset + .25f, GarageSurface.Trim);
                    Panel(DaytonaFacade.Front, a, b, canopyY + .06f, canopyY + .13f, .068f, .118f, GarageSurface.Bollard);
                }

                void CapSides(DaytonaFacade face) =>
                    Panel(face, -d + .16f, d - .16f, canopyY - .09f, canopyY + .13f, .035f, .15f, GarageSurface.Trim);
            }

            void BuildOffice()
            {
                bool media = string.Equals(site.name, "Media Center", StringComparison.OrdinalIgnoreCase);
                bool care = site.name.IndexOf("Care Center", StringComparison.OrdinalIgnoreCase) >= 0;
                bool fire = site.name.IndexOf("Fire Station", StringComparison.OrdinalIgnoreCase) >= 0;
                float wallTop = floor + Mathf.Max(media ? 7.4f : 4.8f, height);
                bool upper = wallTop - floor >= 6.2f;
                const float entryInset = 1.12f;
                Part(-w + .15f, floor + .27f, -d + .15f, w - .15f, wallTop, d - entryInset, GarageSurface.Concrete);
                float entryHalf = Mathf.Min(media ? 2.65f : 1.85f, w * .30f);
                float entryAxis = media ? -w * .13f : care ? w * .13f : 0f;
                float entryLeft = entryAxis - entryHalf, entryRight = entryAxis + entryHalf;
                Panel(DaytonaFacade.Front, -w + .12f, entryLeft - .11f, floor + .34f, wallTop, .14f, entryInset + .02f,
                    GarageSurface.AlternateConcrete);
                Panel(DaytonaFacade.Front, entryRight + .11f, w - .12f, floor + .34f, wallTop, .14f, entryInset + .02f,
                    GarageSurface.Concrete);
                Panel(DaytonaFacade.Front, entryLeft - .13f, entryRight + .13f, floor + 2.78f, wallTop, .14f, entryInset + .02f,
                    GarageSurface.AlternateConcrete);
                Entry(DaytonaFacade.Front, entryAxis, floor + .30f, floor + 2.76f, entryHalf, entryInset - .125f);
                Panel(DaytonaFacade.Front, entryLeft - .37f, entryRight + .37f, floor + 2.73f, floor + 2.97f,
                    .055f, entryInset + .03f, GarageSurface.Trim);
                Panel(DaytonaFacade.Front, entryLeft - .37f, entryRight + .37f, floor + 2.78f, floor + 2.83f,
                    .039f, .059f, GarageSurface.Bollard);
                float sill = floor + 1.03f;
                float head = floor + (media ? 3.17f : 2.63f);
                Ribbon(DaytonaFacade.Front, -w + .51f, entryLeft - .36f, sill, head, .087f, true);
                Ribbon(DaytonaFacade.Front, entryRight + .36f, w - .51f, sill, head, .087f, true);
                Ribbon(DaytonaFacade.Right, -d + .67f, d - 1.64f, sill, head, .10f, true);
                Ribbon(DaytonaFacade.Left, -d + .67f, d - 1.64f, sill, head, .10f, true);
                Ribbon(DaytonaFacade.Rear, -w + .68f, w - .68f, sill + .24f, head - .02f, .10f, true);
                if (upper)
                {
                    Ribbon(DaytonaFacade.Front, -w + .68f, w - .68f, floor + 3.82f, wallTop - .72f, .087f, true);
                    Ribbon(DaytonaFacade.Right, -d + .71f, d - 1.54f, floor + 3.82f, wallTop - .72f, .10f, true);
                    Ribbon(DaytonaFacade.Left, -d + .71f, d - 1.54f, floor + 3.82f, wallTop - .72f, .10f, true);
                }
                if (media || care || fire)
                {
                    float signY = upper ? floor + 3.42f : (floor + 3.09f + wallTop) * .5f;
                    Plaque(signY, Mathf.Min(w * 1.45f, 15f), upper ? .45f : .57f, .074f);
                }
                Cap(wallTop);
                RoofPlant(wallTop, w * .29f, -d * .22f, Mathf.Min(w * .32f, 5.8f), Mathf.Min(d * .36f, 3.3f));
            }

            void Ribbon(DaytonaFacade face, float a, float b, float sill, float head, float frontInset, bool divided)
            {
                if (b - a < .5f || head - sill < .25f)
                    return;
                Panel(face, a, b, sill - .055f, head + .065f, frontInset, frontInset + .077f, GarageSurface.DarkMetal);
                int panes = Mathf.Max(1, Mathf.CeilToInt((b - a) / (divided ? 2.20f : 2.88f)));
                for (int i = 0; i < panes; i++)
                {
                    float from = Mathf.Lerp(a, b, i / (float)panes);
                    float to = Mathf.Lerp(a, b, (i + 1f) / panes);
                    float margin = divided ? .105f : .043f;
                    Panel(face, from + margin, to - margin, sill, head, frontInset - .028f, frontInset + .015f,
                        GarageSurface.Glass);
                }
                Panel(face, a - .025f, b + .025f, sill - .061f, sill - .005f, frontInset - .041f,
                    frontInset + .019f, GarageSurface.Trim);
            }

            void Entry(DaytonaFacade face, float axis, float baseY, float topY, float halfWidth, float frontInset)
            {
                float a = axis - halfWidth;
                float b = axis + halfWidth;
                Panel(face, a, b, baseY, topY, frontInset, frontInset + .11f, GarageSurface.DarkMetal);
                Panel(face, a + .08f, b - .08f, baseY + .035f, baseY + .48f,
                    frontInset - .014f, frontInset + .014f, GarageSurface.Door);
                Panel(face, a + .085f, axis - .038f, baseY + .49f, topY - .095f,
                    frontInset - .026f, frontInset + .01f, GarageSurface.Glass);
                Panel(face, axis + .038f, b - .085f, baseY + .49f, topY - .095f,
                    frontInset - .026f, frontInset + .01f, GarageSurface.Glass);
                Panel(face, axis - .23f, axis + .23f, baseY + .99f, baseY + 1.035f,
                    frontInset - .055f, frontInset - .022f, GarageSurface.Trim);
            }

            void Cap(float wallTop)
            {
                Part(-w + .025f, wallTop - .10f, -d + .025f, w - .025f, wallTop + .22f, d - .025f, GarageSurface.Roof);
                Panel(DaytonaFacade.Front, -w + .03f, w - .03f, wallTop - .085f, wallTop + .075f,
                    .012f, .064f, GarageSurface.Trim);
            }

            void RoofPlant(float level, float x, float z, float length, float width)
            {
                float x0 = x - length * .5f, x1 = x + length * .5f;
                float z0 = z - width * .5f, z1 = z + width * .5f;
                Part(x0, level + .21f, z0, x1, level + 1.07f, z1, GarageSurface.Door);
                Part(x0 + .12f, level + .39f, z1 - .015f, x1 - .12f, level + .94f, z1 + .030f, GarageSurface.DarkMetal);
                for (int blade = 0; blade < 5; blade++)
                {
                    float y = level + .43f + blade * .098f;
                    Part(x0 + .16f, y, z1 + .02f, x1 - .16f, y + .035f, z1 + .055f, GarageSurface.DoorRib);
                }
            }

            void Plaque(float y, float width, float letterHeight, float frontInset)
            {
                Panel(DaytonaFacade.Front, -width * .52f, width * .52f, y - letterHeight * .65f, y + letterHeight * .65f,
                    frontInset, frontInset + .072f, GarageSurface.DarkMetal);
                Panel(DaytonaFacade.Front, -width * .52f, width * .52f, y - letterHeight * .68f, y - letterHeight * .60f,
                    frontInset - .008f, frontInset + .01f, GarageSurface.Bollard);
                if (font == null)
                    return;
                var sign = CreateObject("Building name", root);
                sign.transform.SetLocalPositionAndRotation(new Vector3(0f, y + .012f, d - frontInset + .013f),
                    Quaternion.Euler(0f, 180f, 0f));
                var text = sign.AddComponent<TextMesh>();
                text.font = font;
                text.anchor = TextAnchor.MiddleCenter;
                text.alignment = TextAlignment.Center;
                text.fontSize = 80;
                text.characterSize = 1f;
                text.color = new Color32(249, 246, 235, 255);
                text.text = site.name.ToUpperInvariant();
                var renderer = sign.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = GetCarDecalMaterial(font);
                Vector3 size = renderer.localBounds.size;
                sign.transform.localScale = Vector3.one * Mathf.Min(width / Mathf.Max(.01f, size.x),
                    letterHeight / Mathf.Max(.01f, size.y));
            }

            float Grade(float x, float z)
            {
                Vector3 source = customLayout.ToSourceSpace(position + heading * new Vector3(x, 0f, z));
                return terrain.FinishedSurfaceHeightAt(source.x, source.z) - position.y;
            }

            void Part(float x0, float y0, float z0, float x1, float y1, float z1, GarageSurface surface)
            {
                if (x1 > x0 && y1 > y0 && z1 > z0)
                    model.Box(x0, y0, z0, x1, y1, z1, surface);
            }

            void Panel(DaytonaFacade face, float a, float b, float bottom, float top, float near, float far, GarageSurface surface)
            {
                switch (face)
                {
                    case DaytonaFacade.Front:
                        Part(a, bottom, d - far, b, top, d - near, surface);
                        break;
                    case DaytonaFacade.Right:
                        Part(w - far, bottom, -b, w - near, top, -a, surface);
                        break;
                    case DaytonaFacade.Rear:
                        Part(-b, bottom, -d + near, -a, top, -d + far, surface);
                        break;
                    case DaytonaFacade.Left:
                        Part(-w + near, bottom, a, -w + far, top, b, surface);
                        break;
                }
            }
        }
    }
}
