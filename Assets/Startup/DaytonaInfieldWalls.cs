using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class DaytonaInfieldWallLayout
    {
        public float thicknessMetres;
        public float heightMetres;
        public DaytonaInfieldWallRun[] runs;
    }

    [Serializable]
    private sealed class DaytonaInfieldWallRun
    {
        public string name;
        public bool catchFence;
        public float fenceStartInsetMetres;
        public float fenceEndInsetMetres;
        public Vector2[] points;
        public float[] faceGrades;
    }

    private void AddDaytonaInfieldWalls(IndianapolisTerrainGrid terrain)
    {
        var asset = Resources.Load<TextAsset>("Startup/DaytonaGisInfieldWalls");
        if (asset == null)
            throw new InvalidOperationException("Daytona GIS is missing its infield wall layout.");

        var layout = JsonUtility.FromJson<DaytonaInfieldWallLayout>(asset.text);
        if (layout?.runs == null || layout.runs.Length == 0 ||
            !(layout.thicknessMetres > 0f) || !(layout.heightMetres > 0f))
            throw new InvalidOperationException("Daytona GIS has an invalid infield wall layout.");

        const float footingDepth = .32f;
        const float minimumFenceInset = .75f;
        float half = layout.thicknessMetres * .5f;
        var concrete = MakeMaterial(new Color32(190, 190, 181, 255));
        concrete.SetFloat("_Smoothness", .14f);
        var steel = MakeMaterial(new Color32(95, 104, 111, 255));
        foreach (var run in layout.runs)
        {
            if (string.IsNullOrWhiteSpace(run.name) || run.points == null || run.points.Length < 2)
                throw new InvalidOperationException("Daytona GIS has an incomplete infield wall run.");
            if (run.faceGrades != null && run.faceGrades.Length != 0 && run.faceGrades.Length != run.points.Length)
                throw new InvalidOperationException($"Daytona infield wall {run.name} has mismatched grade controls.");
            bool preservesCap = run.faceGrades?.Length == run.points.Length;

            var centerline = Array.ConvertAll(run.points, p => customLayout.ToTrackSpace(new Vector3(p.x, 0f, p.y)));
            var edge = new Vector3[centerline.Length];
            var solid = new Vector3[edge.Length];
            var footing = new float[edge.Length];
            for (int i = 0; i < edge.Length; i++)
            {
                Vector3 before = centerline[Mathf.Max(0, i - 1)];
                Vector3 after = centerline[Mathf.Min(edge.Length - 1, i + 1)];
                Vector3 tangent = after - before;
                tangent.y = 0f;
                if (tangent.sqrMagnitude < .000001f)
                    throw new InvalidOperationException($"Daytona infield wall {run.name} has a repeated point.");
                solid[i] = Vector3.Cross(Vector3.up, tangent).normalized * customLayout.InsideSign;

                Vector3 center = centerline[i];
                Vector3 front = center - solid[i] * half;
                Vector3 back = center + solid[i] * half;
                float frontGrade = GradeAt(front);
                float centerGrade = GradeAt(center);
                float backGrade = GradeAt(back);
                // Keep the cap and fence on their existing grade when runoff
                // changes the shoulder. The footing still reaches the new bed.
                front.y = preservesCap ? run.faceGrades[i] : frontGrade;
                edge[i] = front;
                footing[i] = Mathf.Min(frontGrade, Mathf.Min(centerGrade, backGrade)) - footingDepth;
            }
            AddIndianapolisWall($"Infield perimeter wall {run.name}", concrete, edge, solid,
                layout.thicknessMetres, -footingDepth, layout.heightMetres, false, footing: footing);

            if (!run.catchFence)
                continue;

            var stations = new float[edge.Length];
            for (int i = 1; i < edge.Length; i++)
                stations[i] = stations[i - 1] + Vector3.Distance(edge[i - 1], edge[i]);
            float start = Mathf.Max(minimumFenceInset, run.fenceStartInsetMetres);
            float end = stations[^1] - Mathf.Max(minimumFenceInset, run.fenceEndInsetMetres);
            if (end - start < .25f)
                continue;

            int first = 0;
            int last = stations.Length - 1;
            while (stations[first + 1] <= start)
                first++;
            while (stations[last - 1] >= end)
                last--;

            var fence = new (Vector3 Edge, Vector3 Outside, Vector3 Up)[last - first + 1];
            for (int i = first + 1; i < last; i++)
                fence[i - first] = (edge[i], solid[i], Vector3.up);
            fence[0] = At(first, first + 1, start);
            fence[^1] = At(last - 1, last, end);
            AddDaytonaCatchFence(fence, layout.heightMetres, customLayout.InsideSign, steel,
                loop: false, capOffset: half, meshName: $"Daytona infield catch fence {run.name}");

            (Vector3 Edge, Vector3 Outside, Vector3 Up) At(int a, int b, float station)
            {
                float blend = (station - stations[a]) / (stations[b] - stations[a]);
                return (Vector3.Lerp(edge[a], edge[b], blend),
                    Vector3.Lerp(solid[a], solid[b], blend).normalized, Vector3.up);
            }
        }

        float GradeAt(Vector3 point)
        {
            Vector3 source = customLayout.ToSourceSpace(point);
            return terrain.FinishedSurfaceHeightAt(source.x, source.z);
        }
    }
}
