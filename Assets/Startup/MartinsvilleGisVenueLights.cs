using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public sealed partial class TrackPreview
{
    private const string MartinsvilleGisVenueLightingResource = "Startup/MartinsvilleGisVenueLights";
    private const string MartinsvilleP6ReflectorName = "P6 optical reflectors";
    private const uint MartinsvillePitLightingLayers = IowaRaceLightingLayer | IowaPitLightingLayer;
    private static readonly int MartinsvilleP6EmissionColor = Shader.PropertyToID("_EmissionColor");
    private Material martinsvilleP6Reflectors;

    [Serializable]
    private sealed class MartinsvilleP6LightPlan
    {
        public int trackId;
        public MartinsvilleP6Pole[] poles;
    }

    [Serializable]
    private sealed class MartinsvilleP6Pole
    {
        public string id;
        public MartinsvilleP6Head[] heads;
    }

    [Serializable]
    private sealed class MartinsvilleP6Head
    {
        public int row, column;
        public string lightingGroup;
        public Vector3 origin, target;
        public float[] sourceAimSectorDegrees;
    }

    private void AddMartinsvilleGisVenueLights(Transform venueDetailsRoot)
    {
        var asset = Resources.Load<TextAsset>(MartinsvilleGisVenueLightingResource);
        if (asset == null)
            return;

        var plan = JsonUtility.FromJson<MartinsvilleP6LightPlan>(asset.text);
        if (plan?.trackId != MartinsvilleGisPrototypeTrackId || plan.poles is not { Length: 18 } ||
            plan.poles.Any(pole => pole == null || string.IsNullOrWhiteSpace(pole.id) ||
                pole.heads is not { Length: 15 } || !pole.heads.All(ValidMartinsvilleP6Head) ||
                pole.heads.Select(head => (head.row, head.column)).Distinct().Count() != 15) ||
            plan.poles.Select(pole => pole.id).Distinct().Count() != 18)
        {
            Debug.LogError("Martinsville GIS requires the approved aiming plan for all 18 Techline P6 poles.", this);
            return;
        }

        var root = CreateObject("Martinsville P6 emitters", transform).transform;
        foreach (var pole in plan.poles)
        {
            // Keep the original rows and directional fans independent, especially the opposing infield fans.
            var beams = pole.heads.GroupBy(head => (head.row, head.lightingGroup,
                head.sourceAimSectorDegrees[0], head.sourceAimSectorDegrees[1]));
            int index = 0;
            foreach (var beam in beams)
                AddMartinsvilleP6Beam(root, pole.id, ++index, beam.Key.lightingGroup, beam.ToArray());
        }

        martinsvilleP6Reflectors = venueDetailsRoot.GetComponentsInChildren<Renderer>(true)
            .SelectMany(renderer => renderer.sharedMaterials)
            .FirstOrDefault(material => material != null && material.name == MartinsvilleP6ReflectorName &&
                material.HasProperty(MartinsvilleP6EmissionColor));
        if (martinsvilleP6Reflectors == null)
            Debug.LogWarning("Martinsville GIS could not bind the P6 optical reflectors for the night session.", this);

        ApplyIowaNightLighting(TrackSkyIsNight);
    }

    private static bool ValidMartinsvilleP6Head(MartinsvilleP6Head head) =>
        head != null && head.row is >= 1 and <= 3 && head.column is >= 1 and <= 5 &&
        head.lightingGroup is "track" or "pit" && head.sourceAimSectorDegrees is { Length: 2 } &&
        (head.target - head.origin).sqrMagnitude > 1f;

    private void AddMartinsvilleP6Beam(Transform root, string pole, int index, string kind, MartinsvilleP6Head[] heads)
    {
        var placements = heads.Select(head => (Origin: customLayout.ToTrackSpace(head.origin),
            Target: customLayout.ToTrackSpace(head.target))).ToArray();
        Vector3 source = Vector3.zero;
        Vector3 direction = Vector3.zero;
        foreach (var placement in placements)
        {
            source += placement.Origin;
            direction += (placement.Target - placement.Origin).normalized;
        }
        source /= placements.Length;
        direction.Normalize();

        float halfSpread = 0f;
        float furthest = 0f;
        float totalDistanceSquared = 0f;
        foreach (var placement in placements)
        {
            Vector3 aim = placement.Target - source;
            halfSpread = Mathf.Max(halfSpread, Vector3.Angle(direction, aim),
                Vector3.Angle(direction, placement.Target - placement.Origin));
            furthest = Mathf.Max(furthest, aim.magnitude);
            totalDistanceSquared += aim.sqrMagnitude;
        }

        GameObject emitter = CreateObject($"Martinsville P6 {pole} {kind} beam {index:00}", root);
        emitter.transform.SetLocalPositionAndRotation(source, Quaternion.LookRotation(direction));
        var light = emitter.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = new Color32(234, 242, 255, 255);
        light.shadows = LightShadows.None;
        // Each cone includes all head targets in its row and reaches beyond them for overlap.
        light.range = 1.45f * furthest + 7f;
        light.spotAngle = Mathf.Max(40f, 2f * halfSpread + 20f);
        light.innerSpotAngle = Mathf.Clamp(2f * halfSpread + 4f, 26f, light.spotAngle - 8f);
        // Calibrate intensity per head and aim distance for the dark asphalt.
        bool racing = kind == "track";
        light.intensity = (racing ? 1050f : 1400f) * totalDistanceSquared / (5f * 29f * 29f);
        RegisterIowaVenueLight(light, racing);
        if (!racing)
            light.GetUniversalAdditionalLightData().renderingLayers = IowaPitLightingLayer;
    }

    private void SetMartinsvilleVenueLightLenses(bool night)
    {
        if (martinsvilleP6Reflectors == null)
            return;

        martinsvilleP6Reflectors.SetColor(MartinsvilleP6EmissionColor,
            night ? new Color(.82f, .90f, 1f) * 3.5f : Color.black);
        if (night)
            martinsvilleP6Reflectors.EnableKeyword("_EMISSION");
        else
            martinsvilleP6Reflectors.DisableKeyword("_EMISSION");
    }

    private uint MartinsvilleLightingZone(Renderer renderer)
    {
        string name = renderer.name;
        // Light both sides of the pavement joins, including the asphalt fill
        // exposed beside the apron and connectors.
        if (name is "Racing surface" or "Apron asphalt" or "Pit road" or "Pit road asphalt" or
            "Pit entrance" or "Pit entrance asphalt" or "Pit exit" or "Pit exit asphalt" or
            "Martinsville infield asphalt" or "Pit wall and stall asphalt")
            return MartinsvillePitLightingLayers;

        if (name.StartsWith("Pit road apron divider", StringComparison.Ordinal) ||
            name.StartsWith("Backstretch infield wall", StringComparison.Ordinal))
            return MartinsvillePitLightingLayers;

        if (name is "Backstretch garage" or "Infield media center" or "Turn 1–2 service building" ||
            renderer.GetComponentInParent<TeamHauler>() != null)
            return IowaPitLightingLayer;

        if (teamPitBoxes != null && renderer.transform.IsChildOf(teamPitBoxes.transform) ||
            name is "Concrete pit wall" or "White rectangular pit stall outlines" ||
            name.StartsWith("Stall-side infield wall", StringComparison.Ordinal) ||
            name.StartsWith("Pit speed-limit ", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Pit road stripe", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Martinsville pit ", StringComparison.OrdinalIgnoreCase) ||
            name == "Martinsville backstretch yellow seam" ||
            name.Contains("pit road continuation", StringComparison.OrdinalIgnoreCase))
            return MartinsvillePitLightingLayers;

        if (name is "Inside edge paint" or "Outside SAFER wall" or "Dashed lane markings" or
                "Martinsville choose cone outline" or "Martinsville choose cone orange" or
                "Turns 1 and 2 yellow curb" or "Turns 1 and 2 grass strip" or
                "Turns 3 and 4 yellow curb" or "Turns 3 and 4 yellow pavement" ||
            name.StartsWith("Daytona catch fence ", StringComparison.Ordinal) ||
            name.StartsWith("Start finish checker", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Start and finish apron", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Restart zone ", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Martinsville Turn 3 sand barrels", StringComparison.Ordinal) ||
            name.StartsWith("P6 ", StringComparison.Ordinal))
            return IowaRaceLightingLayer;

        return 0;
    }
}
