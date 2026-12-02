using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TrackPreview
{
    private enum DaytonaStandFinish
    {
        Concrete, Foundation, Fascia, Rail, Glass, WindowFrame, MixedSeats, WhiteSeats, BlackSeats
    }

    private void AddDaytonaGrandstands(IndianapolisTerrainGrid terrain, DaytonaGrandstandLayout layout)
    {
        const float wingClearance = 50f * .3048f;
        const float extensionReach = 4.2f;
        const float pressDepth = 17f;
        const float seatPitch = .54f;
        const float checkerWidth = 12f;
        const int seatsAcrossTexture = 64;
        const int rowsAcrossTexture = 16;

        if (!(layout.startStation >= 0f && layout.startStation < layout.centerStation && layout.centerStation < layout.endStation &&
              layout.endStation < lapLength && layout.pressBoxFrontageMetres > 20f && layout.setbackMetres > 5f &&
              layout.depthMetres >= 44f && layout.depthMetres <= 68f))
        {
            Debug.LogError("Daytona's grandstand stations or footprint are invalid.", this);
            return;
        }

        var frames = new Dictionary<float, (Vector3 Front, Vector3 Outside, Vector3 Forward)>();
        float depth = layout.depthMetres;
        float lowerRear = depth * .315f;
        float middleFront = lowerRear - 3.2f;
        float middleRear = depth * .707f;
        float upperFront = middleRear - 3.4f;
        float pressFront = depth - 3f;
        float center = layout.centerStation;
        float pressHalfSpan = SolveSpan(span => CurveLength(center - span, center + span, pressFront + .07f),
            layout.pressBoxFrontageMetres, Mathf.Min(center - layout.startStation, layout.endStation - center));
        float pressStart = center - pressHalfSpan;
        float pressEnd = center + pressHalfSpan;
        float westWingEnd = pressStart - SolveSpan(span => CurveLength(pressStart - span, pressStart, upperFront),
            wingClearance, pressStart - layout.startStation);
        float eastWingStart = pressEnd + SolveSpan(span => CurveLength(pressEnd, pressEnd + span, upperFront),
            wingClearance, layout.endStation - pressEnd);
        if (!(layout.startStation < westWingEnd && eastWingStart < layout.endStation))
        {
            Debug.LogError("Daytona's grandstand has insufficient frontage for its press box and upper wings.", this);
            return;
        }

        var concreteTexture = BristolPavementTexture(true);
        var mixedTexture = CreateSeatTexture(mixed: true);
        var whiteTexture = CreateSeatTexture(mixed: false);
        carPaintTextures.Add(mixedTexture);
        carPaintTextures.Add(whiteTexture);
        var finishes = new[]
        {
            Finish("Grandstand concrete", new Color32(163, 163, 158, 255), .16f, concreteTexture),
            Finish("Grandstand shaded concrete", new Color32(105, 107, 104, 255), .16f, concreteTexture),
            Finish("Grandstand silver fascia", new Color32(178, 183, 183, 255), .25f),
            Finish("Grandstand galvanized rails", new Color32(157, 163, 164, 255), .28f),
            Finish("Press box dark glazing", new Color32(37, 60, 72, 255), .72f),
            Finish("Press box glazing frames", new Color32(66, 76, 82, 255), .36f),
            Finish("Level 1 multicolor seats", Color.white, .26f, mixedTexture),
            Finish("White checkerboard seats", Color.white, .26f, whiteTexture),
            Finish("Black checkerboard seats", new Color32(57, 60, 62, 255), .26f, whiteTexture)
        };

        var root = CreateObject("Daytona Frontstretch Grandstands", transform);
        grandstandScenery = root;
        // Bay lines remain continuous across the independent center overhang and press-box runs.
        float[] boundaries = { layout.startStation, westWingEnd, pressStart, pressEnd, eastWingStart, layout.endStation };
        for (int zone = 0; zone < boundaries.Length - 1; zone++)
        {
            float start = boundaries[zone];
            float end = boundaries[zone + 1];
            int bays = Mathf.CeilToInt((end - start) / 26f);
            bool upper = zone == 0 || zone == 4;
            bool central = zone == 2;
            for (int first = 0; first < bays; first += 2)
            {
                var geometry = new DaytonaStandMesh();
                int last = Mathf.Min(first + 2, bays);
                float groupStart = Mathf.Lerp(start, end, first / (float)bays);
                float groupEnd = Mathf.Lerp(start, end, last / (float)bays);
                geometry.Origin = At((groupStart + groupEnd) * .5f, depth * .5f, 0f);
                for (int bay = first; bay < last; bay++)
                {
                    float a = Mathf.Lerp(start, end, bay / (float)bays);
                    float b = Mathf.Lerp(start, end, (bay + 1f) / bays);
                    AddBay(geometry, a, b, upper, central);
                }
                BuildMesh($"{(upper ? "Three-level" : "Two-level")} grandstand section {zone + 1}.{first / 2 + 1}", geometry);
            }
        }

        BuildPressBox();

        Material Finish(string name, Color color, float smoothness, Texture texture = null)
        {
            var material = MakeMaterial(color);
            material.name = name;
            material.SetFloat("_Smoothness", smoothness);
            if (texture != null)
                material.SetTexture("_BaseMap", texture);
            return material;
        }

        (Vector3 Front, Vector3 Outside, Vector3 Forward) Frame(float station)
        {
            if (frames.TryGetValue(station, out var frame))
                return frame;

            float lane = -customLayout.InsideSign * RoadWidths(station).x * .5f;
            Vector3 edge = TrackPoint(station, lane, out var tangent, out _);
            tangent.y = 0f;
            tangent.Normalize();
            Vector3 outside = Vector3.Cross(Vector3.up, tangent) * -customLayout.InsideSign;
            Vector3 front = edge + outside * layout.setbackMetres;
            front.y = Mathf.Max(TerrainHeight(front), TerrainHeight(front + outside * 3f)) + .30f;
            frame = (front, outside, tangent);
            frames.Add(station, frame);
            return frame;
        }

        float TerrainHeight(Vector3 point)
        {
            Vector3 source = customLayout.ToSourceSpace(point);
            return terrain.FinishedSurfaceHeightAt(source.x, source.z);
        }

        Vector3 At(float station, float offset, float height)
        {
            var frame = Frame(station);
            return frame.Front + frame.Outside * offset + Vector3.up * height;
        }

        float SolveSpan(Func<float, float> measure, float target, float high)
        {
            if (!(high > 0f && measure(high) > target))
                return float.NaN;
            float low = 0f;
            for (int iteration = 0; iteration < 21; iteration++)
            {
                float probe = (low + high) * .5f;
                if (measure(probe) < target)
                    low = probe;
                else
                    high = probe;
            }
            return (low + high) * .5f;
        }

        float CurveLength(float start, float stop, float offset)
        {
            const int samples = 64;
            float length = 0f;
            Vector3 previous = At(start, offset, 0f);
            for (int sample = 1; sample <= samples; sample++)
            {
                Vector3 next = At(Mathf.Lerp(start, stop, sample / (float)samples), offset, 0f);
                length += new Vector2(next.x - previous.x, next.z - previous.z).magnitude;
                previous = next;
            }
            return length;
        }

        void AddBay(DaytonaStandMesh mesh, float a, float b, bool upper, bool central)
        {
            Tier(a, b, 0f, lowerRear, 0f, 23, .435f, 0, false);
            Tier(a, b, middleFront, middleRear, 13.4f, 23, .455f, 1, central);
            if (upper)
                Tier(a, b, upperFront, depth - .8f, 27.2f, 20, .45f, 2, false);
            if (central)
                Tier(a, b, middleFront - extensionReach, middleFront, 13.4f - 4f * .41f, 4, .41f, 1, true,
                    lowerExtension: true);

            // Continuous decks, pocket concourses and recessed rear structure share bay endpoints.
            GroundWalk(mesh, a, b);
            Slab(mesh, a, b, -.23f, lowerRear + 2.5f, -.18f, -.85f, DaytonaStandFinish.Foundation);
            Slab(mesh, a, b, lowerRear - .02f, middleRear + .09f, 10.02f, 9.45f, DaytonaStandFinish.Concrete);
            Slab(mesh, a, b, middleRear - .02f, depth + .05f, 23.85f, 23.1f, DaytonaStandFinish.Concrete);

            float supports = upper ? 27.1f : 23.82f;
            Slab(mesh, a, b, depth - .88f, depth, supports, 1.05f, DaytonaStandFinish.Foundation);
            float midpoint = (a + b) * .5f;
            Pier(a + .46f, lowerRear - 2.7f, 10.1f, .88f);
            Pier(midpoint, lowerRear - 2.7f, 10.1f, 1.0f);
            Pier(a + .46f, middleRear - 3.1f, supports, 1.24f);
            Pier(midpoint, middleRear - 3.1f, supports, 1.24f);
            Pier(a + .46f, depth - 1.7f, supports, 1.35f);
            Pier(midpoint, depth - 1.7f, supports, 1.35f);
            Guard(mesh, a, b, depth - .30f, supports);

            void Pier(float s, float offset, float top, float width)
            {
                Vector3 location = At(s, offset, 0f);
                float footing = TerrainHeight(location) - location.y - .6f;
                Solid(mesh, s - width * .5f, s + width * .5f, offset - width * .5f,
                    offset + width * .5f, footing, top, DaytonaStandFinish.Foundation);
            }

            void Tier(float from, float to, float front, float back, float grade, int rows, float stepHeight,
                int level, bool centerSection, bool lowerExtension = false)
            {
                float tread = (back - front) / rows;
                if (!centerSection || lowerExtension)
                {
                    if (level == 0)
                        Guard(mesh, from + 1.02f, to - 1.02f, front - .14f, grade - .04f);
                    else
                        Guard(mesh, from, to, front - .14f, grade - .04f);
                }
                Slab(mesh, from, to, front - .17f, front, grade, grade - .65f, DaytonaStandFinish.Concrete);
                if (level > 0)
                {
                    // An exposed, silver-edged front beam gives the upper deck its small overhang.
                    Slab(mesh, from, to, front - .28f, front + .24f, grade - .08f, grade - .38f,
                        DaytonaStandFinish.Fascia);
                    Ribbon(mesh, from, to, front + .4f, grade - .64f, back, grade + (rows - 1) * stepHeight - .65f,
                        DaytonaStandFinish.Foundation, Facing.Down);
                }

                for (int row = 0; row < rows; row++)
                {
                    float d = front + row * tread;
                    float y = grade + row * stepHeight;
                    Ribbon(mesh, from, to, d, y, d + tread, y, DaytonaStandFinish.Concrete, Facing.Up);
                    Ribbon(mesh, from, to, d + tread, y, d + tread, y + stepHeight,
                        DaytonaStandFinish.Foundation, Facing.Track);
                    // Aisles remain entirely free of seat geometry. Their concrete treads follow the tier.
                    float seatStart = from + 1.02f;
                    float seatEnd = to - 1.02f;
                    if (level == 0)
                        SeatBand(seatStart, seatEnd, DaytonaStandFinish.MixedSeats, row);
                    else
                    {
                        int colorRow = lowerExtension ? -1 : row / 5;
                        float start = seatStart;
                        while (start < seatEnd - .0001f)
                        {
                            int tile = Mathf.FloorToInt((start - center) / checkerWidth + .0001f);
                            float stop = Mathf.Min(seatEnd, center + (tile + 1) * checkerWidth);
                            var finish = ((tile + colorRow) & 1) == 0 ? DaytonaStandFinish.WhiteSeats : DaytonaStandFinish.BlackSeats;
                            SeatBand(start, stop, finish, row);
                            start = stop;
                        }
                    }

                    void SeatBand(float start, float end, DaytonaStandFinish finish, int textureRow)
                    {
                        float v = (textureRow % rowsAcrossTexture) / (float)rowsAcrossTexture;
                        float unit = 1f / rowsAcrossTexture;
                        var u = (start / (seatPitch * seatsAcrossTexture), end / (seatPitch * seatsAcrossTexture));
                        Ribbon(mesh, start, end, d + .28f * tread, y + .18f, d + .76f * tread, y + .22f,
                            finish, Facing.Up, u, (v + .16f * unit, v + .49f * unit));
                        Ribbon(mesh, start, end, d + .76f * tread, y + .22f, d + .92f * tread, y + .64f,
                            finish, Facing.Track, u, (v + .47f * unit, v + .92f * unit));
                    }
                }
                float farHeight = grade + rows * stepHeight;
                if (!lowerExtension)
                {
                    if (level < 2)
                        Guard(mesh, from + 1.02f, to - 1.02f, back - .06f, farHeight);
                    else
                        Guard(mesh, from, to, back - .06f, farHeight);
                }
                StairRail(from + .72f, front, back, grade, farHeight - stepHeight);
                StairRail(to - .72f, front, back, grade, farHeight - stepHeight);

                void StairRail(float s, float near, float far, float low, float high)
                {
                    Vector3 aRail = At(s, near + .25f, low + .88f);
                    Vector3 bRail = At(s, far - .23f, high + .91f);
                    mesh.Beam(aRail, bRail, Frame(s).Forward, .042f, DaytonaStandFinish.Rail);
                    for (float fraction = .1f; fraction < .95f; fraction += .2f)
                    {
                        float offset = Mathf.Lerp(near + .25f, far - .23f, fraction);
                        float foot = low + Mathf.Floor(fraction * rows) * stepHeight;
                        mesh.Beam(At(s, offset, foot), Vector3.Lerp(aRail, bRail, fraction), Frame(s).Forward,
                            .035f, DaytonaStandFinish.Rail);
                    }
                }
            }
        }

        void GroundWalk(DaytonaStandMesh mesh, float a, float b)
        {
            const float near = -3.58f;
            const float far = -.24f;
            int segments = Mathf.CeilToInt((b - a) / 2.25f);
            for (int i = 0; i < segments; i++)
            {
                float from = Mathf.Lerp(a, b, i / (float)segments);
                float to = Mathf.Lerp(a, b, (i + 1f) / segments);
                Vector3 firstNear = WalkEdge(from, near), lastNear = WalkEdge(to, near);
                Vector3 lastFar = WalkEdge(to, far), firstFar = WalkEdge(from, far);
                float middle = (near + far) * .5f;
                Vector3 firstMiddle = WalkEdge(from, middle), lastMiddle = WalkEdge(to, middle);
                var outside = Frame(from).Outside;
                mesh.Face(firstNear, lastNear, lastMiddle, firstMiddle, Vector3.up, DaytonaStandFinish.Concrete,
                    from * .25f, to * .25f, 0f, (middle - near) * .25f);
                mesh.Face(firstMiddle, lastMiddle, lastFar, firstFar, Vector3.up, DaytonaStandFinish.Concrete,
                    from * .25f, to * .25f, (middle - near) * .25f, (far - near) * .25f);
                mesh.Face(firstNear, lastNear, lastNear - Vector3.up * .19f, firstNear - Vector3.up * .19f,
                    -outside, DaytonaStandFinish.Foundation);
                mesh.Face(firstFar, lastFar, lastFar - Vector3.up * .19f, firstFar - Vector3.up * .19f,
                    outside, DaytonaStandFinish.Foundation);
            }

            Vector3 WalkEdge(float station, float offset)
            {
                Vector3 edge = At(station, offset, 0f);
                edge.y = TerrainHeight(edge) + .09f;
                return edge;
            }
        }

        void BuildPressBox()
        {
            const float glassBottom = 29.6f;
            const float glassTop = 38.1f;
            const float roof = 39.65f;
            float rear = pressFront + pressDepth;
            const float foundation = 27.9f;
            int sections = Mathf.CeilToInt((pressEnd - pressStart) / 48f);
            for (int i = 0; i < sections; i++)
            {
                float a = Mathf.Lerp(pressStart, pressEnd, i / (float)sections);
                float b = Mathf.Lerp(pressStart, pressEnd, (i + 1f) / sections);
                var mesh = new DaytonaStandMesh { Origin = At((a + b) * .5f, pressFront, foundation) };
                Slab(mesh, a, b, pressFront, rear, glassBottom, foundation, DaytonaStandFinish.Fascia);
                Slab(mesh, a, b, pressFront, rear, roof, glassTop, DaytonaStandFinish.Fascia);
                Slab(mesh, a, b, rear - .5f, rear, glassTop, glassBottom, DaytonaStandFinish.Foundation);
                Ribbon(mesh, a, b, pressFront + .07f, glassBottom, pressFront + .07f, glassTop,
                    DaytonaStandFinish.Glass, Facing.Track);
                Solid(mesh, a + .43f, a + 1.74f, pressFront + .6f, pressFront + 3f,
                    22.8f, foundation + .1f, DaytonaStandFinish.Foundation);
                if (i == 0)
                    Solid(mesh, a, a + .34f, pressFront, rear, glassBottom, glassTop, DaytonaStandFinish.Fascia);
                if (i == sections - 1)
                    Solid(mesh, b - .34f, b, pressFront, rear, glassBottom, glassTop, DaytonaStandFinish.Fascia);
                int panes = Mathf.CeilToInt((b - a) / 2.85f);
                for (int window = 0; window < panes; window++)
                {
                    float station = Mathf.Lerp(a, b, window / (float)panes);
                    float postA = Mathf.Max(a, station - .038f);
                    Solid(mesh, postA, station + .038f, pressFront - .015f, pressFront + .09f,
                        glassBottom, glassTop, DaytonaStandFinish.WindowFrame);
                }
                for (int rail = 1; rail <= 2; rail++)
                {
                    float y = Mathf.Lerp(glassBottom, glassTop, rail / 3f);
                    Ribbon(mesh, a, b, pressFront + .045f, y - .035f, pressFront + .045f, y + .035f,
                        DaytonaStandFinish.WindowFrame, Facing.Track);
                }
                for (int column = 0; column < 4; column++)
                {
                    float s = Mathf.Lerp(a, b, (column + .5f) / 4f);
                    float offset = rear - 2.2f;
                    Vector3 footing = At(s, offset, 0f);
                    float low = TerrainHeight(footing) - footing.y - .6f;
                    Solid(mesh, s - .76f, s + .76f, offset - .65f, offset + .65f,
                        low, foundation + .2f, DaytonaStandFinish.Foundation);
                }
                Guard(mesh, a, b, rear - .45f, roof);
                BuildMesh($"Daytona press box section {i + 1}", mesh);
            }
        }

        void Guard(DaytonaStandMesh mesh, float a, float b, float offset, float y)
        {
            Slab(mesh, a, b, offset - .025f, offset + .025f, y + 1.08f, y + 1.025f, DaytonaStandFinish.Rail);
            Slab(mesh, a, b, offset - .019f, offset + .019f, y + .57f, y + .53f, DaytonaStandFinish.Rail);
            int count = Mathf.CeilToInt((b - a) / 1.55f);
            for (int i = 0; i < count; i++)
            {
                float s = Mathf.Lerp(a, b, (i + .5f) / count);
                Solid(mesh, s - .021f, s + .021f, offset - .021f, offset + .021f, y, y + 1.07f,
                    DaytonaStandFinish.Rail);
            }
        }

        void Slab(DaytonaStandMesh mesh, float a, float b, float near, float far, float high, float low,
            DaytonaStandFinish finish)
        {
            Ribbon(mesh, a, b, near, high, far, high, finish, Facing.Up);
            Ribbon(mesh, a, b, near, low, far, low, finish, Facing.Down);
            Ribbon(mesh, a, b, near, low, near, high, finish, Facing.Track);
            Ribbon(mesh, a, b, far, low, far, high, finish, Facing.Outside);
        }

        void Solid(DaytonaStandMesh mesh, float a, float b, float near, float far, float low, float high, DaytonaStandFinish finish)
        {
            Slab(mesh, a, b, near, far, high, low, finish);
            mesh.Face(At(a, near, low), At(a, far, low), At(a, far, high), At(a, near, high), -Frame(a).Forward, finish);
            mesh.Face(At(b, near, low), At(b, far, low), At(b, far, high), At(b, near, high), Frame(b).Forward, finish);
        }

        void Ribbon(DaytonaStandMesh mesh, float a, float b, float near, float y0, float far, float y1,
            DaytonaStandFinish finish, Facing facing, (float A, float B)? u = null, (float A, float B)? v = null)
        {
            if (b - a < .001f)
                return;
            int strips = Mathf.CeilToInt((b - a) / 3.5f);
            for (int ii = 0; ii < strips; ii++)
            {
                float t0 = ii / (float)strips;
                float t1 = (ii + 1f) / strips;
                float s0 = Mathf.Lerp(a, b, t0);
                float s1 = Mathf.Lerp(a, b, t1);
                var outside = Frame(s0).Outside;
                Vector3 normal = facing switch
                {
                    Facing.Track => -outside,
                    Facing.Outside => outside,
                    Facing.Up => Vector3.up,
                    _ => Vector3.down
                };
                float u0 = u.HasValue ? Mathf.Lerp(u.Value.A, u.Value.B, t0) : s0 * .25f;
                float u1 = u.HasValue ? Mathf.Lerp(u.Value.A, u.Value.B, t1) : s1 * .25f;
                float v0 = v?.A ?? (near + y0) * .25f;
                float v1 = v?.B ?? (far + y1) * .25f;
                mesh.Face(At(s0, near, y0), At(s1, near, y0), At(s1, far, y1), At(s0, far, y1), normal, finish,
                    u0, u1, v0, v1);
            }
        }

        void BuildMesh(string name, DaytonaStandMesh data)
        {
            Mesh mesh = data.Build(name, finishes, out var materialsForMesh);
            roadMeshes.Add(mesh);
            var part = CreateObject(name, root.transform);
            part.transform.localPosition = data.Origin;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = materialsForMesh;
        }

        Texture2D CreateSeatTexture(bool mixed)
        {
            const int tileSize = 8;
            int width = seatsAcrossTexture * tileSize;
            int height = rowsAcrossTexture * tileSize;
            var buffer = new Color32[width * height];
            var random = new System.Random(4501);
            var colors = new[]
            {
                new Color32(36, 102, 164, 255), new Color32(52, 143, 193, 255), new Color32(228, 72, 51, 255),
                new Color32(238, 167, 50, 255), new Color32(240, 212, 76, 255), new Color32(78, 137, 84, 255),
                new Color32(123, 97, 146, 255), new Color32(224, 224, 203, 255)
            };
            for (int row = 0; row < rowsAcrossTexture; row++)
            for (int seat = 0; seat < seatsAcrossTexture; seat++)
            {
                Color32 color = mixed ? colors[random.Next(colors.Length)] : new Color32(225, 227, 226, 255);
                for (int y = 0; y < tileSize; y++)
                for (int x = 0; x < tileSize; x++)
                {
                    float light = x == 0 || x == 7 ? .41f : x == 1 || y == 1 ? .69f : y >= 6 ? 1f : .89f;
                    buffer[(row * tileSize + y) * width + seat * tileSize + x] = new Color32(
                        (byte)(color.r * light), (byte)(color.g * light), (byte)(color.b * light), 255);
                }
            }
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = mixed ? "Daytona multicolor seat atlas" : "Daytona checkerboard seat atlas",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            texture.SetPixels32(buffer);
            texture.Apply(true, true);
            return texture;
        }
    }

    private enum Facing { Up, Down, Track, Outside }

    private sealed class DaytonaStandMesh
    {
        public Vector3 Origin;
        private readonly List<Vector3> vertices = new();
        private readonly List<Vector2> uv = new();
        private readonly List<int>[] faces = new List<int>[(int)DaytonaStandFinish.BlackSeats + 1];

        public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, DaytonaStandFinish finish,
            float u0 = 0f, float u1 = 1f, float v0 = 0f, float v1 = 1f)
        {
            int first = vertices.Count;
            vertices.Add(a - Origin);
            vertices.Add(b - Origin);
            vertices.Add(c - Origin);
            vertices.Add(d - Origin);
            uv.Add(new Vector2(u0, v0));
            uv.Add(new Vector2(u1, v0));
            uv.Add(new Vector2(u1, v1));
            uv.Add(new Vector2(u0, v1));
            var face = faces[(int)finish] ??= new List<int>();
            bool reverse = Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f;
            face.Add(first);
            face.Add(first + (reverse ? 2 : 1));
            face.Add(first + (reverse ? 1 : 2));
            face.Add(first);
            face.Add(first + (reverse ? 3 : 2));
            face.Add(first + (reverse ? 2 : 3));
        }

        public void Beam(Vector3 start, Vector3 end, Vector3 side, float width, DaytonaStandFinish finish)
        {
            Vector3 rise = Vector3.Cross(end - start, side).normalized;
            Vector3 x = side * (width * .5f);
            Vector3 y = rise * (width * .5f);
            Face(start - x - y, end - x - y, end - x + y, start - x + y, -side, finish);
            Face(start + x - y, end + x - y, end + x + y, start + x + y, side, finish);
            Face(start - x - y, end - x - y, end + x - y, start + x - y, -rise, finish);
            Face(start - x + y, end - x + y, end + x + y, start + x + y, rise, finish);
        }

        public Mesh Build(string name, Material[] finishes, out Material[] materialOrder)
        {
            var used = new List<Material>();
            var mesh = new Mesh
            {
                name = name,
                indexFormat = vertices.Count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            for (int i = 0; i < faces.Length; i++)
                if (faces[i] != null)
                    used.Add(finishes[i]);
            mesh.subMeshCount = used.Count;
            int submesh = 0;
            foreach (var triangles in faces)
                if (triangles != null)
                    mesh.SetTriangles(triangles, submesh++, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            materialOrder = used.ToArray();
            return mesh;
        }
    }
}
