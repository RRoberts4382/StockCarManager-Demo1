using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private void AddTalladegaInfieldBuildings(Transform parent, TalladegaInfieldBuilding[] buildings,
        Func<Vector2, Vector3> place, Func<Vector3, float> sampleGround)
    {
        if (buildings == null || buildings.Length == 0)
            return;

        // Keep the finishes in the same order as GarageSurface.
        var finishes = new[]
        {
            MakeMaterial(new Color32(224, 221, 208, 255)),
            MakeMaterial(new Color32(199, 196, 181, 255)),
            MakeMaterial(new Color32(157, 154, 145, 255)),
            MakeMaterial(new Color32(180, 184, 182, 255)),
            MakeMaterial(new Color32(205, 207, 200, 255)),
            MakeMaterial(new Color32(68, 75, 78, 255)),
            MakeMaterial(new Color32(170, 178, 181, 255)),
            MakeMaterial(new Color32(53, 76, 91, 255)),
            MakeMaterial(new Color32(191, 200, 204, 255)),
            MakeMaterial(new Color32(220, 174, 47, 255))
        };
        finishes[(int)GarageSurface.Trim].SetFloat("_Metallic", .40f);
        finishes[(int)GarageSurface.Roof].SetFloat("_Metallic", .25f);
        finishes[(int)GarageSurface.Glass].SetFloat("_Smoothness", .50f);
        var supportFinishes = new[]
        {
            finishes[(int)GarageSurface.Concrete], finishes[(int)GarageSurface.Roof],
            finishes[(int)GarageSurface.Foundation], finishes[(int)GarageSurface.Glass],
            finishes[(int)GarageSurface.Trim]
        };
        Vector3 towardPit = place(Vector2.zero) - place(Vector2.up);
        towardPit.y = 0f;
        towardPit.Normalize();

        foreach (var building in buildings)
        {
            Vector2[] ring = building?.outline;
            if (ring == null || ring.Length < 3)
                continue;
            int count = ring.Length - (ring[0] == ring[ring.Length - 1] ? 1 : 0);
            if (count < 3)
                continue;
            var points = new Vector3[count];
            Vector3 center = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                points[i] = place(ring[i]);
                points[i].y = 0f;
                center += points[i];
            }
            center /= count;
            float bottom = sampleGround(center);
            float grade = bottom;
            foreach (var point in points)
            {
                float height = sampleGround(point);
                bottom = Mathf.Min(bottom, height);
                grade = Mathf.Max(grade, height);
            }

            if (building.kind is "club" or "service")
            {
                AddTalladegaSupportBuilding(parent, building, points, towardPit, bottom, grade, supportFinishes);
                continue;
            }

            Vector3 front;
            if (building.kind == "pavilion")
            {
                if (building.openEnds?.Length != 4)
                    continue;
                front = place((building.openEnds[0] + building.openEnds[1]) * .5f) -
                    place((building.openEnds[2] + building.openEnds[3]) * .5f);
                front.y = 0f;
            }
            else
            {
                Vector3 side = Vector3.zero;
                for (int i = 0; i < count; i++)
                {
                    Vector3 edge = points[(i + 1) % count] - points[i];
                    if (edge.sqrMagnitude > side.sqrMagnitude)
                        side = edge;
                }
                front = Vector3.Cross(side, Vector3.up);
            }
            if (front.sqrMagnitude < .001f)
                continue;
            if (Vector3.Dot(front, towardPit) < 0f)
                front = -front;
            Quaternion rotation = Quaternion.LookRotation(front, Vector3.up);
            Quaternion inverse = Quaternion.Inverse(rotation);
            Vector3 min = Vector3.zero;
            Vector3 max = Vector3.zero;
            foreach (var point in points)
            {
                Vector3 local = inverse * (point - center);
                min = Vector3.Min(min, local);
                max = Vector3.Max(max, local);
            }
            center += rotation * ((min + max) * .5f);
            center.y = grade;
            float halfWidth = (max.x - min.x) * .5f;
            float halfDepth = (max.z - min.z) * .5f;
            if (halfWidth < 2f || halfDepth < 2f)
                continue;

            var root = CreateObject(building.name, parent);
            root.transform.SetLocalPositionAndRotation(center, rotation);
            var model = new GarageBuildingMesh();
            float baseY = bottom - grade - .16f;
            if (building.kind == "pavilion")
                BuildPavilion(root.transform, model, halfWidth, halfDepth, baseY);
            else
                BuildGarage(model, building.name, halfWidth, halfDepth, baseY);
            Mesh mesh = model.Finish(building.name);
            roadMeshes.Add(mesh);
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            root.AddComponent<MeshRenderer>().sharedMaterials = finishes;
        }

        static void BuildGarage(GarageBuildingMesh model, string name, float w, float d, float bottom)
        {
            const float eave = 4.65f;
            const float wall = .32f;
            model.Box(-w, bottom, -d, w, eave, -d + wall, GarageSurface.Concrete);
            model.Box(-w, bottom, -d + wall, -w + wall, eave, d, GarageSurface.Concrete);
            model.Box(w - wall, bottom, -d + wall, w, eave, d, GarageSurface.Concrete);
            model.Box(-w, bottom, -d, w, .04f, d, GarageSurface.Foundation);
            model.Box(-w - .17f, eave, -d - .17f, w + .17f, eave + .29f, d + .17f, GarageSurface.Roof);
            model.Box(-w, eave - .22f, d - .045f, w, eave, d + .055f, GarageSurface.Trim);
            int bays = name.StartsWith("Celebration Plaza", StringComparison.OrdinalIgnoreCase)
                ? 11 : Mathf.Clamp(Mathf.RoundToInt((2f * w - 2f) / 5.3f), 1, 36);
            const float margin = .85f;
            float pitch = (2f * (w - margin)) / bays;
            Front(-w, bottom, -w + margin, eave, -wall, 0f, GarageSurface.Concrete);
            Front(w - margin, bottom, w, eave, -wall, 0f, GarageSurface.Concrete);
            Front(-w + margin, 3.52f, w - margin, eave, -wall, 0f, GarageSurface.Concrete);
            for (int i = 0; i < bays; i++)
            {
                float left = -w + margin + i * pitch;
                float right = left + pitch;
                float center = (left + right) * .5f;
                float doorHalf = Mathf.Min(4.25f, pitch - .64f) * .5f;
                float a = center - doorHalf;
                float b = center + doorHalf;
                Front(left, bottom, a, 3.52f, -wall, 0f, GarageSurface.Concrete);
                Front(b, bottom, right, 3.52f, -wall, 0f, GarageSurface.Concrete);
                Front(a, bottom, b, .05f, -wall, -.12f, GarageSurface.Foundation);
                Front(a, .05f, b, 3.52f, -.20f, -.15f, GarageSurface.DarkMetal);
                Front(a + .075f, .08f, b - .075f, 3.43f, -.15f, -.10f, GarageSurface.Door);
                for (float rib = .28f; rib < 3.43f; rib += .24f)
                    Front(a + .085f, rib, b - .085f, rib + .017f, -.10f, -.083f, GarageSurface.DoorRib);
                Front(a - .13f, -.04f, a, .61f, .004f, .12f, GarageSurface.Bollard);
            }

            void Front(float a, float y0, float b, float y1, float z0, float z1, GarageSurface finish) =>
                model.Box(a, y0, d + z0, b, y1, d + z1, finish);
        }

        void BuildPavilion(Transform root, GarageBuildingMesh model, float w, float d, float bottom)
        {
            // The garage wings flank a clear open-air hall. Both ends of the hall stay open.
            float hall = w * .55f;
            const float wingEave = 4.85f;
            const float hallEave = 8f;
            const float ridge = 10.6f;
            foreach (float side in new[] { -1f, 1f })
            {
                float a = Mathf.Min(side * hall, side * w);
                float b = Mathf.Max(side * hall, side * w);
                model.Box(a, bottom, -d, b, wingEave, d, GarageSurface.Concrete);
                model.Box(a, wingEave, -d, b, wingEave + .23f, d, GarageSurface.Roof);
                int panels = Mathf.Max(2, Mathf.FloorToInt(2f * d / 7.0f));
                float face = side * hall;
                for (int i = 0; i < panels; i++)
                {
                    float z = Mathf.Lerp(-d, d, (i + .5f) / panels);
                    float inner = face - side * .07f;
                    float left = Mathf.Min(face, inner), right = Mathf.Max(face, inner);
                    model.Box(left, .10f, z - 2.25f, right, 3.55f, z + 2.25f, GarageSurface.DarkMetal);
                    left = Mathf.Min(inner, inner - side * .05f);
                    right = Mathf.Max(inner, inner - side * .05f);
                    model.Box(left, .15f, z - 2.12f, right, 3.42f, z + 2.12f, GarageSurface.Door);
                }
                int posts = Mathf.Max(2, Mathf.CeilToInt(2f * d / 9f));
                for (int i = 0; i <= posts; i++)
                {
                    float z = Mathf.Lerp(-d + .31f, d - .31f, i / (float)posts);
                    model.Box(face - .22f, bottom, z - .22f, face + .22f, hallEave, z + .22f, GarageSurface.Trim);
                }

                var eavePoint = new Vector3(side * (hall + .35f), hallEave, 0f);
                var ridgePoint = new Vector3(0f, ridge, 0f);
                Vector3 slope = eavePoint - ridgePoint;
                var roof = Box("Corrugated hall roof", root, (eavePoint + ridgePoint) * .5f,
                    new Vector3(slope.magnitude, .24f, 2f * d + .52f), finishes[(int)GarageSurface.Roof]);
                roof.transform.localRotation = Quaternion.FromToRotation(Vector3.right, side * slope);
            }
            model.Box(-.145f, ridge - .09f, -d - .27f, .145f, ridge + .15f, d + .27f, GarageSurface.Trim);
        }
    }

    private void AddTalladegaSupportBuilding(Transform parent, TalladegaInfieldBuilding building,
        Vector3[] points, Vector3 towardPit, float bottom, float grade, Material[] finishes)
    {
        bool club = building.kind == "club";
        float height = club ? 7.35f : 4.30f;
        float roofBottom = grade + height;
        float roofTop = roofBottom + .27f;
        var outline = Array.ConvertAll(points, p => new Vector2(p.x, p.z));
        double signedArea = 0.0;
        for (int i = 0; i < outline.Length; i++)
        {
            Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
            signedArea += (double)a.x * b.y - (double)b.x * a.y;
        }
        if (signedArea < 0.0)
            Array.Reverse(outline);
        var roofTriangles = TriangulateIndianapolisOutline(outline);
        if (roofTriangles.Count == 0)
            return;

        var model = new IndianapolisSceneryMesh();
        foreach (var point in outline)
            model.Add(new Vector3(point.x, roofTop, point.y));
        foreach (var (a, b, c) in roofTriangles)
            model.Triangle(a, c, b, 1);
        for (int i = 0; i < outline.Length; i++)
        {
            var a = new Vector3(outline[i].x, 0f, outline[i].y);
            var b = new Vector3(outline[(i + 1) % outline.Length].x, 0f, outline[(i + 1) % outline.Length].y);
            Facade(a, b, bottom - .16f, grade + .21f, 2);
            Facade(a, b, grade + .21f, roofBottom, 0);
            Facade(a, b, roofBottom, roofTop, 1);

            Vector3 span = b - a;
            float length = span.magnitude;
            Vector3 normal = Vector3.Cross(Vector3.up, span).normalized;
            if (length < 3f || (!club && Vector3.Dot(normal, towardPit) < .3f))
                continue;
            int panels = Mathf.CeilToInt(length / (club ? 3.15f : 4f));
            Vector3 facadeA = a + normal * .034f, facadeB = b + normal * .034f;
            for (int panel = 0; panel < panels; panel++)
            {
                Vector3 start = Vector3.Lerp(facadeA, facadeB, (panel + .08f) / panels);
                Vector3 end = Vector3.Lerp(facadeA, facadeB, (panel + .92f) / panels);
                Facade(start, end, grade + (club ? 3.76f : 1.16f),
                    grade + (club ? 6.42f : 2.54f), 3);
            }
            if (club)
                Facade(facadeA, facadeB, grade + 3.51f, grade + 3.76f, 4);
        }

        var mesh = new Mesh { name = building.name };
        mesh.SetVertices(model.vertices);
        mesh.subMeshCount = finishes.Length;
        for (int i = 0; i < finishes.Length; i++)
            mesh.SetTriangles(model.triangles[i], i, false);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        roadMeshes.Add(mesh);
        var root = CreateObject(building.name, parent);
        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        root.AddComponent<MeshRenderer>().sharedMaterials = finishes;

        void Facade(Vector3 a, Vector3 b, float low, float high, int material) =>
            model.Quad(a + Vector3.up * low, a + Vector3.up * high,
                b + Vector3.up * high, b + Vector3.up * low, material);
    }
}
