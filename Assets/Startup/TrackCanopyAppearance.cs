using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    private sealed class TrackCanopyAppearance
    {
        private const float ArtworkHeight = 3f;
        private static readonly Color32 WhiteFabric = new(249, 249, 246, 255);
        private static readonly Color32[] SolidFabricColors =
        {
            new(195, 46, 54, 255),
            new(44, 104, 191, 255),
            new(30, 136, 112, 255),
            new(223, 113, 40, 255),
            new(118, 62, 161, 255),
            new(214, 174, 47, 255),
            new(35, 145, 174, 255),
            new(75, 119, 48, 255)
        };

        private enum Style { White, Solid, Sponsor }

        private readonly TrackPreview preview;
        private readonly System.Random random;
        private readonly Style[] styles = { Style.White, Style.Solid, Style.Sponsor };
        private readonly Color32[] solidColors = (Color32[])SolidFabricColors.Clone();
        private readonly int[] sponsors = new int[BillboardSponsors.Length];
        private readonly Dictionary<(Material Source, Color32 Color), Material> fabricMaterials = new();
        private readonly Material[] sponsorPanels = new Material[BillboardSponsors.Length];
        private readonly Material[] sponsorAccents = new Material[BillboardSponsors.Length];
        private Material logoPaper;
        private Font sponsorFont;
        private int placedCount;
        private int solidCount;
        private int sponsorCount;

        internal TrackCanopyAppearance(TrackPreview preview, int trackId)
        {
            this.preview = preview;
            random = new System.Random(unchecked(78523 + trackId * 317));
            for (int i = 0; i < sponsors.Length; i++)
                sponsors[i] = i;
        }

        internal void Place(Transform parent,
            (Transform Source, Vector3 GroundCenter, float Scale, float HalfWidth, float HalfLength) model,
            Vector3 position, Quaternion orientation)
        {
            Apply(PlaceModel(parent, model, position, orientation));
        }

        internal Color32 PlaceBranded(Transform parent,
            (Transform Source, Vector3 GroundCenter, float Scale, float HalfWidth, float HalfLength) model,
            Vector3 position, Quaternion orientation, bool whiteFabric)
        {
            var canopy = PlaceModel(parent, model, position, orientation);
            placedCount++;
            int sponsor = NextSponsor();
            Color32 color = whiteFabric ? WhiteFabric : BillboardSponsors[sponsor].Panel;
            TintFabric(canopy, color);
            AddSponsorArtwork(canopy, sponsor, whiteFabric);
            return color;
        }

        private Transform PlaceModel(Transform parent,
            (Transform Source, Vector3 GroundCenter, float Scale, float HalfWidth, float HalfLength) model,
            Vector3 position, Quaternion orientation)
        {
            var canopy = Instantiate(model.Source.gameObject, parent, false);
            canopy.name = $"{model.Source.name} {placedCount + 1}";
            canopy.transform.SetLocalPositionAndRotation(
                position - orientation * (model.GroundCenter * model.Scale),
                orientation * model.Source.localRotation);
            canopy.transform.localScale = model.Source.localScale * model.Scale;
            foreach (var child in canopy.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = PreviewLayer;
            return canopy.transform;
        }

        private void Apply(Transform canopy)
        {
            // Each group of three placements has one of each style, in a different order.
            int slot = placedCount++ % styles.Length;
            if (slot == 0)
                Shuffle(styles);

            switch (styles[slot])
            {
                case Style.White:
                    TintFabric(canopy, WhiteFabric);
                    break;
                case Style.Solid:
                    int solid = solidCount++ % solidColors.Length;
                    if (solid == 0)
                        Shuffle(solidColors);
                    TintFabric(canopy, solidColors[solid]);
                    break;
                case Style.Sponsor:
                    int sponsor = NextSponsor();
                    TintFabric(canopy, BillboardSponsors[sponsor].Panel);
                    AddSponsorArtwork(canopy, sponsor);
                    break;
            }
        }

        private int NextSponsor()
        {
            int brand = sponsorCount++ % sponsors.Length;
            if (brand == 0)
                Shuffle(sponsors);
            return sponsors[brand];
        }

        private void TintFabric(Transform canopy, Color32 color)
        {
            foreach (var renderer in canopy.GetComponentsInChildren<MeshRenderer>())
            {
                var slots = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    Material cloth = slots[i];
                    if (cloth == null || cloth.name is not
                        ("TradeShowCanopyFabric" or "TradeShowTentRoof" or "TradeShowTentDrapes"))
                        continue;

                    var key = (cloth, color);
                    if (!fabricMaterials.TryGetValue(key, out var tinted))
                    {
                        tinted = new Material(cloth) { color = color };
                        fabricMaterials.Add(key, tinted);
                        preview.materials.Add(tinted);
                    }
                    slots[i] = tinted;
                    changed = true;
                }
                if (changed)
                    renderer.sharedMaterials = slots;
            }
        }

        private void AddSponsorArtwork(Transform canopy, int sponsorIndex, bool whiteFabric = false)
        {
            var sponsor = BillboardSponsors[sponsorIndex];
            Material panel = sponsorPanels[sponsorIndex] ??= preview.MakeBillboardPaint(sponsor.Panel, .36f);
            Material accent = sponsorAccents[sponsorIndex] ??= preview.MakeBillboardPaint(sponsor.Accent, .52f);
            logoPaper ??= preview.MakeBillboardPaint(WhiteFabric, .40f);
            sponsorFont ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // Each FBX anchor describes a clear area of fabric and its outward normal.
            foreach (Transform anchor in canopy)
            {
                if (!anchor.name.StartsWith("Canopy Branding ", StringComparison.Ordinal))
                    continue;
                Transform top = null;
                Transform outside = null;
                foreach (Transform marker in anchor)
                {
                    if (marker.name == "Up" || marker.name.StartsWith("Up.", StringComparison.Ordinal))
                        top = marker;
                    else if (marker.name == "Out" || marker.name.StartsWith("Out.", StringComparison.Ordinal))
                        outside = marker;
                }
                if (top == null || outside == null)
                    continue;

                Vector3 up = top.localPosition;
                Vector3 outward = outside.localPosition;
                var artwork = CreateObject(sponsor.Name + " canopy artwork", anchor).transform;
                artwork.localRotation = Quaternion.LookRotation(-outward, up);
                artwork.localScale = Vector3.one * (up.magnitude * 2f / ArtworkHeight);

                preview.AddBillboardLogo(artwork, 0f, sponsorIndex, accent, logoPaper, panel);
                preview.AddBillboardText(artwork, "Canopy sponsor wordmark", sponsor.Name,
                    new Vector3(1.55f, .20f, -.10f), 1.70f, whiteFabric ? new Color(.08f, .10f, .13f) : Color.white, sponsorFont);
                Box("Canopy sponsor accent", artwork, new Vector3(1.55f, -1.04f, -.09f),
                    new Vector3(10.75f, .18f, .04f), accent);
            }
        }

        private void Shuffle<T>(T[] choices)
        {
            for (int i = choices.Length - 1; i > 0; i--)
            {
                int other = random.Next(i + 1);
                (choices[i], choices[other]) = (choices[other], choices[i]);
            }
        }
    }
}
