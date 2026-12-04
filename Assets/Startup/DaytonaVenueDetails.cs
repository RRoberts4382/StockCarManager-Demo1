using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class DaytonaDetailSite
    {
        public float x, y, z, heading;
        public Vector3 up;
        public int campRow;
        public bool liftRaised;
    }

    [Serializable]
    private sealed class DaytonaDetailLayout
    {
        public DaytonaDetailSite[] cars, campers, carts, tents, support, canopies, concessions, toilets, streetlights;
        public DaytonaDetailSite[] fenceFans, extraFenceFans, campPods, teamHaulers;
        public DaytonaCartRoute[] cartRoutes;
        public DaytonaResponseSpace[] responseParking;
        public DaytonaDetailSite[] pitPromenadeBarrels, pitPromenadeFans;
        public DaytonaPitWalk[] pitPromenadeWalks;
    }

    [Serializable]
    private sealed class DaytonaPitWalk
    {
        public Vector3[] points;
    }

    private GameObject ovalRaceCrowd;
    private IndianapolisTerrainGrid daytonaDetailsTerrain;

    private void AddDaytonaVenueDetails(IndianapolisTerrainGrid terrain)
    {
        var data = Resources.Load<TextAsset>("Startup/DaytonaVenueDetails");
        if (data == null)
        {
            Debug.LogWarning("Daytona venue detail placements are missing.", this);
            AddDaytonaVenueLighting(terrain);
            return;
        }
        var layout = JsonUtility.FromJson<DaytonaDetailLayout>(data.text);
        if (layout == null)
            return;

        AddOvalOutdoorDetails(layout, point => DaytonaDetailGrade(terrain, point), "Daytona", 450612);
        AddDaytonaVenueLighting(terrain);
    }

    private void AddOvalOutdoorDetails(DaytonaDetailLayout layout, Func<Vector3, float> ground, string venue,
        int seed, bool rearRvBanners = false)
    {
        var random = new System.Random(seed);
        var rvSite = new IowaVehicleSite(transform);
        var vehicles = new Dictionary<Vector2Int, IowaRvMesh>();
        bool closeRvDetail = UsesKansasGisPrototype || UsesRichmondGisPrototype || definition.id == LasVegasTrackId;
        // The two near-model pools independently remove ranges from their own far meshes.
        var campers = closeRvDetail ? new Dictionary<Vector2Int, IowaRvMesh>() : vehicles;
        var camp = new Dictionary<Vector2Int, IowaRvMesh>();
        Color32[] colors =
        {
            new(225,223,213,255), new(177,172,153,255), new(185,196,204,255), new(214,204,188,255),
            new(92,121,127,255), new(136,101,73,255), new(96,107,128,255), new(141,110,98,255),
            new(46,61,69,255), new(42,42,41,255), new(173,175,169,255), new(137,49,43,255)
        };
        var surfaces = Array.ConvertAll(colors, color => MakeMaterial(color));
        surfaces[8].SetFloat("_Smoothness", .45f);

        ForEach(layout.cars, (p, q, i) =>
        {
            int style = random.Next(3);
            Batch(vehicles, p).AddParkedCar(p, LevelHeading(ground, p, q, 2.2f, .95f), style, style == 1 ? 2.34f : 2.19f, random.Next(8));
        });
        var bannerRandom = rearRvBanners ? new System.Random(seed ^ 0x16d9fe) : null;
        ForEach(layout.campers, (p, q, i) =>
        {
            int row = layout.campers[i].campRow;
            Action<IowaParkingSpace, Bounds> attachBanner = null;
            if (row == 1 && bannerRandom?.Next(6) == 0)
            {
                int rosterSeed = bannerRandom.Next();
                attachBanner = (site, rearPanel) =>
                    AddTrackFacingRvBanner(venue, site, rearPanel, rosterSeed);
            }
            Batch(campers, p).AddRv(rvSite, p, LevelHeading(ground, p, q, 4f, 1f), 0f,
                i % 3 != 0 || row > 1 ? null : (site, roof, length) => RoofDeck(site, roof, length, i),
                attachBanner, closeDetail: closeRvDetail);
        });
        ForEach(layout.carts, (p, q, i) => Batch(vehicles, p).AddGolfCart(p, q, random.Next(8)));
        foreach (var (tile, mesh) in vehicles)
            AddIowaVehicleMesh($"{venue} parked vehicles {tile.x}, {tile.y}", mesh, surfaces);
        if (closeRvDetail)
            foreach (var (tile, mesh) in campers)
                AddIowaVehicleMesh($"{venue} parked RVs {tile.x}, {tile.y}", mesh, surfaces);
        AddDaytonaCartTraffic(layout.cartRoutes, surfaces, venue);
        if (definition.id == DaytonaTrackId)
            AddDaytonaResponseParking(layout.responseParking);
        AddOvalSupportHaulers(layout.support, venue);

        ForEach(layout.tents, (p, q, i) =>
        {
            var props = Batch(camp, p);
            props.AddTent(p, q, 4 + random.Next(4));
            if (i % 2 == 0)
            {
                props.AddLawnChair(Floor(p + q * new Vector3(.75f, 0f, 1.75f)), q, 4 + i % 4);
                props.AddGrill(Floor(p + q * new Vector3(-.84f, 0f, 1.62f)), q, i % 4 == 0);
                QueueIowaStandingFan(Floor(p + q * new Vector3(.79f, 0f, 2.25f)), q * Vector3.back, seed + i);
            }
        });


        var canopyModels = LoadTracksideCanopies(1.6f, 1.6f);
        var canopyGroup = CreateObject(venue + " sponsored canopies", transform).transform;
        var artwork = new TrackCanopyAppearance(this, definition.id);
        var amenities = new IowaPitWorkMesh();
        var coloredBarrels = new Dictionary<Color32, IowaPitWorkMesh>();
        var overflowFans = new List<(Vector3 Point, Vector3 Look, int Seed)>();
        ForEach(layout.canopies, (p, q, i) =>
        {
            if (canopyModels.Count == 0)
                return;
            var model = FitCanopy(i, 3.85f);
            float maxExtent = Mathf.Max(model.HalfWidth, model.HalfLength);
            Color32 color = artwork.PlaceBranded(canopyGroup, model, p, q, i % 3 == 0);
            if (i % 4 == 0)
                color = new Color32(245, 245, 240, 255);
            if (!coloredBarrels.TryGetValue(color, out var barrels))
                coloredBarrels.Add(color, barrels = new IowaPitWorkMesh());
            AddIowaTrashBarrel(barrels, Floor(p + q * new Vector3(model.HalfWidth + .55f, 0f, .5f)));
            Crowd(p, q, i, Mathf.Max(model.HalfLength, model.HalfWidth), Mathf.CeilToInt(maxExtent));
        });
        foreach (var (color, barrels) in coloredBarrels)
            AddIowaFanFurnishings(barrels, venue + " canopy trash barrels", color);
        ForEach(layout.concessions, (p,q,i) =>
        {
            AddIowaConcessionCart(amenities, p, q, i % 2 == 0);
            AddIowaTrashBarrel(amenities, Floor(p + q * Vector3.right * 2.35f));
            QueueIowaStandingFan(Floor(p + q * Vector3.back * 1.1f), q * Vector3.forward, seed + 320000 + i);
            Crowd(p, q, i + 1000, 1.75f, 1);
        });
        ForEach(layout.toilets, (p,q,i) => AddIowaPortableToilet(amenities, p, q));
        ForEach(layout.pitPromenadeBarrels, (p, q, i) => AddIowaTrashBarrel(amenities, p));
        ForEach(layout.campPods, AddCampPod);
        foreach (var (tile, mesh) in camp)
            AddIowaVehicleMesh($"{venue} campsite props {tile.x}, {tile.y}", mesh, surfaces);
        AddIowaFanFurnishings(amenities, venue + " concessions, portable toilets and campsite trash cans");

        ForEach(layout.fenceFans, (p,q,i) => QueueIowaStandingFan(p, q * Vector3.forward, seed + 200000 + i));
        ForEach(layout.extraFenceFans, (p,q,i) => overflowFans.Add((p, q * Vector3.forward, seed + 210000 + i)));
        ForEach(layout.pitPromenadeFans, (p, q, i) =>
            QueueIowaStandingFan(p, q * Vector3.forward, seed + 380000 + i));
        var pitWalks = layout.pitPromenadeWalks ?? Array.Empty<DaytonaPitWalk>();
        for (int i = 0; i < pitWalks.Length; i++)
        {
            if (pitWalks[i]?.points is not { Length: > 1 } points)
                continue;

            var path = Array.ConvertAll(points, customLayout.ToTrackSpace);
            QueueIowaWalkingFan(path[0], path[^1], seed + 390000 + i,
                groundHeights: Array.ConvertAll(path, point => point.y));
        }
        if (UsesTalladegaBakedVenue)
            AddTalladegaPitPromenade(overflowFans);
        BuildIowaFans(null, venue + " fan areas", compactStanding: true);
        if (overflowFans.Count > 0)
        {
            ovalRaceCrowd = CreateObject(venue + " race-only fan areas", transform);
            foreach (var (point, look, fanSeed) in overflowFans)
                QueueIowaStandingFan(point, look, fanSeed);
            BuildIowaFans(ovalRaceCrowd.transform, venue + " race attendance", compactStanding: true);
            ovalRaceCrowd.SetActive(false);
        }

        (Transform Source, Vector3 GroundCenter, float Scale, float HalfWidth, float HalfLength)
            FitCanopy(int index, float limit)
        {
            var model = canopyModels[index % canopyModels.Count];
            float factor = Mathf.Min(1f, limit / Mathf.Max(model.HalfWidth, model.HalfLength));
            return (model.Source, model.GroundCenter, model.Scale * factor,
                model.HalfWidth * factor, model.HalfLength * factor);
        }

        void AddCampPod(Vector3 center, Quaternion heading, int index)
        {
            var campRandom = new System.Random(seed + 370000 + index * 37);
            var props = Batch(camp, center);
            Vector3 Site(float x, float z) => Floor(center + heading * new Vector3(x, 0f, z));
            if (canopyModels.Count > 0 && campRandom.NextDouble() < .78)
                artwork.PlaceBranded(canopyGroup, FitCanopy(index, 1.46f), Site(0f, -.59f), heading,
                    campRandom.Next(3) == 0);
            AddIowaTrashBarrel(amenities, Site(1.92f, -.91f));
            if (campRandom.NextDouble() < .74)
                props.AddGrill(Site(-2.12f, -.65f), heading * Quaternion.Euler(0f, 24f, 0f),
                    campRandom.Next(3) == 0);

            for (int chair = 0; chair < 2; chair++)
            {
                float x = chair == 0 ? -.82f : .82f;
                var position = Site(x, .91f + (float)campRandom.NextDouble() * .3f);
                var pose = heading * Quaternion.Euler(0f, (float)campRandom.NextDouble() * 50f - 25f, 0f);
                props.AddLawnChair(position, pose, 4 + campRandom.Next(4));
                if (campRandom.NextDouble() < .82)
                    QueueIowaStandingFan(position, pose * Vector3.forward, campRandom.Next(), seatHeight: .44f);
            }
            QueueIowaStandingFan(Site(2.15f, 1.28f), heading * new Vector3(-.74f, 0f, -.36f), campRandom.Next());
            if (campRandom.NextDouble() < .69)
                QueueIowaStandingFan(Site(-2.05f, 1.15f), heading * new Vector3(.68f, 0f, -.42f), campRandom.Next());
            if (campRandom.NextDouble() < .53)
                QueueIowaStandingFan(Site(.45f, -.57f), heading * Vector3.forward, campRandom.Next());
        }

        void RoofDeck(IowaParkingSpace site, float roof, float length, int i)
        {
            var q = site.Heading;
            Vector3 deck = site.Center + q * new Vector3(0f, roof + .09f, -length + 1.35f);
            var platform = Box(venue + " RV spectator platform", transform, deck,
                new Vector3(2.08f, .18f, 2.1f), surfaces[10]);
            platform.transform.localRotation = q;
            var standing = deck + q * new Vector3(.46f, .09f, -.15f);
            QueueIowaStandingFan(standing, q * Vector3.back, seed + 230000 + i, rooftop: closeRvDetail);
            Vector3 chair = deck + q * new Vector3(-.47f, .09f, -.12f);
            Batch(camp, deck).AddLawnChair(chair, q * Quaternion.Euler(0f, 180f, 0f), 4 + i % 4);
            QueueIowaStandingFan(chair, q * Vector3.back, seed + 240000 + i, seatHeight: .44f, rooftop: closeRvDetail);

            var pole = Box(venue + " RV team flag mast", transform, deck + q * new Vector3(.88f, .86f, .69f),
                new Vector3(.035f, 1.55f, .035f), surfaces[10]);
            pole.transform.localRotation = q;
            int number = random.Next(1, 100);
            var color = TeamLivery(number);
            var flagPosition = deck + q * new Vector3(.46f, 1.47f, .69f);
            var flag = Box(venue + " RV team flag", transform, flagPosition,
                new Vector3(.86f, .35f, .025f), MakeMaterial(color.RoofAndSides));
            flag.transform.localRotation = q;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                return;
            for (int side = -1; side <= 1; side += 2)
            {
                var label = CreateObject("RV flag car number", transform);
                label.transform.SetLocalPositionAndRotation(flagPosition + q * Vector3.forward * (side * .016f),
                    q * Quaternion.Euler(0f, side == 1 ? 180f : 0f, 0f));
                var text = label.AddComponent<TextMesh>();
                text.font = font;
                text.fontSize = 52;
                text.characterSize = .042f;
                text.anchor = TextAnchor.MiddleCenter;
                text.text = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                text.color = CarNumberFonts.ContrastColor(color.RoofAndSides);
                text.GetComponent<MeshRenderer>().sharedMaterial = GetCarDecalMaterial(font);
            }
        }

        void Crowd(Vector3 p, Quaternion q, int i, float depth, int size)
        {
            int count = Mathf.Clamp(size, 1, 4) * 5;
            float row = Mathf.Min(depth + .65f, 4.75f);
            for (int n = 0; n < count; n++)
            {
                float x = (n % 5 - 2) * .74f + (float)(random.NextDouble() - .5) * .29f;
                float z = row - (n / 5) * .95f + (float)(random.NextDouble() - .5) * .21f;
                Vector3 fan = Floor(p + q * new Vector3(x, 0f, z));
                int fanSeed = seed + i * 57 + n;
                if (n % 5 == 0)
                    QueueIowaStandingFan(fan, p - fan, fanSeed);
                else
                    overflowFans.Add((fan, p - fan, fanSeed));
            }
        }

        IowaRvMesh Batch(Dictionary<Vector2Int, IowaRvMesh> buckets, Vector3 point)
        {
            const float tileSize = 120f;
            var tile = new Vector2Int(Mathf.FloorToInt(point.x / tileSize), Mathf.FloorToInt(point.z / tileSize));
            if (!buckets.TryGetValue(tile, out var mesh))
                buckets.Add(tile, mesh = new IowaRvMesh(unchecked(seed + tile.x * 97379 + tile.y * 61283)));
            return mesh;
        }

        Vector3 Floor(Vector3 p)
        {
            p.y = ground(p);
            return p;
        }

        void ForEach(DaytonaDetailSite[] array, Action<Vector3, Quaternion, int> show)
        {
            if (array == null)
                return;
            for (int i = 0; i < array.Length; i++)
            {
                var site = array[i];
                var point = customLayout.ToTrackSpace(new Vector3(site.x, site.y, site.z));
                show(point, Quaternion.Euler(0f, site.heading, 0f), i);
            }
        }
    }

    private float DaytonaDetailGrade(IndianapolisTerrainGrid terrain, Vector3 point)
    {
        var source = customLayout.ToSourceSpace(point);
        return terrain.FinishedSurfaceHeightAt(source.x, source.z);
    }

    private static Quaternion LevelHeading(Func<Vector3, float> ground, Vector3 point, Quaternion yaw, float length, float width)
    {
        var forward = yaw * Vector3.forward;
        var right = yaw * Vector3.right;
        forward.y = (ground(point + forward * length) - ground(point - forward * length)) / (2f * length);
        right.y = (ground(point + right * width) - ground(point - right * width)) / (2f * width);
        return Quaternion.LookRotation(forward, Vector3.Cross(forward, right));
    }

    private void AddCharlotteSupportHaulers(string seriesId)
    {
        const string venue = "Charlotte GIS prototype";
        if (transform.Find(venue + " series and supplier transporters") != null)
            return;
        var data = Resources.Load<TextAsset>("Startup/CharlottePrototypeSupportHaulers");
        if (data == null)
            return;

        var layout = JsonUtility.FromJson<DaytonaDetailLayout>(data.text);
        AddOvalSupportHaulers(layout?.support, venue, seriesId);
    }

    private void AddOvalSupportHaulers(DaytonaDetailSite[] sites, string venue, string seriesId = null,
        string[] supplierBrands = null, Transform installedParent = null)
    {
        var model = Resources.Load<GameObject>("Startup/RaceHauler");
        if (model == null || sites == null)
            return;
        var parent = installedParent ?? CreateObject(venue + " series and supplier transporters", transform).transform;
        if (string.IsNullOrWhiteSpace(seriesId))
            seriesId = "nascar-cup";
        var seriesLogo = Resources.Load<Texture2D>($"SeriesBranding/{seriesId}/logo")
            ?? Resources.Load<Texture2D>("SeriesBranding/nascar-cup/logo");
        var wheelsBrand = SponsorBrandCatalog.Find("sunspoke-wheels");
        var fuelBrand = SponsorBrandCatalog.Find("cedar-crest-fuel");
        for (int index = 0; index < sites.Length; index++)
        {
            var site = sites[index];
            var vehicle = Instantiate(model, parent, false).transform;
            var tractor = vehicle.Find("Tractor")?.GetComponent<Renderer>();
            var trailer = vehicle.Find("Trailer")?.GetComponent<Renderer>();
            var wheels = vehicle.Find("Wheels")?.GetComponent<Renderer>();
            if (tractor == null || trailer == null || wheels == null)
            {
                Destroy(vehicle.gameObject);
                return;
            }
            Bounds bounds = HaulerBounds(tractor, vehicle);
            Bounds deck = HaulerBounds(trailer, vehicle);
            bounds.Encapsulate(deck);
            Bounds tires = HaulerBounds(wheels, vehicle);
            float turn = HaulerBounds(tractor, vehicle).center.z > deck.center.z ? 0f : 180f;
            var q = Quaternion.Euler(0f, site.heading + turn, 0f);
            if (site.up.y > .5f)
            {
                // Keep the saved plan heading while seating the tires on the baked crossfall.
                var forward = q * Vector3.forward;
                forward.y = -Vector3.Dot(forward, site.up) / site.up.y;
                q = Quaternion.LookRotation(forward, site.up);
            }
            var p = customLayout.ToTrackSpace(new Vector3(site.x, site.y, site.z));
            var offset = new Vector3(bounds.center.x, tires.min.y, bounds.center.z);
            vehicle.SetLocalPositionAndRotation(p - q * offset, q);
            foreach (var child in vehicle.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = PreviewLayer;
            vehicle.name = index == 0 ? venue + " series transporter" : $"{venue} support transporter {index}";
            var brand = index == 0 ? null : supplierBrands != null && index <= supplierBrands.Length
                ? SponsorBrandCatalog.Find(supplierBrands[index - 1]) : index % 2 == 1 ? wheelsBrand : fuelBrand;
            Color32 color = brand?.Primary ?? new Color32(31, 37, 46, 255);
            Color32 accent = brand?.Secondary ?? new Color32(193, 41, 44, 255);
            PaintHauler(vehicle, (accent, color), color, new MaterialPropertyBlock());
            var artwork = index == 0 ? seriesLogo : brand?.Wordmark;
            if (artwork == null)
                continue;
            var shader = Resources.Load<Shader>("Startup/ContingencyDecal");
            if (shader == null)
                continue;
            var material = new Material(shader) { mainTexture = artwork };
            materials.Add(material);
            float aspect = (float)artwork.width / artwork.height;
            float height = Mathf.Min(deck.size.y * .60f, deck.size.z * .69f / aspect);
            for (int side = -1; side <= 1; side += 2)
            {
                var decal = CreateSponsorBillboardQuad("Transporter side artwork", vehicle);
                decal.sharedMaterial = material;
                decal.transform.localScale = new Vector3(height * aspect, height, 1f);
                decal.transform.SetLocalPositionAndRotation(deck.center + Vector3.right * (side * (deck.extents.x + .012f)),
                    Quaternion.Euler(0f, -side * 90f, 0f));
            }
        }
    }
}
