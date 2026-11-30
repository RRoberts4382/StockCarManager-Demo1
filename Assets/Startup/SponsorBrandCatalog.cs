using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

internal sealed class SponsorBrand
{
    internal SponsorBrand(string id, string name, string seriesId, int companyId, Color32 primary, Color32 secondary, Color32 trim)
    {
        Id = id;
        Name = name;
        SeriesId = seriesId;
        CompanyId = companyId;
        Primary = primary;
        Secondary = secondary;
        Trim = trim;
    }

    internal string Id { get; }
    internal string Name { get; }
    internal string SeriesId { get; }
    internal int CompanyId { get; }
    internal bool IsPlayer => CompanyId >= 0;
    internal Color32 Primary { get; }
    internal Color32 Secondary { get; }
    internal Color32 Trim { get; }
    internal Texture2D Logo => logo ??= Resources.Load<Texture2D>("SponsorBrands/mark-" + Id);
    internal Texture2D Wordmark => wordmark ??= Resources.Load<Texture2D>("SponsorBrands/wordmark-" + Id);

    private Texture2D logo;
    private Texture2D wordmark;
}

internal static class SponsorBrandCatalog
{
    [Serializable]
    private sealed class Catalog
    {
        public Record[] brands;
    }

    [Serializable]
    private sealed class Record
    {
        public string id, name, seriesId, primary, secondary, trim;
        public int companyId;
    }

    private static readonly SponsorBrand[] Brands = LoadBrands();
    private static readonly SponsorBrand[] Players = Brands.Where(brand => brand.IsPlayer).ToArray();
    private static readonly Dictionary<int, SponsorBrand> ByCompany = Players.ToDictionary(brand => brand.CompanyId);
    private static readonly Dictionary<string, SponsorBrand> ById =
        Brands.ToDictionary(brand => brand.Id, StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, SponsorBrand> ByName =
        Brands.ToDictionary(brand => brand.Name, StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, SponsorBrand[]> RivalPools = new(StringComparer.OrdinalIgnoreCase);

    internal static IReadOnlyList<SponsorBrand> All => Brands;
    internal static IReadOnlyList<SponsorBrand> PlayerBrands => Players;

    internal static SponsorBrand PlayerFor(int companyId) => ByCompany.GetValueOrDefault(companyId);

    internal static SponsorBrand Find(string nameOrId)
    {
        if (string.IsNullOrWhiteSpace(nameOrId))
            return null;
        return ById.GetValueOrDefault(nameOrId) ?? ByName.GetValueOrDefault(nameOrId);
    }

    internal static SponsorBrand RivalFor(string seriesId, int stableRivalSlot)
    {
        if (stableRivalSlot < 1 || stableRivalSlot >= TrackPreview.CarCount)
            return null;
        seriesId = string.IsNullOrWhiteSpace(seriesId) ? "nascar-cup" : RacingSeries.CanonicalId(seriesId);
        if (!RivalPools.TryGetValue(seriesId, out var pool))
            RivalPools.Add(seriesId, pool = AssignRivals(Brands, seriesId, TrackPreview.CarCount - 1));
        return stableRivalSlot <= pool.Length ? pool[stableRivalSlot - 1] : null;
    }

    // The shared roster has stable slot numbers. Shuffle once per series, then assign without replacement.
    internal static SponsorBrand[] AssignRivals(IReadOnlyList<SponsorBrand> brands, string seriesId, int fieldSize)
    {
        var shared = brands.Where(brand => !brand.IsPlayer && string.IsNullOrEmpty(brand.SeriesId)).ToList();
        var series = brands.Where(brand => !brand.IsPlayer && !string.IsNullOrEmpty(brand.SeriesId) &&
            string.Equals(brand.SeriesId, seriesId, StringComparison.OrdinalIgnoreCase)).ToList();
        uint seed = 2166136261;
        foreach (char character in seriesId.ToLowerInvariant())
            seed = unchecked((seed ^ character) * 16777619);
        var random = new System.Random(unchecked((int)seed));
        Shuffle(shared, random);
        Shuffle(series, random);
        series.AddRange(shared.Take(Math.Max(0, fieldSize - series.Count)));
        Shuffle(series, random);
        return series.Take(fieldSize).ToArray();
    }

    private static void Shuffle(List<SponsorBrand> brands, System.Random random)
    {
        for (int i = brands.Count - 1; i > 0; i--)
        {
            int swap = random.Next(i + 1);
            (brands[i], brands[swap]) = (brands[swap], brands[i]);
        }
    }

    private static SponsorBrand[] LoadBrands()
    {
        var source = Resources.Load<TextAsset>("SponsorBrands/Catalog");
        if (source == null)
            return Array.Empty<SponsorBrand>();
        return (JsonUtility.FromJson<Catalog>(source.text)?.brands ?? Array.Empty<Record>())
            .Select(record => new SponsorBrand(record.id, record.name, record.seriesId, record.companyId,
                Parse(record.primary, Color.white), Parse(record.secondary, Color.black), Parse(record.trim, Color.gray)))
            .ToArray();
    }

    private static Color32 Parse(string hex, Color fallback) =>
        ColorUtility.TryParseHtmlString(hex, out Color color) ? color : fallback;
}
