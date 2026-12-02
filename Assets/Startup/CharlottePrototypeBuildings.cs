using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class TrackPreview
{
    private enum CharlotteOpeningKind { Window, Entry, Service, RollUp }

    private readonly struct CharlotteOpening
    {
        internal readonly float Left, Right, Bottom, Top;
        internal readonly CharlotteOpeningKind Kind;

        internal CharlotteOpening(float left, float right, float bottom, float top, CharlotteOpeningKind kind)
        {
            Left = left;
            Right = right;
            Bottom = bottom;
            Top = top;
            Kind = kind;
        }
    }

    private void AddCharlottePrototypeBuildings(CharlotteInfieldBuilding[] buildings, IndianapolisTerrainGrid terrain)
    {
        var root = CreateObject("Charlotte infield buildings", transform).transform;
        var plans = buildings.Select(building => Array.ConvertAll(building.footprint, customLayout.ToTrackSpace)).ToArray();
        var finishes = new Dictionary<string, Material[]>(StringComparer.Ordinal);
        for (int index = 0; index < buildings.Length; index++)
        {
            var building = buildings[index];
            Vector3[] plan = plans[index];
            Vector3 origin = Vector3.zero;
            foreach (Vector3 corner in plan)
                origin += corner;
            origin /= plan.Length;
            origin.y = Ground(origin);

            var footprint = Array.ConvertAll(plan, corner => new Vector3(corner.x - origin.x, 0f, corner.z - origin.z));
            var eaves = Array.ConvertAll(footprint, corner => corner + Vector3.up * building.height);
            int shortEnd = (footprint[1] - footprint[0]).sqrMagnitude < (footprint[2] - footprint[1]).sqrMagnitude ? 0 : 1;
            bool gable = building.roof == "gable" && footprint.Length == 4;
            bool shed = building.roof == "shed" && footprint.Length == 4;
            bool canopy = building.architecture == "shelter";
            if (shed)
            {
                float rise = building.architecture == "suites" ? .44f : .82f;
                eaves[shortEnd].y += rise;
                eaves[(shortEnd + 3) % 4].y += rise;
            }

            float footing = float.PositiveInfinity;
            for (int edge = 0; edge < footprint.Length; edge++)
            {
                int next = (edge + 1) % footprint.Length;
                int samples = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(footprint[edge], footprint[next]) / 4f));
                for (int i = 0; i < samples; i++)
                    footing = Mathf.Min(footing, Ground(origin + Vector3.Lerp(footprint[edge], footprint[next], i / (float)samples)) - origin.y);
            }
            footing -= .25f;

            var model = new GarageBuildingMesh();
            for (int edge = 0; edge < footprint.Length; edge++)
            {
                int next = (edge + 1) % footprint.Length;
                Vector3 first = footprint[edge], last = footprint[next];
                Vector3 outward = CharlotteOutward(first, last);
                Vector3 right = Vector3.Cross(Vector3.up, outward);
                bool reverse = Vector3.Dot(right, last - first) < 0f;
                float width = Vector3.Distance(first, last);
                var frame = Matrix4x4.TRS(reverse ? last : first, Quaternion.LookRotation(outward), Vector3.one);
                float leftTop = eaves[reverse ? next : edge].y;
                float rightTop = eaves[reverse ? edge : next].y;
                var facade = new GarageBuildingMesh();

                float Grade(float x) => Ground(origin + frame.MultiplyPoint3x4(new Vector3(x, 0f, .12f))) - origin.y;
                bool IsClear(float x)
                {
                    var point = origin + frame.MultiplyPoint3x4(new Vector3(x, 0f, .24f));
                    for (int other = 0; other < plans.Length; other++)
                        if (other != index && CharlotteInsideBuilding(point, plans[other]))
                            return false;
                    return true;
                }

                if (canopy)
                {
                    int sections = Mathf.Max(1, Mathf.RoundToInt(width / 6.4f));
                    for (int post = 0; post < sections; post++)
                    {
                        // Each corner belongs to a single span.
                        float x = width * post / sections;
                        float end = Mathf.Lerp(leftTop, rightTop, x / width);
                        facade.Box(x, Grade(x) - .19f, -.21f, x + .22f, end, .01f, GarageSurface.DarkMetal);
                    }
                }
                else
                {
                    int frontage = Array.IndexOf(building.frontages ?? Array.Empty<int>(), edge);
                    bool service = Array.IndexOf(building.serviceEdges ?? Array.Empty<int>(), edge) >= 0;
                    var openings = CharlotteOpenings(building, width, Mathf.Min(leftTop, rightTop), frontage, service, Grade, IsClear);
                    BuildCharlotteFacade(facade, width, leftTop, rightTop, footing, openings,
                        building.architecture is "media" or "mediaEntrance");
                }
                model.AddPlaced(facade, frame);
            }

            AddCharlotteRoof(model, building.architecture, footprint, eaves, shortEnd, gable, shed, canopy);
            string style = building.architecture ?? "service";
            if (!finishes.TryGetValue(style, out var materials))
                finishes.Add(style, materials = CharlotteBuildingFinishes(style));
            var instance = CreateObject(building.name, root);
            instance.transform.localPosition = origin;
            Mesh mesh = model.Finish(building.name + " architecture");
            roadMeshes.Add(mesh);
            instance.AddComponent<MeshFilter>().sharedMesh = mesh;
            instance.AddComponent<MeshRenderer>().sharedMaterials = materials;
        }

        float Ground(Vector3 point)
        {
            Vector3 source = customLayout.ToSourceSpace(point);
            return terrain.FinishedSurfaceHeightAt(source.x, source.z);
        }
    }

    private static List<CharlotteOpening> CharlotteOpenings(CharlotteInfieldBuilding building, float width, float eave,
        int frontage, bool service, Func<float, float> grade, Func<float, bool> clear)
    {
        var openings = new List<CharlotteOpening>();
        string architecture = building.architecture;
        bool media = architecture == "media";
        bool mediaEntry = architecture == "mediaEntrance";
        bool glazed = architecture is "care" or "club" or "media" or "mediaEntrance" or "lounge" or "loungeAnnex" or "suites" or "officials";
        if (building.bays > 0 && frontage >= 0)
        {
            const float margin = 1.5f;
            float pitch = (width - 2f * margin) / building.bays;
            for (int i = 0; i < building.bays; i++)
            {
                float x = margin + (i + .5f) * pitch;
                float sill = grade(x) + .025f;
                float header = Mathf.Min(sill + 3.24f, eave - 1.25f);
                Add(x, Mathf.Min(pitch - .72f, 4.25f), sill, header, CharlotteOpeningKind.RollUp);
                float window = Mathf.Min(header + .42f, eave - 1.05f);
                Add(x, Mathf.Min(pitch - 1.1f, 3.30f), window, window + .56f, CharlotteOpeningKind.Window);
            }
        }
        else if (frontage >= 0 || service)
        {
            float x = width * .5f;
            bool entrance = frontage == 0 && !media;
            float doorWidth = entrance && glazed ? Mathf.Min(width - 1.1f, mediaEntry ? 2.35f : 1.85f) : 1.08f;
            if (entrance || service)
            {
                float sill = grade(x) + .045f;
                Add(x, doorWidth, sill, sill + (entrance && glazed ? 2.45f : 2.20f),
                    entrance && glazed ? CharlotteOpeningKind.Entry : CharlotteOpeningKind.Service);
            }

            if (frontage >= 0)
            {
                bool ribbon = glazed && !mediaEntry;
                int count = Mathf.Max(1, Mathf.RoundToInt((width - .75f) / (ribbon ? 3.7f : 6.4f)));
                for (int i = 0; i < count; i++)
                {
                    float center = width * (i + .5f) / count;
                    float paneWidth = Mathf.Min(width / count - .43f, ribbon ? 3.15f : mediaEntry ? 1.16f : 1.47f);
                    if ((entrance || service) && Mathf.Abs(center - x) < (paneWidth + doorWidth) * .5f + .14f)
                        continue;
                    float floor = grade(center);
                    float sill = floor + (ribbon || mediaEntry ? .92f : 2.05f);
                    Add(center, paneWidth, sill, sill + (ribbon ? 1.68f : mediaEntry ? 1.25f : .54f),
                        CharlotteOpeningKind.Window);
                }

                if (mediaEntry && width > doorWidth + 1.45f)
                {
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float sideX = x + side * (doorWidth * .5f + .53f);
                        float sill = grade(sideX) + .76f;
                        Add(sideX, .73f, sill, sill + 1.61f, CharlotteOpeningKind.Window);
                    }
                }
            }
        }
        return openings;

        void Add(float center, float size, float bottom, float top, CharlotteOpeningKind kind)
        {
            float left = center - size * .5f, right = center + size * .5f;
            top = Mathf.Min(eave - .36f, top);
            if (size < .40f || top - bottom < .35f || left < .23f || right > width - .23f ||
                !clear(left + .10f) || !clear(center) || !clear(right - .10f))
                return;
            if (openings.Any(other => left < other.Right + .075f && right > other.Left - .075f &&
                bottom < other.Top + .075f && top > other.Bottom - .075f))
                return;
            openings.Add(new CharlotteOpening(left, right, bottom, top, kind));
        }
    }

    private static void BuildCharlotteFacade(GarageBuildingMesh facade, float width, float leftTop, float rightTop,
        float footing, List<CharlotteOpening> openings, bool media)
    {
        var stations = new SortedSet<float> { 0f, width };
        foreach (var opening in openings)
        {
            stations.Add(opening.Left);
            stations.Add(opening.Right);
            AddCharlotteOpening(facade, opening, media);
        }
        float[] edges = stations.ToArray();
        var vertical = new List<CharlotteOpening>();
        for (int i = 1; i < edges.Length; i++)
        {
            float a = edges[i - 1], b = edges[i];
            float sample = (a + b) * .5f;
            float lower = footing;
            vertical.Clear();
            foreach (var opening in openings)
                if (sample > opening.Left && sample < opening.Right)
                    vertical.Add(opening);
            vertical.Sort((first, second) => first.Bottom.CompareTo(second.Bottom));
            foreach (var opening in vertical)
            {
                Panel(a, b, lower, opening.Bottom, opening.Bottom);
                lower = opening.Top;
            }
            Panel(a, b, lower, Mathf.Lerp(leftTop, rightTop, a / width), Mathf.Lerp(leftTop, rightTop, b / width));
        }

        void Panel(float a, float b, float bottom, float topA, float topB)
        {
            const float plinth = .34f;
            float baseEnd = Mathf.Min(Mathf.Min(topA, topB), plinth);
            if (bottom < baseEnd)
            {
                Face(bottom, baseEnd, baseEnd, GarageSurface.Foundation);
                bottom = baseEnd;
            }
            if (Mathf.Min(topA, topB) > bottom + .001f)
                Face(bottom, topA, topB, GarageSurface.Concrete);

            void Face(float low, float highA, float highB, GarageSurface finish) => CharlotteQuad(facade,
                new Vector3(a, low, 0f), new Vector3(b, low, 0f), new Vector3(b, highB, 0f),
                new Vector3(a, highA, 0f), Vector3.forward, finish);
        }
    }

    private static void AddCharlotteOpening(GarageBuildingMesh facade, CharlotteOpening opening, bool media)
    {
        float a = opening.Left, b = opening.Right, lo = opening.Bottom, hi = opening.Top;
        bool window = opening.Kind == CharlotteOpeningKind.Window;
        bool shutter = opening.Kind == CharlotteOpeningKind.RollUp;
        var surround = media ? GarageSurface.DoorRib : GarageSurface.DarkMetal;
        float trim = shutter ? .105f : .065f;
        // The wall mesh leaves the aperture open. These pieces give the glass and shutters a recessed jamb.
        facade.Box(a - .04f, lo, -.14f, a + trim, hi, .025f, surround);
        facade.Box(b - trim, lo, -.14f, b + .04f, hi, .025f, surround);
        facade.Box(a, hi - trim, -.14f, b, hi + .045f, .025f, surround);
        facade.Box(a, lo - .027f, -.15f, b, lo + trim, window ? .085f : .12f,
            window ? GarageSurface.Trim : GarageSurface.Foundation);
        bool glazed = window || opening.Kind == CharlotteOpeningKind.Entry;
        facade.Box(a + trim, lo + trim, -.18f, b - trim, hi - trim, -.12f,
            glazed ? GarageSurface.Glass : GarageSurface.Door);

        if (shutter)
        {
            for (float y = lo + .25f; y < hi - trim; y += .24f)
                facade.Box(a + trim + .01f, y, -.12f, b - trim - .01f, y + .016f, -.096f, GarageSurface.DoorRib);
            facade.Box(a - .23f, lo - .10f, .015f, a - .11f, lo + .69f, .15f, GarageSurface.Bollard);
            facade.Box(b + .11f, lo - .10f, .015f, b + .23f, lo + .69f, .15f, GarageSurface.Bollard);
        }
        else if (glazed)
        {
            float center = (a + b) * .5f;
            if (b - a > 1.24f)
                facade.Box(center - .028f, lo + trim, -.12f, center + .028f, hi - trim, -.079f, surround);
            if (!window)
            {
                facade.Box(center - .28f, lo + .93f, -.09f, center + .28f, lo + 1.02f, -.033f, GarageSurface.Trim);
                if (media)
                {
                    facade.Box(a - .16f, lo - .12f, -.025f, a - .05f, hi + .15f, .14f, GarageSurface.AlternateConcrete);
                    facade.Box(b + .05f, lo - .12f, -.025f, b + .16f, hi + .15f, .14f, GarageSurface.AlternateConcrete);
                    facade.Box(a - .18f, hi + .10f, -.05f, b + .18f, hi + .24f, .18f, GarageSurface.Trim);
                }
            }
        }
        else
        {
            facade.Box(b - .23f, lo + .94f, -.12f, b - .115f, lo + 1.01f, -.036f, GarageSurface.Trim);
        }
    }

    private static void AddCharlotteRoof(GarageBuildingMesh model, string style, Vector3[] footprint, Vector3[] eaves,
        int shortEnd, bool gable, bool shed, bool canopy)
    {
        float overhang = canopy ? .27f : style == "pavilion" ? .12f : .18f;
        var roof = new Vector3[footprint.Length];
        var miters = new Vector3[footprint.Length];
        for (int i = 0; i < roof.Length; i++)
        {
            Vector3 before = CharlotteOutward(footprint[(i + roof.Length - 1) % roof.Length], footprint[i]);
            Vector3 after = CharlotteOutward(footprint[i], footprint[(i + 1) % roof.Length]);
            Vector3 bisector = (before + after).normalized;
            miters[i] = bisector / Mathf.Max(.45f, Vector3.Dot(bisector, after));
            roof[i] = eaves[i] + miters[i] * overhang;
        }

        if (gable)
        {
            Vector3 a = roof[shortEnd], b = roof[(shortEnd + 1) % 4];
            Vector3 c = roof[(shortEnd + 2) % 4], d = roof[(shortEnd + 3) % 4];
            float rise = Mathf.Clamp(Vector3.Distance(a, b) * .09f, .50f, 1.85f);
            Vector3 near = (a + b) * .5f + Vector3.up * rise;
            Vector3 far = (c + d) * .5f + Vector3.up * rise;
            Vector3 wallNear = (eaves[shortEnd] + eaves[(shortEnd + 1) % 4]) * .5f + Vector3.up * rise;
            Vector3 wallFar = (eaves[(shortEnd + 2) % 4] + eaves[(shortEnd + 3) % 4]) * .5f + Vector3.up * rise;
            model.AddTriangle(eaves[shortEnd], eaves[(shortEnd + 1) % 4], wallNear,
                CharlotteOutward(a, b), GarageSurface.AlternateConcrete);
            model.AddTriangle(eaves[(shortEnd + 2) % 4], eaves[(shortEnd + 3) % 4], wallFar,
                CharlotteOutward(c, d), GarageSurface.AlternateConcrete);
            Slab(new[] { a, near, far, d }, .16f, 1);
            Slab(new[] { b, near, far, c }, .16f, 1);
            AddSeams(a, d, near, far);
            AddSeams(b, c, near, far);
            Vector3 ridge = (far - near).normalized;
            Vector3 offset = Vector3.Cross(Vector3.up, ridge) * .17f;
            Vector3 crown = Vector3.up * .19f;
            CharlotteQuad(model, near + crown - offset, far + crown - offset, far + crown + offset,
                near + crown + offset, Vector3.up, GarageSurface.Trim);
        }
        else if (shed)
        {
            Slab(roof, .17f);
            AddSeams(roof[shortEnd], roof[(shortEnd + 3) % 4], roof[(shortEnd + 1) % 4], roof[(shortEnd + 2) % 4]);
        }
        else
        {
            Slab(roof, .17f);
        }

        bool parapet = !gable && !shed;
        bool media = style is "media" or "mediaEntrance";
        for (int i = 0; i < roof.Length; i++)
        {
            int next = (i + 1) % roof.Length;
            Vector3 a = roof[i], b = roof[next];
            Vector3 outward = CharlotteOutward(a, b);
            float depth = media ? -.37f : -.14f;
            Vector3 start = a + Vector3.up * depth + miters[i] * .009f;
            Vector3 end = b + Vector3.up * depth + miters[next] * .009f;
            float height = parapet ? media ? .73f : .47f : .32f;
            CharlotteQuad(model, start, end, end + Vector3.up * height, start + Vector3.up * height,
                outward, GarageSurface.Trim);
            if (parapet)
            {
                Vector3 topA = start + Vector3.up * height, topB = end + Vector3.up * height;
                Vector3 insetA = -miters[i] * .17f;
                Vector3 insetB = -miters[next] * .17f;
                CharlotteQuad(model, topA, topB, topB + insetB, topA + insetA, Vector3.up, GarageSurface.AlternateConcrete);
                CharlotteQuad(model, topA + insetA, topB + insetB, b + insetB + Vector3.up * .16f,
                    a + insetA + Vector3.up * .16f, -outward, GarageSurface.Trim);
            }
            if (media)
            {
                Vector3 bandA = start + miters[i] * .012f + Vector3.up * .08f;
                Vector3 bandB = end + miters[next] * .012f + Vector3.up * .08f;
                CharlotteQuad(model, bandA, bandB, bandB + Vector3.up * .095f,
                    bandA + Vector3.up * .095f, outward, GarageSurface.DoorRib);
            }
        }

        if (parapet && style != "mediaEntrance")
        {
            int count = style == "media" ? 5 : style == "lounge" ? 3 : 2;
            Vector3 along = (footprint[(shortEnd + 3) % footprint.Length] - footprint[shortEnd]).normalized;
            Vector3 forward = Vector3.Cross(along, Vector3.up);
            float length = Vector3.Distance(footprint[shortEnd], footprint[(shortEnd + 3) % footprint.Length]);
            float unit = style == "media" ? .86f : .49f;
            var housing = new GarageBuildingMesh();
            housing.Box(-unit, 0f, -.63f, unit, .55f, .63f, GarageSurface.AlternateConcrete);
            housing.Box(-unit * .79f, .55f, -.48f, unit * .79f, .585f, .48f, GarageSurface.DarkMetal);
            for (int rib = -2; rib <= 2; rib++)
                housing.Box(-unit * .72f, .585f, rib * .16f, unit * .72f, .605f, rib * .16f + .031f, GarageSurface.Trim);
            for (int i = 0; i < count; i++)
            {
                Vector3 point = along * ((i + .5f) / count - .5f) * length * .66f;
                if (!CharlotteInsideBuilding(point + along * unit, footprint) ||
                    !CharlotteInsideBuilding(point - along * unit, footprint))
                    continue;
                point.y = roof[0].y + .17f;
                model.AddPlaced(housing, Matrix4x4.TRS(point, Quaternion.LookRotation(forward), Vector3.one));
            }
        }

        void Slab(Vector3[] outline, float thickness, int openEdge = -1)
        {
            Vector3 lift = Vector3.up * thickness;
            for (int i = 1; i < outline.Length - 1; i++)
            {
                model.AddTriangle(outline[0] + lift, outline[i] + lift, outline[i + 1] + lift, Vector3.up, GarageSurface.Roof);
                model.AddTriangle(outline[0], outline[i], outline[i + 1], Vector3.down, GarageSurface.Foundation);
            }
            for (int i = 0; i < outline.Length; i++)
            {
                if (i == openEdge)
                    continue;
                Vector3 a = outline[i], b = outline[(i + 1) % outline.Length];
                CharlotteQuad(model, a, b, b + lift, a + lift, CharlotteOutward(a, b), GarageSurface.Trim);
            }
        }

        void AddSeams(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(Vector3.Distance(a, b) / (gable ? 1.9f : 1.53f)));
            Vector3 lift = Vector3.up * (gable ? .18f : .19f);
            Vector3 rib = (b - a).normalized * .025f;
            for (int i = 1; i < count; i++)
            {
                float phase = i / (float)count;
                Vector3 edge = Vector3.Lerp(a, b, phase) + lift;
                Vector3 upper = Vector3.Lerp(c, d, phase) + lift;
                CharlotteQuad(model, edge - rib, upper - rib, upper + rib, edge + rib, Vector3.up, GarageSurface.DoorRib);
            }
        }
    }

    private Material[] CharlotteBuildingFinishes(string style)
    {
        bool media = style is "media" or "mediaEntrance";
        bool garage = style is "cupGarage" or "xfinityGarage";
        Color32 walls = style switch
        {
            "care" => new(216, 215, 205, 255),
            "media" or "mediaEntrance" => new(186, 153, 122, 255),
            "lounge" or "loungeAnnex" => new(177, 137, 109, 255),
            "suites" => new(185, 192, 198, 255),
            "cupGarage" => new(205, 207, 200, 255),
            "xfinityGarage" => new(205, 191, 163, 255),
            "bathhouse" => new(185, 171, 149, 255),
            "club" => new(211, 196, 171, 255),
            _ => new(188, 195, 185, 255)
        };
        Color32 roofs = style switch
        {
            "cupGarage" => new(205, 217, 220, 255),
            "xfinityGarage" => new(186, 179, 161, 255),
            "media" or "mediaEntrance" => new(208, 208, 198, 255),
            "care" => new(212, 211, 198, 255),
            "suites" => new(96, 105, 132, 255),
            "club" or "shelter" => new(149, 156, 161, 255),
            _ => new(128, 130, 119, 255)
        };
        Color32 trim = style switch
        {
            "media" or "mediaEntrance" => new(36, 69, 124, 255),
            "lounge" or "loungeAnnex" => new(153, 90, 73, 255),
            "suites" => new(73, 91, 113, 255),
            _ => new(173, 182, 183, 255)
        };
        return new[]
        {
            Finish("facade", walls, .19f),
            Finish("coping and rooftop equipment", new(218, 214, 201, 255), .30f),
            Finish("foundation and soffit", new(116, 116, 109, 255), .19f),
            Finish(garage ? "roll-up doors" : "service doors", garage ? new(167, 180, 182, 255) : new(101, 114, 108, 255), .36f),
            Finish("door seams and mullions", media ? new(139, 45, 52, 255) : new(145, 151, 153, 255), .32f),
            Finish("recess and posts", new(57, 64, 70, 255), .25f),
            Finish("eaves and fascia", trim, .27f),
            Finish("glazing", new(75, 102, 116, 255), .72f),
            Finish("roof", roofs, IsMetalRoof(style) ? .37f : .22f),
            Finish("safety posts", new(213, 165, 63, 255), .31f)
        };

        static bool IsMetalRoof(string kind) => kind is "cupGarage" or "xfinityGarage" or "suites" or "shelter" or "club";

        Material Finish(string name, Color32 color, float smoothness)
        {
            Material material = MakeMaterial(color);
            material.name = "Charlotte " + name;
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }
    }

    private static Vector3 CharlotteOutward(Vector3 a, Vector3 b)
    {
        Vector3 outward = Vector3.Cross(Vector3.up, b - a).normalized;
        return Vector3.Dot(outward, a + b) >= 0f ? outward : -outward;
    }

    private static bool CharlotteInsideBuilding(Vector3 point, Vector3[] footprint)
    {
        float direction = 0f;
        for (int i = 0; i < footprint.Length; i++)
        {
            Vector3 a = footprint[i];
            float side = Vector3.Cross(footprint[(i + 1) % footprint.Length] - a, point - a).y;
            if (Mathf.Abs(side) < .0005f)
                continue;
            if (direction * side < 0f)
                return false;
            direction = side;
        }
        return true;
    }

    private static void CharlotteQuad(GarageBuildingMesh model, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector3 outward, GarageSurface finish)
    {
        model.AddTriangle(a, b, c, outward, finish);
        model.AddTriangle(a, c, d, outward, finish);
    }
}
