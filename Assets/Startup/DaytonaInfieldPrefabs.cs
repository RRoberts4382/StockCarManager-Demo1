using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string DaytonaSharedGarage = "IndianapolisModularGarage";
    private const string DaytonaSharedShed = "IndianapolisUtilityBuilding";

    private void AddDaytonaInfieldPrefabs(IndianapolisTerrainGrid terrain, DaytonaInfieldBuildingSite[] sites)
    {
        if (!Array.Exists(sites, site => site.kind is "garage" or "shed"))
            return;

        var source = Resources.Load<TextAsset>("Startup/IndianapolisRacewayScenery");
        var layout = source == null ? null : JsonUtility.FromJson<IndianapolisSceneryLayout>(source.text);
        if (layout?.modelFinishes == null)
        {
            Debug.LogWarning("Daytona infield prefabs could not load their shared building finishes.", this);
            return;
        }

        var finishes = new Dictionary<string, IndianapolisBuildingFinish>(StringComparer.Ordinal);
        foreach (var finish in layout.modelFinishes)
        {
            switch (finish.name)
            {
                case "IRP_Garage_Siding_Warm_Zinc":
                case "IRP_Utility_Sage_enamel_siding":
                    finish.color = new Color32(232, 226, 209, 255);
                    break;
                case "IRP_Garage_Wainscot_and_Trim_Oxide_Green":
                case "IRP_Utility_Dark_green_enamel_door":
                    finish.color = new Color32(129, 133, 135, 255);
                    break;
                case "IRP_Garage_Roofing_Charcoal_Standing_Seam":
                case "IRP_Utility_Weathered_charcoal_roofing":
                    finish.color = new Color32(99, 104, 109, 255);
                    break;
            }
            finishes.Add(finish.name, finish);
        }
        var palette = new Dictionary<string, Material>(StringComparer.Ordinal);
        var boundsByResource = new Dictionary<string, Bounds>(StringComparer.Ordinal);
        var venue = CreateObject("Daytona shared infield buildings", transform).transform;
        Material footingPaint = null;
        foreach (var site in sites)
        {
            if (site.kind is not ("garage" or "shed"))
                continue;

            string resource = site.kind == "garage" ? DaytonaSharedGarage : DaytonaSharedShed;
            if (!boundsByResource.TryGetValue(resource, out Bounds bounds))
            {
                bounds = DaytonaPrefabBounds(resource);
                boundsByResource.Add(resource, bounds);
            }
            if (bounds.size.x <= 0f || bounds.size.z <= 0f || bounds.max.y <= 0f)
                continue;

            var building = CreateObject(site.name, venue).transform;
            float heading = site.headingDegrees * Mathf.Deg2Rad;
            var facing = new Vector2(Mathf.Sin(heading), Mathf.Cos(heading));
            var right = new Vector2(facing.y, -facing.x);
            // Repeat the original bays across a long frontage. Limit shed width
            // scaling so its doors and glazing still read at building scale.
            const float maximumShedWidthScale = 2.25f;
            bool garage = site.kind == "garage";
            int modules = garage
                ? Mathf.Max(1, Mathf.RoundToInt(site.lengthMetres / bounds.size.x))
                : Mathf.CeilToInt(site.lengthMetres / (bounds.size.x * maximumShedWidthScale));
            float width = site.lengthMetres / modules;
            var horizontalScale = new Vector2(width / bounds.size.x, site.depthMetres / bounds.size.z);
            float verticalScale = site.heightMetres > 0f ? site.heightMetres / bounds.max.y : 1f;
            float low = float.PositiveInfinity;
            float high = float.NegativeInfinity;
            int columns = Mathf.Max(1, Mathf.CeilToInt(site.lengthMetres / 4f));
            int rows = Mathf.Max(1, Mathf.CeilToInt(site.depthMetres / 4f));
            for (int col = 0; col <= columns; col++)
            {
                for (int row = 0; row <= rows; row++)
                {
                    Vector2 point = At((col / (float)columns - .5f) * site.lengthMetres,
                        (row / (float)rows - .5f) * site.depthMetres);
                    float grade = terrain.FinishedSurfaceHeightAt(point.x, point.y);
                    low = Mathf.Min(low, grade);
                    high = Mathf.Max(high, grade);
                }
            }
            float elevation = high + .006f;
            for (int i = 0; i < modules; i++)
            {
                Vector2 anchor = At((i + .5f) * width - site.lengthMetres * .5f - bounds.center.x * horizontalScale.x,
                    -bounds.center.z * horizontalScale.y);
                int nextChild = building.childCount;
                string label = garage ? "Garage module" : "Shed module";
                string name = modules == 1 ? "Shared building model" : $"{label} {i + 1:00}";
                if (!AddTrackBuildingModel(resource, name, building, new Vector3(anchor.x, elevation, anchor.y),
                    facing, horizontalScale, finishes, palette))
                    break;
                var instance = building.GetChild(nextChild);
                var scale = instance.localScale;
                scale.y = verticalScale;
                instance.localScale = scale;
            }

            // Cover the terrain step under any exposed edge where the stock slab
            // does not reach the local grade. The skirt fits inside the roof bounds.
            const float footingInset = .07f;
            float foundationTop = elevation + bounds.min.y * verticalScale + .02f;
            if (building.childCount == modules && foundationTop > low + .015f)
            {
                footingPaint ??= MakeMaterial(new Color32(162, 160, 154, 255));
                float halfWidth = site.lengthMetres * .5f - footingInset;
                float halfDepth = site.depthMetres * .5f - footingInset;
                Vector2[] corners = { At(-halfWidth, -halfDepth), At(halfWidth, -halfDepth),
                    At(halfWidth, halfDepth), At(-halfWidth, halfDepth) };
                var outline = Array.ConvertAll(corners,
                    corner => customLayout.ToTrackSpace(new Vector3(corner.x, foundationTop, corner.y)));
                AddSpecialtyGarageFoundation(site.name + " footing", footingPaint, outline, low - .05f);
            }

            Vector2 At(float across, float depth) => site.center + right * across + facing * depth;
        }
    }

    private Bounds DaytonaPrefabBounds(string resource)
    {
        var asset = Resources.Load<GameObject>("Startup/" + resource);
        if (asset != null)
        {
            Transform root = asset.transform;
            var nodes = root.GetComponentsInChildren<Transform>(true);
            var footing = Array.Find(nodes, node => node.name == "Building Footing");
            var facade = Array.Find(nodes, node => node.name == "Building Facade");
            var up = Array.Find(nodes, node => node.name == "Building Up");
            if (footing != null && facade != null && up != null)
            {
                Vector3 origin = root.InverseTransformPoint(footing.position);
                Vector3 front = root.InverseTransformPoint(facade.position) - origin;
                Vector3 vertical = root.InverseTransformPoint(up.position) - origin;
                float unit = front.magnitude;
                if (unit > .0001f && Mathf.Abs(vertical.magnitude - unit) <= unit * .01f &&
                    Mathf.Abs(Vector3.Dot(front.normalized, vertical.normalized)) <= .01f)
                {
                    Quaternion orientation = Quaternion.Inverse(Quaternion.LookRotation(front, vertical));
                    Vector3 minimum = Vector3.one * float.PositiveInfinity;
                    Vector3 maximum = Vector3.one * float.NegativeInfinity;
                    foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        Matrix4x4 toRoot = root.worldToLocalMatrix * renderer.localToWorldMatrix;
                        Bounds local = renderer.localBounds;
                        for (int corner = 0; corner < 8; corner++)
                        {
                            Vector3 point = new Vector3(
                                (corner & 1) == 0 ? local.min.x : local.max.x,
                                (corner & 2) == 0 ? local.min.y : local.max.y,
                                (corner & 4) == 0 ? local.min.z : local.max.z);
                            point = orientation * (toRoot.MultiplyPoint3x4(point) - origin) / unit;
                            minimum = Vector3.Min(minimum, point);
                            maximum = Vector3.Max(maximum, point);
                        }
                    }
                    if (minimum.x < maximum.x && minimum.y < maximum.y && minimum.z < maximum.z)
                        return new Bounds((minimum + maximum) * .5f, maximum - minimum);
                }
            }
        }
        Debug.LogWarning($"Daytona infield prefab {resource} is missing usable placement geometry.", this);
        return default;
    }
}
