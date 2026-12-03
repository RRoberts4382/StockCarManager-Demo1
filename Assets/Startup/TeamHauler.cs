using System.Collections.Generic;
using UnityEngine;

internal sealed class TeamHauler : MonoBehaviour
{
    internal const int LiftCarLod = 1;
    internal const float BayOriginBehindTrailerNose = 5.6f;
    internal const float LiftTipBeyondBayCenter = 16.295f;

    internal string CarNumber { get; set; }
    internal string SponsorName { get; set; }
    internal int TractorVariant { get; set; }
    internal int GraphicsLayout { get; set; }
    internal bool LiftRaised { get; set; }
    internal Transform LiftCar { get; set; }
    internal string LiftCarModel { get; set; }
    internal Vector3 LiftCarPoint { get; set; }
    internal Transform Trailer { get; set; }
    internal Transform Cab { get; set; }
    internal Transform Graphics { get; set; }
    internal readonly List<(Renderer Renderer, int Slot, bool Trim)> TrailerPaint = new();
    internal readonly List<(Renderer Renderer, int Slot)> CabPaint = new();
    internal readonly List<Object> ArtworkResources = new();
    internal readonly List<Object> LiftCarResources = new();
    internal CarThumbnails CarArtwork { get; set; }

    internal void ClearAppearance()
    {
        Remove(Graphics);
        Remove(LiftCar);
        Graphics = null;
        LiftCar = null;
        LiftCarModel = null;
        ReleaseResources();
    }

    private static void Remove(Transform part)
    {
        if (part == null) return;
        part.gameObject.SetActive(false);
        Destroy(part.gameObject);
    }

    private void ReleaseResources()
    {
        CarArtwork?.Dispose();
        CarArtwork = null;
        foreach (var resource in ArtworkResources)
            Destroy(resource);
        ArtworkResources.Clear();
        foreach (var resource in LiftCarResources)
            Destroy(resource);
        LiftCarResources.Clear();
    }

    private void OnDestroy() => ReleaseResources();
}
