using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    [Serializable]
    private sealed class CharlottePrototypeSigns
    {
        public CharlotteFlagStand flagstand;
        public CharlotteRvBannerSite[] banners;
    }

    [Serializable]
    private sealed class CharlotteFlagStand
    {
        public Vector3 position, outward;
        public float leftPost, rightPost, ladder, postZ, ladderZ;
    }

    [Serializable]
    private sealed class CharlotteRvBannerSite
    {
        public Vector3 origin, forward, rearCenter, rearSize, roofFoot;
        public int rosterSeed;
    }

    private void AddCharlottePrototypeSigns()
    {
        var asset = Resources.Load<TextAsset>("Startup/CharlottePrototypeSigns");
        if (asset == null)
            return;
        var layout = JsonUtility.FromJson<CharlottePrototypeSigns>(asset.text);
        if (layout?.flagstand == null || layout.banners is not { Length: > 0 })
        {
            Debug.LogError("Charlotte GIS prototype is missing its flagstand or RV banner placements.", this);
            return;
        }

        var stand = layout.flagstand;
        BuildIowaFlagArmRig(AddIowaFlagStandScenery(
            authoredPlacement: (customLayout.ToTrackSpace(stand.position), stand.outward),
            authoredFootings: (stand.leftPost, stand.rightPost, stand.ladder),
            authoredOffsets: (stand.postZ, stand.ladderZ)));
        var flagpoles = new IowaPitWorkMesh();
        bool hasRoofFlags = false;
        foreach (var banner in layout.banners)
        {
            var heading = Quaternion.LookRotation(banner.forward);
            var space = new IowaParkingSpace(customLayout.ToTrackSpace(banner.origin),
                heading, banner.rearSize.x * .5f, -banner.rearCenter.z);
            AddTrackFacingRvBanner("Charlotte", space, new Bounds(banner.rearCenter, banner.rearSize),
                banner.rosterSeed);
            if (banner.roofFoot == Vector3.zero)
                continue;

            Vector3 foot = customLayout.ToTrackSpace(banner.roofFoot);
            flagpoles.Cylinder(foot, foot + Vector3.up * 1.07f, .013f, .011f, IowaPitWorkMesh.Part.Metal, 8);
            var roof = new IowaParkingSpace(foot, heading, .36f, .04f);
            var flag = new Bounds(new Vector3(-.35f, .728f, 0f), new Vector3(.77f, .573f, .04f));
            AddTrackFacingRvBanner("Charlotte", roof, flag, banner.rosterSeed);
            hasRoofFlags = true;
        }
        if (hasRoofFlags)
            IowaFlagStandMesh("Charlotte rooftop team flagpoles", transform, flagpoles,
                MakeMaterial(new Color32(135, 144, 151, 255)));
    }
}
