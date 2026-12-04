using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const float RichmondBaseLevelWalkwayWidth = 2.4384f;
    private const float RichmondWalkwayWidthScale = .5f;
    private const float RichmondOutsideWallFooting = .35f;
    private const int RichmondWalkwayGradeStrips = 8;

    private void AddRichmondGisGrandstands(Material grass)
    {
        // Front and back offsets are plan-view traces from the Henrico County orthophoto.
        // Unwrap at Turn 4. The gap around 1.169 is the Turn 1 pedestrian portal.
        var concrete = MakeMaterial(new Color32(163, 161, 152, 255));
        var walkway = MakeMaterial(new Color32(181, 177, 164, 255));
        var aluminum = MakeMaterial(new Color32(167, 173, 176, 255));
        var glass = MakeMaterial(new Color32(53, 75, 84, 255));
        var cladding = MakeMaterial(new Color32(126, 133, 135, 255));

        var partyDeck = new RichmondStandPlan(5.18f, new[]
        {
            new RichmondStandOffset(.843f, 15f, 33f), new RichmondStandOffset(.865f, 11f, 31f),
            new RichmondStandOffset(.884f, 10f, 29f)
        });

        var main = new RichmondStandPlan(3.86f, new[]
        {
            new RichmondStandOffset(.898f, 15f, 43f), new RichmondStandOffset(.961f, 11.5f, 50f),
            new RichmondStandOffset(1.035f, 9f, 50f), new RichmondStandOffset(1.098f, 11f, 57f),
            new RichmondStandOffset(1.139f, 16f, 64f), new RichmondStandOffset(1.160f, 15f, 60f)
        });

        var east = new RichmondStandPlan(5.74f, new[]
        {
            new RichmondStandOffset(1.178f, 17f, 57f), new RichmondStandOffset(1.229f, 9f, 53f),
            new RichmondStandOffset(1.268f, 6f, 53f), new RichmondStandOffset(1.301f, 16f, 56f),
            new RichmondStandOffset(1.333f, 24f, 56f), new RichmondStandOffset(1.358f, 22f, 57f),
            new RichmondStandOffset(1.369f, 19f, 58f)
        });

        // The outside track edge falls toward the backstretch. Give that end its own level pad.
        var dogwoodEnd = new RichmondStandPlan(3.15f, new[]
        {
            new RichmondStandOffset(1.386f, 14f, 59f), new RichmondStandOffset(1.404f, 14f, 61f),
            new RichmondStandOffset(1.431f, 17f, 64f)
        });

        var plans = new[] { partyDeck, main, east, dogwoodEnd };
        AddRichmondGradedExterior(grass, plans);
        AddStand("Turn 4 party deck", partyDeck, 12, .36f);
        AddStand("Capital and Commonwealth", main, 24, .44f);
        AddStandBuilding("Richmond frontstretch press box", main, .956f, 1.053f, 11f, 5.4f, 24 * .44f);
        AddStandBuilding("Richmond Commonwealth suites", main, 1.109f, 1.156f, 12f, 6.3f, 24 * .44f);
        AddStand("Veranda and Dogwood", east, 25, .43f);
        AddRichmondStandWalkway("Richmond Dogwood access walkway", walkway,
            RichmondGrandstandSections(east.End, dogwoodEnd.Start, (fraction, edge, outward) =>
            {
                var (offsets, elevation) = GetRichmondExteriorPad(Mathf.Repeat(fraction, 1f), edge.y, plans);
                return new RichmondStandSection(edge, outward, offsets, elevation);
            }));
        AddStand("Dogwood backstretch end", dogwoodEnd, 25, .43f);

        void AddStand(string name, RichmondStandPlan plan, int rows, float rise)
        {
            var sections = RichmondGrandstandSections(plan, plan.Start, plan.End);
            AddRichmondStandWalkway($"Richmond {name} concrete walkway", walkway, sections);

            var front = new Vector3[sections.Length];
            var back = new Vector3[sections.Length];
            var vertices = new List<Vector3>();
            var treads = new List<int>();
            var risers = new List<int>();

            // Sweep the foundation and seating cross sections around the local wall.
            for (int row = 0; row < rows; row++)
            {
                int index = vertices.Count;
                for (int i = 0; i < sections.Length; i++)
                {
                    var section = sections[i];
                    float depth = section.Back - section.Front;
                    float leading = section.Front + row / (float)rows * depth;
                    float trailing = section.Front + (row + 1f) / rows * depth;
                    float bottom = plan.Elevation + row * rise;
                    vertices.Add(section.At(leading, bottom));
                    vertices.Add(section.At(leading, bottom + rise));
                    vertices.Add(section.At(trailing, bottom + rise));
                    if (i == 0)
                        continue;
                    int previous = index + (i - 1) * 3;
                    int current = previous + 3;
                    AddIndianapolisPavingFace(vertices, treads, previous + 1, current + 1, previous + 2);
                    AddIndianapolisPavingFace(vertices, treads, previous + 2, current + 1, current + 2);
                    AddRichmondStandQuad(vertices, risers, previous, current, current + 1, previous + 1, -section.Outward);
                }

                AddEndCap(index, sections[0].Edge - sections[1].Edge);
                AddEndCap(index + (sections.Length - 1) * 3, sections[^1].Edge - sections[^2].Edge);
            }

            for (int i = 0; i < sections.Length; i++)
            {
                var section = sections[i];
                front[i] = section.At(section.Front, plan.Elevation);
                back[i] = section.At(section.Back, plan.Elevation);
                vertices.Add(back[i]);
                vertices.Add(back[i] + Vector3.up * (rows * rise));
                if (i > 0)
                {
                    int last = vertices.Count - 1;
                    AddRichmondStandQuad(vertices, risers, last - 3, last - 1, last, last - 2, section.Outward);
                }
            }
            AddIndianapolisStrip($"Richmond {name} level foundation", concrete, front, back, loop: false);
            var meshVertices = vertices.ToArray();
            AddRoadMesh($"Richmond {name} grandstand seating", aluminum, meshVertices, treads.ToArray());
            AddRoadMesh($"Richmond {name} grandstand structure", concrete, meshVertices, risers.ToArray());
            void AddEndCap(int index, Vector3 outward)
            {
                Vector3 near = vertices[index + 1];
                Vector3 far = vertices[index + 2];
                near.y = far.y = plan.Elevation;
                int baseIndex = vertices.Count;
                vertices.Add(near);
                vertices.Add(far);
                AddRichmondStandQuad(vertices, risers, baseIndex, index + 1, index + 2, baseIndex + 1,
                    outward);
            }
        }

        void AddStandBuilding(string name, RichmondStandPlan plan, float start, float end,
            float depth, float height, float lowerRoof)
        {
            var sections = RichmondGrandstandSections(plan, start, end);
            var front = new Vector3[sections.Length];
            var outside = new Vector3[sections.Length];
            for (int i = 0; i < sections.Length; i++)
            {
                var section = sections[i];
                front[i] = section.At(section.Back - depth - .30f, plan.Elevation + lowerRoof);
                outside[i] = section.Outward;
            }

            AddIndianapolisWall($"{name} wall and glazing", glass, front, outside, depth,
                -lowerRoof, height, loop: false);
            for (int i = 0; i < front.Length; i++)
                front[i] -= outside[i] * .10f;
            AddIndianapolisWall($"{name} roof", cladding, front, outside, depth + .20f,
                height - .04f, height + .32f, loop: false);
            AddIndianapolisWall($"{name} fascia", cladding, front, outside, depth + .20f,
                -.03f, .63f, loop: false);
        }
    }

    private readonly struct RichmondStandOffset
    {
        internal readonly float Fraction;
        internal readonly float Front;
        internal readonly float Back;

        internal RichmondStandOffset(float fraction, float front, float back)
        {
            Fraction = fraction;
            Front = front;
            Back = back;
        }
    }

    private readonly struct RichmondStandPlan
    {
        internal readonly float Elevation;
        private readonly RichmondStandOffset[] offsets;

        internal float Start => offsets[0].Fraction;
        internal float End => offsets[^1].Fraction;

        internal RichmondStandPlan(float elevation, RichmondStandOffset[] offsets)
        {
            Elevation = elevation;
            this.offsets = offsets;
        }

        internal Vector2 OffsetsAt(float fraction)
        {
            int i = 0;
            while (i + 1 < offsets.Length - 1 && fraction > offsets[i + 1].Fraction)
                i++;
            var a = offsets[i];
            var b = offsets[i + 1];
            float t = Mathf.InverseLerp(a.Fraction, b.Fraction, fraction);
            return new Vector2(Mathf.Lerp(a.Front, b.Front, t), Mathf.Lerp(a.Back, b.Back, t));
        }
    }

    private readonly struct RichmondStandSection
    {
        internal readonly Vector3 Edge;
        internal readonly Vector3 Outward;
        internal readonly float LevelStart;
        internal readonly float Front;
        internal readonly float Back;
        internal readonly float Elevation;

        internal RichmondStandSection(Vector3 edge, Vector3 outward, Vector2 offsets, float elevation)
        {
            Edge = edge;
            Outward = outward;
            Elevation = elevation;
            const float fullWidthGrade = .12f;
            float gradeRun = 1.5f * Mathf.Abs(edge.y - elevation) / fullWidthGrade;
            float fullWidthFront = Mathf.Max(offsets.x,
                RichmondOutsideWallFooting + gradeRun + RichmondBaseLevelWalkwayWidth);

            // Scale the full paved approach and its level strip while preserving the rear footprint.
            Front = Mathf.Lerp(RichmondOutsideWallFooting, fullWidthFront, RichmondWalkwayWidthScale);
            LevelStart = Front - RichmondBaseLevelWalkwayWidth * RichmondWalkwayWidthScale;
            Back = Mathf.Max(offsets.y, fullWidthFront + 3f);
        }

        internal Vector3 WalkwayGradePoint(int column)
        {
            float t = column / (float)RichmondWalkwayGradeStrips;
            return At(Mathf.Lerp(RichmondOutsideWallFooting, LevelStart, t), Mathf.SmoothStep(Edge.y, Elevation, t));
        }

        internal Vector3 At(float offset, float height)
        {
            Vector3 point = Edge + Outward * offset;
            point.y = height;
            return point;
        }
    }

    private RichmondStandSection[] RichmondGrandstandSections(RichmondStandPlan plan, float start, float end) =>
        RichmondGrandstandSections(start, end, (fraction, edge, outward) =>
            new RichmondStandSection(edge, outward, plan.OffsetsAt(fraction), plan.Elevation));

    private RichmondStandSection[] RichmondGrandstandSections(float start, float end,
        System.Func<float, Vector3, Vector3, RichmondStandSection> sectionAt)
    {
        var sections = new List<RichmondStandSection>();
        AddSection(start);
        for (int lap = Mathf.FloorToInt(start); lap <= Mathf.FloorToInt(end); lap++)
        {
            for (int i = 0; i < customLayout.Samples; i++)
            {
                float fraction = customLayout.SampleDistance(i) / lapLength + lap;
                if (fraction > start && fraction < end)
                    AddSection(fraction);
            }
        }
        AddSection(end);
        return sections.ToArray();

        void AddSection(float fraction)
        {
            Vector3 edge = IndianapolisOuterEdge(Mathf.Repeat(fraction, 1f) * lapLength, out var outward);
            sections.Add(sectionAt(fraction, edge, outward));
        }
    }

    private void AddRichmondGradedExterior(Material grass, RichmondStandPlan[] plans)
    {
        const int rearStrips = 18;
        const int stride = 3 + RichmondWalkwayGradeStrips + rearStrips;
        const float gradeUnderlay = .008f;
        const float rearSetback = 4f;
        const float maximumRearGrade = .09f;
        float exterior = LevelOvalGroundElevation - RichmondGisGrassSurfaceClearance;
        var stations = new SortedSet<float>();
        for (int i = 0; i < customLayout.Samples; i++)
            stations.Add(customLayout.SampleDistance(i) / lapLength);
        foreach (var plan in plans)
        {
            stations.Add(Mathf.Repeat(plan.Start, 1f));
            stations.Add(Mathf.Repeat(plan.End, 1f));
        }

        var vertices = new Vector3[stations.Count * stride];
        var triangles = new List<int>(stations.Count * (stride - 1) * 6);
        int row = 0;
        foreach (float fraction in stations)
        {
            Vector3 edge = IndianapolisOuterEdge(fraction * lapLength, out var outward);
            var (offsets, elevation) = GetRichmondExteriorPad(fraction, edge.y, plans);
            var section = new RichmondStandSection(edge, outward, offsets, elevation);
            int first = row * stride;
            vertices[first] = edge - Vector3.up * gradeUnderlay;
            for (int i = 0; i <= RichmondWalkwayGradeStrips; i++)
                vertices[first + 1 + i] = section.WalkwayGradePoint(i) - Vector3.up * gradeUnderlay;

            float rear = section.Back + rearSetback;
            float level = elevation - gradeUnderlay;
            float fall = Mathf.Max(18f, 1.5f * Mathf.Abs(level - exterior) / maximumRearGrade);
            for (int i = 0; i <= rearStrips; i++)
            {
                float t = i / (float)rearStrips;
                vertices[first + 2 + RichmondWalkwayGradeStrips + i] =
                    section.At(rear + fall * t, Mathf.SmoothStep(level, exterior, t));
            }
            row++;
        }

        for (row = 0; row < stations.Count; row++)
        {
            int first = row * stride;
            int next = (row + 1) % stations.Count * stride;
            for (int column = 0; column < stride - 1; column++)
            {
                int a = first + column;
                int b = next + column;
                AddIndianapolisPavingFace(vertices, triangles, a, b, a + 1);
                AddIndianapolisPavingFace(vertices, triangles, a + 1, b, b + 1);
            }
        }
        AddRoadMesh("Richmond graded exterior", grass, vertices, triangles.ToArray());
    }

    private (Vector2 Offsets, float Elevation) GetRichmondExteriorPad(float fraction, float edgeHeight,
        RichmondStandPlan[] plans)
    {
        if (fraction < plans[0].Start)
            fraction += 1f;
        for (int i = 0; i < plans.Length; i++)
        {
            var plan = plans[i];
            if (fraction <= plan.End)
                return (plan.OffsetsAt(fraction), plan.Elevation);

            bool wraps = i == plans.Length - 1;
            var next = plans[(i + 1) % plans.Length];
            float nextStart = next.Start + (wraps ? 1f : 0f);
            if (fraction < nextStart || wraps)
            {
                const float transitionMetres = 36f;
                float transition = Mathf.Min(transitionMetres / lapLength, (nextStart - plan.End) * .5f);
                if (nextStart - plan.End <= 2f * transition)
                {
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(plan.End, nextStart, fraction));
                    return (Vector2.Lerp(plan.OffsetsAt(plan.End), next.OffsetsAt(next.Start), t),
                        Mathf.Lerp(plan.Elevation, next.Elevation, t));
                }

                var naturalOffsets = new Vector2(6f, 9f);
                if (fraction < plan.End + transition)
                {
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(plan.End, plan.End + transition, fraction));
                    return (Vector2.Lerp(plan.OffsetsAt(plan.End), naturalOffsets, t), Mathf.Lerp(plan.Elevation, edgeHeight, t));
                }
                float approach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(nextStart - transition, nextStart, fraction));
                return (Vector2.Lerp(naturalOffsets, next.OffsetsAt(next.Start), approach),
                    Mathf.Lerp(edgeHeight, next.Elevation, approach));
            }
        }
        return (new Vector2(6f, 9f), edgeHeight);
    }

    private void AddRichmondStandWalkway(string name, Material concrete, RichmondStandSection[] sections)
    {
        const float surfaceLift = .02f;
        const int stride = RichmondWalkwayGradeStrips + 2;
        var vertices = new Vector3[sections.Length * stride];
        var triangles = new List<int>((sections.Length - 1) * (stride - 1) * 6);
        for (int i = 0; i < sections.Length; i++)
        {
            var section = sections[i];
            for (int j = 0; j <= RichmondWalkwayGradeStrips; j++)
                vertices[i * stride + j] = section.WalkwayGradePoint(j) + Vector3.up * surfaceLift;
            vertices[i * stride + stride - 1] = section.At(section.Front + .035f,
                section.Elevation + surfaceLift);
            if (i == 0)
                continue;
            for (int j = 0; j < stride - 1; j++)
            {
                int a = (i - 1) * stride + j;
                int b = a + stride;
                AddIndianapolisPavingFace(vertices, triangles, a, b, a + 1);
                AddIndianapolisPavingFace(vertices, triangles, a + 1, b, b + 1);
            }
        }
        AddRoadMesh(name, concrete, vertices, triangles.ToArray());
    }

    private static void AddRichmondStandQuad(List<Vector3> vertices, List<int> triangles, int a, int b, int c, int d,
        Vector3 normal)
    {
        bool flip = Vector3.Dot(Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]), normal) < 0f;
        triangles.Add(a);
        triangles.Add(flip ? c : b);
        triangles.Add(flip ? b : c);
        triangles.Add(a);
        triangles.Add(flip ? d : c);
        triangles.Add(flip ? c : d);
    }
}
