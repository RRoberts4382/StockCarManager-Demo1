using System;
using UnityEngine;

public sealed partial class TrackPreview
{
    private const string RichmondRecoveryResource = "Startup/RichmondGisRecoveryRoutes";
    private const float RichmondRecoveryPitTransition = 32f;

    private bool UsesRichmondGisRecovery => UsesRichmondGisPrototype && richmondGisBakedPitData != null;
    private bool UsesRoutedPitRecovery => UsesKansasGisPrototype || UsesRichmondGisRecovery || UsesMichiganGisRecovery;

    private void AddRichmondGisRecovery()
    {
        var asset = Resources.Load<TextAsset>(RichmondRecoveryResource);
        var layout = asset == null ? null : JsonUtility.FromJson<KansasRecoveryLayout>(asset.text);
        if (!ValidRichmondRecoveryLayout(layout))
        {
            Debug.LogError("Richmond recovery requires ten routed tow bays and one ambulance bay at the two paved access gates.", this);
            return;
        }

        int truck = 0;
        foreach (var site in layout.sites)
        foreach (var bay in site.bays)
        {
            Vector3[] outbound = Array.ConvertAll(bay.outbound, customLayout.ToTrackSpace);
            Vector3 facing = Vector3.ProjectOnPlane(outbound[1] - outbound[0], Vector3.up);
            string label = bay.ambulance ? "Richmond staged ambulance" : $"Richmond tow truck {++truck:00}";
            bool parkedAmbulance = bay.ambulance && !AmbulanceResponseEnabled;
            Transform vehicle = CreateResponseVehicle(label, outbound[0], Quaternion.LookRotation(facing, Vector3.up),
                ambulance: bay.ambulance, parkedAmbulance: parkedAmbulance);
            if (parkedAmbulance)
                continue;

            Vector3[] homebound = Array.ConvertAll(bay.homebound, customLayout.ToTrackSpace);
            float station = TrackUtilityGeometry.ClosestMainDistance(customLayout, lapLength, outbound[^1]);
            iowaResponseUnits.Add(new IowaResponseUnit(vehicle, site.gate, bay.ambulance, outbound, station, homebound));
        }
    }

    private static bool ValidRichmondRecoveryLayout(KansasRecoveryLayout layout)
    {
        if (layout?.sites is not { Length: 2 } || layout.sites[0]?.gate != 1 || layout.sites[1]?.gate != 2)
            return false;

        int ambulances = 0;
        foreach (var site in layout.sites)
        {
            if (site.bays == null)
                return false;

            int trucks = 0;
            foreach (var bay in site.bays)
            {
                if (bay == null || !ValidKansasRecoveryPath(bay.outbound) || !ValidKansasRecoveryPath(bay.homebound) ||
                    (bay.outbound[0] - bay.homebound[^1]).sqrMagnitude > .0001f)
                    return false;
                if (bay.ambulance)
                    ambulances++;
                else
                    trucks++;
            }
            if (trucks != 5)
                return false;
        }
        return ambulances == 1;
    }
}
