using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class TrackPreview
{
    private SponsorBrand daytonaGaragePlayerSponsor;
    private Bounds daytonaHaulerTrailer;
    private bool daytonaHaulerNoseForward;
    private readonly Dictionary<Texture2D, Material> daytonaHaulerDecalMaterials = new();

    private void AddDaytonaGarageHaulers(IndianapolisTerrainGrid terrain, DaytonaGarageHauler[] haulers) =>
        AddOvalGarageHaulers(haulers, point => DaytonaDetailGrade(terrain, point), "Daytona");

    private void AddOvalGarageHaulers(DaytonaGarageHauler[] haulers, Func<Vector3, float> heightAt, string venue)
    {
        if (haulers == null || haulers.Length == 0)
            return;

        var prefab = Resources.Load<GameObject>("Startup/RaceHauler");
        if (prefab == null)
        {
            Debug.LogWarning(venue + " garage parking could not load the race hauler model.", this);
            return;
        }

        var group = CreateObject(venue + " garage haulers", transform).transform;
        var firstHauler = Instantiate(prefab, group, false).transform;
        var tractor = firstHauler.Find("Tractor")?.GetComponent<Renderer>();
        var trailer = firstHauler.Find("Trailer")?.GetComponent<Renderer>();
        var wheels = firstHauler.Find("Wheels")?.GetComponent<Renderer>();
        if (tractor == null || trailer == null || wheels == null)
        {
            Debug.LogWarning(venue + " garage parking requires the race hauler tractor, trailer, and wheels.", this);
            Destroy(group.gameObject);
            return;
        }

        Bounds tractorBounds = HaulerBounds(tractor, firstHauler);
        daytonaHaulerTrailer = HaulerBounds(trailer, firstHauler);
        Bounds wheelBounds = HaulerBounds(wheels, firstHauler);
        Bounds footprint = tractorBounds;
        footprint.Encapsulate(daytonaHaulerTrailer);
        footprint.Encapsulate(wheelBounds);
        daytonaHaulerNoseForward = tractorBounds.center.z > daytonaHaulerTrailer.center.z;

        venueHaulers = new Transform[haulers.Length];
        venueGuestHaulerPaint = new (Color32, Color32)[haulers.Length];
        var random = new System.Random(45);
        var paint = new MaterialPropertyBlock();
        for (int i = 0; i < haulers.Length; i++)
        {
            DaytonaGarageHauler bay = haulers[i];
            var hauler = i == 0 ? firstHauler : Instantiate(prefab, group, false).transform;
            float yaw = bay.headingDegrees + (daytonaHaulerNoseForward ? 0f : 180f);
            Quaternion heading = Quaternion.Euler(0f, yaw, 0f);
            Vector3 center = customLayout.ToTrackSpace(new Vector3(bay.center.x, 0f, bay.center.y));
            SeatOnPavement(hauler, center, heading);
            foreach (var child in hauler.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = PreviewLayer;
            hauler.name = $"{venue} garage hauler {i + 1:00}";
            venueHaulers[i] = hauler;
            var guestPaint = (HoodAndTrunk: RandomHaulerPaint(random), RoofAndSides: RandomHaulerPaint(random));
            venueGuestHaulerPaint[i] = guestPaint;
            PaintHauler(hauler, guestPaint, Color.Lerp(guestPaint.RoofAndSides, guestPaint.HoodAndTrunk, .35f), paint);
        }

        void SeatOnPavement(Transform hauler, Vector3 center, Quaternion yaw)
        {
            // The original wheels have a 0.5 m radius. Sample the outer axles
            // and align the rigid model to the pad's slope across both axes.
            const float tireRadius = .5f;
            const float tireHalfWidth = .18f;
            Bounds axle = wheelBounds;
            axle.Expand(new Vector3(-2f * tireHalfWidth, 0f, -2f * tireRadius));
            var originOffset = new Vector3(footprint.center.x, 0f, footprint.center.z);
            var nominal = center - yaw * originOffset;
            var contact = new[]
            {
                new Vector3(axle.min.x, wheelBounds.min.y, axle.min.z),
                new Vector3(axle.max.x, wheelBounds.min.y, axle.min.z),
                new Vector3(axle.min.x, wheelBounds.min.y, axle.max.z),
                new Vector3(axle.max.x, wheelBounds.min.y, axle.max.z)
            };
            float leftBack = heightAt(nominal + yaw * contact[0]);
            float rightBack = heightAt(nominal + yaw * contact[1]);
            float leftFront = heightAt(nominal + yaw * contact[2]);
            float rightFront = heightAt(nominal + yaw * contact[3]);
            float rise = (.5f * (leftFront + rightFront - leftBack - rightBack)) / axle.size.z;
            float crossfall = (.5f * (rightBack + rightFront - leftBack - leftFront)) / axle.size.x;
            Vector3 forward = yaw * Vector3.forward + Vector3.up * rise;
            Vector3 right = yaw * Vector3.right + Vector3.up * crossfall;
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.Cross(forward, right));
            Vector3 position = center - rotation * originOffset;
            float support = float.NegativeInfinity;
            foreach (Vector3 point in contact)
            {
                Vector3 offset = rotation * point;
                support = Mathf.Max(support, heightAt(position + offset) - offset.y);
            }
            position.y = support;
            hauler.SetLocalPositionAndRotation(position, rotation);
        }
    }

    private static Bounds HaulerBounds(Renderer renderer, Transform hauler)
    {
        Matrix4x4 toHauler = hauler.worldToLocalMatrix * renderer.localToWorldMatrix;
        Bounds source = renderer.localBounds;
        var bounds = new Bounds(toHauler.MultiplyPoint3x4(source.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            bounds.Encapsulate(toHauler.MultiplyPoint3x4(new Vector3(
                (i & 1) == 0 ? source.min.x : source.max.x,
                (i & 2) == 0 ? source.min.y : source.max.y,
                (i & 4) == 0 ? source.min.z : source.max.z)));
        }
        return bounds;
    }

    private void PaintOvalGarageHaulers(CarSimulationContext context, string seriesId)
    {
        if (venueHaulers == null)
            return;

        string venue = UsesTalladegaBakedVenue ? "Talladega" : "Daytona";
        var teamNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var teams = context.Cars.Select((entry, slot) => (Entry: entry, Slot: slot))
            .Where(item => item.Entry != null)
            .OrderByDescending(item => item.Entry.playerEntry)
            .Where(item => string.IsNullOrWhiteSpace(item.Entry.teamName) || teamNames.Add(item.Entry.teamName.Trim()))
            .Take(venueHaulers.Length).ToArray();
        var paint = new MaterialPropertyBlock();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        for (int i = 0; i < venueHaulers.Length; i++)
        {
            var hauler = venueHaulers[i];
            SessionCarResult entry = i < teams.Length ? teams[i].Entry : null;
            var colors = entry == null ? venueGuestHaulerPaint[i]
                : entry.teamPaint ?? entry.car?.Paint ?? TeamLivery(entry.carNumber);
            Color roofColor = Color.Lerp(colors.RoofAndSides, colors.HoodAndTrunk, .35f);
            hauler.name = entry == null ? $"{venue} garage guest hauler {i + 1:00}"
                : $"{venue} garage hauler No. {entry.DisplayCarNumber}";
            PaintHauler(hauler, colors, roofColor, paint);

            var roofArt = hauler.Find("Trailer roof artwork");
            if (entry == null)
            {
                if (roofArt != null)
                    roofArt.gameObject.SetActive(false);
                continue;
            }

            if (roofArt == null)
                roofArt = CreateObject("Trailer roof artwork", hauler).transform;
            roofArt.gameObject.SetActive(true);
            SponsorBrand brand = entry.playerEntry ? daytonaGaragePlayerSponsor
                : SponsorCarDecals.ForRival(entry.car) ?? SponsorBrandCatalog.RivalFor(seriesId, teams[i].Slot);
            SetDaytonaHaulerRoofArtwork(roofArt, entry, brand, roofColor, font);
        }
    }

    private void SetDaytonaHaulerRoofArtwork(Transform roof, SessionCarResult entry, SponsorBrand brand,
        Color roofColor, Font font)
    {
        Bounds trailer = daytonaHaulerTrailer;
        const float decalLift = .008f;
        float forward = daytonaHaulerNoseForward ? 1f : -1f;
        float rear = forward > 0f ? trailer.min.z : trailer.max.z;
        float roofWidth = trailer.size.x - .30f;
        Quaternion acrossTrailer = Quaternion.Euler(90f, forward > 0f ? 0f : 180f, 0f);
        Vector3 Position(float station) =>
            new Vector3(trailer.center.x, trailer.max.y + decalLift, rear + forward * station);

        if (font != null)
        {
            var label = roof.Find("Roof number");
            if (label == null)
                label = CreateObject("Roof number", roof).transform;
            if (!label.TryGetComponent<TextMesh>(out var number))
                number = label.gameObject.AddComponent<TextMesh>();
            number.font = font;
            number.text = entry.DisplayCarNumber;
            number.anchor = TextAnchor.MiddleCenter;
            number.fontSize = 64;
            number.characterSize = 1f;
            number.color = CarNumberFonts.ContrastColor(roofColor);
            CarNumberFonts.Apply(number, entry.car?.PaintStyle);
            var renderer = number.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = GetCarDecalMaterial(number.font);
            Bounds ink = CarNumberInkBounds(number, renderer.localBounds);
            float fit = Mathf.Min(roofWidth / Mathf.Max(.001f, ink.size.x), 2.4f / Mathf.Max(.001f, ink.size.y));
            label.localScale = Vector3.one * fit;
            label.SetLocalPositionAndRotation(Position(trailer.size.z * .145f) - acrossTrailer * (ink.center * fit),
                acrossTrailer);
        }

        PlaceSponsor("Sponsor logo", brand?.Logo, trailer.size.z * .415f,
            new Vector2(roofWidth, trailer.size.z * .25f), acrossTrailer);
        Quaternion alongTrailer = acrossTrailer * Quaternion.Euler(0f, 0f, 90f);
        PlaceSponsor("Sponsor name", brand?.Wordmark, trailer.size.z * .747f,
            new Vector2(trailer.size.z * .40f, roofWidth), alongTrailer);

        void PlaceSponsor(string title, Texture2D artwork, float station, Vector2 available, Quaternion orientation)
        {
            var existing = roof.Find(title);
            if (artwork == null)
            {
                if (existing != null)
                    existing.gameObject.SetActive(false);
                return;
            }

            if (!daytonaHaulerDecalMaterials.TryGetValue(artwork, out var material))
            {
                var shader = Resources.Load<Shader>("Startup/ContingencyDecal");
                if (shader == null)
                    return;
                material = new Material(shader) { mainTexture = artwork };
                daytonaHaulerDecalMaterials.Add(artwork, material);
                materials.Add(material);
            }

            var decal = existing == null ? CreateSponsorBillboardQuad(title, roof) : existing.GetComponent<MeshRenderer>();
            decal.gameObject.SetActive(true);
            decal.sharedMaterial = material;
            float aspect = (float)artwork.width / artwork.height;
            float height = Mathf.Min(available.y, available.x / aspect);
            decal.transform.localScale = new Vector3(height * aspect, height, 1f);
            decal.transform.SetLocalPositionAndRotation(Position(station), orientation);
        }
    }
}
