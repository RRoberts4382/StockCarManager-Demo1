using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class DaytonaRoadCourseBarrierLayout
    {
        public DaytonaRoadCourseBarrierRun[] runs;
    }

    [Serializable]
    private sealed class DaytonaRoadCourseBarrierRun
    {
        public string name;
        public Vector2 start;
        public Vector2 end;
    }

    private const float DaytonaJerseyHalfBase = .3048f;

    // Cross-section from the base through the 3-inch toe and 13-inch break.
    private static readonly Vector2[] DaytonaJerseyProfile =
    {
        new(-DaytonaJerseyHalfBase, -.06f), new(DaytonaJerseyHalfBase, -.06f),
        new(DaytonaJerseyHalfBase, .0762f), new(.1269f, .3302f), new(.0762f, .8128f),
        new(-.0762f, .8128f), new(-.1269f, .3302f), new(-DaytonaJerseyHalfBase, .0762f)
    };

    private void AddDaytonaRoadCourseBarriers(IndianapolisTerrainGrid terrain)
    {
        var text = Resources.Load<TextAsset>("Startup/DaytonaGisRoadCourseBarriers");
        if (text == null)
            throw new InvalidOperationException("Daytona GIS is missing its oval road-course closures.");

        var layout = JsonUtility.FromJson<DaytonaRoadCourseBarrierLayout>(text.text);
        if (layout?.runs == null || layout.runs.Length == 0)
            throw new InvalidOperationException("Daytona GIS has an invalid road-course closure layout.");

        const float maximumSectionLength = 3.5f;
        const float jointWidth = .025f;
        var concrete = MakeMaterial(new Color32(192, 187, 177, 255));
        concrete.SetFloat("_Smoothness", .14f);
        var faces = BuildDaytonaJerseyFaces();
        foreach (var run in layout.runs)
        {
            Vector3 start = customLayout.ToTrackSpace(new Vector3(run.start.x, 0f, run.start.y));
            Vector3 end = customLayout.ToTrackSpace(new Vector3(run.end.x, 0f, run.end.y));
            Vector3 span = end - start;
            float length = span.magnitude;
            if (string.IsNullOrWhiteSpace(run.name) || !(length > jointWidth))
                throw new InvalidOperationException("Daytona GIS has an incomplete road-course closure.");

            Vector3 along = span / length;
            Vector3 across = Vector3.Cross(Vector3.up, along);
            int count = Mathf.CeilToInt(length / maximumSectionLength);
            float sectionLength = length / count;
            for (int i = 0; i < count; i++)
            {
                float begin = sectionLength * i + (i == 0 ? 0f : jointWidth * .5f);
                float finish = sectionLength * (i + 1) - (i == count - 1 ? 0f : jointWidth * .5f);
                Vector3 front = start + along * begin;
                Vector3 back = start + along * finish;
                var vertices = new Vector3[DaytonaJerseyProfile.Length * 2];
                WriteProfile(front, 0);
                WriteProfile(back, DaytonaJerseyProfile.Length);
                AddRoadMesh($"Infield perimeter wall Daytona Jersey {run.name} {i + 1:00}",
                    concrete, vertices, faces);

                void WriteProfile(Vector3 center, int index)
                {
                    float left = GradeAt(center - across * DaytonaJerseyHalfBase);
                    float right = GradeAt(center + across * DaytonaJerseyHalfBase);
                    for (int j = 0; j < DaytonaJerseyProfile.Length; j++)
                    {
                        Vector2 point = DaytonaJerseyProfile[j];
                        Vector3 vertex = center + across * point.x;
                        float acrossFraction = .5f + point.x / (DaytonaJerseyHalfBase * 2f);
                        vertex.y = Mathf.Lerp(left, right, acrossFraction) + point.y;
                        vertices[index + j] = vertex;
                    }
                }
            }
        }

        float GradeAt(Vector3 point)
        {
            Vector3 source = customLayout.ToSourceSpace(point);
            return terrain.FinishedSurfaceHeightAt(source.x, source.z);
        }
    }

    private static int[] BuildDaytonaJerseyFaces()
    {
        int sides = DaytonaJerseyProfile.Length;
        var faces = new int[sides * 6 + (sides - 2) * 6];
        int next = 0;
        for (int i = 0; i < sides; i++)
        {
            int edge = (i + 1) % sides;
            Triangle(i, edge, sides + edge);
            Triangle(i, sides + edge, sides + i);
        }
        // Fill the two caps by cross-section tier so the bevel follows the profile.
        int lowLeft = 0;
        int lowRight = 1;
        for (int tier = 0; tier < 3; tier++)
        {
            int highLeft = sides - 1 - tier;
            int highRight = tier + 2;
            Triangle(lowLeft, highLeft, highRight);
            Triangle(lowLeft, highRight, lowRight);
            Triangle(sides + lowLeft, sides + highRight, sides + highLeft);
            Triangle(sides + lowLeft, sides + lowRight, sides + highRight);
            lowLeft = highLeft;
            lowRight = highRight;
        }
        return faces;

        void Triangle(int a, int b, int c)
        {
            faces[next++] = a;
            faces[next++] = b;
            faces[next++] = c;
        }
    }
}
