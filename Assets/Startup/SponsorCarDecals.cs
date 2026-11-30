using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal static class SponsorCarDecals
{
    private const float DecalOffset = .002f;
    private static readonly Dictionary<(string Visual, string Reference, float Logo, float Wordmark), Mesh[]> Placements = new();
    private static readonly Dictionary<Texture2D, Material> Materials = new();

    internal static SponsorBrand ForRival(TeamCar car)
    {
        const string slotPrefix = "/rival/";
        string identity = car?.rivalDriverId;
        if (string.IsNullOrEmpty(identity))
            return null;

        int separator = identity.LastIndexOf(slotPrefix, StringComparison.Ordinal);
        if (separator <= 0 || !int.TryParse(identity.Substring(separator + slotPrefix.Length), out int slot) ||
            slot < 1 || slot >= TrackPreview.CarCount)
            return null;

        return SponsorBrandCatalog.RivalFor(identity.Substring(0, separator), slot);
    }

    internal static bool Apply(Transform car, GameObject model, string visual, string reference, SponsorBrand brand)
    {
        Texture2D logo = brand.Logo ?? brand.Wordmark;
        Texture2D wordmark = brand.Wordmark ?? logo;
        if (logo == null)
            return false;

        Material logoMaterial = MaterialFor(logo);
        Material wordmarkMaterial = MaterialFor(wordmark);
        if (logoMaterial == null || wordmarkMaterial == null)
            return false;

        float logoAspect = Aspect(logo);
        float wordmarkAspect = Aspect(wordmark);
        var key = (Visual: model == null ? "" : visual ?? model.name, reference, logoAspect, wordmarkAspect);
        if (!Placements.TryGetValue(key, out var meshes))
        {
            meshes = BuildPlacements(car, model, logoAspect, wordmarkAspect, key.Visual);
            Placements.Add(key, meshes);
        }

        bool logos = Attach(car, "Primary sponsor logos", meshes[0], logoMaterial);
        bool names = Attach(car, "Primary sponsor names", meshes[1], wordmarkMaterial);
        return logos || names;
    }

    private static float Aspect(Texture2D texture) => Mathf.Round(texture.width * 100f / texture.height) / 100f;

    private static Material MaterialFor(Texture2D texture)
    {
        if (Materials.TryGetValue(texture, out var material) && material != null)
            return material;

        var shader = Resources.Load<Shader>("Startup/ContingencyDecal");
        if (shader == null)
            return null;

        material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, mainTexture = texture };
        Materials[texture] = material;
        return material;
    }

    private static bool Attach(Transform car, string label, Mesh mesh, Material material)
    {
        if (mesh == null)
            return false;

        var decal = new GameObject(label) { layer = car.gameObject.layer };
        decal.transform.SetParent(car, false);
        decal.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = decal.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return true;
    }

    private static Mesh[] BuildPlacements(Transform car, GameObject model, float logoAspect, float wordmarkAspect,
        string visual)
    {
        var measuredAreas = RearPaintAreas(visual);
        var body = (model == null ? car : model.transform).GetComponentsInChildren<MeshRenderer>();
        var panels = new List<(Mesh Mesh, Matrix4x4 ToCar, PaintRegion Region)>();
        Bounds hull = new Bounds(Vector3.zero, Vector3.zero);
        Bounds? hood = null, deck = null, bumper = null, leftQuarter = null, rightQuarter = null;
        Bounds? leftRearWheel = null, rightRearWheel = null;
        bool hasRearQuarterPanels = false;
        foreach (var panel in body)
        {
            var toCar = car.worldToLocalMatrix * panel.localToWorldMatrix;
            if (!measuredAreas.HasValue && (panel.name.Contains(".Wheel.Bk.", StringComparison.Ordinal) ||
                panel.name.Contains(".Wheel.Rr.", StringComparison.Ordinal)))
            {
                Bounds wheel = TransformBounds(panel.localBounds, toCar);
                if (wheel.center.x < 0f) leftRearWheel = wheel;
                else rightRearWheel = wheel;
            }

            if (!IsPaintedPanel(panel.name) || !panel.TryGetComponent<MeshFilter>(out var filter) ||
                filter.sharedMesh == null || !filter.sharedMesh.isReadable)
                continue;

            bool isDeck = panel.name is "Decklid" or "Trunk";
            Bounds bounds = TransformBounds(panel.localBounds, toCar);
            bool isRearQuarter = panel.name.StartsWith("Rear Quarter Panel", StringComparison.Ordinal) ||
                (panel.name.StartsWith("Quarter Panel", StringComparison.Ordinal) && bounds.center.z < -.2f);
            bool isRearBumper = panel.name is "Rear Bumper" or "TV Panel";
            hasRearQuarterPanels |= isRearQuarter;
            PaintRegion region = isDeck ? PaintRegion.Deck : isRearQuarter ? PaintRegion.RearQuarter :
                isRearBumper ? PaintRegion.RearBumper : PaintRegion.Any;
            panels.Add((filter.sharedMesh, toCar, region));
            if (panel.name is "Hood" or "HoodPaint" ||
                (panel.name == "HoodTrunkPaint" && bounds.min.z > 0f))
                Expand(ref hood, bounds);
            if (isDeck)
                Expand(ref deck, bounds);
            if (isRearBumper)
                Expand(ref bumper, bounds);
            if (measuredAreas.HasValue)
                continue;

            hull.Encapsulate(bounds);
            if (isRearQuarter)
            {
                if (bounds.min.x < -.1f) Expand(ref leftQuarter, bounds);
                if (bounds.max.x > .1f) Expand(ref rightQuarter, bounds);
            }
        }

        var scopes = new Projection[7];
        scopes[0] = HoodProjection(hood, MarkCenter("HoodSponsor", hood, .90f), logoAspect, visual);
        if (measuredAreas is { } measured)
        {
            if (measured.Deck is PaintArea deckArea)
            {
                scopes[1] = new Projection(0, 1, 1, 0, 1, 2, new Vector2(deckArea.U, deckArea.V),
                    Fit(new Vector2(deckArea.Width, deckArea.Height), logoAspect), deck?.min.y - .025f ?? deckArea.Depth,
                    region: deck.HasValue ? PaintRegion.Deck : PaintRegion.Any, splitRearFace: !deck.HasValue);
                scopes[6] = new Projection(1, 2, -1, 0, 1, 1, new Vector2(measured.Tail.U, measured.Tail.V),
                    Fit(new Vector2(measured.Tail.Width, measured.Tail.Height), wordmarkAspect), measured.Tail.Depth,
                    region: bumper.HasValue ? PaintRegion.RearBumper : PaintRegion.Any,
                    splitRearFace: !deck.HasValue);
            }
            else
            {
                // The Modified's rear bodywork has no flat deck large enough for a centered logo.
                MakeArtworkPair(1, 6, measured.Tail, 2, -1, 0, 1);
            }

            MakeMeasuredFender(2, -1, measured.Quarter, measured.QuarterName);
            MakeMeasuredFender(4, 1, measured.Quarter, measured.QuarterName);
        }
        else
        {
            float deckZ = MarkCenter("TrunkSponsor", deck, -1.04f);
            scopes[1] = new Projection(0, 1, 1, 0, 1, 2, new Vector2(0f, deckZ),
                Fit(new Vector2(.47f, .34f), logoAspect), deck?.min.y - .025f ?? .38f);
            MakeRearFender(2, -1, leftRearWheel, leftQuarter);
            MakeRearFender(4, 1, rightRearWheel, rightQuarter);
            float tailY = bumper == null ? Mathf.Lerp(.30f, Mathf.Max(.45f, hull.max.y), .24f)
                : Mathf.Lerp(bumper.Value.min.y, bumper.Value.max.y, .66f);
            scopes[6] = new Projection(1, 2, -1, 0, 1, 1, new Vector2(0f, tailY),
                Fit(new Vector2(.92f, .20f), wordmarkAspect), -(bumper?.min.z ?? hull.min.z) - .22f);
        }
        // Each car needs one draw for the logos and one for the wordmarks.
        return Project(panels, scopes, 2);

        void MakeMeasuredFender(int first, int side, PaintArea logo, PaintArea? name)
        {
            if (name is PaintArea wordmark)
            {
                scopes[first] = new Projection(0, 0, side, 2, side, 1, new Vector2(logo.U * side, logo.V),
                    Fit(new Vector2(logo.Width, logo.Height), logoAspect), logo.Depth);
                scopes[first + 1] = new Projection(1, 0, side, 2, side, 1, new Vector2(wordmark.U * side, wordmark.V),
                    Fit(new Vector2(wordmark.Width, wordmark.Height), wordmarkAspect), wordmark.Depth);
                return;
            }
            MakeArtworkPair(first, first + 1, logo, 0, side, 2, side,
                hasRearQuarterPanels ? PaintRegion.RearQuarter : PaintRegion.Any);
        }

        void MakeArtworkPair(int logo, int wordmark, PaintArea area, int facingAxis, int facing, int uAxis, int uDirection,
            PaintRegion region = PaintRegion.Any)
        {
            const float gap = .02f;
            float height = Mathf.Min(area.Height, (area.Width - gap) / (logoAspect + wordmarkAspect));
            var logoSize = new Vector2(height * logoAspect, height);
            var wordmarkSize = new Vector2(height * wordmarkAspect, height);
            float center = area.U * uDirection;
            scopes[logo] = new Projection(0, facingAxis, facing, uAxis, uDirection, 1,
                new Vector2(center - (wordmarkSize.x + gap) * .5f, area.V), logoSize, area.Depth, region: region);
            scopes[wordmark] = new Projection(1, facingAxis, facing, uAxis, uDirection, 1,
                new Vector2(center + (logoSize.x + gap) * .5f, area.V), wordmarkSize, area.Depth, region: region);
        }

        float MarkCenter(string label, Bounds? part, float fallback)
        {
            if (model != null)
            {
                foreach (var node in model.GetComponentsInChildren<Transform>())
                    if (node.name == label)
                        return car.InverseTransformPoint(node.position).z;
            }
            return part?.center.z ?? fallback;
        }

        void MakeRearFender(int first, int side, Bounds? wheel, Bounds? quarterPanel)
        {
            Vector2 logoSize = Fit(new Vector2(.17f, .145f), logoAspect);
            Vector2 wordmarkSize = Fit(new Vector2(.48f, .15f), wordmarkAspect);
            const float spacing = .022f;
            float halfWidth = (logoSize.x + wordmarkSize.x + spacing) * .5f;
            float sideY = quarterPanel?.max.y - .095f ?? Mathf.Max(.39f, (wheel?.max.y ?? .39f) + .03f);
            float sideZ = wheel?.center.z ?? -.83f;
            if (!quarterPanel.HasValue)
                sideZ -= .09f;
            if (quarterPanel is Bounds quarter && quarter.size.z >= halfWidth * 2f)
                sideZ = Mathf.Clamp(sideZ, quarter.min.z + halfWidth, quarter.max.z - halfWidth);

            float sideDepth = (side < 0 ? -hull.min.x : hull.max.x) * .55f;
            float center = Mathf.Min(sideZ, -.25f - halfWidth) * side;
            scopes[first] = new Projection(0, 0, side, 2, side, 1,
                new Vector2(center - (wordmarkSize.x + spacing) * .5f, sideY), logoSize, sideDepth);
            scopes[first + 1] = new Projection(1, 0, side, 2, side, 1,
                new Vector2(center + (logoSize.x + spacing) * .5f, sideY), wordmarkSize, sideDepth);
        }
    }

    private readonly struct PaintArea
    {
        internal readonly float U, V, Width, Height, Depth;

        internal PaintArea(float u, float v, float width, float height, float depth)
        {
            U = u;
            V = v;
            Width = width;
            Height = height;
            Depth = depth;
        }
    }

    // Centers, sizes, and projection depths are measured in the normalized 2.9 m car space.
    private static (PaintArea? Deck, PaintArea Tail, PaintArea Quarter, PaintArea? QuarterName)? RearPaintAreas(string visual)
    {
        var cupDeck = new PaintArea(0f, -1.25f, .27f, .22f, .53f);
        var cupQuarter = new PaintArea(-.795f, .465f, .73f, .175f, .46f);
        return visual switch
        {
            _ when visual.StartsWith("LateModelStockCar", StringComparison.Ordinal) =>
                (new PaintArea(0f, -1.18f, .48f, .36f, .34f), new PaintArea(0f, .34f, .92f, .30f, 1.23f),
                    new PaintArea(-1.239f, .41f, .17f, .17f, .33f), new PaintArea(-.934f, .41f, .397f, .13f, .33f)),
            _ when visual.StartsWith("RaceTruck", StringComparison.Ordinal) =>
                (new PaintArea(0f, -1.10f, .76f, .64f, .49f), new PaintArea(0f, .44f, 1.02f, .33f, 1.23f),
                    new PaintArea(-.745f, .46f, .13f, .13f, .314f), new PaintArea(-1.106f, .43f, .549f, .18f, .314f)),
            _ when visual.StartsWith("Impala", StringComparison.Ordinal) =>
                (new PaintArea(0f, -1.16f, .55f, .34f, .38f), new PaintArea(0f, .47f, .655f, .215f, 1.15f),
                    new PaintArea(-1.013f, .424f, .56f, .135f, .30f), null),
            _ when visual.StartsWith("TourModified", StringComparison.Ordinal) =>
                (null, new PaintArea(0f, .40f, .76f, .24f, 1.15f), new PaintArea(-.81f, .525f, .67f, .16f, .22f), null),
            _ when visual.StartsWith("ChevroletCupCamaro", StringComparison.Ordinal) =>
                (cupDeck, new PaintArea(0f, .395f, .702f, .23f, 1.31f), cupQuarter, null),
            _ when visual.StartsWith("FordCupMustang", StringComparison.Ordinal) =>
                (cupDeck, new PaintArea(0f, .42f, .381f, .125f, 1.31f), cupQuarter, null),
            _ when visual.StartsWith("ToyotaCupCamry", StringComparison.Ordinal) =>
                (cupDeck, new PaintArea(0f, .3775f, .717f, .235f, 1.31f), cupQuarter, null),
            _ => null
        };
    }

    private static Projection HoodProjection(Bounds? panel, float markerZ, float aspect, string visual)
    {
        // Authored hoods supply their own usable length. Leave a narrow paint border at the seams.
        const float seamInset = .02f;
        Vector2 center;
        Vector2 available;
        float depth;
        if (visual.StartsWith("TourModified", StringComparison.Ordinal) && panel is Bounds modifiedHood)
        {
            // The sides of the Modified hood taper in, so its bounds are wider than the usable top.
            center = new Vector2(.015f, .97f);
            available = new Vector2(.52f, .52f);
            depth = modifiedHood.min.y - .025f;
        }
        else if (panel is Bounds hood && hood.size.x > .2f && hood.size.z > .2f)
        {
            // Cup hood vents leave less printable space than the panel's outer rectangle.
            (float maximumLength, float longitudinalOffset) = visual switch
            {
                _ when visual.StartsWith("ChevroletCupCamaro", StringComparison.Ordinal) => (.68f, -.015f),
                _ when visual.StartsWith("FordCupMustang", StringComparison.Ordinal) => (.55f, -.10f),
                _ when visual.StartsWith("ToyotaCupCamry", StringComparison.Ordinal) => (.64f, .075f),
                _ => (hood.size.z, 0f)
            };
            float length = Mathf.Min(maximumLength, hood.size.z - 2f * seamInset);
            float endClearance = length * .5f + seamInset;
            float centerZ = Mathf.Clamp(hood.center.z + longitudinalOffset,
                hood.min.z + endClearance, hood.max.z - endClearance);
            center = new Vector2(hood.center.x, centerZ);
            available = new Vector2(hood.size.x - 2f * seamInset, length);
            depth = hood.min.y - .025f;
        }
        else
        {
            // On unified bodies the cowl and nose are measured in the normalized 2.9 m car space.
            (float centerZ, float width, float length, float minimumHeight) = visual switch
            {
                _ when visual.StartsWith("LateModelStockCar", StringComparison.Ordinal) => (.825f, .85f, .73f, .315f),
                _ when visual.StartsWith("RaceTruck", StringComparison.Ordinal) => (.97f, .85f, .64f, .44f),
                _ when visual.StartsWith("Impala", StringComparison.Ordinal) => (.84f, .85f, .72f, .40f),
                _ => (markerZ, .72f, .60f, .38f)
            };
            center = new Vector2(0f, centerZ);
            available = new Vector2(width, length);
            depth = minimumHeight;
        }

        return new Projection(0, 1, 1, 0, 1, 2, center, Fit(available, aspect), depth, rotateArtworkHalfTurn: true);
    }

    internal static Mesh BuildContingencyFallback(Transform car, MeshRenderer[] renderers, int side, bool openWheel,
        float artworkAspect)
    {
        var panels = new List<(Mesh Mesh, Matrix4x4 ToCar, PaintRegion Region)>();
        float outer = 0f;
        foreach (var renderer in renderers)
        {
            // The Modified's nose is a separate painted mesh from the door panels.
            if (!IsPaintedPanel(renderer.name) || (openWheel && renderer.name == "HoodTrunkPaint") ||
                !renderer.TryGetComponent<MeshFilter>(out var filter) ||
                filter.sharedMesh == null || !filter.sharedMesh.isReadable)
                continue;

            var toCar = car.worldToLocalMatrix * renderer.localToWorldMatrix;
            panels.Add((filter.sharedMesh, toCar, PaintRegion.Any));
            var bounds = TransformBounds(renderer.localBounds, toCar);
            outer = Mathf.Max(outer, side < 0 ? -bounds.min.x : bounds.max.x);
        }

        var size = openWheel ? Fit(new Vector2(.25f, .245f), artworkAspect) : new Vector2(.145f, .145f);
        // Grow rearward from the front of the door to preserve clearance at the nose.
        var center = openWheel ? new Vector2((.431f - size.x * .5f) * side, .298f) : new Vector2(.52f * side, .43f);
        var projection = new Projection(0, 0, side, 2, side, 1, center, size, outer * .45f);
        return Project(panels, new[] { projection }, 1)[0];
    }

    private static Vector2 Fit(Vector2 available, float aspect) =>
        new Vector2(Mathf.Min(available.x, available.y * aspect), Mathf.Min(available.y, available.x / aspect));

    private static bool IsPaintedPanel(string name) =>
        name is "Body" or "BodyPaint" or "Chassis" or "Hood" or "HoodPaint" or "HoodTrunkPaint" or "Trunk" or
            "Decklid" or "Rear Bumper" or "TV Panel" or "Front Bumper" or "Side Skirts" ||
        name.EndsWith(".Body", StringComparison.Ordinal) ||
        name.StartsWith("Fender", StringComparison.Ordinal) ||
        name.StartsWith("Door Panel", StringComparison.Ordinal) ||
        name.StartsWith("Quarter Panel", StringComparison.Ordinal) ||
        name.StartsWith("Rear Quarter Panel", StringComparison.Ordinal);

    private static void Expand(ref Bounds? part, Bounds next)
    {
        if (part is Bounds bounds)
        {
            bounds.Encapsulate(next);
            part = bounds;
        }
        else
            part = next;
    }

    private static Bounds TransformBounds(Bounds bounds, Matrix4x4 toCar)
    {
        var transformed = new Bounds(toCar.MultiplyPoint3x4(bounds.center), Vector3.zero);
        for (int corner = 0; corner < 8; corner++)
        {
            var point = new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                (corner & 2) == 0 ? bounds.min.y : bounds.max.y, (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
            transformed.Encapsulate(toCar.MultiplyPoint3x4(point));
        }
        return transformed;
    }

    private enum PaintRegion { Any, Deck, RearQuarter, RearBumper }

    private sealed class Projection
    {
        internal readonly int Artwork, FacingAxis, Facing, UAxis, UDirection, VAxis;
        internal readonly float Depth, MinimumU, MaximumU, MinimumV, MaximumV;
        internal readonly bool RotateArtworkHalfTurn, SplitRearFace;
        internal readonly PaintRegion Region;

        internal Projection(int artwork, int facingAxis, int facing, int uAxis, int uDirection, int vAxis,
            Vector2 center, Vector2 size, float depth, bool rotateArtworkHalfTurn = false,
            PaintRegion region = PaintRegion.Any, bool splitRearFace = false)
        {
            Artwork = artwork;
            FacingAxis = facingAxis;
            Facing = facing;
            UAxis = uAxis;
            UDirection = uDirection;
            VAxis = vAxis;
            MinimumU = center.x - size.x * .5f;
            MaximumU = center.x + size.x * .5f;
            MinimumV = center.y - size.y * .5f;
            MaximumV = center.y + size.y * .5f;
            Depth = depth;
            RotateArtworkHalfTurn = rotateArtworkHalfTurn;
            Region = region;
            SplitRearFace = splitRearFace;
        }
    }

    private sealed class DecalGeometry
    {
        internal readonly List<Vector3> Vertices = new();
        internal readonly List<Vector2> Uv = new();
        internal readonly List<int> Indices = new();

        internal Mesh BuildMesh()
        {
            if (Indices.Count == 0)
                return null;

            var mesh = new Mesh { name = "Projected car decal", hideFlags = HideFlags.HideAndDontSave };
            if (Vertices.Count > ushort.MaxValue)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(Vertices);
            mesh.SetUVs(0, Uv);
            mesh.SetTriangles(Indices, 0);
            return mesh;
        }
    }

    private static Mesh[] Project(List<(Mesh Mesh, Matrix4x4 ToCar, PaintRegion Region)> panels, Projection[] scopes, int artworkCount)
    {
        var geometry = new DecalGeometry[artworkCount];
        for (int i = 0; i < geometry.Length; i++)
            geometry[i] = new DecalGeometry();

        var polygon = new Vector3[10];
        var working = new Vector3[10];
        foreach (var (source, toCar, region) in panels)
        {
            var points = source.vertices;
            for (int i = 0; i < points.Length; i++)
                points[i] = toCar.MultiplyPoint3x4(points[i]);
            bool mirrored = toCar.determinant < 0f;
            for (int slot = 0; slot < source.subMeshCount; slot++)
            {
                if (source.GetTopology(slot) != MeshTopology.Triangles)
                    continue;

                var triangles = source.GetTriangles(slot);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = points[triangles[i]];
                    var b = points[triangles[i + (mirrored ? 2 : 1)]];
                    var c = points[triangles[i + (mirrored ? 1 : 2)]];
                    var normal = Vector3.Cross(b - a, c - a).normalized;
                    foreach (var projection in scopes)
                    {
                        if (projection.Region != PaintRegion.Any && projection.Region != region)
                            continue;
                        if (normal[projection.FacingAxis] * projection.Facing < .30f)
                            continue;
                        // On a unified body, assign each triangle at the deck's rear edge to a single face.
                        if (projection.SplitRearFace && (normal.y >= -normal.z) != (projection.FacingAxis == 1))
                            continue;
                        Append(projection, a, b, c, normal);
                    }
                }
            }
        }

        var meshes = new Mesh[artworkCount];
        for (int i = 0; i < meshes.Length; i++)
            meshes[i] = geometry[i].BuildMesh();
        return meshes;

        void Append(Projection scope, Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            polygon[0] = a;
            polygon[1] = b;
            polygon[2] = c;
            int count = Clip(polygon, working, 3, scope.FacingAxis, scope.Depth, scope.Facing);
            count = Clip(working, polygon, count, scope.UAxis, scope.MinimumU, scope.UDirection);
            count = Clip(polygon, working, count, scope.UAxis, -scope.MaximumU, -scope.UDirection);
            count = Clip(working, polygon, count, scope.VAxis, scope.MinimumV, 1);
            count = Clip(polygon, working, count, scope.VAxis, -scope.MaximumV, -1);
            if (count < 3)
                return;

            var decal = geometry[scope.Artwork];
            int start = decal.Vertices.Count;
            for (int i = 0; i < count; i++)
            {
                Vector3 point = working[i];
                decal.Vertices.Add(point + normal * DecalOffset);
                var uv = new Vector2(
                    Mathf.InverseLerp(scope.MinimumU, scope.MaximumU, point[scope.UAxis] * scope.UDirection),
                    Mathf.InverseLerp(scope.MinimumV, scope.MaximumV, point[scope.VAxis]));
                decal.Uv.Add(scope.RotateArtworkHalfTurn ? Vector2.one - uv : uv);
            }
            for (int i = 1; i < count - 1; i++)
            {
                decal.Indices.Add(start);
                decal.Indices.Add(start + i);
                decal.Indices.Add(start + i + 1);
            }
        }
    }

    private static int Clip(Vector3[] input, Vector3[] output, int count, int axis, float edge, int direction)
    {
        if (count == 0)
            return 0;
        int written = 0;
        Vector3 previous = input[count - 1];
        float previousDistance = previous[axis] * direction - edge;
        for (int i = 0; i < count; i++)
        {
            Vector3 current = input[i];
            float distance = current[axis] * direction - edge;
            if ((previousDistance >= 0f) != (distance >= 0f))
                output[written++] = Vector3.LerpUnclamped(previous, current, previousDistance / (previousDistance - distance));
            if (distance >= 0f)
                output[written++] = current;
            previous = current;
            previousDistance = distance;
        }
        return written;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        foreach (var meshes in Placements.Values)
            foreach (var mesh in meshes)
                if (mesh != null)
                    UnityEngine.Object.Destroy(mesh);
        Placements.Clear();
        foreach (var material in Materials.Values)
            if (material != null)
                UnityEngine.Object.Destroy(material);
        Materials.Clear();
    }
}
