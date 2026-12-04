using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class BakedSpectators
    {
        public SpectatorSeatStrip[] seats;
        public BakedStandingSpectator[] standing;
        public BakedWalkingSpectator[] walking;
        public BakedFanArea[] fanAreas;
        public BakedStandingSpectator[] raceGrandstandStanding, raceFanAreaStanding;
        public BakedStandingSpectator[] infieldWallStanding, raceInfieldWallStanding;
        public BakedStandingSpectator[] martinsvilleFanAreaStanding;
        public BakedVenueStaff[] martinsvilleStaff;
    }

    [Serializable]
    private sealed class BakedFanArea
    {
        public Vector3 position, forward, up, barrel;
        public float scale;
        public bool corner;
        public BakedStandingSpectator[] standing;
        public BakedWalkingSpectator[] walking;
    }

    [Serializable]
    private sealed class SpectatorSeatStrip
    {
        public int section;
        public Vector3 start, end;
    }

    [Serializable]
    private sealed class BakedStandingSpectator
    {
        public Vector3 position, facing;
        public int seed;
        public float seatHeight;
    }

    [Serializable]
    private sealed class BakedWalkingSpectator
    {
        public Vector3 start, end;
        public int seed;
        public float[] groundHeights;
    }

    [Serializable]
    private sealed class BakedVenueStaff
    {
        public Vector3 position, facing;
        public int seed;
        public string role;
    }

    private BakedSpectators bakedSpectators;
    private Transform bakedFanAreaScenery, bakedInfieldWallScenery;
    private GameObject bakedGrandstandRaceCrowd, bakedFanAreaRaceCrowd, bakedInfieldWallRaceCrowd;

    private void ReadBakedTrackSpectators(string resource)
    {
        if (string.IsNullOrEmpty(resource))
            return;

        var asset = Resources.Load<TextAsset>(resource);
        if (asset != null)
            bakedSpectators = JsonUtility.FromJson<BakedSpectators>(asset.text);
        else
            Debug.LogError($"Baked venue could not load spectator placements at {resource}.", this);
    }

    // The walking-fan palette reads the car colors, so populate the crowd after the grid is initialized.
    private void AddBakedTrackSpectators()
    {
        if (bakedSpectators == null || grandstandScenery == null)
            return;

        if (bakedSpectators.seats is { Length: > 0 })
        {
            var attendance = grandstandScenery.AddComponent<GrandstandAttendance>();
            foreach (var row in bakedSpectators.seats)
            {
                Vector3 start = customLayout.ToTrackSpace(row.start);
                Vector3 end = customLayout.ToTrackSpace(row.end);
                float length = (end - start).magnitude;
                const float edgeClearance = .30f;
                float spacing = GrandstandMeshBuilder.SeatSpacing;
                int count = Mathf.FloorToInt((length - 2f * edgeClearance) / spacing);
                if (count < 1)
                    continue;

                Vector3 rear = Vector3.Cross(end - start, Vector3.up).normalized;
                float firstSeat = -(count - 1) * spacing * .5f;
                var strip = new GrandstandMeshBuilder.SeatStrip(new Vector3(firstSeat, 0f, 0f), count);
                attendance.Register($"Grandstand section {row.section:00}", strip, start, end, rear, rear, length);
            }
        }

        QueueBakedFans(bakedSpectators.standing, bakedSpectators.walking);
        BuildIowaFans(grandstandScenery.transform, grandstandScenery.name);
        AddBakedTrackFanAreas();

        if (bakedSpectators.infieldWallStanding is { Length: > 0 })
        {
            bakedInfieldWallScenery = CreateObject("Infield wall crowd", transform).transform;
            QueueBakedFans(bakedSpectators.infieldWallStanding, null);
            BuildIowaFans(bakedInfieldWallScenery, "Infield wall");
        }

        if (UsesMartinsvilleGisPrototype)
            AddMartinsvilleGisVenueStaff(bakedSpectators);
    }

    private void SetBakedSpectatorAttendance(RaceSessionKind session)
    {
        bool race = session == RaceSessionKind.Race;
        if (race && bakedSpectators != null)
        {
            bakedGrandstandRaceCrowd ??= BuildRaceCrowd(bakedSpectators.raceGrandstandStanding,
                grandstandScenery != null ? grandstandScenery.transform : null, "Race grandstand crowd");
            bakedFanAreaRaceCrowd ??= BuildRaceCrowd(bakedSpectators.raceFanAreaStanding,
                bakedFanAreaScenery, "Race fan-area crowd");
            bakedInfieldWallRaceCrowd ??= BuildRaceCrowd(bakedSpectators.raceInfieldWallStanding,
                bakedInfieldWallScenery, "Infield wall race crowd");
        }
        if (bakedGrandstandRaceCrowd != null)
            bakedGrandstandRaceCrowd.SetActive(race);
        if (bakedFanAreaRaceCrowd != null)
            bakedFanAreaRaceCrowd.SetActive(race);
        if (bakedInfieldWallRaceCrowd != null)
            bakedInfieldWallRaceCrowd.SetActive(race);

        GameObject BuildRaceCrowd(BakedStandingSpectator[] fans, Transform parent, string name)
        {
            if (fans is not { Length: > 0 } || parent == null)
                return null;
            var crowd = CreateObject(name, parent);
            QueueBakedFans(fans, null);
            BuildIowaFans(crowd.transform, name, compactStanding: true);
            return crowd;
        }
    }

    private void QueueBakedFans(BakedStandingSpectator[] standing, BakedWalkingSpectator[] walking)
    {
        if (standing != null)
            foreach (var fan in standing)
                QueueIowaStandingFan(customLayout.ToTrackSpace(fan.position), fan.facing, fan.seed, seatHeight: fan.seatHeight);
        if (walking != null)
            foreach (var fan in walking)
                QueueIowaWalkingFan(customLayout.ToTrackSpace(fan.start), customLayout.ToTrackSpace(fan.end),
                    fan.seed, groundHeights: fan.groundHeights);
    }

    private void AddBakedTrackFanAreas()
    {
        if (bakedSpectators.fanAreas is not { Length: > 0 })
            return;

        var models = LoadTracksideCanopies(1.15f, 1.38f, includeCorner: true);
        var tent = models.Find(model => model.Source.name == "Canopy Tent");
        var corner = models.Find(model => model.Source.name == "Canopy Corner");
        if (tent.Source == null || (corner.Source == null && Array.Exists(bakedSpectators.fanAreas, area => area.corner)))
        {
            Debug.LogError("The baked venue cannot load its shared fan-area canopy models.", this);
            return;
        }

        var parent = CreateObject("Grandstand fan areas", transform).transform;
        bakedFanAreaScenery = parent;
        var appearance = new TrackCanopyAppearance(this, definition.id);
        var bins = new Dictionary<Color32, IowaPitWorkMesh>();
        for (int i = 0; i < bakedSpectators.fanAreas.Length; i++)
        {
            var area = bakedSpectators.fanAreas[i];
            var model = area.corner ? corner : tent;
            model.Scale *= area.scale;
            Vector3 position = customLayout.ToTrackSpace(area.position);
            var rotation = Quaternion.LookRotation(area.forward, area.up);
            bool white = i % 3 == 0;
            Color32 fabric = appearance.PlaceBranded(parent, model, position, rotation, white);
            if (!bins.TryGetValue(fabric, out var mesh))
            {
                mesh = new IowaPitWorkMesh();
                bins.Add(fabric, mesh);
            }
            AddIowaTrashBarrel(mesh, customLayout.ToTrackSpace(area.barrel));
            QueueBakedFans(area.standing, area.walking);
        }

        foreach (var bin in bins)
            AddIowaFanFurnishings(bin.Value, "Grandstand fan-area trash cans", bin.Key);
        BuildIowaFans(parent, "Grandstand fan-area");
    }
}
