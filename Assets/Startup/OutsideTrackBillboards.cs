using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private const float BillboardWidth = 15.5f;
    private const float BillboardSetback = 4.5f;
    private readonly Dictionary<Texture2D, Material> sponsorBillboardArtMaterials = new();
    private readonly Dictionary<Color32, Material> sponsorBillboardPaints = new();
    private Shader sponsorBillboardShader;
    private Mesh sponsorBillboardQuad;
    private int authoredSponsorBillboardCount;

    private static readonly (string Name, Color32 Panel, Color32 Accent)[] BillboardSponsors =
    {
        ("HAWKEYE", new Color32(25, 54, 107, 255), new Color32(255, 193, 43, 255)),
        ("PRAIRIE", new Color32(117, 38, 38, 255), new Color32(255, 201, 55, 255)),
        ("HEARTLAND", new Color32(22, 92, 72, 255), new Color32(237, 199, 83, 255)),
        ("CROSSWIND", new Color32(31, 65, 113, 255), new Color32(66, 216, 246, 255)),
        ("REDLINE", new Color32(132, 35, 43, 255), new Color32(248, 151, 43, 255)),
        ("RIDGEWAY", new Color32(89, 49, 135, 255), new Color32(155, 237, 236, 255)),
        ("BOLTWORKS", new Color32(38, 70, 90, 255), new Color32(255, 148, 48, 255)),
        ("IRON VALLEY", new Color32(30, 86, 77, 255), new Color32(250, 224, 79, 255)),
        ("FIRECREST", new Color32(133, 48, 34, 255), new Color32(249, 229, 169, 255)),
        ("TURNPOINT", new Color32(40, 53, 87, 255), new Color32(234, 89, 98, 255)),
        ("NORTHSTAR", new Color32(40, 84, 143, 255), new Color32(187, 242, 248, 255)),
        ("MILEMARK", new Color32(105, 38, 97, 255), new Color32(251, 176, 207, 255)),
        ("AXLESTONE", new Color32(65, 91, 34, 255), new Color32(228, 251, 100, 255)),
        ("SPEEDWELL", new Color32(28, 74, 121, 255), new Color32(244, 232, 205, 255)),
        ("GRAVEL RUN", new Color32(117, 52, 31, 255), new Color32(129, 222, 206, 255)),
        ("HIGHBANK", new Color32(47, 58, 111, 255), new Color32(255, 201, 93, 255))
    };

    private static readonly string[] BillboardProducts =
    {
        "RACING TIRES", "GARAGE TOOLS", "MOTOR FUEL", "BRAKE SYSTEMS",
        "SYNTHETIC OIL", "WHEELS", "RACING BATTERIES", "INTAKE SYSTEMS",
        "CAR CARE", "SPARK PLUGS", "PERFORMANCE EXHAUST", "DRIVE BELTS",
        "CHASSIS PARTS", "COOLING SYSTEMS", "RACING SEATS", "TRANSMISSION FLUID"
    };

    private void AddOutsideBillboards()
    {
        if (definition.id == LasVegasTrackId && lasVegasFixtures?.billboards is { Length: > 0 } vegasBoards)
        {
            AddLasVegasBillboards(vegasBoards);
            return;
        }
        if (definition.id == IowaTrackId)
        {
            if (importedTrackGeometry) AddIowaBillboards();
            return;
        }
        if (customLayout == null || definition.majorStyle == "Road" ||
            !Array.Exists(GetComponentsInChildren<MeshRenderer>(), renderer =>
                (renderer.name.Contains("outside", StringComparison.OrdinalIgnoreCase) ||
                    renderer.name.Contains("outer", StringComparison.OrdinalIgnoreCase)) &&
                renderer.name.Contains("wall", StringComparison.OrdinalIgnoreCase))) return;

        var sights = new OutsideBillboardObstacles(transform, cars);
        var sites = new List<IowaParkingSpace>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var steel = MakeMaterial(new Color32(74, 85, 92, 255));
        var paper = MakeBillboardPaint(new Color32(245, 247, 236, 255), .40f);
        var backgrounds = new Material[BillboardSponsors.Length];
        var accents = new Material[backgrounds.Length];
        string venue = definition.name;

        Vector3[] riversideWall = null;
        if (definition.id == RiversideModelledTrackId)
        {
            var wall = Array.Find(GetComponentsInChildren<MeshFilter>(), filter =>
                filter.name.Equals("Outside continuous concrete wall", StringComparison.Ordinal));
            if (wall != null && wall.sharedMesh != null)
            {
                Matrix4x4 wallToTrack = transform.worldToLocalMatrix * wall.transform.localToWorldMatrix;
                riversideWall = Array.ConvertAll(wall.sharedMesh.vertices, wallToTrack.MultiplyPoint3x4);
            }
        }

        float pitch = Mathf.Max(24f, lapLength / 120f);
        float nextStation = 0f;
        for (float station = 0f; station < lapLength; station += 2f)
        {
            if (station < nextStation) continue;
            var edge = SampleOutsideEdge(station);
            Quaternion rotation = Quaternion.LookRotation(edge.Outward, Vector3.up);
            var corridor = new IowaParkingSpace(edge.Position + edge.Outward * 12f, rotation,
                BillboardWidth * .5f + 1f, 10.6f);
            Vector3 foot = edge.Position + edge.Outward * BillboardSetback;
            foot.y = groundHeight;
            var spacing = new IowaParkingSpace(foot, rotation, BillboardWidth * .5f + 3.5f, 4f);
            if (!sights.IsClear(corridor) || sites.Exists(site => spacing.Intersects(site)) ||
                !BillboardClearsTrack(station, spacing)) continue;

            Place(foot, edge.Outward, edge.Position.y);
            nextStation = station + pitch;
        }

        void Place(Vector3 foot, Vector3 outward, float edgeHeight)
        {
            int index = sites.Count;
            int theme = index % BillboardSponsors.Length;
            var sponsor = BillboardSponsors[theme];
            string product = BillboardProducts[(theme + index / BillboardSponsors.Length) % BillboardProducts.Length];
            int sponsorIndex = authoredSponsorBillboardCount + index;
            var brand = GetBillboardBrand(sponsorIndex);
            Material panel = brand != null
                ? GetSponsorBillboardPaint(SponsorBillboardFaceColor(brand, sponsorIndex))
                : (backgrounds[theme] ??= MakeBillboardPaint(sponsor.Panel, .36f));
            var board = CreateObject($"{venue} track-facing billboard {index + 1:00}", transform).transform;
            board.SetLocalPositionAndRotation(foot, Quaternion.LookRotation(outward, Vector3.up));
            sites.Add(new IowaParkingSpace(foot, board.localRotation, BillboardWidth * .5f, 3.7f));
            float height = edgeHeight - foot.y + 6.85f;
            if (riversideWall != null)
            {
                float cap = float.NegativeInfinity;
                Vector3 alongWall = Vector3.Cross(Vector3.up, outward);
                foreach (Vector3 vertex in riversideWall)
                {
                    Vector3 offset = vertex - foot;
                    float depth = Vector3.Dot(offset, outward);
                    if (Mathf.Abs(Vector3.Dot(offset, alongWall)) <= BillboardWidth * .5f + .45f &&
                        depth > -8f && depth < .2f)
                        cap = Mathf.Max(cap, vertex.y);
                }
                if (!float.IsNegativeInfinity(cap))
                    height = cap - foot.y + 1.9f + .15f;
            }
            const float panelHeight = 3.8f;
            Box("Billboard panel", board, Vector3.up * height, new Vector3(BillboardWidth, panelHeight, .27f), panel);
            for (int side = -1; side <= 1; side += 2)
                Box("Billboard support", board, new Vector3(side * 4.65f, (height - 1.4f) * .5f, .22f),
                    new Vector3(.31f, height - 1.4f, .40f), steel);
            if (brand != null)
            {
                AddSponsorBillboardArtwork(board, brand, sponsorIndex,
                    new Vector3(0f, height, -.18f), BillboardWidth, panelHeight);
                return;
            }
            Material accent = accents[theme] ??= MakeBillboardPaint(sponsor.Accent, .52f);
            AddBillboardLogo(board, height, index, accent, paper, panel);
            AddBillboardText(board, "Billboard sponsor", sponsor.Name, new Vector3(1.55f, height + .43f, -.187f), 1.18f, Color.white, font);
            AddBillboardText(board, "Billboard product", product, new Vector3(1.55f, height - .67f, -.187f), .48f, sponsor.Accent, font);
        }
    }

    private void AddIowaBillboards()
    {
        var palette = new Dictionary<string, Material>(StringComparer.Ordinal)
        {
            ["Iowa billboard face"] = MakeBillboardPaint(new Color32(60, 79, 107, 255), .30f),
            ["Iowa billboard steel"] = MakeMaterial(new Color32(74, 85, 92, 255))
        };
        BakedTrackDetailPlacement details;
        try
        {
            details = BakedTrackDetailPlacement.Read(
                Resources.Load<TextAsset>("Startup/IowaBillboardModels"),
                Resources.Load<TextAsset>("Startup/IowaBillboardPlacements"),
                palette, new HashSet<string>(StringComparer.Ordinal));
        }
        catch (Exception ex) when (ex is System.IO.IOException || ex is System.IO.InvalidDataException)
        {
            Debug.LogError($"Could not load Iowa's billboard run. {ex.Message}", this);
            return;
        }

        var run = CreateObject("Iowa Turn 2 billboards", transform).transform;
        Vector3 origin = customLayout.ToTrackSpace(Vector3.zero);
        float scale = customLayout.ToTrackSpace(Vector3.right).x - origin.x;
        details.Place(run, origin, scale, PreviewLayer, roadMeshes);
        Transform faces = run.Find("Placed track details/Faces");
        for (int i = 0; i < faces.childCount; i++)
        {
            var face = faces.GetChild(i);
            var brand = GetBillboardBrand(i);
            if (brand?.Logo == null || brand.Wordmark == null)
            {
                Debug.LogError($"Iowa billboard {i + 1} requires a sponsor logo and wordmark.", this);
                continue;
            }

            face.GetComponent<MeshRenderer>().sharedMaterial = GetSponsorBillboardPaint(SponsorBillboardFaceColor(brand, i));
            Vector3 size = face.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            AddSponsorBillboardArtwork(face, brand, i, Vector3.back * (size.z * .5f + .045f),
                size.x, size.y, requireNameAndLogo: true);
        }
    }

    private void ApplyAuthoredSponsorBillboards(Renderer[] renderers)
    {
        // Some imported boards have a separate accent mesh in front of the face.
        foreach (var renderer in renderers)
        {
            string name = renderer.name;
            if (name.Contains("billboard", StringComparison.OrdinalIgnoreCase) &&
                name.Contains("accent stripe", StringComparison.OrdinalIgnoreCase))
                renderer.enabled = false;
        }

        if (customLayout == null || SponsorBrandCatalog.All.Count == 0)
            return;

        var lettering = Array.FindAll(renderers, renderer =>
        {
            string name = renderer.name;
            return name.Contains("billboard", StringComparison.OrdinalIgnoreCase) &&
                name.Contains("lettering", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Michigan ad ", StringComparison.OrdinalIgnoreCase);
        });

        foreach (var renderer in renderers)
        {
            string name = renderer.name;
            if (renderer is not MeshRenderer || !renderer.enabled ||
                (!name.Contains("billboard", StringComparison.OrdinalIgnoreCase) &&
                    !name.StartsWith("Backstretch fictional ad", StringComparison.OrdinalIgnoreCase)))
                continue;

            var filter = renderer.GetComponent<MeshFilter>();
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
                continue;

            Matrix4x4 toTrack = transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            string baseName = WithoutBillboardImportSuffix(name);
            bool isPanel = baseName.EndsWith(" panel", StringComparison.OrdinalIgnoreCase) ||
                baseName.EndsWith(" face", StringComparison.OrdinalIgnoreCase) ||
                baseName.Equals("Backstretch fictional ad", StringComparison.OrdinalIgnoreCase);
            if (isPanel)
            {
                if (mesh.isReadable)
                    AddPanel(Array.ConvertAll(mesh.vertices, toTrack.MultiplyPoint3x4), mesh.triangles);
                else
                    AddBoundsPanel(mesh.bounds, toTrack);
                continue;
            }

            if (!mesh.isReadable)
                continue;

            var slots = renderer.sharedMaterials;
            Vector3[] vertices = null;
            for (int slot = 0; slot < Mathf.Min(slots.Length, mesh.subMeshCount); slot++)
            {
                string materialName = slots[slot] != null ? slots[slot].name : string.Empty;
                if (!materialName.StartsWith("Michigan ad panel ", StringComparison.OrdinalIgnoreCase) &&
                    !materialName.StartsWith("Billboard ad panel ", StringComparison.OrdinalIgnoreCase))
                    continue;

                vertices ??= Array.ConvertAll(mesh.vertices, toTrack.MultiplyPoint3x4);
                foreach (var panel in SplitBillboardPanels(vertices, mesh.GetTriangles(slot)))
                    AddPanel(vertices, panel);
            }
        }

        void AddBoundsPanel(Bounds bounds, Matrix4x4 toTrack)
        {
            // Some single-board FBX meshes, including Dover, discard their vertex arrays at import.
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            var corners = new[]
            {
                new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z),
                new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z),
                new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z),
                new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z)
            };
            AddPanel(Array.ConvertAll(corners, toTrack.MultiplyPoint3x4),
                new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7,
                    0, 4, 5, 0, 5, 1, 3, 7, 6, 3, 6, 2 });
        }

        void AddPanel(Vector3[] vertices, IReadOnlyList<int> triangles)
        {
            float largestFace = 0f;
            Vector3 normal = Vector3.zero;
            Vector3 faceSample = Vector3.zero;
            for (int i = 0; i < triangles.Count; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 b = vertices[triangles[i + 1]];
                Vector3 c = vertices[triangles[i + 2]];
                Vector3 cross = Vector3.Cross(b - a, c - a);
                if (cross.sqrMagnitude <= largestFace || Mathf.Abs(cross.normalized.y) > .15f)
                    continue;

                largestFace = cross.sqrMagnitude;
                normal = Vector3.ProjectOnPlane(cross, Vector3.up).normalized;
                faceSample = (a + b + c) / 3f;
            }
            if (largestFace == 0f)
                return;

            float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, faceSample);
            Vector3 trackPosition = TrackPoint(station, 0f, out _, out _);
            if (Vector3.Dot(trackPosition - faceSample, normal) < 0f)
                normal = -normal;
            Vector3 right = Vector3.Cross(normal, Vector3.up);
            float low = float.PositiveInfinity;
            float high = float.NegativeInfinity;
            float left = float.PositiveInfinity;
            float rightEdge = float.NegativeInfinity;
            float front = float.NegativeInfinity;
            float back = float.PositiveInfinity;
            foreach (int vertex in triangles)
            {
                Vector3 point = vertices[vertex];
                low = Mathf.Min(low, point.y);
                high = Mathf.Max(high, point.y);
                float horizontal = Vector3.Dot(point, right);
                left = Mathf.Min(left, horizontal);
                rightEdge = Mathf.Max(rightEdge, horizontal);
                float depth = Vector3.Dot(point, normal);
                front = Mathf.Max(front, depth);
                back = Mathf.Min(back, depth);
            }
            float width = rightEdge - left;
            float height = high - low;
            if (width < 1f || height < .45f || front - back > Mathf.Min(width, height) * .35f)
                return;

            int index = authoredSponsorBillboardCount++;
            var brand = GetBillboardBrand(index);
            if (brand == null)
                return;
            Vector3 center = right * ((left + rightEdge) * .5f) +
                Vector3.up * ((low + high) * .5f) + normal * front;
            var sign = CreateObject($"Authored sponsor billboard {index + 1:00}", transform).transform;
            sign.SetLocalPositionAndRotation(center, Quaternion.LookRotation(-normal, Vector3.up));
            const float faceScale = .995f;
            var face = CreateSponsorBillboardQuad("Sponsor billboard face", sign);
            face.transform.localPosition = new Vector3(0f, 0f, -.012f);
            face.transform.localScale = new Vector3(width * faceScale, height * faceScale, 1f);
            face.sharedMaterial = GetSponsorBillboardPaint(SponsorBillboardFaceColor(brand, index));
            AddSponsorBillboardArtwork(sign, brand, index,
                new Vector3(0f, 0f, -.024f), width * faceScale, height * faceScale);

            foreach (var detail in lettering)
            {
                if (!detail.enabled)
                    continue;
                Vector3 local = sign.InverseTransformPoint(detail.bounds.center);
                if (Mathf.Abs(local.x) <= width * .52f && Mathf.Abs(local.y) <= height * .56f &&
                    Mathf.Abs(local.z) <= Mathf.Max(.14f, height * .09f))
                    detail.enabled = false;
            }
        }
    }

    private static string WithoutBillboardImportSuffix(string name)
    {
        // Imported Blender duplicates conventionally carry a numeric suffix such as .001.
        int dot = name.LastIndexOf('.');
        if (dot < 0 || dot == name.Length - 1)
            return name;
        for (int i = dot + 1; i < name.Length; i++)
            if (!char.IsDigit(name[i]))
                return name;
        return name.Substring(0, dot);
    }

    private static IEnumerable<List<int>> SplitBillboardPanels(Vector3[] vertices, int[] triangles)
    {
        // UV and normal seams can give the same physical corner several imported vertex indices.
        var cornerOwners = new Dictionary<Vector3, int>();
        int[] parents = new int[triangles.Length / 3];
        for (int triangle = 0; triangle < parents.Length; triangle++)
        {
            parents[triangle] = triangle;
            for (int i = 0; i < 3; i++)
            {
                Vector3 corner = vertices[triangles[triangle * 3 + i]];
                if (cornerOwners.TryGetValue(corner, out int owner))
                    parents[FindRoot(triangle)] = FindRoot(owner);
                else
                    cornerOwners.Add(corner, triangle);
            }
        }

        var panels = new Dictionary<int, List<int>>();
        for (int triangle = 0; triangle < parents.Length; triangle++)
        {
            int root = FindRoot(triangle);
            if (!panels.TryGetValue(root, out var panel))
            {
                panel = new List<int>();
                panels.Add(root, panel);
            }
            for (int i = 0; i < 3; i++)
                panel.Add(triangles[triangle * 3 + i]);
        }
        return panels.Values;

        int FindRoot(int triangle)
        {
            while (parents[triangle] != triangle)
            {
                parents[triangle] = parents[parents[triangle]];
                triangle = parents[triangle];
            }
            return triangle;
        }
    }

    private SponsorBrand GetBillboardBrand(int index)
    {
        var brands = SponsorBrandCatalog.All;
        if (brands.Count == 0 ||
            (sponsorBillboardShader ??= Resources.Load<Shader>("Startup/ContingencyDecal")) == null)
            return null;

        uint venue = unchecked((uint)definition.id);
        var players = SponsorBrandCatalog.PlayerBrands;
        var brand = players.Count != 0 && index % 6 == 0
            ? players[(int)((venue + (uint)(index / 6)) % (uint)players.Count)]
            : brands[(int)((venue + (uint)index) % (uint)brands.Count)];
        return brand.Logo != null || brand.Wordmark != null ? brand : null;
    }

    private static Color32 SponsorBillboardFaceColor(SponsorBrand brand, int index)
    {
        // Prefer a vivid company color for the solid billboard face.
        bool primaryFace = index % 3 == 1;
        Color32 face = primaryFace ? brand.Primary : brand.Secondary;
        if (ChannelSpread(face) < 48)
            face = primaryFace ? brand.Secondary : brand.Primary;
        return ChannelSpread(face) < 48 ? brand.Trim : face;

        static int ChannelSpread(Color32 color) =>
            Mathf.Max(Mathf.Max(color.r, color.g), color.b) -
            Mathf.Min(Mathf.Min(color.r, color.g), color.b);
    }

    private Material GetSponsorBillboardPaint(Color32 color)
    {
        if (!sponsorBillboardPaints.TryGetValue(color, out var material))
        {
            material = MakeBillboardPaint(color, .30f);
            sponsorBillboardPaints.Add(color, material);
        }
        return material;
    }

    private void AddSponsorBillboardArtwork(Transform board, SponsorBrand brand, int index, Vector3 center,
        float width, float height, bool requireNameAndLogo = false)
    {
        int layout = (int)((unchecked((uint)definition.id * 3) + (uint)index + (uint)(index / 8)) % 8);
        Texture2D logo = brand.Logo;
        Texture2D wordmark = brand.Wordmark;
        Vector2 area = new Vector2(width, height) * .98f;
        if (wordmark == null || !requireNameAndLogo && layout == 0 && logo != null)
        {
            Place("Sponsor logo", logo, Vector2.zero, FitArtwork(logo, area));
            return;
        }
        if (logo == null || !requireNameAndLogo && layout == 4)
        {
            Place("Sponsor name", wordmark, Vector2.zero, FitArtwork(wordmark, area));
            return;
        }

        float gap = Mathf.Min(area.x, area.y) * .025f;
        // Use the full panel proportions to keep the existing stacked and side-by-side layouts.
        if (width < height * 2.27f)
        {
            float logoAbove = layout < 4 ? 1f : -1f;
            float stackHeight = area.y - gap;
            // Leave room for the shorter wordmark, then give unused height to whichever image can fill it.
            float nameHeight = FitArtwork(wordmark, new Vector2(area.x, stackHeight * .40f)).y;
            Vector2 logoSize = FitArtwork(logo, new Vector2(area.x, stackHeight - nameHeight));
            Vector2 nameSize = FitArtwork(wordmark, new Vector2(area.x, stackHeight - logoSize.y));
            Place("Sponsor logo", logo, new Vector2(0f, (nameSize.y + gap) * .5f * logoAbove), logoSize);
            Place("Sponsor name", wordmark, new Vector2(0f, -(logoSize.y + gap) * .5f * logoAbove), nameSize);
            return;
        }

        float nameSide = layout < 4 ? 1f : -1f;
        float nameRise = (layout % 3 - 1) * area.y * .035f;
        float rowHeight = area.y - 2f * Mathf.Abs(nameRise);
        float rowWidth = area.x - gap;
        float logoAspect = (float)logo.width / logo.height;
        float nameAspect = (float)wordmark.width / wordmark.height;
        // Keep the name at least three quarters of the logo's height if the pair is width limited.
        float logoHeight = Mathf.Min(rowHeight, rowWidth / (logoAspect + nameAspect * .75f));
        var rowLogo = new Vector2(logoAspect * logoHeight, logoHeight);
        Vector2 rowName = FitArtwork(wordmark, new Vector2(rowWidth - rowLogo.x, rowHeight));
        Place("Sponsor logo", logo, new Vector2(-(rowName.x + gap) * .5f * nameSide, -nameRise), rowLogo);
        Place("Sponsor name", wordmark, new Vector2((rowLogo.x + gap) * .5f * nameSide, nameRise), rowName);

        static Vector2 FitArtwork(Texture2D texture, Vector2 bounds)
        {
            float aspect = (float)texture.width / texture.height;
            float fittedHeight = Mathf.Min(bounds.y, bounds.x / aspect);
            return new Vector2(fittedHeight * aspect, fittedHeight);
        }

        void Place(string objectName, Texture2D texture, Vector2 offset, Vector2 size)
        {
            var art = CreateSponsorBillboardQuad(objectName, board);
            art.transform.localPosition = center + new Vector3(offset.x, offset.y, 0f);
            art.transform.localScale = new Vector3(size.x, size.y, 1f);
            if (!sponsorBillboardArtMaterials.TryGetValue(texture, out var material))
            {
                material = new Material(sponsorBillboardShader) { mainTexture = texture };
                materials.Add(material);
                sponsorBillboardArtMaterials.Add(texture, material);
            }
            art.sharedMaterial = material;
        }
    }

    private MeshRenderer CreateSponsorBillboardQuad(string objectName, Transform parent)
    {
        if (sponsorBillboardQuad == null)
        {
            sponsorBillboardQuad = new Mesh
            {
                name = "Sponsor billboard face",
                vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f), new Vector3(.5f, -.5f) },
                uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            sponsorBillboardQuad.RecalculateNormals();
            sponsorBillboardQuad.RecalculateBounds();
            roadMeshes.Add(sponsorBillboardQuad);
        }
        var quad = CreateObject(objectName, parent);
        quad.AddComponent<MeshFilter>().sharedMesh = sponsorBillboardQuad;
        var renderer = quad.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    private Material MakeBillboardPaint(Color color, float glow)
    {
        var paint = MakeMaterial(color);
        paint.SetColor("_EmissionColor", color * glow);
        paint.EnableKeyword("_EMISSION");
        return paint;
    }

    private bool BillboardClearsTrack(float placementStation, IowaParkingSpace space)
    {
        // A flat panel can cut across the wall near a sharp or concave oval bend.
        for (float offset = -28f; offset <= 28f; offset += 2f)
        {
            var edge = SampleOutsideEdge(placementStation + offset);
            Vector3 point = edge.Position + edge.Outward * 1.2f;
            if (Mathf.Abs(Vector3.Dot(point - space.Center, space.Along)) < .72f &&
                Mathf.Abs(Vector3.Dot(point - space.Center, space.Across)) < space.HalfWidth)
                return false;
        }
        return true;
    }

    private void AddBillboardText(Transform board, string name, string line, Vector3 position,
        float height, Color color, Font font)
    {
        if (font == null) return;
        var label = CreateObject(name, board);
        label.transform.localPosition = position;
        var text = label.AddComponent<TextMesh>();
        text.font = font;
        text.anchor = TextAnchor.MiddleCenter;
        text.fontStyle = FontStyle.Bold;
        text.fontSize = 72;
        text.characterSize = 1f;
        text.color = color;
        text.text = line;
        var renderer = label.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = GetCarDecalMaterial(font);
        float scale = Mathf.Min(10.75f / Mathf.Max(.01f, renderer.localBounds.size.x),
            height / Mathf.Max(.01f, renderer.localBounds.size.y));
        label.transform.localScale = Vector3.one * scale;
    }

    private void AddBillboardLogo(Transform board, float height, int style, Material accent, Material paper, Material panel)
    {
        const float x = -5.65f;
        switch (style % 4)
        {
            case 0: // Wheel and hub.
                Disc(1.40f, -.18f, accent);
                Disc(.94f, -.25f, panel);
                Disc(.37f, -.31f, paper);
                Stripe(new Vector2(0f, 0f), new Vector2(.94f, .12f), .18f, -.32f, paper);
                Stripe(new Vector2(0f, 0f), new Vector2(-.62f, .70f), .18f, -.32f, paper);
                Stripe(new Vector2(0f, 0f), new Vector2(-.40f, -.78f), .18f, -.32f, paper);
                break;
            case 1: // Crossed hand tools.
                Disc(1.42f, -.18f, accent);
                Stripe(new Vector2(-.76f, -.76f), new Vector2(.64f, .76f), .23f, -.26f, panel);
                Stripe(new Vector2(.74f, -.72f), new Vector2(-.60f, .72f), .23f, -.29f, panel);
                Stripe(new Vector2(-.94f, .72f), new Vector2(-.28f, .72f), .29f, -.29f, panel);
                Stripe(new Vector2(.30f, .74f), new Vector2(.98f, .74f), .29f, -.26f, panel);
                break;
            case 2: // Fuel pump and hose.
                Box("Billboard logo", board, new Vector3(x - .22f, height, -.20f), new Vector3(1.48f, 2.45f, .10f), accent);
                Box("Billboard logo", board, new Vector3(x - .23f, height + .51f, -.275f), new Vector3(.99f, .56f, .09f), panel);
                Stripe(new Vector2(.44f, .20f), new Vector2(.99f, .20f), .15f, -.22f, paper);
                Stripe(new Vector2(.97f, .23f), new Vector2(.97f, -.64f), .15f, -.22f, paper);
                break;
            default: // Automotive performance chevrons.
                Stripe(new Vector2(-1.17f, .91f), new Vector2(-.23f, 0f), .37f, -.21f, accent);
                Stripe(new Vector2(-.23f, 0f), new Vector2(-1.17f, -.91f), .37f, -.21f, accent);
                Stripe(new Vector2(-.13f, .91f), new Vector2(.81f, 0f), .37f, -.21f, paper);
                Stripe(new Vector2(.81f, 0f), new Vector2(-.13f, -.91f), .37f, -.21f, paper);
                break;
        }

        void Stripe(Vector2 start, Vector2 end, float thickness, float z, Material paint)
        {
            var center = (start + end) * .5f;
            var shape = Box("Billboard logo", board, new Vector3(x + center.x, height + center.y, z),
                new Vector3((end - start).magnitude, thickness, .075f), paint);
            shape.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(end.y - start.y, end.x - start.x) * Mathf.Rad2Deg);
        }

        void Disc(float radius, float z, Material paint)
        {
            var meshBuilder = new IowaPitWorkMesh();
            var center = new Vector3(x, height, z);
            meshBuilder.Cylinder(center, center - Vector3.forward * .09f, radius, radius, IowaPitWorkMesh.Part.Primary, 24);
            Mesh mesh = meshBuilder.Build("Billboard logo", 0, 1);
            roadMeshes.Add(mesh);
            var shape = CreateObject("Billboard logo", board);
            shape.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = shape.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = paint;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private sealed class OutsideBillboardObstacles
    {
        private const float CellSize = 2.5f;
        private readonly HashSet<Vector2Int> covered = new HashSet<Vector2Int>();

        internal OutsideBillboardObstacles(Transform root, Transform[] cars)
        {
            var raceCars = new HashSet<Transform>(cars);
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.gameObject.activeInHierarchy || !renderer.enabled || !BlocksBillboard(renderer)) continue;
                Transform group = renderer.transform;
                while (group.parent != root && group.parent != null) group = group.parent;
                if (raceCars.Contains(group)) continue;

                Bounds bounds = renderer.bounds;
                // Some imported lamp heads are one high mesh for the whole oval. Their individual masts still reserve their ground footprint.
                if (renderer.name.Contains("Floodlight lenses", StringComparison.OrdinalIgnoreCase) &&
                    root.InverseTransformPoint(bounds.min).y > 20f) continue;
                Vector3 center = root.InverseTransformPoint(bounds.center);
                var filter = renderer.GetComponent<MeshFilter>();
                var mesh = filter != null ? filter.sharedMesh : null;
                if (mesh != null && mesh.isReadable && Mathf.Max(bounds.size.x, bounds.size.z) > 13f)
                {
                    Matrix4x4 pose = root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                    Vector3[] vertices = mesh.vertices;
                    for (int i = 0; i < vertices.Length; i++) vertices[i] = pose.MultiplyPoint3x4(vertices[i]);
                    int[] triangles = mesh.triangles;
                    for (int i = 0; i < triangles.Length; i += 3)
                        FillTriangle(vertices[triangles[i]], vertices[triangles[i + 1]], vertices[triangles[i + 2]]);
                }
                else
                {
                    for (int x = Cell(center.x - bounds.extents.x); x <= Cell(center.x + bounds.extents.x); x++)
                    for (int z = Cell(center.z - bounds.extents.z); z <= Cell(center.z + bounds.extents.z); z++)
                        covered.Add(new Vector2Int(x, z));
                }
            }
        }

        internal bool IsClear(IowaParkingSpace strip)
        {
            Vector3 across = strip.Across * strip.HalfWidth;
            Vector3 along = strip.Along * strip.HalfLength;
            float radiusX = Mathf.Abs(across.x) + Mathf.Abs(along.x);
            float radiusZ = Mathf.Abs(across.z) + Mathf.Abs(along.z);
            for (int x = Cell(strip.Center.x - radiusX); x <= Cell(strip.Center.x + radiusX); x++)
            for (int z = Cell(strip.Center.z - radiusZ); z <= Cell(strip.Center.z + radiusZ); z++)
                if (covered.Contains(new Vector2Int(x, z)) && strip.Intersects(CellArea(x, z))) return false;
            return true;
        }

        private void FillTriangle(Vector3 a, Vector3 b, Vector3 c)
        {
            var first = new Vector2(a.x, a.z);
            var second = new Vector2(b.x, b.z);
            var third = new Vector2(c.x, c.z);
            int minX = Cell(Mathf.Min(a.x, Mathf.Min(b.x, c.x)));
            int maxX = Cell(Mathf.Max(a.x, Mathf.Max(b.x, c.x)));
            int minZ = Cell(Mathf.Min(a.z, Mathf.Min(b.z, c.z)));
            int maxZ = Cell(Mathf.Max(a.z, Mathf.Max(b.z, c.z)));
            for (int x = minX; x <= maxX; x++)
            for (int z = minZ; z <= maxZ; z++)
            {
                var coordinate = new Vector2Int(x, z);
                if (!covered.Contains(coordinate) && CellArea(x, z).Intersects(first, second, third)) covered.Add(coordinate);
            }
        }

        private static IowaParkingSpace CellArea(int x, int z) => new IowaParkingSpace(
            new Vector3((x + .5f) * CellSize, 0f, (z + .5f) * CellSize), Quaternion.identity, CellSize * .5f, CellSize * .5f);

        private static int Cell(float coordinate) => Mathf.FloorToInt(coordinate / CellSize);

        private static bool BlocksBillboard(Renderer renderer)
        {
            string name = renderer.name.ToLowerInvariant();
            if (name.Contains("grandstand") || name.Contains("parking") || name.Contains("access") ||
                name.Contains("pit road") || name.Contains("pit lane") || name.Contains("service road"))
                return true;
            if (name.Contains("fence") || name.Contains("wall") || name.Contains("embankment") ||
                name.Contains("asphalt") || name.Contains("racing surface") || name.Contains("racing edge") || name.Contains("apron") ||
                name.Contains("grass") || name.Contains("restart") || name.Contains("stripe") || name.Contains("checker") ||
                name is "road surface" or "inner edge" or "outer edge" or "start and finish")
                return false;
            return renderer.bounds.size.y > .24f;
        }
    }
}
