using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    // Henrico's 2026 orthophoto on the same 1,100-pixel digitizing grid as build_layout.py.
    private const float RichmondFoundationMetresPerPixel = 900f / 1100f;
    private const float RichmondHardstandElevation = LevelOvalGroundElevation + .012f;

    private void AddRichmondGisBuildings(Material pavement)
    {
        Material concrete = MakeMaterial(new Color32(158, 154, 143, 255));
        AddRichmondGisHardstand("Richmond garage and FanGrounds hardstand", concrete, new[]
        {
            new Vector2(568, 424), new Vector2(603, 409), new Vector2(872, 342), new Vector2(875, 334),
            new Vector2(881, 278), new Vector2(890, 259), new Vector2(916, 266), new Vector2(936, 282),
            new Vector2(952, 298), new Vector2(964, 318), new Vector2(963, 341), new Vector2(954, 354),
            new Vector2(938, 369), new Vector2(924, 391), new Vector2(902, 408), new Vector2(864, 427),
            new Vector2(655, 479), new Vector2(586, 489), new Vector2(571, 476)
        });
        AddRichmondGisHardstand("Richmond team parking hardstand", pavement, new[]
        {
            new Vector2(550, 399), new Vector2(552, 331), new Vector2(602, 314), new Vector2(817, 261),
            new Vector2(855, 255), new Vector2(869, 267), new Vector2(870, 293), new Vector2(857, 321),
            new Vector2(811, 337), new Vector2(607, 388), new Vector2(570, 398)
        });
        AddRichmondGisHardstand("Richmond utility hardstand", pavement, new[]
        {
            new Vector2(518, 356), new Vector2(540, 350), new Vector2(548, 378), new Vector2(526, 384)
        });

        Material wall = MakeMaterial(new Color32(160, 153, 139, 255));
        Material roof = MakeMaterial(new Color32(206, 210, 208, 255));
        Material redRoof = MakeMaterial(new Color32(117, 77, 70, 255));
        Material panel = MakeMaterial(new Color32(80, 87, 92, 255));
        Material glass = MakeMaterial(new Color32(46, 64, 77, 255));
        var garageFinishes = new[] { wall, roof, concrete, glass, panel };
        var shelterFinishes = new[] { wall, redRoof, concrete, glass, panel };

        AddRichmondGisBuilding("Richmond garage and Victory Lane complex", RichmondGarageRoof, 5.5f,
            garageFinishes, garage: true);
        AddRichmondGisBuilding("Richmond Media Center", RichmondMediaCenterRoof, 4.5f, garageFinishes);
        AddRichmondGisBuilding("Richmond FanGrounds west building", RichmondFanGroundsWestRoof, 3.35f, shelterFinishes);
        AddRichmondGisBuilding("Richmond FanGrounds central building", RichmondFanGroundsCentralRoof, 3.35f, shelterFinishes);
        AddRichmondGisBuilding("Richmond FanGrounds east building", RichmondFanGroundsEastRoof, 3.35f, shelterFinishes);
        AddRichmondGisBuilding("Richmond FanGrounds corner building", RichmondFanGroundsCornerRoof, 3.35f, shelterFinishes);
        AddRichmondGisBuilding("Richmond infield pavilion", RichmondInfieldPavilionRoof, 3.7f, shelterFinishes);
        AddRichmondGisBuilding("Richmond infield utility building", RichmondInfieldUtilityRoof, 3.8f, garageFinishes);
    }

    private void AddRichmondGisHardstand(string name, Material pavement, Vector2[] footprint)
    {
        Vector2[] outline = RichmondGisFoundationOutline(footprint);
        var vertices = Array.ConvertAll(outline, point => new Vector3(point.x, RichmondHardstandElevation, point.y));
        var triangles = new List<int>();
        foreach (var (a, b, c) in TriangulateIndianapolisOutline(outline))
            AddIndianapolisPavingFace(vertices, triangles, a, b, c);
        AddRoadMesh(name, pavement, vertices, triangles.ToArray(), castShadows: false);
    }

    private void AddRichmondGisBuilding(string name, Vector2[] footprint, float height, Material[] finishes,
        bool garage = false)
    {
        const float slabTop = RichmondHardstandElevation + .18f;
        const float roofDepth = .25f;
        float eave = slabTop + height;
        Vector2[] outline = RichmondGisFoundationOutline(footprint);
        var model = new IndianapolisSceneryMesh();
        foreach (var point in outline)
            model.Add(new Vector3(point.x, eave + roofDepth, point.y));
        foreach (var (a, b, c) in TriangulateIndianapolisOutline(outline))
            model.Triangle(a, c, b, 1);

        for (int i = 0; i < outline.Length; i++)
        {
            var a = new Vector3(outline[i].x, 0f, outline[i].y);
            var next = outline[(i + 1) % outline.Length];
            var b = new Vector3(next.x, 0f, next.y);
            Facade(a, b, LevelOvalGroundElevation - .06f, slabTop, 2);
            Facade(a, b, slabTop, eave, 0);
            Facade(a, b, eave, eave + roofDepth, 1);

            Vector3 span = b - a;
            float length = span.magnitude;
            if (length < 3.5f)
                continue;

            Vector3 outward = Vector3.Cross(Vector3.up, span).normalized;
            int garageDoors = garage ? RichmondGarageDoorsOnFace(i) : 0;
            int bays = garageDoors > 0 ? garageDoors : Mathf.Max(1, Mathf.FloorToInt(length / 3.8f));
            Vector3 offset = outward * .04f;
            for (int bay = 0; bay < bays; bay++)
            {
                Vector3 start = Vector3.Lerp(a, b, (bay + .14f) / bays) + offset;
                Vector3 end = Vector3.Lerp(a, b, (bay + .86f) / bays) + offset;
                if (garageDoors > 0)
                {
                    Vector3 middle = (start + end) * .5f;
                    Vector3 halfDoor = span.normalized * Mathf.Min(2.15f, length * .36f / bays);
                    Facade(middle - halfDoor, middle + halfDoor, slabTop + .04f, slabTop + 3.2f, 4);
                    Facade(middle - halfDoor + offset, middle + halfDoor + offset, slabTop + 2.83f, slabTop + 3.04f, 3);
                }
                else if (bay == bays / 2 && length >= 8f)
                {
                    Vector3 mid = (start + end) * .5f;
                    Vector3 halfDoor = span.normalized * .62f;
                    Facade(mid - halfDoor, mid + halfDoor, slabTop + .04f, slabTop + 2.23f, 4);
                }
                else
                    Facade(start, end, slabTop + 1.04f, slabTop + 2.38f, 3);
            }
        }

        var mesh = new Mesh { name = name };
        mesh.SetVertices(model.vertices);
        mesh.subMeshCount = finishes.Length;
        for (int i = 0; i < finishes.Length; i++)
            mesh.SetTriangles(model.triangles[i], i, false);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        roadMeshes.Add(mesh);
        GameObject building = CreateObject(name, transform);
        building.AddComponent<MeshFilter>().sharedMesh = mesh;
        building.AddComponent<MeshRenderer>().sharedMaterials = finishes;

        void Facade(Vector3 a, Vector3 b, float bottom, float top, int material) =>
            model.Quad(a + Vector3.up * bottom, a + Vector3.up * top,
                b + Vector3.up * top, b + Vector3.up * bottom, material);
    }

    // Face indices follow the counterclockwise garage outline. The two long sides have 20 bays each.
    private static int RichmondGarageDoorsOnFace(int face) => face switch
    {
        2 => 20,
        4 => 5,
        6 or 18 => 1,
        8 or 10 or 14 or 16 or 22 => 2,
        12 => 3,
        _ => 0
    };

    private Vector2[] RichmondGisFoundationOutline(Vector2[] footprint)
    {
        var outline = new Vector2[footprint.Length];
        for (int i = 0; i < footprint.Length; i++)
        {
            Vector2 point = footprint[i];
            Vector3 world = customLayout.ToTrackSpace(new Vector3(
                (point.x - 716f) * RichmondFoundationMetresPerPixel, 0f,
                (390f - point.y) * RichmondFoundationMetresPerPixel));
            outline[i] = new Vector2(world.x, world.z);
        }

        double winding = 0.0;
        for (int i = 0; i < outline.Length; i++)
        {
            Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
            winding += (double)a.x * b.y - (double)b.x * a.y;
        }
        if (winding < 0.0)
            Array.Reverse(outline);
        return outline;
    }

    // Henrico County Building Footprints in the same orthophoto digitizing grid.
    private static readonly Vector2[] RichmondGarageRoof =
    {
        // County footprint OBJECTID 133443.
        new Vector2(903.64f, 275.53f), new Vector2(902.62f, 282.48f),
        new Vector2(914.04f, 284.16f), new Vector2(909.02f, 318.25f),
        new Vector2(904.95f, 317.65f), new Vector2(904.69f, 319.42f),
        new Vector2(900.79f, 318.85f), new Vector2(901.06f, 317.04f),
        new Vector2(897.64f, 316.54f), new Vector2(895.38f, 331.87f),
        new Vector2(896.46f, 332.03f), new Vector2(896.29f, 333.15f),
        new Vector2(895.18f, 332.98f), new Vector2(895.09f, 333.60f),
        new Vector2(896.12f, 333.75f), new Vector2(895.90f, 335.27f),
        new Vector2(895.14f, 335.16f), new Vector2(893.94f, 343.31f),
        new Vector2(894.94f, 343.45f), new Vector2(894.13f, 349.09f),
        new Vector2(891.60f, 351.86f), new Vector2(894.70f, 354.83f),
        new Vector2(885.55f, 364.58f), new Vector2(882.49f, 361.74f),
        new Vector2(881.04f, 363.36f), new Vector2(882.49f, 364.80f),
        new Vector2(880.38f, 366.93f), new Vector2(879.03f, 365.59f),
        new Vector2(878.93f, 365.70f), new Vector2(873.26f, 366.82f),
        new Vector2(874.15f, 370.49f), new Vector2(860.15f, 373.89f),
        new Vector2(859.01f, 369.16f), new Vector2(846.95f, 372.09f),
        new Vector2(850.07f, 384.95f), new Vector2(837.01f, 388.12f),
        new Vector2(837.96f, 392.00f), new Vector2(811.01f, 398.54f),
        new Vector2(806.91f, 381.63f), new Vector2(781.73f, 387.74f),
        new Vector2(784.41f, 398.79f), new Vector2(744.36f, 408.51f),
        new Vector2(741.71f, 397.58f), new Vector2(716.66f, 403.66f),
        new Vector2(720.72f, 420.42f), new Vector2(693.73f, 426.97f),
        new Vector2(692.77f, 423.02f), new Vector2(679.90f, 426.14f),
        new Vector2(676.79f, 413.35f), new Vector2(611.08f, 429.30f),
        new Vector2(606.75f, 411.44f), new Vector2(868.64f, 347.94f),
        new Vector2(875.44f, 340.80f), new Vector2(885.44f, 272.85f),
    };

    private static readonly Vector2[] RichmondMediaCenterRoof =
    {
        // County footprint OBJECTID 131479.
        new Vector2(665.24f, 451.43f), new Vector2(639.10f, 457.78f),
        new Vector2(640.30f, 462.72f), new Vector2(587.66f, 475.50f),
        new Vector2(585.78f, 467.73f), new Vector2(584.78f, 467.97f),
        new Vector2(584.47f, 466.69f), new Vector2(585.37f, 466.47f),
        new Vector2(585.08f, 465.25f), new Vector2(584.35f, 465.43f),
        new Vector2(583.91f, 463.63f), new Vector2(584.63f, 463.46f),
        new Vector2(582.49f, 454.64f), new Vector2(581.92f, 454.78f),
        new Vector2(581.59f, 453.45f), new Vector2(580.95f, 453.60f),
        new Vector2(580.67f, 452.44f), new Vector2(581.80f, 452.17f),
        new Vector2(579.85f, 444.15f), new Vector2(654.40f, 426.05f),
        new Vector2(654.42f, 426.12f), new Vector2(658.84f, 425.05f),
    };

    private static readonly Vector2[] RichmondFanGroundsWestRoof =
    {
        // County footprint OBJECTID 131367.
        new Vector2(725.73f, 443.35f), new Vector2(686.64f, 452.62f),
        new Vector2(684.82f, 444.92f), new Vector2(723.91f, 435.65f),
    };

    private static readonly Vector2[] RichmondFanGroundsCentralRoof =
    {
        // County footprint OBJECTID 131573.
        new Vector2(784.28f, 428.84f), new Vector2(751.70f, 436.77f),
        new Vector2(749.89f, 429.35f), new Vector2(782.47f, 421.43f),
    };

    private static readonly Vector2[] RichmondFanGroundsEastRoof =
    {
        // County footprint OBJECTID 131799.
        new Vector2(849.47f, 412.90f), new Vector2(816.77f, 421.01f),
        new Vector2(814.95f, 413.66f), new Vector2(847.65f, 405.55f),
    };

    private static readonly Vector2[] RichmondFanGroundsCornerRoof =
    {
        // County footprint OBJECTID 132073.
        new Vector2(875.98f, 395.07f), new Vector2(878.51f, 394.44f),
        new Vector2(878.95f, 396.20f), new Vector2(881.89f, 395.48f),
        new Vector2(883.27f, 401.09f), new Vector2(881.06f, 401.64f),
        new Vector2(882.22f, 406.34f), new Vector2(868.62f, 409.68f),
        new Vector2(863.18f, 387.52f), new Vector2(873.50f, 384.99f),
    };

    private static readonly Vector2[] RichmondInfieldPavilionRoof =
    {
        // County footprint OBJECTID 133042.
        new Vector2(957.17f, 308.34f), new Vector2(952.17f, 341.36f),
        new Vector2(944.29f, 340.17f), new Vector2(944.20f, 340.79f),
        new Vector2(931.02f, 338.79f), new Vector2(932.16f, 331.26f),
        new Vector2(945.47f, 333.28f), new Vector2(949.42f, 307.17f),
    };

    private static readonly Vector2[] RichmondInfieldUtilityRoof =
    {
        // County footprint OBJECTID 132300.
        new Vector2(543.22f, 375.23f), new Vector2(530.26f, 378.98f),
        new Vector2(527.47f, 369.33f), new Vector2(525.62f, 369.87f),
        new Vector2(524.53f, 366.12f), new Vector2(526.39f, 365.59f),
        new Vector2(525.08f, 361.06f), new Vector2(523.44f, 361.54f),
        new Vector2(522.71f, 359.02f), new Vector2(524.46f, 358.51f),
        new Vector2(524.27f, 357.86f), new Vector2(537.12f, 354.15f),
    };
}
