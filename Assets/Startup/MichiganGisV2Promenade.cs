using System;
using System.Collections.Generic;
using UnityEngine;
using Part = IowaPitWorkMesh.Part;

public sealed partial class TrackPreview
{
    private const float MichiganPromenadePavingLift = .012f;

    [Serializable]
    private sealed class MichiganPromenadeLayout
    {
        public MichiganPavement[] pavements;
        public MichiganDetailSite[] sites;
    }

    private void AddMichiganPitPromenade(Transform venue, MichiganDetailSite[] existingSites)
    {
        var asset = Resources.Load<TextAsset>("Startup/MichiganGisV2Promenade");
        var layout = asset == null ? null : JsonUtility.FromJson<MichiganPromenadeLayout>(asset.text);
        if (layout?.pavements is not { Length: > 0 } || layout.sites is not { Length: > 0 })
            throw new InvalidOperationException("Michigan is missing the fitted pit promenade.");

        var concrete = MakeMaterial(new Color32(188, 181, 166, 255));
        foreach (var pavement in layout.pavements)
        {
            var vertices = Array.ConvertAll(pavement.points, point => Floor(point, MichiganPromenadePavingLift));
            AddRoadMesh(pavement.name, concrete, vertices, pavement.triangles, castShadows: false);
        }

        var promenade = CreateObject("Michigan pit promenade detail", venue).transform;
        var camping = CreateObject("Michigan campground and exterior canopies", venue).transform;
        var models = LoadTracksideCanopies(1.15f, 1.38f);
        models.RemoveAll(model => model.Source.name == "Canopy Tent");
        if (models.Count == 0)
            Debug.LogError("Michigan cannot load the shared branded canopy models.", this);
        var artwork = new TrackCanopyAppearance(this, definition.id);
        var furnishings = new IowaPitWorkMesh();
        var barrels = new Dictionary<Color32, IowaPitWorkMesh>();
        var raceFans = new List<(Vector3 Position, Vector3 Facing, int Seed)>();
        int canopyNumber = 0;
        foreach (var site in existingSites)
        {
            if (site.kind == "canopy")
                PlaceCanopy(camping, Floor(site.position), Facing(site), 8200 + canopyNumber * 37, false);
        }
        for (int i = 0; i < layout.sites.Length; i++)
        {
            var site = layout.sites[i];
            int seed = 50100 + i * 37;
            bool onPaving = site.kind != "fans";
            Vector3 floor = Floor(site.position, onPaving ? MichiganPromenadePavingLift : 0f);
            Quaternion heading = Facing(site);
            Vector3 forward = heading * Vector3.forward;
            Vector3 right = heading * Vector3.right;
            switch (site.kind)
            {
                case "canopy":
                    PlaceCanopy(promenade, floor, heading, seed, true);
                    break;
                case "concession":
                    Vector3 cart = floor - forward * .92f;
                    AddIowaConcessionCart(furnishings, cart, heading, i % 2 == 0);
                    AddIowaTrashBarrel(furnishings, cart + right * 1.74f);
                    QueueIowaStandingFan(floor + forward * .72f, -forward, seed);
                    QueueIowaStandingFan(floor - right * 1.58f + forward * .56f, -forward, seed + 1);
                    raceFans.Add((floor + forward * 1.53f, -forward, seed + 2));
                    raceFans.Add((floor + right * 1.17f + forward * 1.34f, -forward, seed + 3));
                    break;
                case "rest area":
                    TrackPortableToilet.TryPlace(promenade, "Michigan promenade portable toilet",
                        floor + right * 1.17f - forward * .75f, heading, new Vector3(1.21f, 2.25f, 1.18f), PreviewLayer);
                    AddMichiganPromenadeBench(furnishings, floor - right * .95f - forward * .58f, heading);
                    AddIowaTrashBarrel(furnishings, floor - right * 1.90f + forward * .28f);
                    QueueIowaStandingFan(floor - right * .7f + forward * .91f, forward, seed);
                    raceFans.Add((floor + forward * 1.53f, -right, seed + 1));
                    break;
                case "fans":
                    QueueIowaStandingFan(floor - right * .47f, forward, seed);
                    raceFans.Add((floor + right * .47f, forward, seed + 1));
                    break;
            }
        }
        AddIowaFanFurnishings(furnishings, "Michigan pit promenade carts, bins and benches");
        foreach (var batch in barrels)
            AddIowaFanFurnishings(batch.Value, "Michigan canopy bins", batch.Key);
        BuildIowaFans(promenade, "Michigan pit promenade fans", compactStanding: true);

        bakedFanAreaRaceCrowd = CreateObject("Michigan pit promenade race-day fans", promenade);
        foreach (var fan in raceFans)
            QueueIowaStandingFan(fan.Position, fan.Facing, fan.Seed);
        BuildIowaFans(bakedFanAreaRaceCrowd.transform, "Michigan pit promenade race-day fans", compactStanding: true);
        bakedFanAreaRaceCrowd.SetActive(false);

        Vector3 Floor(TrackPitPoint point, float lift = 0f) =>
            customLayout.ToTrackSpace(new Vector3(point.x, LevelOvalGroundElevation + lift, point.z));

        Quaternion Facing(MichiganDetailSite site) =>
            Quaternion.LookRotation(new Vector3(site.forward.x, 0f, site.forward.z), Vector3.up);

        void PlaceCanopy(Transform parent, Vector3 floor, Quaternion heading, int seed, bool pitBay)
        {
            if (models.Count == 0)
                return;
            int index = canopyNumber++;
            bool white = index % 3 == 0;
            var size = models[index % models.Count];
            // Keep the cans and fans inside the saved footprint for each canopy.
            Color32 color = artwork.PlaceBranded(parent, size, floor, heading, white);
            if (!barrels.TryGetValue(color, out var batch))
            {
                batch = new IowaPitWorkMesh();
                barrels.Add(color, batch);
            }
            Vector3 forward = heading * Vector3.forward;
            Vector3 right = heading * Vector3.right;
            AddIowaTrashBarrel(batch, floor + right * 1.67f - forward * .53f);
            QueueIowaStandingFan(floor - right * .55f + forward * .46f, right, seed);
            QueueIowaStandingFan(floor + right * .55f - forward * .40f, -right, seed + 1);
            if (pitBay)
            {
                raceFans.Add((floor + right * 1.50f + forward * .79f, -right, seed + 2));
                raceFans.Add((floor - right * 1.40f - forward * .65f, right, seed + 3));
            }
        }
    }

    private static void AddMichiganPromenadeBench(IowaPitWorkMesh mesh, Vector3 floor, Quaternion heading)
    {
        mesh.Box(floor + heading * new Vector3(0f, .46f, 0f), new Vector3(1.46f, .10f, .46f), heading, Part.Light);
        mesh.Box(floor + heading * new Vector3(0f, .73f, -.21f), new Vector3(1.46f, .32f, .08f), heading, Part.Light);
        foreach (float side in new[] { -.56f, .56f })
            mesh.Box(floor + heading * new Vector3(side, .22f, 0f), new Vector3(.10f, .44f, .38f), heading, Part.DarkMetal);
    }
}
